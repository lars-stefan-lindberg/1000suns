using System.Collections;
using System.Collections.Generic;
using FMOD.Studio;
using FMODUnity;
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
    private const string EliGettingUpStateName = "player_getting_up";
    private const float EliGetUpAnimationTimeoutSeconds = 10f;
    private const float WaitAfterEliGotUpSeconds = 1f;
    private const int DeeOrbShakeSeedIndex = 100;
    private const float KnockbackEaseOutPower = 3f;
    private const float PullParticlesClearanceFromCollider = 0.25f;
    private const float TemporaryEndHoldSeconds = 3f;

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

    [Header("Dee's orb (world units, 1 unit = 8 pixels)")]
    [Tooltip("Dee's magical orb. Keep it inactive in the scene; the cutscene activates it.")]
    [SerializeField] private GameObject _deeOrb;
    [Tooltip("Dee's orb sprite renderer, hidden when the orb enters Eli.")]
    [SerializeField] private SpriteRenderer _deeOrbRenderer;
    [Tooltip("Fader for Dee's orb light. Set its Start Alpha to 0: the light fades in when the orb leaves Dee and out when it enters Eli.")]
    [SerializeField] private LightSprite2DFadeManager _deeOrbLightFader;
    [Tooltip("How high above the midpoint between Eli and Dee the orb stops, in units.")]
    [SerializeField] private float _deeOrbHoverHeight = 2f;
    [Tooltip("Speed of the orb moving from Dee to the hover point, in units per second.")]
    [Min(0.01f)]
    [SerializeField] private float _deeOrbRiseSpeed = 3f;
    [Tooltip("How long the orb pauses (shaking in place) at the hover point, in seconds.")]
    [Min(0f)]
    [SerializeField] private float _deeOrbHoverPauseSeconds = 0.5f;
    [Tooltip("Speed of the orb flying into Eli, in units per second.")]
    [Min(0.01f)]
    [SerializeField] private float _deeOrbFlyIntoEliSpeed = 8f;

    [Header("Eli knockback")]
    [Tooltip("The room's bounds collider (the RoomMgr trigger). Its center is the room's center.")]
    [SerializeField] private Collider2D _roomBounds;
    [Tooltip("How long Eli slides back after Dee's orb hits him, in seconds. He ends as far from the room's center as Dee, on the other side.")]
    [Min(0.01f)]
    [SerializeField] private float _eliKnockbackSeconds = 0.6f;

    [Header("Pulled together (world units, 1 unit = 8 pixels)")]
    [Tooltip("How long Eli and Dee stand still after Eli's knockback before the invisible force grabs them, in seconds.")]
    [Min(0f)]
    [SerializeField] private float _pauseBeforeGrabSeconds = 1.5f;
    [Tooltip("Loop that plays on Eli from the start of the pull (with the particles) until they merge, then fades out.")]
    [SerializeField] private EventReference _pulledTogetherLoopSfx;
    [Tooltip("How far Eli and Dee are lifted into the air by the invisible force, in units.")]
    [SerializeField] private float _levitateHeight = 4f;
    [Tooltip("Total duration of the lift, in seconds.")]
    [Min(0.01f)]
    [SerializeField] private float _levitateSeconds = 3f;
    [Tooltip("How long the lift speeds up at the start and slows down at the end, in seconds. Clamped to half the lift duration.")]
    [Min(0f)]
    [SerializeField] private float _levitateEaseSeconds = 0.75f;
    [Tooltip("How long they hang at the top of the lift before the flash and the pull, in seconds.")]
    [Min(0f)]
    [SerializeField] private float _pauseAtPeakSeconds = 0.5f;
    [Tooltip("How long the particles stream between them (after the flash) before they start moving towards each other, in seconds.")]
    [Min(0f)]
    [SerializeField] private float _waitBeforePullSeconds = 1f;
    [Tooltip("How fast the pull towards each other speeds up, in units per second squared (Cave-23-D uses 1).")]
    [Min(0.01f)]
    [SerializeField] private float _pullAcceleration = 1f;
    [Tooltip("Top speed of each character while being pulled together, in units per second (Cave-23-D uses 4).")]
    [Min(0.01f)]
    [SerializeField] private float _pullMaxSpeed = 4f;
    [Tooltip("Horizontal distance at which they count as touching, in units (Cave-23-D uses 1).")]
    [Min(0f)]
    [SerializeField] private float _touchDistance = 1f;
    [Tooltip("Their sprites start getting brighter when the pull starts. This is the share of the pull's duration after which they are at full brightness (1 = exactly when they touch).")]
    [Range(0.1f, 1f)]
    [SerializeField] private float _fullBrightnessAtPullFraction = 0.8f;
    [Tooltip("The room's ceiling light beam. It fades out when the pull starts.")]
    [SerializeField] private StraightCeilingLightBeam _ceilingLight;
    [Tooltip("How long the ceiling light takes to fade out when the pull starts, in seconds.")]
    [Min(0f)]
    [SerializeField] private float _ceilingLightFadeOutSeconds = 1.5f;
    [Tooltip("Particles streaming from Eli towards Dee while they are pulled together. Keep inactive in the scene.")]
    [SerializeField] private ParticleSystem _eliPullParticles;
    [Tooltip("Particles streaming from Dee towards Eli while they are pulled together. Keep inactive in the scene.")]
    [SerializeField] private ParticleSystem _deePullParticles;
    [Tooltip("Light flash played before the pull starts and when they merge.")]
    [SerializeField] private LightFlash _pullFlash;
    [Tooltip("The ball of light that remains after Eli and Dee merge. Keep inactive in the scene.")]
    [SerializeField] private GameObject _lightBall;
    [Tooltip("The light ball's light sprite. Starts disabled; enabled when the ball appears.")]
    [SerializeField] private FunkyCode.LightSprite2D _lightBallLight;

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
    private bool _areBodiesHeldForPull;
    private RigidbodyConstraints2D _eliConstraintsBeforePull;
    private RigidbodyConstraints2D _deeConstraintsBeforePull;
    private EventInstance _pulledTogetherLoopInstance;
    private readonly List<Collider2D> _attachedCollidersBuffer = new List<Collider2D>();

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
        yield return MoveOrbTo(_orb.transform, _orbRiseTarget.position, _orbRiseSpeed);

        StartOrbTrail();
        yield return OrbWakeUpMovement();
        yield return OrbFlyIntoDee();
        yield return Wait(HoldBeforeEliWakesUpSeconds);

        // Eli wakes up: resume his get up animation from the lying pose.
        if (IsSkipping) {
            Player.obj.ResetAnimator();
        }
        Player.obj.StartAnimator();
        Animator eliAnimator = Player.obj.GetComponentInChildren<Animator>();
        yield return WaitForAnimatorStateToFinish(eliAnimator, EliGettingUpStateName, EliGetUpAnimationTimeoutSeconds);
        yield return Wait(WaitAfterEliGotUpSeconds);

        // Dee's magical orb leaves her body, hovers between them, and flies into Eli.
        AddCleanup(HideDeeOrb);
        SpawnDeeOrb();
        yield return MoveOrbTo(_deeOrb.transform, GetDeeOrbHoverPoint(), _deeOrbRiseSpeed);
        yield return ShakeOrbInPlace(_deeOrb.transform, _deeOrbHoverPauseSeconds, DeeOrbShakeSeedIndex);
        yield return DeeOrbFlyIntoEli();
        yield return KnockEliBack();
        yield return Wait(_pauseBeforeGrabSeconds);

        // Eli and Dee are grabbed by an invisible force, lifted, pulled together and merge into a ball of light.
        AddCleanup(RestoreCharactersAfterPull);
        if (_pullFlash != null) {
            AddSkipAction(_pullFlash.AbortFlash);
        }
        yield return LevitateTogether();
        yield return Wait(_pauseAtPeakSeconds);
        StartPullingTogether();
        yield return Wait(_waitBeforePullSeconds);
        yield return PullTogether();
        MergeIntoLightBall();

        // Temporary end: hold so the light ball is visible before cleanup restores the characters.
        // The next part of the cutscene (and its proper end and skip state) is added later.
        yield return Wait(TemporaryEndHoldSeconds);
    }

    /// <summary>
    /// Grabs Eli and Dee with an invisible force: both switch to the being pulled animation and are lifted straight up.
    /// All rigidbody movement is frozen so gravity and their movement scripts don't fight the scripted motion.
    /// The bodies stay dynamic so the room's trigger still detects Dee (a static body would count as leaving the room and unload its objects).
    /// The lift speeds up, moves at constant speed, then slows to a stop. Places them at the top instantly while skipping.
    /// </summary>
    private IEnumerator LevitateTogether() {
        Transform eliTransform = Player.obj.transform;
        Transform deeTransform = ShadowTwinPlayer.obj.transform;
        HoldBodyStill(Player.obj.rigidBody, ref _eliConstraintsBeforePull);
        HoldBodyStill(ShadowTwinPlayer.obj.rigidBody, ref _deeConstraintsBeforePull);
        _areBodiesHeldForPull = true;
        Player.obj.StartBeingPulled();
        ShadowTwinPlayer.obj.StartBeingPulled();

        float eliStartY = eliTransform.position.y;
        float deeStartY = deeTransform.position.y;
        float startTime = Time.time;
        float elapsed = 0f;
        while (!IsSkipping && elapsed < _levitateSeconds) {
            elapsed = Mathf.Min(Time.time - startTime, _levitateSeconds);
            float liftedDistance = GetLevitateDistance(elapsed);
            SetY(eliTransform, eliStartY + liftedDistance);
            SetY(deeTransform, deeStartY + liftedDistance);
            yield return null;
        }
        SetY(eliTransform, eliStartY + _levitateHeight);
        SetY(deeTransform, deeStartY + _levitateHeight);
    }

    /// <summary>
    /// Distance lifted after the given time, using a trapezoidal speed profile:
    /// constant acceleration during the ease time, constant speed in the middle, constant deceleration at the end.
    /// </summary>
    private float GetLevitateDistance(float elapsed) {
        float easeSeconds = Mathf.Min(_levitateEaseSeconds, _levitateSeconds * 0.5f);
        float cruiseSpeed = _levitateHeight / (_levitateSeconds - easeSeconds);
        if (easeSeconds <= 0f) {
            return cruiseSpeed * elapsed;
        }
        float acceleration = cruiseSpeed / easeSeconds;
        if (elapsed < easeSeconds) {
            return 0.5f * acceleration * elapsed * elapsed;
        }
        if (elapsed < _levitateSeconds - easeSeconds) {
            return 0.5f * acceleration * easeSeconds * easeSeconds + cruiseSpeed * (elapsed - easeSeconds);
        }
        float remaining = _levitateSeconds - elapsed;
        return _levitateHeight - 0.5f * acceleration * remaining * remaining;
    }

    /// <summary>
    /// Start of the pull: the ceiling light starts fading out and both sprites start getting brighter, timed to reach
    /// full brightness before they touch (including the wait before they start moving). Plays the light flash between them, starts the streaming particles and the pulled together loop.
    /// While skipping, the light and the brightness are applied instantly and no effects or sounds play.
    /// </summary>
    private void StartPullingTogether() {
        if (_ceilingLight != null) {
            _ceilingLight.FadeOut(IsSkipping ? 0f : _ceilingLightFadeOutSeconds);
        }
        float brightenSeconds = IsSkipping ? 0f : _waitBeforePullSeconds + EstimatePullSeconds() * _fullBrightnessAtPullFraction;
        Player.obj.StartContrastFade(brightenSeconds);
        ShadowTwinPlayer.obj.StartContrastFade(brightenSeconds);

        if (IsSkipping) {
            return;
        }
        PlayPullFlashAt(GetMidpointBetweenCharacters());
        UpdatePullParticlePositions();
        _eliPullParticles.gameObject.SetActive(true);
        _deePullParticles.gameObject.SetActive(true);
        _eliPullParticles.Play(true);
        _deePullParticles.Play(true);
        _pulledTogetherLoopInstance = PlayTrackedSfx(_pulledTogetherLoopSfx, Player.obj.gameObject);
    }

    /// <summary>
    /// How long the pull takes from standstill until they touch: each character covers half the gap above the touch distance,
    /// speeding up at the pull acceleration until the top speed, then moving at top speed.
    /// </summary>
    private float EstimatePullSeconds() {
        float horizontalDistance = Mathf.Abs(ShadowTwinPlayer.obj.transform.position.x - Player.obj.transform.position.x);
        float distancePerCharacter = Mathf.Max(0f, horizontalDistance - _touchDistance) * 0.5f;
        float secondsToTopSpeed = _pullMaxSpeed / _pullAcceleration;
        float distanceToTopSpeed = 0.5f * _pullAcceleration * secondsToTopSpeed * secondsToTopSpeed;
        if (distancePerCharacter <= distanceToTopSpeed) {
            return Mathf.Sqrt(2f * distancePerCharacter / _pullAcceleration);
        }
        return secondsToTopSpeed + (distancePerCharacter - distanceToTopSpeed) / _pullMaxSpeed;
    }

    /// <summary>
    /// Pulls Eli and Dee horizontally towards each other with increasing speed (like Cave-23-D) until they touch.
    /// Places them touching instantly while skipping.
    /// </summary>
    private IEnumerator PullTogether() {
        Transform eliTransform = Player.obj.transform;
        Transform deeTransform = ShadowTwinPlayer.obj.transform;
        float pullSpeed = 0f;

        while (!IsSkipping && Mathf.Abs(deeTransform.position.x - eliTransform.position.x) > _touchDistance) {
            float horizontalDistance = Mathf.Abs(deeTransform.position.x - eliTransform.position.x);
            pullSpeed = Mathf.Min(pullSpeed + _pullAcceleration * Time.deltaTime, _pullMaxSpeed);
            // Don't overshoot: each character covers at most half of the remaining gap above the touch distance.
            float step = Mathf.Min(pullSpeed * Time.deltaTime, (horizontalDistance - _touchDistance) * 0.5f);
            float eliTowardsDee = Mathf.Sign(deeTransform.position.x - eliTransform.position.x);
            SetX(eliTransform, eliTransform.position.x + eliTowardsDee * step);
            SetX(deeTransform, deeTransform.position.x - eliTowardsDee * step);
            UpdatePullParticlePositions();
            yield return null;
        }

        if (IsSkipping) {
            float meetingX = (eliTransform.position.x + deeTransform.position.x) * 0.5f;
            float eliSide = Mathf.Sign(eliTransform.position.x - deeTransform.position.x);
            SetX(eliTransform, meetingX + eliSide * _touchDistance * 0.5f);
            SetX(deeTransform, meetingX - eliSide * _touchDistance * 0.5f);
        }
    }

    /// <summary>
    /// When Eli and Dee touch: a flash, the particles stop, the pulled together loop fades out,
    /// both characters disappear and only a ball of light remains.
    /// </summary>
    private void MergeIntoLightBall() {
        Vector3 meetingPoint = GetMidpointBetweenCharacters();
        if (!IsSkipping) {
            PlayPullFlashAt(meetingPoint);
        }
        _eliPullParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        _deePullParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        StopTrackedSfx(_pulledTogetherLoopInstance);
        _pulledTogetherLoopInstance = default;

        PlayerMovement.obj.spriteRenderer.enabled = false;
        ShadowTwinMovement.obj.spriteRenderer.enabled = false;

        _lightBall.transform.position = meetingPoint;
        _lightBall.SetActive(true);
        _lightBallLight.enabled = true;
    }

    /// <summary>
    /// Undoes everything the pull changed on the persistent characters and hides the pull effects:
    /// sprites shown, contrast reset, being pulled animation stopped, original rigidbody constraints restored.
    /// </summary>
    private void RestoreCharactersAfterPull() {
        if (Player.obj != null) {
            PlayerMovement.obj.spriteRenderer.enabled = true;
            Player.obj.StopBeingPulled();
            Player.obj.ResetContrast();
        }
        if (ShadowTwinPlayer.obj != null) {
            ShadowTwinMovement.obj.spriteRenderer.enabled = true;
            ShadowTwinPlayer.obj.StopBeingPulled();
            ShadowTwinPlayer.obj.ResetContrast();
        }
        if (_areBodiesHeldForPull) {
            _areBodiesHeldForPull = false;
            if (Player.obj != null) {
                Player.obj.rigidBody.constraints = _eliConstraintsBeforePull;
            }
            if (ShadowTwinPlayer.obj != null) {
                ShadowTwinPlayer.obj.rigidBody.constraints = _deeConstraintsBeforePull;
            }
        }

        if (_eliPullParticles != null) {
            _eliPullParticles.gameObject.SetActive(false);
        }
        if (_deePullParticles != null) {
            _deePullParticles.gameObject.SetActive(false);
        }
        if (_lightBall != null) {
            _lightBallLight.enabled = false;
            _lightBall.SetActive(false);
        }
    }

    /// <summary>Stops the body and freezes all its movement and rotation, remembering its previous constraints.</summary>
    private static void HoldBodyStill(Rigidbody2D body, ref RigidbodyConstraints2D previousConstraints) {
        previousConstraints = body.constraints;
        body.velocity = Vector2.zero;
        body.constraints = RigidbodyConstraints2D.FreezeAll;
    }

    /// <summary>Plays the light flash centered on the given point.</summary>
    private void PlayPullFlashAt(Vector3 point) {
        if (_pullFlash == null) {
            return;
        }
        _pullFlash.transform.position = point;
        _pullFlash.Flash();
    }

    /// <summary>
    /// Keeps each particle emitter at its character's sprite center height, just outside the side of the character's
    /// collider that faces the other character. The particles collide with the world and die on contact, so an emitter
    /// inside its own character's collider would kill them as soon as they are born.
    /// </summary>
    private void UpdatePullParticlePositions() {
        Vector3 eliCenter = PlayerMovement.obj.spriteRenderer.bounds.center;
        Vector3 deeCenter = ShadowTwinMovement.obj.spriteRenderer.bounds.center;
        float eliTowardsDee = Mathf.Sign(deeCenter.x - eliCenter.x);
        float eliEmitterX = GetColliderEdgeX(Player.obj.rigidBody, eliTowardsDee, eliCenter.x) + eliTowardsDee * PullParticlesClearanceFromCollider;
        float deeEmitterX = GetColliderEdgeX(ShadowTwinPlayer.obj.rigidBody, -eliTowardsDee, deeCenter.x) - eliTowardsDee * PullParticlesClearanceFromCollider;
        _eliPullParticles.transform.position = new Vector3(eliEmitterX, eliCenter.y, _eliPullParticles.transform.position.z);
        _deePullParticles.transform.position = new Vector3(deeEmitterX, deeCenter.y, _deePullParticles.transform.position.z);
    }

    /// <summary>
    /// The x position of the outermost edge, in the given direction, of the solid (non-trigger) colliders attached to the body.
    /// Returns the fallback when the body has no enabled solid colliders.
    /// </summary>
    private float GetColliderEdgeX(Rigidbody2D body, float direction, float fallbackX) {
        int colliderCount = body.GetAttachedColliders(_attachedCollidersBuffer);
        bool hasEdge = false;
        float edgeX = fallbackX;
        for (int i = 0; i < colliderCount; i++) {
            Collider2D attachedCollider = _attachedCollidersBuffer[i];
            if (!attachedCollider.enabled || attachedCollider.isTrigger) {
                continue;
            }
            float colliderEdgeX = direction > 0f ? attachedCollider.bounds.max.x : attachedCollider.bounds.min.x;
            if (!hasEdge || colliderEdgeX * direction > edgeX * direction) {
                edgeX = colliderEdgeX;
                hasEdge = true;
            }
        }
        return edgeX;
    }

    /// <summary>The point halfway between Eli's and Dee's sprite centers.</summary>
    private static Vector3 GetMidpointBetweenCharacters() {
        Vector3 eliCenter = PlayerMovement.obj.spriteRenderer.bounds.center;
        Vector3 deeCenter = ShadowTwinMovement.obj.spriteRenderer.bounds.center;
        return (eliCenter + deeCenter) * 0.5f;
    }

    /// <summary>Moves a transform horizontally, keeping its height.</summary>
    private static void SetX(Transform target, float x) {
        target.position = new Vector3(x, target.position.y, target.position.z);
    }

    /// <summary>Moves a transform vertically, keeping its horizontal position.</summary>
    private static void SetY(Transform target, float y) {
        target.position = new Vector3(target.position.x, y, target.position.z);
    }

    /// <summary>
    /// Slides Eli away from Dee after her orb hits him: fast at first, then decelerating to a stop (cubic ease-out).
    /// He ends at the same horizontal distance from the room's center as Dee, on the opposite side, still facing her.
    /// Places him there instantly while skipping.
    /// </summary>
    private IEnumerator KnockEliBack() {
        Transform eliTransform = Player.obj.transform;
        float deeX = ShadowTwinPlayer.obj.transform.position.x;
        float roomCenterX = _roomBounds.bounds.center.x;
        float awayFromDee = Mathf.Sign(eliTransform.position.x - deeX);
        float targetX = roomCenterX + awayFromDee * Mathf.Abs(deeX - roomCenterX);
        float startX = eliTransform.position.x;

        FaceEliTowards(deeX);
        float startTime = Time.time;
        float progress = 0f;
        while (!IsSkipping && progress < 1f) {
            progress = Mathf.Clamp01((Time.time - startTime) / _eliKnockbackSeconds);
            float easedProgress = 1f - Mathf.Pow(1f - progress, KnockbackEaseOutPower);
            SetX(eliTransform, Mathf.Lerp(startX, targetX, easedProgress));
            yield return null;
        }
        SetX(eliTransform, targetX);
        FaceEliTowards(deeX);
    }

    /// <summary>Flips Eli's sprite so he faces the given world x position.</summary>
    private static void FaceEliTowards(float targetX) {
        PlayerMovement.obj.spriteRenderer.flipX = targetX < Player.obj.transform.position.x;
    }

    /// <summary>Activates Dee's orb in the middle of her body, flashes her once and fades the orb's light in.</summary>
    private void SpawnDeeOrb() {
        _deeOrbRenderer.enabled = true;
        _deeOrb.transform.position = ShadowTwinMovement.obj.spriteRenderer.bounds.center;
        _deeOrb.SetActive(true);
        if (IsSkipping) {
            return;
        }
        ShadowTwinPlayer.obj.FlashOnce();
        if (_deeOrbLightFader != null) {
            _deeOrbLightFader.StartFadeIn();
        }
    }

    /// <summary>The point Dee's orb hovers at: above the midpoint between Eli's and Dee's sprite centers.</summary>
    private Vector3 GetDeeOrbHoverPoint() {
        Vector3 eliCenter = PlayerMovement.obj.spriteRenderer.bounds.center;
        Vector3 deeCenter = ShadowTwinMovement.obj.spriteRenderer.bounds.center;
        return (eliCenter + deeCenter) * 0.5f + Vector3.up * _deeOrbHoverHeight;
    }

    /// <summary>
    /// Flies Dee's orb straight into Eli (following him if he moves). On entering, Eli flashes once,
    /// and the orb disappears while its light fades out.
    /// </summary>
    private IEnumerator DeeOrbFlyIntoEli() {
        Transform orbTransform = _deeOrb.transform;
        SpriteRenderer eliRenderer = PlayerMovement.obj.spriteRenderer;
        while (!IsSkipping && Vector2.Distance(orbTransform.position, eliRenderer.bounds.center) > OrbHitDistance) {
            orbTransform.position = Vector3.MoveTowards(orbTransform.position, eliRenderer.bounds.center, _deeOrbFlyIntoEliSpeed * Time.deltaTime);
            yield return null;
        }

        if (IsSkipping) {
            HideDeeOrb();
            yield break;
        }

        Player.obj.FlashOnce();
        _deeOrbRenderer.enabled = false;
        if (_deeOrbLightFader != null) {
            _deeOrbLightFader.StartFadeOut();
        }
    }

    /// <summary>Deactivates Dee's orb.</summary>
    private void HideDeeOrb() {
        if (_deeOrb == null) {
            return;
        }
        _deeOrb.SetActive(false);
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

    /// <summary>Moves an orb linearly to the target at the given speed. Places it there instantly while skipping.</summary>
    private IEnumerator MoveOrbTo(Transform orbTransform, Vector3 target, float speed) {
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
            yield return MoveOrbTo(_orb.transform, center + (Vector3)hop.offsetFromRiseTarget, hop.speed);
            yield return ShakeOrbInPlace(_orb.transform, hop.pauseAfterSeconds, hopIndex);
        }
    }

    /// <summary>
    /// Keeps an orb restless while it pauses: a subtle, smooth wobble around its current position.
    /// Uses Perlin noise seeded by the given index, so the shake is the same every time. Returns instantly while skipping.
    /// </summary>
    private IEnumerator ShakeOrbInPlace(Transform orbTransform, float seconds, int seedIndex) {
        Vector3 anchor = orbTransform.position;
        float noiseSeedX = seedIndex * OrbShakeNoiseSeedSpacing;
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
    /// Also counts as finished when the state is left again, since a zero-duration exit-time transition
    /// can switch states before normalized time 1 is ever observed.
    /// Gives up after the timeout (e.g. if the state is never reached). Returns instantly while skipping.
    /// </summary>
    private IEnumerator WaitForAnimatorStateToFinish(Animator animator, string stateName, float timeoutSeconds) {
        float endTime = Time.time + timeoutSeconds;
        bool hasEnteredState = false;
        while (!IsSkipping && Time.time < endTime) {
            AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(BaseAnimatorLayerIndex);
            bool isInState = stateInfo.IsName(stateName);
            if (isInState && stateInfo.normalizedTime >= 1f) {
                yield break;
            }
            if (hasEnteredState && !isInState) {
                yield break;
            }
            hasEnteredState |= isInState;
            yield return null;
        }
    }

    protected override void OnDestroy() {
        // Room unloaded mid-cutscene: cleanup actions don't run, so restore the persistent characters here.
        if (IsPlaying) {
            RestoreDeeSorting();
            RestoreCharactersAfterPull();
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
