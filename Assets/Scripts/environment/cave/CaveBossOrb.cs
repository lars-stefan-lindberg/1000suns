using System;
using System.Collections.Generic;
using UnityEngine;

// Magical orb used against CaveBossFight.
// Dee grabs it with the shadow pull, which puts it "in play" (the other orbs can't be grabbed meanwhile).
// Released it hangs in the air. While in play, a force push sends it flying horizontally.
// Hits the exposed boss heart -> consumed. Bounces off the boss body, touches a tentacle or gets too far to the right
// -> back to its home position.
// Snap points (MagicOrbSnapPoint) make lining up a shot easier: released inside a snap radius, the orb slowly gravitates
// to the point and locks there (the point shows its beam). Held, it snaps there for a moment, then Dee can drag it on.
// A locked orb can still be grabbed and dragged away, or force pushed.
// The home position is fixed by default, or driven by a CaveBossOrbOrbit (the orb then circles while resting).
// A reserve orb (e.g. the big orb for the final stage) can't be grabbed until all regular orbs are used up and
// UnlockReserveOrbsIfRegularOrbsUsedUp is called.
// The orb phases through everything solid: its colliders are made triggers on the PhasingPullable layer, so it can be
// dragged through ground and platforms (and grabbed while inside them) and the players can't stand on it.
// It still gets trigger callbacks from the boss hurtbox and tentacle hazards (Enemies), Eli's projectile (Default)
// and Dee's PullableDetector (Pullable), which the layer collision matrix must allow.
// Setup: Rigidbody2D (Kinematic, gravity 0, rotation frozen), a collider and a Pullable (on this object or a child).
public class CaveBossOrb : MonoBehaviour
{
    [Header("Reserve")]
    [Tooltip("Locked (can't be grabbed) until all regular orbs have been used up and the boss unlocks it, e.g. the big orb for the final stage.")]
    [SerializeField] private bool _isReserve;

    [Header("Push")]
    [Tooltip("Horizontal distance the orb flies when force pushed.")]
    [SerializeField] private float _flyDistance = 8f;
    [SerializeField] private float _flySpeed = 14f;
    [Tooltip("How fast the orb slows down after being released from the pull.")]
    [SerializeField] private float _deceleration = 20f;

    [Header("Reset")]
    [Tooltip("The orb is reset if it gets this far to the right of its home position.")]
    [SerializeField] private float _maxDistanceRight = 15f;

    [Header("Return Movement")]
    [Tooltip("Normal speed (units per second) the orb flies back to its home position when reset.")]
    [SerializeField] private float _returnSpeed = 10f;
    [Tooltip("Speed (units per second) right after the orb is touched, easing into the normal return speed.")]
    [SerializeField] private float _returnBurstSpeed = 22f;
    [Tooltip("Distance (units) over which the burst speed eases into the normal return speed.")]
    [SerializeField] private float _returnBurstDistance = 3f;
    [Tooltip("Distance (units) from the home position where the orb starts slowing down.")]
    [SerializeField] private float _returnSlowdownDistance = 1.5f;
    [Tooltip("Speed (units per second) the orb has slowed down to when it reaches the home position.")]
    [SerializeField] private float _returnArrivalSpeed = 4f;

    [Header("Snapping (MagicOrbSnapPoint)")]
    [Tooltip("A released orb gravitates towards the snap point at this many units per second per unit of distance, so it slows down as it gets close.")]
    [SerializeField, Min(0f)] private float _gravitateSpeedPerDistance = 2f;
    [Tooltip("Slowest speed (units per second) of a gravitating orb, so it always arrives.")]
    [SerializeField, Min(0.01f)] private float _gravitateMinSpeed = 0.6f;
    [Tooltip("Fastest speed (units per second) of a gravitating orb.")]
    [SerializeField, Min(0.01f)] private float _gravitateMaxSpeed = 4f;
    [Tooltip("Roughly how long (seconds) a held orb takes to ease into the snap point. It carries its current motion into the snap and slows down smoothly as it arrives. Lower = snappier.")]
    [SerializeField, Min(0.01f)] private float _heldSnapSmoothTime = 0.08f;
    [Tooltip("Top speed (units per second) of a held orb easing into the snap point.")]
    [SerializeField, Min(0.01f)] private float _heldSnapSpeed = 14f;
    [Tooltip("Longest time (seconds) a held orb stays snapped before Dee can drag it on.")]
    [SerializeField, Min(0f)] private float _heldSnapHoldDuration = 0.3f;
    [Tooltip("The hold can be broken early by steering away, but only after the orb has been snapped this long (seconds). " +
             "Keeps the snap noticeable when the player drags straight through the point.")]
    [SerializeField, Min(0f)] private float _heldSnapMinHoldDuration = 0.1f;
    [Tooltip("Steering at least this fast (units per second, stick or mouse aim) breaks the hold early. " +
             "Full stick is the grip's max speed (8.5), and the mouse aim gives about 6 per unit the aim point is away from the orb.")]
    [SerializeField, Min(0f)] private float _heldSnapBreakSteerSpeed = 3f;
    [Tooltip("After a held snap (or grabbing a locked orb), the orb has to leave the held snap radius times this before it snaps to that point again while held.")]
    [SerializeField, Min(1f)] private float _heldSnapExitRadiusMultiplier = 1.2f;

    private const string PhasingLayerName = "PhasingPullable";

    // Distance at which a snapping orb is considered to have arrived at the snap point
    private const float SnapArrivalThreshold = 0.01f;
    // A held snap gives up if the orb can't reach the point within this many seconds, or this many smooth times if longer
    private const float MaxHeldSnapTravelTime = 0.5f;
    private const float MaxHeldSnapTravelSmoothTimes = 6f;
    private const float NotArrived = -1f;

    // Distance at which the returning orb snaps to its home position
    private const float ReturnArrivalThreshold = 0.01f;
    // Lower bound for the return speed so a misconfigured arrival speed can't leave the orb stuck
    private const float MinReturnSpeed = 0.5f;

    // Shared state of all active orbs: only one can be in play, and grabbing can be disabled (e.g. before the fight starts)
    private static readonly List<CaveBossOrb> _orbs = new List<CaveBossOrb>();
    private static bool _grabbingEnabled;
    public static CaveBossOrb InPlay { get; private set; }

    /// <summary>
    /// Raised when the orb in play touches a tentacle hazard and resets. Passes the hazard collider that was touched.
    /// </summary>
    public static event Action<Collider2D> HitByTentacle;

    /// <summary>
    /// Raised when a released orb has gravitated to a snap point and locked into place.
    /// </summary>
    public static event Action LockedToSnapPoint;

    /// <summary>
    /// Raised when Dee grabs an orb that's locked into a snap point.
    /// </summary>
    public static event Action GrabbedFromSnapPoint;

    /// <summary>
    /// Raised right after a force push launches an orb that was locked into a snap point.
    /// </summary>
    public static event Action<CaveBossOrb> LaunchedFromSnapPoint;

    /// <summary>
    /// Raised when a launched orb stops flying for any reason: it hit the heart, bounced off, touched a tentacle,
    /// was grabbed or reached the end of its flight.
    /// </summary>
    public static event Action<CaveBossOrb> FlightEnded;

    private Rigidbody2D _rigidBody;
    private Pullable _pullable;
    private Collider2D[] _colliders;
    private Vector2 _homePosition;
    // Speed (units per second) the home position currently moves at, added to the return speed so a moving home can be caught
    private float _homeSpeed;
    private bool _wasPulled;
    private bool _isFlying;
    private float _flyStartX;
    private int _flyDirection;
    private bool _isReturning;
    private Vector2 _returnFromPosition;
    private bool _isReserveUnlocked;

    // Snap point a released orb is gravitating towards or locked at
    private MagicOrbSnapPoint _releasedSnapPoint;
    private bool _isLockedToSnapPoint;
    // Snap point a held orb is snapping to for a moment
    private MagicOrbSnapPoint _heldSnapPoint;
    private float _heldSnapStartTime;
    private float _heldSnapArrivalTime = NotArrived;
    // Easing velocity of a held orb moving into its snap point (SmoothDamp state)
    private Vector2 _heldSnapVelocity;
    // Snap point the held orb has to leave before it can snap to it again
    private MagicOrbSnapPoint _snapPointToExit;

    private bool IsInPlay => InPlay == this;
    private bool IsLocked => _isReserve && !_isReserveUnlocked;

    /// <summary>
    /// True while the orb rests at its home position: not in play, not grabbed, not flying and not returning.
    /// </summary>
    public bool IsResting => !_isReturning && !IsInPlay && !_isFlying && !_pullable.IsPulled
        && _rigidBody.bodyType == RigidbodyType2D.Kinematic;

    /// <summary>True while the orb flies after a force push.</summary>
    public bool IsFlying => _isFlying;

    /// <summary>Speed (units per second) of a force pushed orb.</summary>
    public float FlySpeed => _flySpeed;

    /// <summary>Horizontal direction of the current flight: -1 left, 1 right.</summary>
    public int FlyDirection => _flyDirection;

    /// <summary>Horizontal distance the flying orb still travels before it stops and hangs in the air.</summary>
    public float RemainingFlyDistance => Mathf.Max(0f, _flyDistance - Mathf.Abs(_rigidBody.position.x - _flyStartX));

    /// <summary>World bounds of all enabled orb colliders. Empty (size zero, at the orb) if none is enabled.</summary>
    public Bounds GetColliderBounds() {
        Bounds bounds = new Bounds(_rigidBody.position, Vector3.zero);
        bool hasBounds = false;
        foreach (var orbCollider in _colliders) {
            if (!orbCollider.enabled) continue;
            if (hasBounds) bounds.Encapsulate(orbCollider.bounds);
            else bounds = orbCollider.bounds;
            hasBounds = true;
        }
        return bounds;
    }

    public static void SetGrabbingEnabled(bool enabled) {
        _grabbingEnabled = enabled;
        foreach (var orb in _orbs) orb.UpdateGrabbable();
    }

    /// <summary>
    /// Unlocks the reserve orbs if no regular orb is left (consumed orbs are disabled and no longer count).
    /// Returns true if the reserve orbs are unlocked after the call.
    /// </summary>
    public static bool UnlockReserveOrbsIfRegularOrbsUsedUp() {
        foreach (var orb in _orbs)
            if (!orb._isReserve) return false;
        foreach (var orb in _orbs) {
            orb._isReserveUnlocked = true;
            orb.UpdateGrabbable();
        }
        return true;
    }

    private static void SetInPlay(CaveBossOrb orb) {
        InPlay = orb;
        foreach (var other in _orbs) other.UpdateGrabbable();
    }

    private void UpdateGrabbable() {
        if (!IsInPlay) _pullable.SetImmune(_isReturning || IsLocked || !_grabbingEnabled || InPlay != null);
    }

    void Awake() {
        _rigidBody = GetComponent<Rigidbody2D>();
        _pullable = GetComponentInChildren<Pullable>();
        _colliders = GetComponentsInChildren<Collider2D>();
        MakePhasing();
        // The orb can end up inside the ground, so Dee must be able to grab it without line of sight
        _pullable.DetectableThroughSurfaces = true;
        _homePosition = _rigidBody.position;
        _rigidBody.gravityScale = 0f;
        // Kinematic bodies need this to get trigger callbacks from the boss hurtbox and tentacle colliders
        _rigidBody.useFullKinematicContacts = true;
        _rigidBody.bodyType = RigidbodyType2D.Kinematic;
    }

    void OnEnable() {
        _orbs.Add(this);
        UpdateGrabbable();
    }

    void OnDisable() {
        _orbs.Remove(this);
        ClearReleasedSnap();
        EndHeldSnap();
        if (IsInPlay) SetInPlay(null);
        // Complete an interrupted return instantly so the orb isn't left without colliders
        if (_isReturning) {
            TeleportTo(_homePosition);
            FinishReturn();
        }
    }

    // Done in code so every orb gets it, also the ones set up directly in a scene.
    // Triggers have no collision response, so platform effectors (which ignore the layer settings) can't stop the orb either.
    // The layer keeps the orb out of the players' ground checks, which also hit triggers.
    private void MakePhasing() {
        int phasingLayer = LayerMask.NameToLayer(PhasingLayerName);
        if (phasingLayer < 0) Debug.LogError($"CaveBossOrb: layer '{PhasingLayerName}' is missing.", this);
        foreach (var orbCollider in _colliders) {
            orbCollider.isTrigger = true;
            if (phasingLayer >= 0) orbCollider.gameObject.layer = phasingLayer;
        }
    }

    /// <summary>
    /// Instantly moves the home position, and the orb itself if it's resting. Use for the initial placement.
    /// </summary>
    public void SnapToHomePosition(Vector2 homePosition) {
        _homePosition = homePosition;
        _homeSpeed = 0f;
        if (IsResting) TeleportTo(homePosition);
    }

    /// <summary>
    /// Moves the home position. A resting orb follows it, a returning orb flies towards its new location.
    /// Call once per FixedUpdate so the home movement speed can be tracked.
    /// </summary>
    public void FollowHomePosition(Vector2 homePosition) {
        _homeSpeed = Vector2.Distance(_homePosition, homePosition) / Time.fixedDeltaTime;
        _homePosition = homePosition;
        if (IsResting) _rigidBody.MovePosition(homePosition);
    }

    void FixedUpdate() {
        if (_isReturning) {
            ReturnToHome();
            return;
        }

        bool isPulled = _pullable.IsPulled;
        if (isPulled && !_wasPulled) OnGrabbed();
        else if (!isPulled && _wasPulled) EndHeldSnap();
        _wasPulled = isPulled;

        UpdateSnapPointToExit();

        if (isPulled)
            UpdateHeldSnap();
        else if (_isFlying)
            Fly();
        else if (_releasedSnapPoint != null)
            GravitateToSnapPoint();
        else if (TryStartGravitating())
            GravitateToSnapPoint();
        else if (_rigidBody.bodyType == RigidbodyType2D.Dynamic) {
            _rigidBody.velocity = Vector2.MoveTowards(_rigidBody.velocity, Vector2.zero, _deceleration * Time.fixedDeltaTime);
            if (_rigidBody.velocity == Vector2.zero) Hang();
        }

        if (IsInPlay && _rigidBody.position.x > _homePosition.x + _maxDistanceRight)
            ResetOrb();
    }

    private void OnGrabbed() {
        StopFlying();
        bool wasLockedToSnapPoint = _isLockedToSnapPoint;
        ClearReleasedSnap();
        if (wasLockedToSnapPoint) GrabbedFromSnapPoint?.Invoke();
        // Grabbing an orb that's at a snap point must not snap it right back, so it can be dragged away
        _snapPointToExit = MagicOrbSnapPoint.FindClosestInHeldSnapRange(_rigidBody.position);
        _rigidBody.bodyType = RigidbodyType2D.Dynamic;
        if (!IsInPlay) SetInPlay(this);
    }

    // Starts gravitating towards a snap point if the released orb (in play) is within its release radius
    private bool TryStartGravitating() {
        if (!IsInPlay) return false;
        MagicOrbSnapPoint snapPoint = MagicOrbSnapPoint.FindClosestInReleaseRange(_rigidBody.position);
        if (snapPoint == null) return false;
        _releasedSnapPoint = snapPoint;
        _isLockedToSnapPoint = false;
        _rigidBody.velocity = Vector2.zero;
        _rigidBody.bodyType = RigidbodyType2D.Kinematic;
        return true;
    }

    // Slowly moves the released orb to its snap point, slowing down as it closes in, and locks it there on arrival
    private void GravitateToSnapPoint() {
        if (_isLockedToSnapPoint) return;

        Vector2 target = _releasedSnapPoint.Position;
        float distance = Vector2.Distance(_rigidBody.position, target);
        float speed = Mathf.Clamp(distance * _gravitateSpeedPerDistance, _gravitateMinSpeed, Mathf.Max(_gravitateMinSpeed, _gravitateMaxSpeed));
        Vector2 nextPosition = Vector2.MoveTowards(_rigidBody.position, target, speed * Time.fixedDeltaTime);
        if (Vector2.Distance(nextPosition, target) <= SnapArrivalThreshold) {
            TeleportTo(target);
            _isLockedToSnapPoint = true;
            _releasedSnapPoint.SetBeamActive(true);
            LockedToSnapPoint?.Invoke();
            return;
        }
        _rigidBody.MovePosition(nextPosition);
    }

    // Stops gravitating or unlocks the orb from its snap point, hiding the beam
    private void ClearReleasedSnap() {
        if (_releasedSnapPoint != null) _releasedSnapPoint.SetBeamActive(false);
        _releasedSnapPoint = null;
        _isLockedToSnapPoint = false;
    }

    // While held: eases into a snap point the orb comes close to, holds it there for a moment (or until the player
    // steers away after the minimum hold), then gives control back to Dee
    private void UpdateHeldSnap() {
        if (_heldSnapPoint == null) {
            MagicOrbSnapPoint snapPoint = MagicOrbSnapPoint.FindClosestInHeldSnapRange(_rigidBody.position);
            if (snapPoint == null || snapPoint == _snapPointToExit) return;
            StartHeldSnap(snapPoint);
        }

        if (_heldSnapArrivalTime == NotArrived) {
            MoveIntoHeldSnapPoint();
            return;
        }

        _rigidBody.velocity = Vector2.zero;
        float heldTime = Time.fixedTime - _heldSnapArrivalTime;
        bool isSteeringAway = heldTime >= _heldSnapMinHoldDuration
            && ShadowTwinPull.obj.GetHeldObjectSteerTargetVelocity().magnitude >= _heldSnapBreakSteerSpeed;
        if (heldTime >= _heldSnapHoldDuration || isSteeringAway) EndHeldSnap();
    }

    // Eases towards the snap point, carrying in the orb's motion and slowing down smoothly, and lands exactly on it
    private void MoveIntoHeldSnapPoint() {
        Vector2 position = _rigidBody.position;
        Vector2 target = _heldSnapPoint.Position;
        float maxTravelTime = Mathf.Max(MaxHeldSnapTravelTime, _heldSnapSmoothTime * MaxHeldSnapTravelSmoothTimes);
        if (Time.fixedTime - _heldSnapStartTime > maxTravelTime) {
            EndHeldSnap();
            return;
        }

        Vector2 nextPosition = Vector2.SmoothDamp(position, target, ref _heldSnapVelocity,
            _heldSnapSmoothTime, _heldSnapSpeed, Time.fixedDeltaTime);
        if (Vector2.Distance(nextPosition, target) <= SnapArrivalThreshold) {
            nextPosition = target;
            _heldSnapArrivalTime = Time.fixedTime;
        }
        _rigidBody.velocity = (nextPosition - position) / Time.fixedDeltaTime;
    }

    private void StartHeldSnap(MagicOrbSnapPoint snapPoint) {
        _heldSnapPoint = snapPoint;
        _heldSnapStartTime = Time.fixedTime;
        _heldSnapArrivalTime = NotArrived;
        _heldSnapVelocity = _rigidBody.velocity;
        _pullable.IsGripSteeringSuspended = true;
    }

    // Gives control back to Dee. The orb has to leave the point before it snaps to it again
    private void EndHeldSnap() {
        if (_heldSnapPoint == null) return;
        _snapPointToExit = _heldSnapPoint;
        _heldSnapPoint = null;
        _heldSnapArrivalTime = NotArrived;
        _heldSnapVelocity = Vector2.zero;
        _pullable.IsGripSteeringSuspended = false;
        if (_pullable.IsPulled) _rigidBody.velocity = Vector2.zero;
    }

    private void UpdateSnapPointToExit() {
        if (_snapPointToExit != null && !_snapPointToExit.IsInHeldSnapRange(_rigidBody.position, _heldSnapExitRadiusMultiplier))
            _snapPointToExit = null;
    }

    private void Launch(int direction) {
        ClearReleasedSnap();
        _isFlying = true;
        _flyDirection = direction;
        _flyStartX = _rigidBody.position.x;
        _rigidBody.bodyType = RigidbodyType2D.Dynamic;
    }

    private void Fly() {
        if (Mathf.Abs(_rigidBody.position.x - _flyStartX) >= _flyDistance) {
            Hang();
            return;
        }
        _rigidBody.velocity = new Vector2(_flyDirection * _flySpeed, 0f);
    }

    // Stops and stays in the air
    private void Hang() {
        StopFlying();
        _rigidBody.velocity = Vector2.zero;
        _rigidBody.bodyType = RigidbodyType2D.Kinematic;
    }

    private void StopFlying() {
        if (!_isFlying) return;
        _isFlying = false;
        FlightEnded?.Invoke(this);
    }

    // The boss body, heart hitbox and tentacle hazard colliders must be on a layer that collides with the orb's layer (e.g. Enemies)
    void OnTriggerEnter2D(Collider2D other) {
        if (!IsInPlay) return;

        if (other.CompareTag("Projectile")) {
            if (!_pullable.IsPulled) {
                bool wasLockedToSnapPoint = _isLockedToSnapPoint;
                Launch(other.GetComponent<Projectile>().horizontalDirection);
                if (wasLockedToSnapPoint) LaunchedFromSnapPoint?.Invoke(this);
            }
        } else if (CaveBossTentacleChain.IsHazard(other)) {
            ResetOrb();
            HitByTentacle?.Invoke(other);
        } else if (_isFlying) {
            CaveBossFight boss = other.GetComponentInParent<CaveBossFight>();
            if (boss == null) return;
            if (boss.IsHeartHitbox(other)) {
                if (boss.TryTakeHit()) Consume();
                else ResetOrb();
            } else if (boss.IsBodyCollider(other) && !IsTouchingHeart(boss)) {
                // The body never takes damage, the orb bounces off and flies home
                ResetOrb();
            }
        }
    }

    // The body and the heart can be entered in the same physics step in any order, so a body contact
    // is ignored while the orb also overlaps the exposed heart, letting the heart contact count as the hit
    private bool IsTouchingHeart(CaveBossFight boss) {
        foreach (var orbCollider in _colliders)
            if (boss.IsOverlappingHeart(orbCollider)) return true;
        return false;
    }

    /// <summary>
    /// Takes the orb out of play and makes it fly back to its home position at the return speed.
    /// The orb can't be grabbed until it has arrived.
    /// </summary>
    public void ResetOrb() {
        if (!IsInPlay) return;
        ReleaseFromPull();
        Hang();
        _isReturning = true;
        _returnFromPosition = _rigidBody.position;
        // No collisions on the way back, so the orb doesn't bump into the player or other objects
        SetCollidersEnabled(false);
        // Out of play right away so the boss stops targeting it, but it stays immune while returning
        SetInPlay(null);
    }

    // Moves the kinematic body towards the (possibly moving) home position, finishing the reset on arrival
    private void ReturnToHome() {
        float speed = GetReturnSpeed();
        Vector2 nextPosition = Vector2.MoveTowards(_rigidBody.position, _homePosition, speed * Time.fixedDeltaTime);
        if (Vector2.Distance(nextPosition, _homePosition) <= ReturnArrivalThreshold) {
            TeleportTo(_homePosition);
            FinishReturn();
            return;
        }
        _rigidBody.MovePosition(nextPosition);
    }

    // Burst speed easing into the normal speed after leaving, then easing down to the arrival speed near the home position.
    // The home movement speed is added on top so the orb always closes in on a moving home.
    private float GetReturnSpeed() {
        float travelledDistance = Vector2.Distance(_returnFromPosition, _rigidBody.position);
        float remainingDistance = Vector2.Distance(_rigidBody.position, _homePosition);

        float burstProgress = _returnBurstDistance > 0f ? Mathf.Clamp01(travelledDistance / _returnBurstDistance) : 1f;
        float speed = Mathf.Lerp(_returnBurstSpeed, _returnSpeed, Mathf.SmoothStep(0f, 1f, burstProgress));

        if (remainingDistance < _returnSlowdownDistance) {
            float slowdownProgress = 1f - remainingDistance / _returnSlowdownDistance;
            speed = Mathf.Lerp(speed, _returnArrivalSpeed, Mathf.SmoothStep(0f, 1f, slowdownProgress));
        }

        // Never stall before reaching the home position
        return Mathf.Max(speed, MinReturnSpeed) + _homeSpeed;
    }

    // Restores collisions and grabbing once the orb is back at its home position
    private void FinishReturn() {
        _isReturning = false;
        SetCollidersEnabled(true);
        UpdateGrabbable();
    }

    private void TeleportTo(Vector2 position) {
        _rigidBody.position = position;
        transform.position = new Vector3(position.x, position.y, transform.position.z);
    }

    private void SetCollidersEnabled(bool enabled) {
        foreach (var orbCollider in _colliders) orbCollider.enabled = enabled;
    }

    // Disabling also takes it out of play
    private void Consume() {
        ReleaseFromPull();
        Hang();
        gameObject.SetActive(false);
    }

    // Also ends any snapping, so a reset or consumed orb never keeps a beam or a suspended grip
    private void ReleaseFromPull() {
        EndHeldSnap();
        ClearReleasedSnap();
        _snapPointToExit = null;
        if (_pullable.IsPulled) ShadowTwinPull.obj.CancelPulling();
        _wasPulled = false;
    }
}
