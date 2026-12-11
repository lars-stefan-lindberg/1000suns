using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;
using UnityEngine.Serialization;
using Random = UnityEngine.Random;

// Stationary cave boss for the boss fight room. Glides in, attacks with tentacles while the player
// hits its heart (CaveBossHeart) with CaveBossOrbs, grows guard tentacles after each hit and retreats to the left after the last hit.
// The heart comes out now and then (timing per stage) and is the only weak spot; orbs bounce off the body.
// Hits needed = number of stages; stage index = hits taken so far.
public class CaveBossFight : MonoBehaviour
{
    [Serializable]
    public class Stage {
        [Tooltip("Guard tentacles that grow out when this stage starts.")]
        public CaveBossGuardTentacle[] guardTentacles;
        [Min(0.1f)] public float minAttackInterval = 3f;
        [Min(0.1f)] public float maxAttackInterval = 5f;
        [Tooltip("Optional, together with Attack Range Max Y. Lowest Y attack tentacles can spawn at during this stage. " +
                 "Targets outside the range are attacked at this Y.")]
        public Transform attackRangeMinY;
        [Tooltip("Optional, together with Attack Range Min Y. Highest Y attack tentacles can spawn at during this stage.")]
        public Transform attackRangeMaxY;

        [Header("Fixed Attacks (optional)")]
        [Tooltip("When on and Fixed Attack Positions are set, the attack tentacles spawn at those positions instead of aiming " +
                 "at the player or the orb in play. When off, the positions are kept but ignored.")]
        public bool useFixedAttacks;
        [Tooltip("Used when Use Fixed Attacks is on. The attack tentacles spawn at these positions, one attack per interval, " +
                 "in this order, looping. The order restarts with the first position when the stage starts.")]
        public Transform[] fixedAttackPositions;
        [Tooltip("Distance (world units) the fixed attack tentacles lunge to the right from their position.")]
        [Min(0.1f)] public float fixedAttackLength = DefaultFixedAttackLength;
        [Tooltip("Seconds between two fixed attacks. Replaces Min/Max Attack Interval while fixed attacks are used.")]
        [Min(0.1f)] public float fixedAttackInterval = DefaultFixedAttackInterval;

        [Header("Heart")]
        [Tooltip("How often and how long the heart comes out during this stage.")]
        public CaveBossHeart.ExposureSettings heartExposure = new CaveBossHeart.ExposureSettings();

        public bool HasAttackRange => attackRangeMinY != null && attackRangeMaxY != null;
        public bool HasFixedAttacks => useFixedAttacks && fixedAttackPositions != null && fixedAttackPositions.Length > 0;
    }

    private const float DefaultFixedAttackLength = 12f;
    private const float DefaultFixedAttackInterval = 2f;
    private const float DefaultOrbLockedAttackPause = 2.5f;
    private const float DefaultOrbLockedAttackPauseCooldown = 3f;
    private const float DefaultHeartAttackClearance = 1.5f;
    private const float DefaultBlockedAttackRetryDelay = 0.5f;
    private const float DefaultHitPredictionMargin = 0.1f;
    // The orb's path is checked up to this distance (units) before the heart's front, so the heart itself and the body
    // edge right behind it don't count as obstacles
    private const float HitPredictionPathEndInset = 0.05f;
    private const int MaxPathOverlapResults = 32;

    private enum State { Idle, Entering, Fighting, HitReaction, Retreating }

    private const float NormalWiggleSpeed = 1f;
    private const float MinimumFadeDuration = 0.01f;
    // The continuous rumble re-applies a camera shake of this length every frame, so it stops shortly after the rumble is stopped
    private const float ContinuousRumbleShakeRefreshDuration = 0.1f;

    [Header("Movement")]
    [Tooltip("Where the boss stops after entering. Only X is used.")]
    [SerializeField] private Transform _fightPosition;
    [SerializeField] private float _enterSpeed = 2f;
    [SerializeField] private float _retreatSpeed = 1.5f;
    [Tooltip("Distance the boss retreats to the left before despawning.")]
    [SerializeField] private float _retreatDistance = 15f;

    [Header("Stages (index = hits taken)")]
    [SerializeField] private Stage[] _stages = new Stage[4];

    [Header("Attack")]
    [SerializeField] private CaveBossAttackTentacle _attackTentaclePrefab;
    [Tooltip("Attack tentacles spawn at this X (inside the body), at the target's Y.")]
    [SerializeField] private Transform _attackRoot;

    [Header("Static Tentacles")]
    [Tooltip("Tentacles that stay attached to the body. Each target keeps its offset from the body, so the tentacles follow it when it moves.")]
    [SerializeField] private CaveBoss.TentacleSlot[] _tentacles;
    [Tooltip("Wiggle speed multiplier of the static tentacles at the peak of a hit.")]
    [SerializeField, Min(0f)] private float _tentacleHitWiggleSpeed = 3f;
    [Tooltip("Seconds for the hit wiggle to fade back to normal.")]
    [SerializeField, Min(MinimumFadeDuration)] private float _tentacleHitWiggleFadeDuration = 1.5f;
    [Tooltip("Wiggle speed multiplier kept from the final hit until the boss despawns.")]
    [SerializeField, Min(0f)] private float _tentacleDefeatedWiggleSpeed = 3f;
    [Tooltip("How quickly the wiggle speed reacts to changes. Higher = snappier.")]
    [SerializeField, Min(0f)] private float _tentacleWiggleResponse = 8f;

    [Header("Body & Heart")]
    [Tooltip("Trigger collider covering the body. Never takes damage, orbs flying into it bounce back home.")]
    [FormerlySerializedAs("_hurtbox")]
    [SerializeField] private Collider2D _bodyCollider;
    [Tooltip("The only weak spot. The boss can only be hit while the heart is out.")]
    [SerializeField] private CaveBossHeart _heart;

    [Header("Orb Locked Pause")]
    [Tooltip("Seconds no new attack starts after an orb locks into a snap point, giving the player time to take the shot.")]
    [SerializeField, Min(0f)] private float _orbLockedAttackPause = DefaultOrbLockedAttackPause;
    [Tooltip("Seconds after a pause has ended before another orb lock can pause the attacks again, " +
             "so re-locking the orb over and over can't stall the boss.")]
    [SerializeField, Min(0f)] private float _orbLockedAttackPauseCooldown = DefaultOrbLockedAttackPauseCooldown;

    [Header("Heart Attack Clearance")]
    [Tooltip("While the heart is shown, no attack tentacle spawns within this vertical distance (units) of the heart's exposure height. " +
             "The attack is skipped and tried again after Blocked Attack Retry Delay.")]
    [SerializeField, Min(0f)] private float _heartAttackClearance = DefaultHeartAttackClearance;
    [Tooltip("Seconds until the next try when an attack was skipped because it would spawn where the heart is.")]
    [SerializeField, Min(0.05f)] private float _blockedAttackRetryDelay = DefaultBlockedAttackRetryDelay;

    [Header("Hit Prediction")]
    [Tooltip("Safety margin (seconds): a force pushed orb only counts as a sure hit if it reaches the heart at least this long " +
             "before the heart starts going back in.")]
    [SerializeField, Min(0f)] private float _hitPredictionMargin = DefaultHitPredictionMargin;

    [Header("Hit Reaction")]
    [Tooltip("Shaken on hit. Body and heads should be children of it, the attack root and tentacles shouldn't.")]
    [SerializeField] private Transform _visual;
    [SerializeField] private SpriteRenderer[] _flashRenderers;
    [SerializeField] private Material _flashMaterial;
    [SerializeField, Min(1)] private int _flashCount = 3;
    [SerializeField] private float _flashDuration = 0.08f;
    [Tooltip("Time the boss shakes and doesn't attack after a hit.")]
    [SerializeField] private float _hitReactionDuration = 1.2f;
    [SerializeField] private float _hitShakeStrength = 0.3f;
    [SerializeField] private float _retreatShakeStrength = 0.15f;
    [SerializeField] private int _shakeVibrato = 20;
    [Tooltip("Floating heads and body parts. Agitated on hit, kept agitated after defeat. Optional.")]
    [SerializeField] private CaveBossFloatingParts _floatingParts;

    [Header("Rumble")]
    [Tooltip("Seconds between rumbles while fighting.")]
    [SerializeField, Min(0f)] private float _rumbleMinInterval = 15f;
    [SerializeField, Min(0f)] private float _rumbleMaxInterval = 25f;
    [SerializeField, Min(0f)] private float _rumbleDuration = 2f;
    [SerializeField] private float _rumbleShakeAmplitude = 1.94f;
    [SerializeField] private float _rumbleShakeFrequency = 1.84f;
    [SerializeField] private EventReference _earthquakeStinger;

    [Header("Debug")]
    [Tooltip("When on, the boss's tentacles and other kill triggers can't kill the player. Can be toggled in Play Mode.")]
    [SerializeField] private bool _debugPlayerInvulnerable;

    public event Action Defeated;
    // Invoked with the index of the stage that just ended, when the boss takes a hit (also for the final hit)
    public event Action<int> StageCleared;

    private State _state = State.Idle;
    private int _hits;
    private readonly List<CaveBossAttackTentacle> _attackTentacles = new List<CaveBossAttackTentacle>();
    private Material[] _originalMaterials;
    private Vector3 _visualStartPosition;
    private Coroutine _attackRoutine;
    private Coroutine _rumbleRoutine;
    private EventInstance _rumbleInstance;
    private Coroutine _continuousRumbleRoutine;
    private EventInstance _continuousRumbleInstance;
    private bool _isStageStartHeld;
    private float _tentacleHitWeight;
    private bool _isTentacleWiggleDefeated;
    private float _currentTentacleWiggleSpeed = NormalWiggleSpeed;
    // No new attack starts before this time (an orb locked into a snap point)
    private float _attackPauseEndTime = float.MinValue;
    // Accepts every layer, depth and trigger, so tentacle hazards and the body are found on the orb's path
    private readonly ContactFilter2D _unfilteredContacts = new ContactFilter2D().NoFilter();
    private readonly Collider2D[] _pathOverlapResults = new Collider2D[MaxPathOverlapResults];

    private Stage CurrentStage => _stages[Mathf.Min(_hits, _stages.Length - 1)];

    void Awake() {
        _originalMaterials = new Material[_flashRenderers.Length];
        for (int i = 0; i < _flashRenderers.Length; i++)
            _originalMaterials[i] = _flashRenderers[i].sharedMaterial;
        _visualStartPosition = _visual.localPosition;

        Vector2 body = transform.position;
        foreach (var slot in _tentacles)
            if (slot.target != null) slot.offset = (Vector2)slot.target.position - body;

        CaveBossOrb.SetGrabbingEnabled(false);
        ApplyDebugPlayerInvulnerability();
    }

    void Update() {
        UpdateTentacleWiggleSpeed();
        UpdateTentacles();
    }

    // Fades the hit wiggle spike, holds the defeated speed once set, and applies the smoothed result to the static tentacles
    private void UpdateTentacleWiggleSpeed() {
        _tentacleHitWeight = Mathf.Max(0f, _tentacleHitWeight - Time.deltaTime / _tentacleHitWiggleFadeDuration);
        float targetSpeed = Mathf.Lerp(NormalWiggleSpeed, _tentacleHitWiggleSpeed, Mathf.SmoothStep(0f, 1f, _tentacleHitWeight));
        if (_isTentacleWiggleDefeated) targetSpeed = Mathf.Max(targetSpeed, _tentacleDefeatedWiggleSpeed);
        // Smoothed so the wiggle eases into the faster speed instead of snapping
        float response = 1f - Mathf.Exp(-_tentacleWiggleResponse * Time.deltaTime);
        _currentTentacleWiggleSpeed = Mathf.Lerp(_currentTentacleWiggleSpeed, targetSpeed, response);
        foreach (var slot in _tentacles)
            if (slot.tentacle != null) slot.tentacle.SetWiggleSpeed(_currentTentacleWiggleSpeed);
    }

    // Keeps each static tentacle target at its offset from the body and points the tentacle at it
    private void UpdateTentacles() {
        Vector2 body = transform.position;
        foreach (var slot in _tentacles) {
            if (slot.target == null) continue;
            slot.target.position = new Vector3(body.x + slot.offset.x, body.y + slot.offset.y, slot.target.position.z);
            if (slot.tentacle != null) slot.tentacle.SetTarget(slot.target.position);
        }
    }

    // Lets the debug toggle be changed from the Inspector during Play Mode
    void OnValidate() {
        if (Application.isPlaying) ApplyDebugPlayerInvulnerability();
    }

    // Updates every kill trigger under the boss (guard tentacles, spawned attack tentacles, body)
    private void ApplyDebugPlayerInvulnerability() {
        foreach (var killTrigger in GetComponentsInChildren<KillTrigger>(true))
            killTrigger.CanKillPlayer = !_debugPlayerInvulnerable;
    }

    void OnEnable() {
        CaveBossOrb.LockedToSnapPoint += OnOrbLockedToSnapPoint;
        CaveBossOrb.GrabbedFromSnapPoint += OnOrbGrabbedFromSnapPoint;
    }

    void OnDisable() {
        CaveBossOrb.LockedToSnapPoint -= OnOrbLockedToSnapPoint;
        CaveBossOrb.GrabbedFromSnapPoint -= OnOrbGrabbedFromSnapPoint;
        AudioUtils.SafeStop(ref _rumbleInstance);
        StopContinuousRumble();
    }

    // Gives the player a moment to take the shot, unless a pause ended only recently
    private void OnOrbLockedToSnapPoint() {
        if (_state != State.Fighting) return;
        if (Time.time < _attackPauseEndTime + _orbLockedAttackPauseCooldown) return;
        _attackPauseEndTime = Time.time + _orbLockedAttackPause;
    }

    // The player passed on the shot, so a running pause ends and the attacks resume right away.
    // The cooldown counts from now, so a quick re-lock doesn't start a new pause
    private void OnOrbGrabbedFromSnapPoint() {
        if (Time.time < _attackPauseEndTime) _attackPauseEndTime = Time.time;
    }

    void OnDestroy() {
        _visual.DOKill();
    }

    /// <summary>True if the collider is the body collider, which orbs bounce off.</summary>
    public bool IsBodyCollider(Collider2D other) => other == _bodyCollider;

    /// <summary>True if the collider is the heart's hitbox.</summary>
    public bool IsHeartHitbox(Collider2D other) => _heart != null && _heart.IsHitbox(other);

    /// <summary>True if the collider overlaps the heart's hitbox while the heart is out.</summary>
    public bool IsOverlappingHeart(Collider2D other) => _heart != null && _heart.IsOverlappingHitbox(other);

    /// <summary>
    /// Predicts whether a flying orb will hit the heart: the heart is out (or coming out) in the orb's path and within its
    /// remaining flight distance, neither a tentacle hazard nor the body is in the way, and the orb arrives once the heart
    /// is fully out and at least Hit Prediction Margin before it starts going back in.
    /// Doesn't account for attack tentacles that spawn after the call; none spawn in the heart's line while it's shown.
    /// </summary>
    public bool WillOrbHitHeart(CaveBossOrb orb) {
        if (_state != State.Fighting || _heart == null || orb == null || !orb.IsFlying) return false;
        if (!_heart.TryGetExposureTiming(out float secondsUntilRetreat, out float secondsUntilFullyOut)) return false;

        int direction = orb.FlyDirection;
        if (!_heart.TryGetExposedHitboxFront(direction, out float heartFrontX, out float heartMinY, out float heartMaxY)) return false;

        Bounds orbBounds = orb.GetColliderBounds();
        if (orbBounds.max.y < heartMinY || orbBounds.min.y > heartMaxY) return false;

        float orbLeadingX = direction < 0 ? orbBounds.min.x : orbBounds.max.x;
        float distanceToHeart = (heartFrontX - orbLeadingX) * direction;
        if (distanceToHeart < 0f || distanceToHeart > orb.RemainingFlyDistance) return false;

        // Arriving before the heart is fully out could hit the body, arriving after it starts going back in could miss it
        float arrivalTime = distanceToHeart / orb.FlySpeed;
        if (arrivalTime < secondsUntilFullyOut || arrivalTime + _hitPredictionMargin > secondsUntilRetreat) return false;

        float pathEndX = heartFrontX - direction * HitPredictionPathEndInset;
        return !IsOrbPathBlocked(orbLeadingX, pathEndX, orbBounds.min.y, orbBounds.max.y);
    }

    // True if a tentacle hazard (resets the orb) or the body (bounces it off) overlaps the box the orb sweeps through
    private bool IsOrbPathBlocked(float fromX, float toX, float minY, float maxY) {
        Vector2 center = new Vector2((fromX + toX) * 0.5f, (minY + maxY) * 0.5f);
        Vector2 size = new Vector2(Mathf.Abs(toX - fromX), maxY - minY);
        int count = Physics2D.OverlapBox(center, size, 0f, _unfilteredContacts, _pathOverlapResults);
        for (int i = 0; i < count; i++) {
            Collider2D overlap = _pathOverlapResults[i];
            if (overlap == _bodyCollider || CaveBossTentacleChain.IsHazard(overlap)) return true;
        }
        return false;
    }

    // True while the heart is shown and the height is within the clearance of the heart's exposure height
    private bool IsInHeartLine(float height) {
        return _heart != null && _heart.TryGetShownHeight(out float heartHeight)
            && Mathf.Abs(height - heartHeight) <= _heartAttackClearance;
    }

    public void PlaceAtFightPosition() {
        SetX(_fightPosition.position.x);
    }

    public IEnumerator Enter() {
        _state = State.Entering;
        yield return MoveToX(_fightPosition.position.x, _enterSpeed);
        _state = State.Idle;
    }

    public void StartFighting(float firstAttackDelay) {
        _state = State.Fighting;
        ActivateStage(_hits);
        CaveBossOrb.SetGrabbingEnabled(true);
        _attackRoutine = StartCoroutine(AttackLoop(firstAttackDelay));
        if (_rumbleRoutine == null) _rumbleRoutine = StartCoroutine(RumbleLoop());
        BeginHeartExposureCycle();
    }

    // Returns false if the boss can't be hit right now (not fighting or the heart isn't out)
    public bool TryTakeHit() {
        if (_state != State.Fighting || _heart == null || !_heart.IsHittable) return false;
        StartCoroutine(HitReaction());
        return true;
    }

    /// <summary>
    /// Keeps the next stage from starting, and the boss from attacking, after the current hit reaction until ReleaseStageStart is called.
    /// Call it from StageCleared, e.g. while the room changes for the next stage.
    /// </summary>
    public void HoldStageStart() {
        _isStageStartHeld = true;
    }

    /// <summary>Lets the next stage start after HoldStageStart. Starts right away if the hit reaction is already over.</summary>
    public void ReleaseStageStart() {
        _isStageStartHeld = false;
    }

    /// <summary>Starts the rumble (camera shake and earthquake sound) and keeps it going until StopContinuousRumble is called.</summary>
    public void StartContinuousRumble() {
        if (_continuousRumbleRoutine != null) return;
        _continuousRumbleInstance = SoundFXManager.obj.CreateAttachedInstance(_earthquakeStinger, gameObject);
        _continuousRumbleRoutine = StartCoroutine(ContinuousRumble());
    }

    /// <summary>Stops the rumble started with StartContinuousRumble. The camera shake ends shortly after and the sound fades out.</summary>
    public void StopContinuousRumble() {
        if (_continuousRumbleRoutine != null) {
            StopCoroutine(_continuousRumbleRoutine);
            _continuousRumbleRoutine = null;
        }
        AudioUtils.SafeStop(ref _continuousRumbleInstance);
    }

    private IEnumerator ContinuousRumble() {
        _continuousRumbleInstance.start();
        bool hasSoundStartedPlaying = false;
        while (true) {
            CameraShakeManager.obj.ShakeCamera(_rumbleShakeAmplitude, _rumbleShakeFrequency, ContinuousRumbleShakeRefreshDuration);
            // Restarts the sound if it's a one-shot that ended before the rumble was stopped.
            // Only once it has been playing, since the playback state can still read as stopped on the frames right after start
            bool isSoundPlaying = AudioUtils.IsPlaying(_continuousRumbleInstance);
            if (isSoundPlaying) hasSoundStartedPlaying = true;
            else if (hasSoundStartedPlaying) {
                _continuousRumbleInstance.start();
                hasSoundStartedPlaying = false;
            }
            yield return null;
        }
    }

    private IEnumerator HitReaction() {
        _state = State.HitReaction;
        _hits++;
        bool defeated = _hits >= _stages.Length;
        if (defeated) CaveBossOrb.SetGrabbingEnabled(false);
        // The heart retreats inside the body right away and stays there until the next stage starts
        if (_heart != null) _heart.EndExposureCycle();
        StageCleared?.Invoke(_hits - 1);
        // The final hit retracts every guard tentacle in Retreat instead
        if (!defeated) RetractClearedStageGuards(_hits - 1, _hits);

        // The final hit keeps the static tentacles wiggling fast until the boss despawns
        _tentacleHitWeight = 1f;
        if (defeated) _isTentacleWiggleDefeated = true;

        if (_attackRoutine != null) StopCoroutine(_attackRoutine);
        _attackTentacles.RemoveAll(t => t == null);
        foreach (var tentacle in _attackTentacles) tentacle.Retract();

        StartCoroutine(Flash());
        if (_floatingParts != null) _floatingParts.Agitate();
        Shake(_hitShakeStrength, _hitReactionDuration, false);
        yield return new WaitForSeconds(_hitReactionDuration);

        if (defeated) {
            yield return Retreat();
            yield break;
        }

        while (_isStageStartHeld)
            yield return null;

        ActivateStage(_hits);
        _state = State.Fighting;
        _attackRoutine = StartCoroutine(AttackLoop(GetAttackInterval()));
        BeginHeartExposureCycle();
    }

    // Starts the heart's hide-expose cycle with the current stage's timing
    private void BeginHeartExposureCycle() {
        if (_heart == null) {
            Debug.LogError("CaveBossFight: no heart assigned, the boss can't be hit.", this);
            return;
        }
        _heart.BeginExposureCycle(CurrentStage.heartExposure);
    }

    private IEnumerator Retreat() {
        _state = State.Retreating;
        if (_floatingParts != null) _floatingParts.SetDefeated();
        foreach (var stage in _stages)
            foreach (var guard in GetGuardTentacles(stage)) guard.Retract();

        Shake(_retreatShakeStrength, 1f, true);
        yield return MoveToX(transform.position.x - _retreatDistance, _retreatSpeed);
        Defeated?.Invoke();
        Destroy(gameObject);
    }

    // Restarted for every stage, so fixed attacks always begin with the stage's first position.
    // An attack that comes due during an orb locked pause waits until the pause is over.
    // An attack that would spawn in the heart's line is skipped and tried again shortly after
    // (a skipped fixed attack moves on to the next position)
    private IEnumerator AttackLoop(float firstDelay) {
        yield return new WaitForSeconds(firstDelay);
        int fixedAttackIndex = 0;
        while (true) {
            while (Time.time < _attackPauseEndTime)
                yield return null;
            Stage stage = CurrentStage;
            bool hasAttacked;
            if (stage.HasFixedAttacks) {
                hasAttacked = TrySpawnFixedAttack(stage, stage.fixedAttackPositions[fixedAttackIndex % stage.fixedAttackPositions.Length]);
                fixedAttackIndex++;
            } else {
                hasAttacked = TrySpawnAimedAttack();
            }
            yield return new WaitForSeconds(hasAttacked ? GetAttackInterval() : _blockedAttackRetryDelay);
        }
    }

    // Attacks the orb in play or the player, from inside the body at the target's height.
    // Returns false if skipped because the heart is shown at that height
    private bool TrySpawnAimedAttack() {
        Vector2 target = ApplyAttackRange(GetAttackTarget());
        if (IsInHeartLine(target.y)) return false;
        Vector3 root = new Vector3(_attackRoot.position.x, target.y, _attackRoot.position.z);
        SpawnAttackTentacle(root, target, true);
        return true;
    }

    // Attacks straight to the right from a fixed position, with a fixed length and no overshoot.
    // Returns false if skipped because the heart is shown at that height
    private bool TrySpawnFixedAttack(Stage stage, Transform attackPosition) {
        // A missing position spawns nothing but keeps the regular rhythm
        if (attackPosition == null) return true;
        Vector3 root = attackPosition.position;
        if (IsInHeartLine(root.y)) return false;
        Vector2 target = (Vector2)root + Vector2.right * stage.fixedAttackLength;
        SpawnAttackTentacle(root, target, false);
        return true;
    }

    private void SpawnAttackTentacle(Vector3 root, Vector2 target, bool overshoot) {
        CaveBossAttackTentacle tentacle = Instantiate(_attackTentaclePrefab, root, Quaternion.identity, transform);
        _attackTentacles.RemoveAll(t => t == null);
        _attackTentacles.Add(tentacle);
        foreach (var killTrigger in tentacle.GetComponentsInChildren<KillTrigger>(true))
            killTrigger.CanKillPlayer = !_debugPlayerInvulnerable;
        tentacle.Launch(target, overshoot);
    }

    // The orb in play if there is one, otherwise the active player
    private Vector2 GetAttackTarget() {
        if (CaveBossOrb.InPlay != null) return CaveBossOrb.InPlay.transform.position;
        Transform player = PlayerManager.obj.GetPlayerTransform(PlayerManager.obj.GetActivePlayerType());
        Collider2D collider = player.GetComponent<Collider2D>();
        return collider != null ? (Vector2)collider.bounds.center : (Vector2)player.position;
    }

    // Keeps the target if it's within the current stage's attack range, otherwise attacks at the bottom of the range.
    // Only the height is limited, the tentacle still lunges towards the target's X.
    private Vector2 ApplyAttackRange(Vector2 target) {
        Stage stage = CurrentStage;
        if (!stage.HasAttackRange) return target;
        float minY = Mathf.Min(stage.attackRangeMinY.position.y, stage.attackRangeMaxY.position.y);
        float maxY = Mathf.Max(stage.attackRangeMinY.position.y, stage.attackRangeMaxY.position.y);
        if (target.y >= minY && target.y <= maxY) return target;
        return new Vector2(target.x, minY);
    }

    private float GetAttackInterval() {
        Stage stage = CurrentStage;
        if (stage.HasFixedAttacks) return stage.fixedAttackInterval;
        return Random.Range(stage.minAttackInterval, stage.maxAttackInterval);
    }

    // Grows the stage's guard tentacles and unlocks the reserve orb (the big orb) once the regular orbs are used up
    private void ActivateStage(int index) {
        if (index >= _stages.Length) return;
        foreach (var guard in GetGuardTentacles(_stages[index])) guard.Activate();
        CaveBossOrb.UnlockReserveOrbsIfRegularOrbsUsedUp();
    }

    // Retracts the cleared stage's guard tentacles right when the heart is hit. Guards also assigned to the next stage
    // stay out, so a guard can be kept over several stages. A guard reused in a later, non-consecutive stage grows out again then
    private void RetractClearedStageGuards(int clearedStageIndex, int nextStageIndex) {
        if (clearedStageIndex < 0 || clearedStageIndex >= _stages.Length) return;
        IEnumerable<CaveBossGuardTentacle> nextStageGuards = nextStageIndex < _stages.Length
            ? GetGuardTentacles(_stages[nextStageIndex])
            : Enumerable.Empty<CaveBossGuardTentacle>();
        foreach (var guard in GetGuardTentacles(_stages[clearedStageIndex]).Except(nextStageGuards))
            guard.Retract();
    }

    // The stage's assigned guard tentacles, skipping empty slots
    private static IEnumerable<CaveBossGuardTentacle> GetGuardTentacles(Stage stage) {
        if (stage.guardTentacles == null) return Enumerable.Empty<CaveBossGuardTentacle>();
        return stage.guardTentacles.Where(guard => guard != null);
    }

    private IEnumerator Flash() {
        for (int i = 0; i < _flashCount; i++) {
            SetFlash(true);
            yield return new WaitForSeconds(_flashDuration);
            SetFlash(false);
            yield return new WaitForSeconds(_flashDuration);
        }
    }

    private void SetFlash(bool on) {
        for (int i = 0; i < _flashRenderers.Length; i++)
            _flashRenderers[i].sharedMaterial = on ? _flashMaterial : _originalMaterials[i];
    }

    private void Shake(float strength, float duration, bool loop) {
        _visual.DOKill();
        _visual.localPosition = _visualStartPosition;
        Tween shake = _visual.DOShakePosition(duration, new Vector3(strength, strength * 0.5f, 0f), _shakeVibrato, 90f, false, false)
            .OnComplete(() => _visual.localPosition = _visualStartPosition);
        if (loop) shake.SetLoops(-1);
    }

    private IEnumerator MoveToX(float x, float speed) {
        while (transform.position.x != x) {
            SetX(Mathf.MoveTowards(transform.position.x, x, speed * Time.deltaTime));
            yield return null;
        }
    }

    private void SetX(float x) {
        transform.position = new Vector3(x, transform.position.y, transform.position.z);
        // Movement runs in coroutines after Update, so refresh the targets right away
        UpdateTentacles();
    }

    // Only counts down while fighting
    private IEnumerator RumbleLoop() {
        while (true) {
            float wait = Random.Range(_rumbleMinInterval, _rumbleMaxInterval);
            for (float t = 0f; t < wait; t += _state == State.Fighting ? Time.deltaTime : 0f)
                yield return null;
            CameraShakeManager.obj.ShakeCamera(_rumbleShakeAmplitude, _rumbleShakeFrequency, _rumbleDuration);
            _rumbleInstance = SoundFXManager.obj.CreateAttachedInstance(_earthquakeStinger, gameObject, null);
            _rumbleInstance.start();
            _rumbleInstance.release();
            yield return new WaitForSeconds(_rumbleDuration);
            AudioUtils.SafeStop(ref _rumbleInstance);
        }
    }
}
