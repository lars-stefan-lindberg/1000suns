using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cave-58 (Dee's timeline): Dee finds Eli lying unconscious in the middle of the room,
/// walks up to him and kneels down to check if he is alive.
/// Eli is shown lying in the room for as long as the cutscene has not completed; afterwards he never lies here again.
/// </summary>
public class Cave58Cutscene : CutsceneBase
{
    private const float FrozenAfterTriggerSeconds = 3f;
    private const float PauseAtEliSeconds = 1f;
    private const bool EliHasCape = true;
    private const int DeeInFrontOfEliSortingOffset = 2;
    private const float KneelAnimationTimeoutSeconds = 8f;
    private const float HoldAfterKneelSeconds = 0.1f;
    private const int BaseAnimatorLayerIndex = 0;
    private const string IdleCasualCrownTrigger = "idleCasualCrown";
    private const string KneelAndReachTrigger = "kneelAndReach";
    private const string KneelAndReachStateName = "kneel_reach";
    private const float OrbHitDistance = 0.2f;
    private const float HoldBeforeEliWakesUpSeconds = 1.5f;
    private const float OrbPathGizmoRadius = 0.25f;
    private const float OrbShakeFadeInSeconds = 0.1f;
    private const float OrbShakeNoiseSeedSpacing = 13.7f;
    private const float OrbShakeNoiseAxisOffset = 71.3f;

    [Tooltip("Where Eli lies on the floor until the cutscene has played.")]
    [SerializeField] private Transform _eliLyingPoint;
    [Tooltip("Where Dee stops next to Eli before kneeling down.")]
    [SerializeField] private Transform _deeTarget;
    [Tooltip("Eli's magical orb. Keep it inactive in the scene; the cutscene activates it.")]
    [SerializeField] private GameObject _orb;
    [Tooltip("The orb's sprite renderer, hidden when the orb hits Dee.")]
    [SerializeField] private SpriteRenderer _orbRenderer;
    [Tooltip("Particle trail on the orb. Emits per distance travelled, starting when the orb wakes up.")]
    [SerializeField] private ParticleSystem _orbTrail;
    [Tooltip("Fader for the orb's light sprite. Set its Start Alpha to 0: the light fades in when the orb spawns and out when it hits Dee.")]
    [SerializeField] private LightSprite2DFadeManager _orbLightFader;
    [Tooltip("Where the orb spawns, in the middle of Eli's body.")]
    [SerializeField] private Transform _orbSpawnPoint;
    [Tooltip("Where the orb rises to before it wakes up.")]
    [SerializeField] private Transform _orbRiseTarget;

    [Header("Orb movement (world units, 1 unit = 8 pixels)")]
    [Tooltip("Speed of the orb rising from Eli to the rise target, in units per second.")]
    [Min(0.01f)]
    [SerializeField] private float _orbRiseSpeed = 1.5f;
    [Tooltip("How long the orb stays still at the rise target before it starts moving, in seconds.")]
    [Min(0f)]
    [SerializeField] private float _orbWaitBeforeMovingSeconds = 0.75f;
    [Tooltip("How far the orb shakes while it pauses between hops, in units (0.125 = 1 pixel). 0 turns the shake off.")]
    [Min(0f)]
    [SerializeField] private float _orbPauseShakeAmplitude = 0.125f;
    [Tooltip("How fast the orb shakes while it pauses between hops. Higher values look more nervous.")]
    [Min(0f)]
    [SerializeField] private float _orbPauseShakeFrequency = 8f;
    [Tooltip("The hops the orb makes after it wakes up, played in order. Select the cutscene object to see the path in the Scene view.")]
    [SerializeField] private List<OrbHop> _orbWakeUpHops = new List<OrbHop> {
        new OrbHop(new Vector2(-2.5f, 1f), 16f, 0.3f),
        new OrbHop(new Vector2(1f, 2.5f), 20f, 0.15f),
        new OrbHop(new Vector2(3.5f, 0.5f), 14f, 0.45f),
        new OrbHop(new Vector2(1.5f, -1.5f), 22f, 0.2f),
        new OrbHop(new Vector2(-1.5f, -0.5f), 18f, 0.35f),
        new OrbHop(new Vector2(-3f, 2f), 24f, 0.15f),
        new OrbHop(new Vector2(0f, 1f), 12f, 0.5f),
    };
    [Tooltip("Speed of the orb flying into Dee, in units per second.")]
    [Min(0.01f)]
    [SerializeField] private float _orbFlyIntoDeeSpeed = 12f;

    /// <summary>One straight-line move of the orb's wake-up movement.</summary>
    [System.Serializable]
    private struct OrbHop
    {
        [Tooltip("Where the orb moves to, relative to the rise target, in units.")]
        public Vector2 offsetFromRiseTarget;
        [Tooltip("Speed of this hop, in units per second.")]
        [Min(0.01f)]
        public float speed;
        [Tooltip("How long the orb pauses (shaking in place) after this hop, in seconds.")]
        [Min(0f)]
        public float pauseAfterSeconds;

        public OrbHop(Vector2 offsetFromRiseTarget, float speed, float pauseAfterSeconds) {
            this.offsetFromRiseTarget = offsetFromRiseTarget;
            this.speed = speed;
            this.pauseAfterSeconds = pauseAfterSeconds;
        }
    }

    private bool _isEliShownLying;
    private bool _isDeeSortingOverridden;
    private int _deeDefaultSortingLayerId;
    private int _deeDefaultSortingOrder;
    private Pullable _eliPullable;
    private bool _isEliGripImmunityOverridden;
    private bool _eliDefaultGripImmunity;

    /// <summary>
    /// Hook up to the room's RoomMgr.OnRoomEnter. Shows Eli lying on the floor while the cutscene is still pending.
    /// Runs after LevelManager has set up the characters, so it also works after a room reload.
    /// </summary>
    public void OnRoomEntered() {
        if (_isEliShownLying || IsPlaying || !IsCutscenePending()) {
            return;
        }
        ShowEliLying();
    }

    /// <summary>
    /// Hook up to the room's RoomMgr.OnRoomExit. Hides Eli again if Dee leaves the room before the cutscene has started.
    /// After the cutscene, Eli stays in the room but gets his normal grip behaviour back once Dee leaves.
    /// </summary>
    public void OnRoomExited() {
        if (IsPlaying) {
            return;
        }
        if (HasCompleted) {
            RestoreEliGrabbable();
            return;
        }
        if (!_isEliShownLying) {
            return;
        }
        HideEli();
    }

    protected override bool CanPlay() {
        return base.CanPlay() && IsDeeTimeline();
    }

    protected override IEnumerator Sequence() {
        if (!_isEliShownLying) {
            ShowEliLying();
        }

        DrawDeeInFrontOfEli();
        AddCleanup(RestoreDeeSorting);

        Animator deeAnimator = ShadowTwinPlayer.obj.GetComponentInChildren<Animator>();

        // Dee stands in her casual idle while frozen, walks to Eli, and settles back into it before kneeling.
        //SetAnimatorTrigger(deeAnimator, IdleCasualCrownTrigger);
        yield return Wait(FrozenAfterTriggerSeconds);
        yield return MovePlayerTo(_deeTarget, useWalkAnimation: true);
        FacePlayer(faceLeft: _eliLyingPoint.position.x < _deeTarget.position.x);
        SetAnimatorTrigger(deeAnimator, IdleCasualCrownTrigger);
        yield return Wait(PauseAtEliSeconds);

        SetAnimatorTrigger(deeAnimator, KneelAndReachTrigger, KneelAndReachStateName);
        // Hold so the kneel plays out while Dee is still drawn in front of Eli.
        yield return WaitForAnimatorStateToFinish(deeAnimator, KneelAndReachStateName, KneelAnimationTimeoutSeconds);
        yield return Wait(HoldAfterKneelSeconds);

        // Eli's magical orb leaves his body, wakes up, and flies into Dee.
        AddCleanup(HideOrb);
        if (!IsSkipping) {
            Player.obj.FlashOnce();
        }
        SpawnOrb();
        yield return MoveOrbTo(_orbRiseTarget.position, _orbRiseSpeed);

        StartOrbTrail();
        yield return OrbWakeUpMovement();
        yield return OrbFlyIntoDee();
        yield return Wait(HoldBeforeEliWakesUpSeconds);

        // Eli wakes up: resume his get up animation from the lying pose.
        if (IsSkipping) {
            Player.obj.ResetAnimator();
        }
        Player.obj.StartAnimator();

        // Temporary end: the next part of the cutscene (and its proper end and skip state) is added later.
    }

    /// <summary>
    /// Activates the orb in the middle of Eli's body and fades its light in.
    /// Activating restarts its animator on the spawn state.
    /// </summary>
    private void SpawnOrb() {
        _orbTrail.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        _orbRenderer.enabled = true;
        _orb.transform.position = _orbSpawnPoint.position;
        _orb.SetActive(true);
        if (!IsSkipping && _orbLightFader != null) {
            _orbLightFader.StartFadeIn();
        }
    }

    /// <summary>Starts emitting the particle trail. The trail emits per distance, so it only leaves particles while the orb moves.</summary>
    private void StartOrbTrail() {
        if (!IsSkipping) {
            _orbTrail.Play(true);
        }
    }

    /// <summary>Moves the orb linearly to the target at the given speed. Places it there instantly while skipping.</summary>
    private IEnumerator MoveOrbTo(Vector3 target, float speed) {
        Transform orbTransform = _orb.transform;
        while (!IsSkipping && orbTransform.position != target) {
            orbTransform.position = Vector3.MoveTowards(orbTransform.position, target, speed * Time.deltaTime);
            yield return null;
        }
        if (IsSkipping) {
            orbTransform.position = target;
        }
    }

    /// <summary>
    /// Plays the authored wake-up hops in order: jerky straight-line moves with pauses in between, as if the orb just woke up.
    /// </summary>
    private IEnumerator OrbWakeUpMovement() {
        yield return Wait(_orbWaitBeforeMovingSeconds);

        Vector3 center = _orbRiseTarget.position;
        for (int hopIndex = 0; hopIndex < _orbWakeUpHops.Count; hopIndex++) {
            if (IsSkipping) {
                yield break;
            }
            OrbHop hop = _orbWakeUpHops[hopIndex];
            yield return MoveOrbTo(center + (Vector3)hop.offsetFromRiseTarget, hop.speed);
            yield return ShakeOrbInPlace(hop.pauseAfterSeconds, hopIndex);
        }
    }

    /// <summary>
    /// Keeps the orb restless while it pauses: a subtle, smooth wobble around its current position.
    /// Uses Perlin noise seeded by the hop index, so the shake is the same every time. Returns instantly while skipping.
    /// </summary>
    private IEnumerator ShakeOrbInPlace(float seconds, int hopIndex) {
        Transform orbTransform = _orb.transform;
        Vector3 anchor = orbTransform.position;
        float noiseSeedX = hopIndex * OrbShakeNoiseSeedSpacing;
        float noiseSeedY = noiseSeedX + OrbShakeNoiseAxisOffset;
        float startTime = Time.time;

        while (!IsSkipping && Time.time < startTime + seconds) {
            float elapsed = Time.time - startTime;
            float noiseTime = elapsed * _orbPauseShakeFrequency;
            // Perlin noise is 0..1; remap to -1..1 so the orb wobbles around the anchor.
            Vector3 shake = new Vector3(
                Mathf.PerlinNoise(noiseSeedX, noiseTime) * 2f - 1f,
                Mathf.PerlinNoise(noiseSeedY, noiseTime) * 2f - 1f);
            // Fade the shake in so the orb doesn't pop away from where the hop ended.
            float fadeIn = Mathf.Clamp01(elapsed / OrbShakeFadeInSeconds);
            orbTransform.position = anchor + shake * (_orbPauseShakeAmplitude * fadeIn);
            yield return null;
        }
    }

    /// <summary>Draws the orb's path in the Scene view: spawn point, rise target, then each wake-up hop in order.</summary>
    private void OnDrawGizmosSelected() {
        if (_orbRiseTarget == null) {
            return;
        }
        Vector3 center = _orbRiseTarget.position;
        Gizmos.color = Color.cyan;
        if (_orbSpawnPoint != null) {
            Gizmos.DrawLine(_orbSpawnPoint.position, center);
        }
        Gizmos.DrawWireSphere(center, OrbPathGizmoRadius);

        Vector3 previous = center;
        Gizmos.color = Color.yellow;
        foreach (OrbHop hop in _orbWakeUpHops) {
            Vector3 hopTarget = center + (Vector3)hop.offsetFromRiseTarget;
            Gizmos.DrawLine(previous, hopTarget);
            Gizmos.DrawWireSphere(hopTarget, OrbPathGizmoRadius);
            previous = hopTarget;
        }
    }

    /// <summary>
    /// Flies the orb straight into Dee (following her if she moves). On impact Dee gets hit, flashes and bounces back,
    /// and the orb disappears while its trail and light fade out.
    /// </summary>
    private IEnumerator OrbFlyIntoDee() {
        Transform orbTransform = _orb.transform;
        SpriteRenderer deeRenderer = ShadowTwinMovement.obj.spriteRenderer;
        while (!IsSkipping && Vector2.Distance(orbTransform.position, deeRenderer.bounds.center) > OrbHitDistance) {
            orbTransform.position = Vector3.MoveTowards(orbTransform.position, deeRenderer.bounds.center, _orbFlyIntoDeeSpeed * Time.deltaTime);
            yield return null;
        }

        if (IsSkipping) {
            HideOrb();
            ShadowTwinPlayer.obj.ResetAnimator();
            yield break;
        }

        // Positive hit direction = hit from the right. GetHit faces Dee towards the hit and pushes her away from it.
        float hitDirection = Mathf.Sign(orbTransform.position.x - deeRenderer.bounds.center.x);
        ShadowTwinMovement.obj.GetHit(hitDirection, playHitSound: false, shakeCamera: false);
        // GetHit also starts a short force push flash; flashing afterwards makes it the regular single flash.
        ShadowTwinPlayer.obj.FlashOnce();

        _orbRenderer.enabled = false;
        _orbTrail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (_orbLightFader != null) {
            _orbLightFader.StartFadeOut();
        }
    }

    /// <summary>Deactivates the orb, which also removes any remaining trail particles.</summary>
    private void HideOrb() {
        if (_orb == null) {
            return;
        }
        _orbTrail.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        _orb.SetActive(false);
    }

    /// <summary>
    /// Waits until the animator has entered the given base layer state and played it through once.
    /// Gives up after the timeout (e.g. if the state is never reached). Returns instantly while skipping.
    /// </summary>
    private IEnumerator WaitForAnimatorStateToFinish(Animator animator, string stateName, float timeoutSeconds) {
        float endTime = Time.time + timeoutSeconds;
        while (!IsSkipping && Time.time < endTime) {
            AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(BaseAnimatorLayerIndex);
            if (stateInfo.IsName(stateName) && stateInfo.normalizedTime >= 1f) {
                yield break;
            }
            yield return null;
        }
    }

    protected override void OnDestroy() {
        // Room unloaded mid-cutscene: cleanup actions don't run, so restore Dee's sorting here.
        if (IsPlaying) {
            RestoreDeeSorting();
        }
        base.OnDestroy();
        // Room unloaded before the cutscene started: don't leave the persistent Eli lying in an unloaded room.
        if (_isEliShownLying && !IsPlaying && !HasCompleted && Player.obj != null) {
            HideEli();
        }
        // Eli is a persistent object: never leave him grip-immune after this room is gone.
        RestoreEliGrabbable();
    }

    /// <summary>
    /// Puts Dee's sprite on Eli's sorting layer, above Eli, so she is drawn in front of him while kneeling.
    /// The offset also covers Eli's Pullable highlight, which raises his order by one.
    /// </summary>
    private void DrawDeeInFrontOfEli() {
        SpriteRenderer deeRenderer = ShadowTwinMovement.obj.spriteRenderer;
        SpriteRenderer eliRenderer = PlayerMovement.obj.spriteRenderer;

        _deeDefaultSortingLayerId = deeRenderer.sortingLayerID;
        _deeDefaultSortingOrder = deeRenderer.sortingOrder;
        _isDeeSortingOverridden = true;

        deeRenderer.sortingLayerID = eliRenderer.sortingLayerID;
        deeRenderer.sortingOrder = eliRenderer.sortingOrder + DeeInFrontOfEliSortingOffset;
    }

    /// <summary>Restores Dee's sprite sorting layer and order to what they were before the cutscene.</summary>
    private void RestoreDeeSorting() {
        if (!_isDeeSortingOverridden || ShadowTwinMovement.obj == null) {
            return;
        }
        _isDeeSortingOverridden = false;

        SpriteRenderer deeRenderer = ShadowTwinMovement.obj.spriteRenderer;
        deeRenderer.sortingLayerID = _deeDefaultSortingLayerId;
        deeRenderer.sortingOrder = _deeDefaultSortingOrder;
    }

    private bool IsDeeTimeline() {
        return GameManager.obj.GetCaveTimeline().GetCaveTimelineId() == CaveTimelineId.Id.Dee;
    }

    private bool IsCutscenePending() {
        return IsDeeTimeline() && !HasCompleted;
    }

    /// <summary>Activates the (uncontrolled) Eli at the lying point and holds him on the first frame of the get up animation, like Cave-1.</summary>
    private void ShowEliLying() {
        // Set before activating: activating Eli inside the room fires RoomMgr.OnRoomEnter again.
        _isEliShownLying = true;

        Player.obj.transform.position = _eliLyingPoint.position;
        Player.obj.gameObject.SetActive(true);
        Player.obj.SetAnimatorLayerAndHasCape(EliHasCape);
        PlayerMovement.obj.isGrounded = true;
        PlayerMovement.obj.SetStartingOnGround();
        PlayerMovement.obj.CancelJumping();
        if (PlayerMovement.obj.IsFacingLeft()) {
            PlayerMovement.obj.FlipPlayer();
        }
        PlayerMovement.obj.Freeze();
        Player.obj.PlayGetUpAnimation();
        MakeEliUngrabbable();
    }

    private void HideEli() {
        // Cleared before deactivating: deactivating Eli inside the room fires RoomMgr.OnRoomExit again.
        _isEliShownLying = false;

        RestoreEliGrabbable();
        Player.obj.StartAnimator();
        Player.obj.ResetAnimator();
        Player.obj.gameObject.SetActive(false);
    }

    /// <summary>
    /// Makes the lying Eli immune to Dee's shadow grip. Otherwise Dee highlights him when she walks up to him,
    /// and the highlight raises Eli's sprite sorting order above Dee's.
    /// </summary>
    private void MakeEliUngrabbable() {
        if (_isEliGripImmunityOverridden) {
            return;
        }
        _eliPullable = Player.obj.GetComponent<Pullable>();
        if (_eliPullable == null) {
            return;
        }
        _eliDefaultGripImmunity = _eliPullable.IsImmune;
        _isEliGripImmunityOverridden = true;
        _eliPullable.SetImmune(true);
    }

    /// <summary>Restores Eli's shadow grip immunity to what it was before he was shown lying.</summary>
    private void RestoreEliGrabbable() {
        if (!_isEliGripImmunityOverridden) {
            return;
        }
        _isEliGripImmunityOverridden = false;
        if (_eliPullable != null) {
            _eliPullable.SetImmune(_eliDefaultGripImmunity);
        }
    }
}
