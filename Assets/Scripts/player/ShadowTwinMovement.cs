using System;
using System.Collections;
using System.Collections.Generic;
using Cinemachine;
using FMOD.Studio;
using UnityEngine;
using UnityEngine.InputSystem;

public class ShadowTwinMovement : MonoBehaviour
{
    // --- Jump Kick Start fields ---
    // private bool _isJumpKickActive = false;
    // private float _jumpKickTimer = 0f;
    // public float _jumpKickDuration = 0.1f; // seconds
    // public float _jumpKickHorizontal = 4f; // tune as needed
    // private float _jumpKickDirection = 1f;
    // --------------------------------
    public SurfaceTypeManager.SurfaceType surface = SurfaceTypeManager.SurfaceType.Default;
    public static ShadowTwinMovement obj;

    public bool isDevMode = true;
    [SerializeField] private ScriptableStats _stats;
    [SerializeField] private GameObject _playerTwin;
    [SerializeField] private GameObject _playerBlob;
    [SerializeField] private GhostTrailManager _ghostTrail;
    [SerializeField] private GameObject _soulVfx;
    
    public SpriteRenderer spriteRenderer;
    public GameObject anchor;
    private BoxCollider2D _collider;
    private Animator _animator;
    private PlayerInput _playerInput;
    private Vector2 _frameVelocity;
    private bool _cachedQueryStartInColliders;

    // --- Quick Turn Detection fields ---
    // [SerializeField] private float _minSpeedForQuickTurn = 5f;   // units/sec threshold to consider the player "moving"
    // [SerializeField] private float _quickTurnDebounce = 0.15f;   // seconds to suppress duplicate logs
    // private float _lastQuickTurnTime = -100f;

    private float _time;
    private bool _jumpHeldInput; 
    private Vector2 _movementInput;

    public bool _isDashing = false;
    public float dashDecelerationTime = 160f;
    public float initialDashSpeed = 40f;

    //Moveables are used to move the player along with the moveable. Like if a floating platform or block is moving and the player is on top
    public bool isOnMoveable = false;
    public Rigidbody2D moveableRigidbody;
    public JumpThroughPlatform jumpThroughPlatform;
    private SharedCharacterAudio _sharedPlayerAudio;
    private DeeAudio _deeAudio;
    
    // --- Hit boost variables ---
    private bool _isHit = false;
    private float _hitBoostTimer = 0f;
    private int _hitBoostPhase = 0; // 0: idle, 1: rising, 2: falling
    private float _currentHitBoost = 0f;
    private float _hitBoostDirection = 1f;
    private float _hitBoostMax = 10f;
    [SerializeField] private float _hitBoostRiseTime = 0.12f;
    [SerializeField] private float _hitBoostFallTime = 0.3f;
    
    // --- Hit reaction variables ---
    [Header("Hit Reaction Configuration")]
    [SerializeField] private float _hitReactionHorizontalForce = 8f;
    [SerializeField] private float _hitReactionVerticalForce = 6f;
    [SerializeField] private float _hitReactionDuration = 0.4f;
    private bool _isInHitReaction = false;
    private float _hitReactionTimer = 0f;
    private Vector2 _hitReactionVelocity = Vector2.zero;

    // --- Wall jump variables ---
    [Header("Wall Jump Configuration")]
    [SerializeField] private float _wallJumpVerticalPower = 12f;
    [SerializeField] private float _wallJumpHorizontalPower = 15f;
    [SerializeField] private float _wallJumpDirectionLockDuration = 0.2f;
    [SerializeField] private float _wallJumpBoostDuration = 0.1f;
    [SerializeField] private float _wallJumpSlackTime = 0.15f; // Time window after releasing lash where wall jump is still possible
    
    private bool _isWallJumping = false;
    private float _wallJumpTimer = 0f;
    private float _wallJumpDirection = 0f;
    private float _wallJumpBoostTimer = 0f;
    private float _frameLeftWallLatch = float.MinValue;
    private Vector2 _lastWallLatchDirection = Vector2.zero;
    private bool _wallJumpSlackUsable = false;

    // --- Floating platform propel variables ---
    [Header("Floating Platform Propel Configuration")]
    [SerializeField] private float _propelThroughPlatformDuration = 0.3f;
    [SerializeField] private float _postPropelFloatyDuration = 0.5f;
    [SerializeField] private float _postPropelGravityModifier = 0.4f; // Lower = more floaty
    
    [Header("Horizontal Propel Configuration")]
    [SerializeField] private float _horizontalPropelDecelerationTime = 160f; // Same as dash deceleration
    [SerializeField] private float _horizontalPropelDirectionLockDuration = 0.3f; // How long to lock direction/flip
    
    private bool _isPropellingThroughPlatform = false;
    private float _propelTimer = 0f;
    private Vector2 _propelVelocity = Vector2.zero;
    private bool _isLatchingToUpwardsPropellingPlatform = false;
    private bool _isLatchingToHorizontalPropellingPlatform = false;
    private bool _isPostPropelFloaty = false;
    private float _postPropelFloatyTimer = 0f;
    private PropellingPlatform _targetUpwardsPropellingPlatform = null;
    private PropellingPlatform _targetHorizontalPropellingPlatform = null;
    
    private bool _isHorizontalPropelling = false;
    private float _horizontalPropelDirectionLockTimer = 0f;
    private float _horizontalPropelDirection = 0f;
    
    private bool _isFlipLocked = false;

    // Scripted slow walk (cutscenes), same behavior as Eli's walk in PlayerMovement.
    private const string WALK_TRIGGER_NAME = "walk";
    private const string IS_WALKING_PARAMETER_NAME = "isWalking";
    private bool _isWalking = false;
    [SerializeField] private float _walkSpeed = 2f;

    private void Awake()
    {
        obj = this;
        _collider = GetComponent<BoxCollider2D>();
        _animator = GetComponentInChildren<Animator>();
        spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        _ceilingLayerMasks = LayerMask.GetMask(new[] { "Ground", "Default", "Block" });
        _latchLayerMask = LayerMask.GetMask(new[] { "Ground", "Block", "JumpThroughs", "Propeller", "HazardCollider", "HazardTrigger"});
        _playerInput = GetComponent<PlayerInput>();
        _sharedPlayerAudio = GetComponent<SharedCharacterAudio>();
        _deeAudio = GetComponent<DeeAudio>();
    }

    private void OnDestroy()
    {
        obj = null;
    }

    public void EnableSharedCharacterAudio()
    {
        if (_sharedPlayerAudio != null)
        {
            _sharedPlayerAudio.EnableSound();
        }
    }

    public void DisableSharedCharacterAudio()
    {
        if (_sharedPlayerAudio != null)
        {
            _sharedPlayerAudio.DisableSound();
        }
    }

    /// <summary>
    /// Starts Dee's hit reaction: flash, animation, optional sound and camera shake, and knockback arc.
    /// </summary>
    /// <param name="hitDirection">Horizontal direction the hit comes from (positive = from the right).</param>
    /// <param name="playHitSound">When false, the get-hit sound effect is skipped (e.g. in cutscenes).</param>
    /// <param name="shakeCamera">When false, the force push camera shake is skipped (e.g. in cutscenes).</param>
    public void GetHit(float hitDirection, bool playHitSound = true, bool shakeCamera = true) {
        ShadowTwinPlayer.obj.ForcePushFlash();
        if (playHitSound) {
            _sharedPlayerAudio.PlayGetHit(transform);
        }
        _animator.SetTrigger("getHit");
        if (shakeCamera) {
            CameraShakeManager.obj.ForcePushShake();
        }

        // Flip player to face the hit direction
        if (hitDirection > 0) {
            // Hit from right, face right
            spriteRenderer.flipX = false;
        } else if (hitDirection < 0) {
            // Hit from left, face left
            spriteRenderer.flipX = true;
        }
        
        // Start hit reaction
        _isInHitReaction = true;
        _hitReactionTimer = 0f;
        
        // Calculate hit reaction velocity with smooth arc motion
        // Horizontal: push backwards (opposite to hit direction)
        // Vertical: create an arc motion (up then down)
        _hitReactionVelocity = new Vector2(
            -hitDirection * _hitReactionHorizontalForce,
            _hitReactionVerticalForce
        );
        
        // Apply initial velocity
        _frameVelocity = _hitReactionVelocity;
    }

    public void TriggerGetHitAnimation() {
        _animator.SetTrigger("getHit");
    }

    private void OnEnable() {
        //Reset transform from any previous squeeze
        anchor.transform.localScale = Vector3.one;
    }

    private void OnDisable() {
        //Clear any lash/propel state so it doesn't persist while inactive (e.g. when switching character mid lash)
        _isPausedInAir = false;
        _isFlipLocked = false;
        _isPropellingThroughPlatform = false;
        _propelTimer = 0f;
        _isPostPropelFloaty = false;
        _postPropelFloatyTimer = 0f;
        _isHorizontalPropelling = false;
        _horizontalPropelDirectionLockTimer = 0f;
        //Moveable is transferred to the new character in the switch methods if grounded on one
        isOnMoveable = false;
        moveableRigidbody = null;
        jumpThroughPlatform = null;
        _isDashing = false;
        if (ShadowTwinPlayer.obj != null && ShadowTwinLash.obj != null) {
            EndLatchPull();
        }
        //Reset wall jump state after EndLatchPull, since it may re-enable wall jump slack. The wall jump timer is only
        //ticked in Update, so if left set the wall jump direction lock (lash direction + flip) would persist after switching back
        _isWallJumping = false;
        _wallJumpTimer = 0f;
        _wallJumpBoostTimer = 0f;
        _wallJumpDirection = 0f;
        _wallJumpSlackUsable = false;
    }

    private void FixedUpdate()
    {
        _roundedCeilingCornerThisFrame = false;
        
        if(!_stopCollisions)
            CheckCollisions();

        HandleJump();
        HandleDirection();
        HandleGravity();

        if(_stopMovement) {
            _frameVelocity = new Vector2(0,0);
        }

        if(_isPausedInAir) {
            _frameVelocity = new Vector2(0,0);
        }

        ApplyMovement();
    }

    private void Update()
    {
        _time += Time.deltaTime;
        if (_pollTransferredJumpHeld && !PlayerManager.IsActionPressed(_playerInput, "Jump"))
        {
            _jumpHeldInput = false;
            _pollTransferredJumpHeld = false;
        }
        UpdateAnimator();
        
        // Update hit reaction timer
        if (_isInHitReaction)
        {
            _hitReactionTimer += Time.deltaTime;
            
            if (_hitReactionTimer >= _hitReactionDuration)
            {
                _isInHitReaction = false;
                _hitReactionTimer = 0f;
            }
        }
        
        HandleFlipPlayer();
        
        if (_mergeSplitHeld)
        {
            _mergeSplitHoldTimer += Time.deltaTime;
            if (_mergeSplitHoldTimer >= _mergeSplitHoldDuration)
            {
                _mergeSplitHeld = false;
                _mergeSplitHoldTimer = 0f;
                PerformMergeSplit();
            }
        }
        
        // Update wall jump timer
        if (_isWallJumping)
        {
            // Cancel wall jump if player lands on ground
            if (IsEffectivelyGrounded())
            {
                _isWallJumping = false;
                _wallJumpBoostTimer = 0f;
            }
            else
            {
                _wallJumpTimer -= Time.deltaTime;
                _wallJumpBoostTimer -= Time.deltaTime;
                
                if (_wallJumpTimer <= 0f)
                {
                    _isWallJumping = false;
                    _wallJumpBoostTimer = 0f;
                }
            }
        }
        
        // Update horizontal propel direction lock timer
        if (_isHorizontalPropelling && _horizontalPropelDirectionLockTimer > 0f)
        {
            _horizontalPropelDirectionLockTimer -= Time.deltaTime;
            
            if (_horizontalPropelDirectionLockTimer <= 0f)
            {
                // Direction lock expired - unlock flip
                UnlockFlip();
            }
        }
        
        // Update propel through platform timer
        if (_isPropellingThroughPlatform)
        {
            _propelTimer -= Time.deltaTime;
            
            if (_propelTimer <= 0f)
            {
                _isPropellingThroughPlatform = false;
                _propelTimer = 0f;
                // Transition to floaty state instead of immediately resetting gravity
                _isPostPropelFloaty = true;
                _postPropelFloatyTimer = _postPropelFloatyDuration;
                ShadowTwinPlayer.obj.ResetGravity();
            }
        }
        
        // Update post-propel floaty timer
        if (_isPostPropelFloaty)
        {
            // Cancel floaty state if player lands on ground
            if (isGrounded)
            {
                _isPostPropelFloaty = false;
                _postPropelFloatyTimer = 0f;
            }
            else
            {
                _postPropelFloatyTimer -= Time.deltaTime;
                
                if (_postPropelFloatyTimer <= 0f)
                {
                    _isPostPropelFloaty = false;
                    _postPropelFloatyTimer = 0f;
                }
            }
        }
        
        // Update jump kick timer
        // if (_isJumpKickActive)
        // {
        //     if(_jumpKickDirection != _movementInput.x){
        //         _isJumpKickActive = false;
        //     } else {
        //         _jumpKickTimer -= Time.deltaTime;
        //         if (_jumpKickTimer <= 0f)
        //             _isJumpKickActive = false;
        //     }
        // }

        //Last, since a switch deactivates this GameObject
        HandleAutoSwitchInput();
    }

    private void HandleFlipPlayer() {
        // Don't allow flipping when flip is locked (during shadow lash)
        if (_isFlipLocked)
        {
            return;
        }
        
        // While gripping, face the held object when standing still; otherwise face the movement direction
        if (ShadowTwinPull.obj != null && ShadowTwinPull.obj.IsControllingObject && _movementInput.x == 0)
        {
            Rigidbody2D controlledObject = ShadowTwinPull.obj.GetControlledObject();
            if (controlledObject != null)
            {
                // Face the controlled object
                float objectX = controlledObject.position.x;
                float playerX = transform.position.x;
                if (objectX < playerX - 0.1f)
                {
                    spriteRenderer.flipX = true;
                }
                else if (objectX > playerX + 0.1f)
                {
                    spriteRenderer.flipX = false;
                }
            }
            return;
        }
        
        if(_isWallJumping) {
            return;
        }
        
        // When latched to a wall, face away from the wall
        if (_isLatchedToSurface && _latchSurfaceType == LatchSurfaceType.Wall)
        {
            // _latchDirection.x tells us which way we're facing the wall
            // If latchDirection.x is positive (1), we latched to the right, so face left (flipX = true)
            // If latchDirection.x is negative (-1), we latched to the left, so face right (flipX = false)
            if (_latchDirection.x > 0)
            {
                spriteRenderer.flipX = true; // Face left (away from wall on the right)
            }
            else if (_latchDirection.x < 0)
            {
                spriteRenderer.flipX = false; // Face right (away from wall on the left)
            }
            return;
        }
        //Don't allow flip x if latched to ceiling
        if (_isLatchedToSurface && _latchSurfaceType == LatchSurfaceType.Ceiling)
            return;

        FlipPlayer(_movementInput.x);
    }

    public float baseProjectilePushPower = 7f;
    private void OnTriggerEnter2D(Collider2D collision) {
        if(collision.transform.CompareTag("Projectile")) {  
            Projectile projectile = collision.gameObject.GetComponent<Projectile>();
            bool hitFromTheLeft = collision.transform.position.x < ShadowTwinPlayer.obj.rigidBody.position.x;

            if(isOnMoveable && moveableRigidbody.CompareTag("FloatingPlatform")) {
                if(PlayerMovement.obj.moveableRigidbody != moveableRigidbody) {
                    FloatyPlatform floatyPlatform = moveableRigidbody.GetComponent<FloatyPlatform>();
                    floatyPlatform.MovePlatform(hitFromTheLeft, projectile.power);
                }
                //else, if both players on same platform, don't apply any force to shadow twin, or the platform. Let PlayerPush handle it
            } else {
                float power = baseProjectilePushPower * projectile.power;
                _frameVelocity.x = hitFromTheLeft ? power : -power;
            }
        }
    }

    private Vector2 GetTopMiddleColliderPosition() {
        return _collider.bounds.center + new Vector3(0, _collider.bounds.extents.y, 0);
    }

    private void FlipPlayer(float _xValue)
    {
        if (_xValue < 0)
            spriteRenderer.flipX = true;
        else if (_xValue > 0)
            spriteRenderer.flipX = false;
    }

    public void FlipPlayer()
    {
        spriteRenderer.flipX = !spriteRenderer.flipX;
    }

    public bool IsFacingLeft()
    {
        return spriteRenderer.flipX;
    }

    public void LockFlip()
    {
        _isFlipLocked = true;
    }

    public void UnlockFlip()
    {
        _isFlipLocked = false;
    }

    //May be used by moveables, like floating platforms, to unregister themselves
    public void UnregisterMoveable() {
        isOnMoveable = false;
        moveableRigidbody = null;
    }

    public float _poweredDashMultiplier = 1.2f;
    public void ExecuteDash(ShadowTwinPull.PullPowerType chargePower)
    {
        _isDashing = true;
        float speed = 0;
        if(chargePower == ShadowTwinPull.PullPowerType.Powered) {
            speed = initialDashSpeed * _poweredDashMultiplier;
            ShadowTwinPlayer.obj.SetHasPowerUp(false);
        } else if(chargePower == ShadowTwinPull.PullPowerType.Full) {
            speed = initialDashSpeed;
        }
        _frameVelocity.x = IsFacingLeft() ? -speed : speed;
    }

    public void EndDash() {
        _isDashing = false;
    }

    public void TriggerForcePullAnimation() {
        _animator.SetTrigger("forcePush");
    }

    /// <summary>True when Dee is on the ground with no horizontal movement input, the only time the pull-start animation should play.</summary>
    public bool IsIdleGrounded() {
        return isGrounded && !isMoving;
    }

    public bool isFalling = false;
    public bool isMoving = false;
    public bool IsPulling = false;
    private bool _isLatchPulling = false;

    /// <summary>Collider found by the latest ground check, or null when nothing is below Dee.</summary>
    public Collider2D GroundCollider { get; private set; }

    private const string SHADOW_GRIP_ACTION_NAME = "ShadowGrip";
    private const string SHOOT_ACTION_NAME = "Shoot";

    private void UpdateAnimator()
    {
        _animator.SetBool("isDashing", _isDashing);
        _animator.SetBool("isGrounded", isGrounded);
        // Keep moving during short grace to avoid triggering stop animation on quick direction changes
        // Velocity is not enough to check though, since player can have velocity, but there's no movement input
        //isMoving = Mathf.Abs(Player.obj.rigidBody.velocity.x) > _movingVelocityEpsilon || _movementInput.x != 0;
        isMoving = _movementInput.x != 0;
        _animator.SetBool("isMoving", isMoving);
        _animator.SetBool(IS_WALKING_PARAMETER_NAME, _isWalking);
        isFalling = _frameVelocity.y < -_stats.MinimumFallAnimationSpeed;
        _animator.SetBool("isFalling", isFalling);
        _animator.SetBool("isLatched", _isLatchedToSurface);
        if (_landed)
        {
            DustParticleMgr.obj.CreateDust(PlayerManager.PlayerType.SHADOW_TWIN);
            _sharedPlayerAudio.PlayLand(surface);
            StartCoroutine(JumpSqueeze(_landedSqueezeX, _landedSqueezeY, _landedSqueezeTime));
            _landed = false;
        }
    }

    private bool _freezePlayer = false;
    private bool _stopMovement = false;
    private bool _stopCollisions = false;
    private bool _isPausedInAir = false;
    public void Freeze(float freezeDuration) {
        DisablePlayerMovement();
        _freezePlayer = true;
        _isDashing = false; //Stop any dash when frozen
        _movementInput = new Vector2(0,0);
        StartCoroutine(FreezeDuration(freezeDuration));
    }

    public bool IsFrozen() {
        return _freezePlayer;
    }
    
    public void Freeze() {
        DisablePlayerMovement();
        _freezePlayer = true;
        _isDashing = false; //Stop any dash when frozen
        _movementInput = new Vector2(0,0);
    }

    public void UnFreeze() {
        _freezePlayer = false;
        EnablePlayerMovement();
    }

    /// <summary>Starts the slow scripted walk (walk animation and walk speed). Used by cutscenes.</summary>
    public void StartWalking() {
        _animator.SetTrigger(WALK_TRIGGER_NAME);
        _animator.SetBool(IS_WALKING_PARAMETER_NAME, true);
        _isWalking = true;
    }

    /// <summary>Stops the slow scripted walk and returns to normal movement.</summary>
    public void StopWalking() {
        _animator.SetBool(IS_WALKING_PARAMETER_NAME, false);
        _isWalking = false;
    }

    public void PauseInAir() {
        _isPausedInAir = true;
        UpdateAnimatorIsLatchPulling(true);
        
        // Snap player's vertical position to the closest pixel grid point
        // One pixel is 0.125 in world units
        float pixelSize = 0.125f;
        Vector3 currentPosition = transform.position;
        float snappedY = Mathf.Round(currentPosition.y / pixelSize) * pixelSize;
        transform.position = new Vector3(currentPosition.x, snappedY, currentPosition.z);
    }

    public void StartShadowLashAnimator(Vector2 direction) {
        if(Mathf.Abs(direction.x) > 0) {
            _animator.SetTrigger("anchorPull");
        } else {
            _animator.SetTrigger("shadowLashUpwards");
        }
    }

    public void UnpauseInAir() {
        _isPausedInAir = false;
    }

    public bool IsPausedInAir() {
        return _isPausedInAir;
    }

    private bool _isTransitioningBetweenLevels = false;
    public void SetTransitioningBetweenLevels() {
        DisablePlayerMovement();
        _freezePlayer = true;
        _movementInput = new Vector2(0,0);
        
        _isTransitioningBetweenLevels = true;
        
        _stopMovement = true;
        _stopCollisions = true;
        ShadowTwinPlayer.obj.rigidBody.gravityScale = 0;
        _animator.speed = 0;
    }

    public void TeleportToNextRoom(Collider2D target) {
        StartCoroutine(TeleportToNextRoomCoroutine(target));
    }

    private IEnumerator TeleportToNextRoomCoroutine(Collider2D target) {
        spriteRenderer.enabled = false;
        
        GameObject soul = Instantiate(_soulVfx, transform.position, transform.rotation);
        PrisonerSoul playerSoul = soul.GetComponent<PrisonerSoul>();
        playerSoul.Target = target.transform.position;
        while(!playerSoul.IsTargetReached) {
            yield return null;
        }
        Destroy(playerSoul.gameObject);
        transform.position = target.transform.position;
        SetStartingOnGround();
        isGrounded = true;
        spriteRenderer.enabled = true;

        EnablePlayerAfterLevelTransition();

        yield return null;
    }

    public void SetPlayerInputDevice(PlayerSlot slot) {
        _playerInput.enabled = true;
        _playerInput.SwitchCurrentControlScheme(slot.device is Keyboard ? "Keyboard" : "Gamepad", slot.device);
    }

    public void EnablePlayerAfterLevelTransition() {
        UnFreeze();
        ShadowTwinPlayer.obj.rigidBody.gravityScale = 1;
        _animator.speed = 1;
        _stopMovement = false;
        _stopCollisions = false;

        _isTransitioningBetweenLevels = false;
    }

    public bool IsTransitioningBetweenLevels() {
        return _isTransitioningBetweenLevels;
    }

    public void TransitionToNextRoom(PlayerManager.PlayerDirection direction) {
        // A held object can't follow Dee into the next room
        if (ShadowTwinPull.obj != null)
            ShadowTwinPull.obj.ReleaseGrip();
        StartCoroutine(TransitionToNextRoomCoroutine(direction));
    }

    private float _transitionDistanceX = 1;
    private float _transitionDistanceUp = 3f;
    private float _transitionDistanceDown = 1.5f;
    [SerializeField] private float _levelTransitionMaxMoveTime = 1.25f; // safety timeout in seconds for move loops
    private IEnumerator TransitionToNextRoomCoroutine(PlayerManager.PlayerDirection direction) {
        float target = 0;
        if(direction == PlayerManager.PlayerDirection.LEFT || direction == PlayerManager.PlayerDirection.RIGHT) {
            if(direction == PlayerManager.PlayerDirection.RIGHT)
                target = transform.position.x + _transitionDistanceX;
            if(direction == PlayerManager.PlayerDirection.LEFT)
                target = transform.position.x - _transitionDistanceX;
            float startTime = Time.time;
            bool timedOut = false;
            while(!Mathf.Approximately(transform.position.x, target)) {
                transform.position = new Vector2(Mathf.MoveTowards(transform.position.x, target, Time.deltaTime * 5f), transform.position.y);
                if(Time.time - startTime > _levelTransitionMaxMoveTime) { 
                    timedOut = true; break; 
                }
                yield return null;
            }
            // Snap to target on success or timeout to ensure completion
            transform.position = new Vector2(target, transform.position.y);
            if(timedOut) Debug.LogWarning("TransitionToNextRoom horizontal move timed out; snapping to target.");
        } else if(direction == PlayerManager.PlayerDirection.UP || direction == PlayerManager.PlayerDirection.DOWN) {
            if(direction == PlayerManager.PlayerDirection.UP) {
                //"Hack" to make sure jump animation is played out while transitioning upwards. Before hack the character was just idle while being pushed upwards, and did not look good
                _animator.speed = 1;
                isGrounded = false;
                target = transform.position.y + _transitionDistanceUp;
            }
            if(direction == PlayerManager.PlayerDirection.DOWN)
                target = transform.position.y - _transitionDistanceDown;
            float startTime = Time.time;
            bool timedOut = false;
            while(!Mathf.Approximately(transform.position.y, target)) {
                transform.position = new Vector2(transform.position.x, Mathf.MoveTowards(transform.position.y, target, Time.deltaTime * 5f));
                if(Time.time - startTime > _levelTransitionMaxMoveTime) { 
                    timedOut = true; break; 
                }
                yield return null;
            }
            // Snap to target on success or timeout to ensure completion
            transform.position = new Vector2(transform.position.x, target);
            if(timedOut) Debug.LogWarning("TransitionToNextRoom vertical move timed out; snapping to target.");
        }

        yield return new WaitForSeconds(0.5f);
        EnablePlayerAfterLevelTransition();
        yield return null;
    }

    [ContextMenu("Get new power")]
    public void SetNewPower() {
        _animator.SetTrigger("isNewPower");
        Freeze();
    }

    [ContextMenu("New power received")]
    public void SetNewPowerReceived() {
        _animator.SetTrigger("newPowerReceived");
    }

    public void DisablePlayerMovement() {
        if(_playerInput != null && _playerInput.currentActionMap != null) {
            _playerInput.currentActionMap.FindAction("Movement").Disable();
            _playerInput.currentActionMap.FindAction("Jump").Disable();
            _playerInput.currentActionMap.FindAction("Shoot").Disable();
            _playerInput.currentActionMap.FindAction(SHADOW_GRIP_ACTION_NAME).Disable();
            _playerInput.currentActionMap.FindAction("Lash").Disable();
            _playerInput.currentActionMap.FindAction("Switch").Disable();
            _playerInput.currentActionMap.FindAction("MergeSplit").Disable();
        }
    }

    public void EnablePlayerMovement() {
        if(_playerInput != null && _playerInput.currentActionMap != null) {
            _playerInput.currentActionMap.FindAction("Movement").Enable();
            _playerInput.currentActionMap.FindAction("Jump").Enable();
            _playerInput.currentActionMap.FindAction("Shoot").Enable();
            _playerInput.currentActionMap.FindAction(SHADOW_GRIP_ACTION_NAME).Enable();
            _playerInput.currentActionMap.FindAction("Lash").Enable();
            _playerInput.currentActionMap.FindAction("Switch").Enable();
            _playerInput.currentActionMap.FindAction("MergeSplit").Enable();
        }
    }

    private IEnumerator FreezeDuration(float freezeDuration) {
        yield return new WaitForSeconds(freezeDuration);
        _freezePlayer = false;
        EnablePlayerMovement();
    }

    public void SetMovementInput(Vector2 movementInput) {
        _freezePlayer = false;
        _movementInput = movementInput;
    }

    public Vector2 GetMovementInput() {
        return _movementInput;
    }

    public void OnMovement(InputAction.CallbackContext value)
    {
        _movementInput = value.ReadValue<Vector2>();
        _movementInput.x = GetHorizontalInput(_movementInput.x);
        if (_stats.SnapInput)
        {
            _movementInput.y = Mathf.Abs(_movementInput.y) < _stats.VerticalDeadZoneThreshold ? 0 : Mathf.Sign(_movementInput.y);
        }

        //Automatic switch: pressing down as Dee turns into Eli's blob form (same rule as Eli's down-to-blob)
        if(_movementInput.y < 0 && value.performed) {
            TryAutoSwitchToBlob();
        }
    } 

    private float GetHorizontalInput(float originInput) {
        if(_stats.SnapInput) {
            // only flip when a strong push happens
            if (spriteRenderer.flipX)
            {
                if(originInput > _stats.HorizontalStrongDeadZoneThreshold) {
                    return 1;
                } else if(originInput < -_stats.HorizontalDeadZoneThreshold) {
                    return -1;
                } else {
                    return 0;
                }
            }
            else if (!spriteRenderer.flipX)
            {
                if(originInput < -_stats.HorizontalStrongDeadZoneThreshold) {
                    return -1;
                } else if(originInput > _stats.HorizontalDeadZoneThreshold) {
                    return 1;
                } else {
                    return 0;
                }
            }    
        } 
        return originInput;
    }
    

    public void NudgePlayer() {
        ShadowTwinPlayer.obj.rigidBody.AddForce(new Vector2(-1000, 0));
    }

    public bool IsHorizontalInput() {
        return _movementInput.x != 0;
    }

    public void SimulateJumpInput(bool jumpHeld, float currentTime) {
        _jumpHeldInput = jumpHeld;
        
        if (jumpHeld && !_previousJumpHeld) {
            if (IsEffectivelyGrounded() || CanUseCoyote) {
                _jumpToConsume = true;
            }
            _timeJumpWasPressed = currentTime;
        }
        
        _previousJumpHeld = jumpHeld;
    }

    public void OnJump(InputAction.CallbackContext context)
    {
        _pollTransferredJumpHeld = false;
        if (context.performed)
        {
            if(jumpThroughPlatform != null &&
                _movementInput.y < 0) {
                jumpThroughPlatform.PassThrough();
                return;
            }

            if (IsEffectivelyGrounded() || CanUseCoyote) {
                _jumpToConsume = true;
            }
            else
            {
                if(_isLatchedToSurface && (_latchSurfaceType == LatchSurfaceType.Wall || _latchSurfaceType == LatchSurfaceType.Ceiling)) {
                    _latchedJumpToConsume = true;
                }
                // Also set latchedJumpToConsume if we can use wall jump slack
                else if (CanUseWallJumpSlack) {
                    _latchedJumpToConsume = true;
                }
            }
            _jumpHeldInput = true;
            _timeJumpWasPressed = _time;
        }
        else if (context.canceled)
        {
            _jumpHeldInput = false;
        }
    }

    public bool isTransforming = false;
    public void OnSwitch(InputAction.CallbackContext context)
    {
        if(PlayerManager.obj.IsCoopActive) {
            return;
        }
        if (context.performed)
        {
            HandleSwitchCharacter();
        }
    }

    public void OnHit(float direction, float hitBoost)
    {
        _isHit = true;
        _hitBoostPhase = 1;
        _hitBoostTimer = 0f;
        _hitBoostDirection = Mathf.Sign(direction);
        _currentHitBoost = 0f;
        _hitBoostMax = hitBoost;
    }

    private void HandleSwitchCharacter() {
        if(isTransforming)
            return;

        if(PlayerPowersManager.obj.CanSwitchBetweenTwinsMerged && !PlayerManager.obj.IsSeparated) {
            //Switch to shadow twin
            _sharedPlayerAudio.PlayShapeshift();
            if(PlayerManager.obj.IsEliInBlobForm()) {
                StartTransformToBlob();
            } else {
                SwitchToEliInstantly();
            }
        } else if(PlayerPowersManager.obj.CanSeparate) {
            StartCoroutine(SwitchTo(PlayerManager.obj.IsEliInBlobForm()));
        }
    }

    /// <summary>Ends any active grip, lash or latch and disables Dee's powers. Called before Dee hands over to Eli or the blob.</summary>
    public void CancelActivePowers() {
        ShadowTwinPull.obj.CancelPulling();
        ShadowTwinPlayer.obj.RestorePlayerPullLight();
        ShadowTwinPlayer.obj.EndFullyChargedVfx();
        ShadowTwinPull.obj.DisablePull();
        ShadowTwinLash.obj.HardCancel();
        ShadowTwinLash.obj.DisableLash();
    }

    //Cancels Dee's powers and swaps to Eli in place. Dee's GameObject is inactive afterwards, so don't start coroutines on it after calling this
    private void SwitchToEliInstantly() {
        isTransforming = true;
        CancelActivePowers();
        ToTwin();
        Player.obj.FlashOnce();
    }

    //True while Dee transforms into the blob because she pressed down (her own blob), false when switching to Eli's blob form
    private bool _isTransformingIntoOwnBlob = false;

    //The blob transform keeps its animation. The actual switch is done from the toTwinBlob animation event (ShadowTwinPlayerAnimationEvents.ToTwinBlob)
    private void StartTransformToBlob(bool isOwnBlob = false) {
        isTransforming = true;
        _isTransformingIntoOwnBlob = isOwnBlob;
        CancelActivePowers();
        ShadowTwinPlayer.obj.PlayToTwinBlobAnimation();
    }

    //Automatic switch: using Eli's force push as Dee swaps to Eli and starts charging
    private void HandleAutoSwitchInput() {
        if(PlayerManager.WasActionPerformedThisFrame(_playerInput, SHOOT_ACTION_NAME)) {
            TryAutoSwitchToEli();
        }
    }

    private bool CanStartAutoSwitch() {
        return !isTransforming && !IsFrozen() && !IsTransitioningBetweenLevels() && PlayerManager.obj.CanAutoSwitch();
    }

    private void TryAutoSwitchToEli() {
        //Blob has no force push, so only auto switch when Eli is in human form
        if(!CanStartAutoSwitch() || PlayerManager.obj.IsEliInBlobForm() || !PlayerPowersManager.obj.EliCanForcePush)
            return;

        _sharedPlayerAudio.PlayShapeshift();
        SwitchToEliInstantly();
        PlayerPush.obj.StartChargeFromSwitch();
    }

    private void TryAutoSwitchToBlob() {
        if(!CanStartAutoSwitch() || !PlayerPowersManager.obj.EliCanTurnFromHumanToBlob)
            return;

        _sharedPlayerAudio.PlayShapeshift();
        StartTransformToBlob(true);
    }

    private IEnumerator SwitchTo(bool isEliInBlobForm) {
        //Before disabling all controls we need to make sure that any ongoing pull will not be cancelled
        if(IsPulling) {
            ShadowTwinPull.obj.HoldPull = true;
        }
        //Disable all controls
        PlayerSwitcher.obj.DisableAll();
        GameObject soul = Instantiate(_soulVfx, transform.position, transform.rotation);
        PrisonerSoul prisonerSoul = soul.GetComponent<PrisonerSoul>();
        if(isEliInBlobForm) {
            prisonerSoul.Target = _playerBlob.transform.position;
        } else {
            prisonerSoul.Target = _playerTwin.transform.position;
        }
        while (!prisonerSoul.IsTargetReached) {
            yield return null;
        }
        if(isEliInBlobForm) {
            PlayerBlob.obj.FlashOnce();
            PlayerSwitcher.obj.SwitchToBlob();
        } else {
            Player.obj.FlashOnce();
            PlayerSwitcher.obj.SwitchToEli();
        }
        Destroy(soul);
        yield return null;
    }

    [SerializeField] private float _mergeSplitHoldDuration = 0.5f;
    private bool _mergeSplitHeld = false;
    private float _mergeSplitHoldTimer = 0f;
    private EventInstance _mergeSplitSfxInstance;

    public void OnMergeSplit(InputAction.CallbackContext context)
    {
        if(PlayerManager.obj.IsCoopActive) {
            return;
        }
        if(!PlayerPowersManager.obj.CanSeparate) {
            return;
        }
        if (context.started)
        {
            //Check if twin is close enough to merge
            if(PlayerManager.obj.IsSeparated && !CloseEnoughToMerge(PlayerManager.obj.IsEliInBlobForm())) {
                HandleSwitchCharacter();
                return;
            }
            _mergeSplitHeld = true;
            _mergeSplitHoldTimer = 0f;
            _sharedPlayerAudio.PlayMergeSplit(ref _mergeSplitSfxInstance);
            ShadowTwinPlayer.obj.StartChargeFlash();
        }
        else if (context.canceled)
        {
            _mergeSplitHeld = false;
            _mergeSplitHoldTimer = 0f;

            //Only abort flash and sfx if eli is active. If not, the split happened and we want to finish the vfx and sfx
            if(PlayerSwitcher.obj.IsDeeActive()) {
                if(AudioUtils.IsPlaying(_mergeSplitSfxInstance)) {
                    AudioUtils.SafeStop(ref _mergeSplitSfxInstance);
                }
                ShadowTwinPlayer.obj.AbortFlash();
            }
        }
    }

    private bool CloseEnoughToMerge(bool isEliInBlobForm) {
        if(isEliInBlobForm) {
            return isGrounded && _playerBlob.GetComponent<PlayerBlobMovement>().isGrounded && Vector3.Distance(_playerBlob.transform.position, transform.position) <= 2f;
        } else {
            return isGrounded && _playerTwin.GetComponent<PlayerMovement>().isGrounded && Vector3.Distance(_playerTwin.transform.position, transform.position) <= 1.5f;
        }
    }

    private void PerformMergeSplit()
    {
        if(PlayerPowersManager.obj.CanSeparate) {
            if(PlayerManager.obj.IsSeparated) {
                StartCoroutine(MergeVfx(PlayerManager.obj.IsEliInBlobForm()));
            } else {
                bool isEliInBlobForm = PlayerManager.obj.IsEliInBlobForm();
                Vector3 splitTarget;
                if(isEliInBlobForm) {
                    if(IsFacingLeft()) {
                        splitTarget = transform.position + new Vector3(-1, -0.5f, 0);
                    } else {
                        splitTarget = transform.position + new Vector3(1, -0.5f, 0);
                    }
                } else {
                    if(IsFacingLeft()) {
                        splitTarget = transform.position + new Vector3(-1, 0, 0);
                    } else {
                        splitTarget = transform.position + new Vector3(1, 0, 0);
                    }
                }
                StartCoroutine(SplitVfx(splitTarget, PlayerManager.obj.IsEliInBlobForm()));
            }
        }
    }

    private IEnumerator MergeVfx(bool isEliInBlobForm) {
        GameObject soul;
        if(isEliInBlobForm) {
            _playerBlob.SetActive(false);
            soul = Instantiate(_soulVfx, _playerBlob.transform.position, _playerBlob.transform.rotation);
        } else {
            _playerTwin.SetActive(false);
            soul = Instantiate(_soulVfx, _playerTwin.transform.position, _playerTwin.transform.rotation);
        }
        
        PrisonerSoul prisonerSoul = soul.GetComponent<PrisonerSoul>();
        prisonerSoul.Target = transform.position;
        while (!prisonerSoul.IsTargetReached) {
            yield return null;
        }
        PlayerManager.obj.IsSeparated = false;
        Destroy(soul);
        yield return null;
    }

    private IEnumerator SplitVfx(Vector3 target, bool isEliInBlobForm) {
        GameObject soul = Instantiate(_soulVfx, transform.position, transform.rotation);
        PrisonerSoul prisonerSoul = soul.GetComponent<PrisonerSoul>();
        prisonerSoul.Target = target;
        while (!prisonerSoul.IsTargetReached) {
            yield return null;
        }
        if(isEliInBlobForm)
            SplitToBlob(target);
        else    
            SplitToTwin(target);
        Destroy(soul);
        yield return null;
    }

    //Captures the state to carry over to the new character when switching. Must be called before this character is disabled
    public PlayerManager.SwitchState GetSwitchState() {
        PlayerManager.SwitchState state = new PlayerManager.SwitchState {
            velocity = _frameVelocity,
            isGrounded = isGrounded,
            isOnMoveable = isOnMoveable,
            moveableRigidbody = moveableRigidbody,
            jumpHeld = _jumpHeldInput,
            endedJumpEarly = _endedJumpEarly,
            movementInput = _movementInput
        };
        PlayerManager.CaptureAnimatorState(_animator, ref state);
        return state;
    }

    //Applies the state from the previous character when switching. Velocity is clamped to regular movement limits,
    //so special movement (dash, shadow jump, wall jump, propel etc) isn't carried over
    public void ApplySwitchState(PlayerManager.SwitchState state) {
        float velocityX = Mathf.Clamp(state.velocity.x, -_stats.MaxSpeed, _stats.MaxSpeed);
        if(state.isGrounded) {
            SetStartingOnGround();
            isGrounded = true;
            isOnMoveable = state.isOnMoveable;
            moveableRigidbody = state.moveableRigidbody;
            _frameVelocity = new Vector2(velocityX, 0);
        } else {
            isGrounded = false;
            startingOnGround = false;
            _frameVelocity = new Vector2(velocityX, Mathf.Clamp(state.velocity.y, -_stats.MaxFallSpeed, _stats.JumpPower));
        }
        _jumpHeldInput = state.jumpHeld;
        _endedJumpEarly = state.endedJumpEarly;
        _pollTransferredJumpHeld = state.jumpHeld;
        if(ShadowTwinPlayer.obj.rigidBody.bodyType != RigidbodyType2D.Static) {
            ShadowTwinPlayer.obj.rigidBody.velocity = _frameVelocity;
        }
        //Carry over the movement input and push the animator parameters right away. The animator resets when the GameObject is
        //reactivated, and the new PlayerInput only reports the held direction on the next input update, so the first frame would otherwise show idle
        _movementInput = state.movementInput;
        UpdateAnimator();
        //Continue the previous character's run/jump/fall animation at the same point instead of starting from idle
        PlayerManager.RestoreAnimatorState(_animator, state);
    }

    public void ToTwin() {
        CameraManager.SwitchFollowTarget(transform, _playerTwin.transform);

        PlayerManager.SwitchState switchState = GetSwitchState();
        ShadowTwinPlayer.obj.rigidBody.velocity = new Vector2(0, 0);
        _frameVelocity = new Vector2(0, 0);
        gameObject.SetActive(false);
        _playerTwin.transform.position = transform.position;
        _playerTwin.GetComponent<PlayerMovement>().spriteRenderer.flipX = IsFacingLeft();
        _playerTwin.GetComponent<PlayerMovement>().CancelJumping();
        _playerTwin.SetActive(true);
        PlayerSwitcher.obj.SwitchToEli();
        _playerTwin.GetComponent<PlayerMovement>().ApplySwitchState(switchState);
        if(IsFrozen()) {
            _playerTwin.GetComponent<PlayerMovement>().Freeze();
        } else {
            _playerTwin.GetComponent<PlayerMovement>().UnFreeze();
        }
        PlayerPush.obj.EnableCharge();
        PlayerManager.obj.RegisterTwinSwitch();
        isTransforming = false;
    }

    public void SplitToTwin(Vector3 splitTarget) {
        CameraManager.SwitchFollowTarget(transform, _playerTwin.transform);

        ShadowTwinPlayer.obj.rigidBody.velocity = new Vector2(0, 0);
        _frameVelocity = new Vector2(0, 0);
        
        _playerTwin.transform.position = splitTarget;
        _playerTwin.GetComponent<PlayerMovement>().spriteRenderer.flipX = IsFacingLeft();
        if(isGrounded) {
            _playerTwin.GetComponent<PlayerMovement>().SetStartingOnGround();
            _playerTwin.GetComponent<PlayerMovement>().isGrounded = true;
        } else {
            _playerTwin.GetComponent<PlayerMovement>().isGrounded = false;
        }
        _playerTwin.SetActive(true);

        //Need to reset animator. For some reason it starts playing jump animation
        Player.obj.ResetAnimator();

        PlayerSwitcher.obj.SwitchToEli();
        
        PlayerPush.obj.EnableCharge();

        PlayerManager.obj.IsSeparated = true;
    }

    public void ToBlob() {
        CameraManager.SwitchFollowTarget(transform, _playerBlob.transform);

        PlayerManager.SwitchState switchState = GetSwitchState();
        ShadowTwinPlayer.obj.rigidBody.velocity = new Vector2(0, 0);
        _frameVelocity = new Vector2(0, 0);
        gameObject.SetActive(false);
        _playerBlob.transform.position = transform.position - new Vector3(0, 0.5f, 0);
        _playerBlob.GetComponent<PlayerBlobMovement>().spriteRenderer.flipX = IsFacingLeft();
        _playerBlob.SetActive(true);
        //Pressing down makes Dee's own blob (turns back into Dee). Switching to Eli while Eli is in blob form keeps it Eli's blob
        if(_isTransformingIntoOwnBlob) {
            PlayerManager.obj.RegisterDeeTurnedIntoBlob();
        } else {
            PlayerManager.obj.RegisterEliTurnedIntoBlob();
        }
        _isTransformingIntoOwnBlob = false;
        PlayerSwitcher.obj.SwitchToBlob();
        _playerBlob.GetComponent<PlayerBlobMovement>().ApplySwitchState(switchState);
        if(IsFrozen()) {
            _playerBlob.GetComponent<PlayerBlobMovement>().Freeze();
        } else {
            _playerBlob.GetComponent<PlayerBlobMovement>().UnFreeze();
        }
        PlayerManager.obj.RegisterTwinSwitch();
        isTransforming = false;
    }

    public void SplitToBlob(Vector3 splitTarget) {
        CameraManager.SwitchFollowTarget(transform, _playerBlob.transform);

        ShadowTwinPlayer.obj.rigidBody.velocity = new Vector2(0, 0);
        _frameVelocity = new Vector2(0, 0);

        _playerBlob.transform.position = splitTarget;

        _playerBlob.GetComponent<PlayerBlobMovement>().spriteRenderer.flipX = IsFacingLeft();
        if(isGrounded) {
            _playerBlob.GetComponent<PlayerBlobMovement>().SetStartingOnGround();
            _playerBlob.GetComponent<PlayerBlobMovement>().isGrounded = true;
        } else {
            _playerBlob.GetComponent<PlayerBlobMovement>().isGrounded = false;
        }
        _playerBlob.SetActive(true);
        PlayerSwitcher.obj.SwitchToBlob();

        PlayerManager.obj.IsSeparated = true;
    }

    public void CancelJumping() {
        _jumpToConsume = false;
    }

    public void ClearLatchedJumpInput() {
        _latchedJumpToConsume = false;
    }

    private IEnumerator JumpSqueeze(float xSqueeze, float ySqueeze, float seconds)
    {
        Vector3 originalSize = Vector3.one;
        Vector3 newSize = new Vector3(xSqueeze, ySqueeze, originalSize.z);
        float time = 0f;
        while (time <= 1.0)
        {
            time += Time.deltaTime / seconds;
            anchor.transform.localScale = Vector3.Lerp(originalSize, newSize, time);
            yield return null;
        }
        time = 0f;
        while(time <= 1.0)
        {
            time += Time.deltaTime / seconds;
            anchor.transform.localScale = Vector3.Lerp(newSize, originalSize, time);
            yield return null;
        }
    }

    #region Collisions

    private float _frameLeftGrounded = float.MinValue;
    public bool isGrounded;
    public bool startingOnGround = true;

    // Helper method to get effective grounded state considering shadow lash
    private bool IsEffectivelyGrounded()
    {
        // During shadow lash, always treat player as airborne even if physically grounded
        if (ShadowTwinLash.obj != null && ShadowTwinLash.obj.ShouldTreatPlayerAsAirborne())
        {
            return false;
        }
        return isGrounded;
    }
    private float _landedSqueezeX = 1.25f;
    private float _landedSqueezeY = 0.65f;
    private float _landedSqueezeTime = 0.08f;
    private bool _landed = false;
    [SerializeField] private LayerMask _groundLayerMasks;
    private LayerMask _moveableLayerMasks;
    private LayerMask _ceilingLayerMasks;
    private bool _roundedCeilingCornerThisFrame = false;

    private bool _startingOnGroundFalseCoroutineStarted;
    private IEnumerator SetStartingOnGroundToFalse() {
        yield return new WaitForSeconds(0.1f);
        startingOnGround = false;
    }

    public void SetStartingOnGround() {
        if(ShadowTwinPlayer.obj.rigidBody.bodyType != RigidbodyType2D.Static) {
            ShadowTwinPlayer.obj.rigidBody.velocity = Vector2.zero;
        }
        startingOnGround = true;
        _startingOnGroundFalseCoroutineStarted = false;
    }

    private bool _isSpawning = false;
    public void SetIsSpawning(float duration) {
        _isSpawning = true;
        StartCoroutine(ClearIsSpawningAfterDelay(duration));
    }

    private IEnumerator ClearIsSpawningAfterDelay(float duration) {
        yield return new WaitForSeconds(duration);
        _isSpawning = false;
    }

    public void DisableCollider() {
        _collider.enabled = false;
    }

    public void EnableCollider() {
        _collider.enabled = true;
    }

    private void CheckCollisions()
    {
        Physics2D.queriesStartInColliders = false;
        GroundCollider = null;

        if(!_isLatchPulling && !_isLatchedToSurface && !ShadowTwinLash.obj.ShouldTreatPlayerAsAirborne()) {
            RaycastHit2D groundRaycastResult = Physics2D.BoxCast(_collider.bounds.center, _collider.size, 0, Vector2.down, _stats.GrounderDistance, _groundLayerMasks);
            bool groundHit = groundRaycastResult.collider != null;
            GroundCollider = groundRaycastResult.collider;

            if(groundHit) {
                surface = SurfaceTypeManager.GetSurfaceType(groundRaycastResult.collider.gameObject.tag);
                if(!isOnMoveable) {
                    Moveable moveable = groundRaycastResult.collider.GetComponent<Moveable>();
                    if(moveable != null) {
                        isOnMoveable = true;
                        moveableRigidbody = moveable.GetRigidbody();
                    }
                }
            }
            
            //Corner case when spawning
            if(startingOnGround) {
                groundHit = true;
                if(!_startingOnGroundFalseCoroutineStarted) {
                    _startingOnGroundFalseCoroutineStarted = true;
                    StartCoroutine(SetStartingOnGroundToFalse());
                }
            }

            if(!isGrounded) {
                bool ceilingHit = Physics2D.BoxCast(_collider.bounds.center, _collider.size, 0, Vector2.up, _stats.RoofDistance, _ceilingLayerMasks);
                // Hit a Ceiling - only handle if moving upward
                if (ceilingHit && !groundHit && _frameVelocity.y > 0)
                {
                    HandleCeilingCollisions();
                }
                // The object Dee is shadow gripping acts like a ceiling, so jumping into it bumps her head
                else if (!groundHit && _frameVelocity.y > 0 && IsHeldObjectAbove())
                {
                    _frameVelocity.y *= _stats.CeilingBounceBackSpeed;
                }
            }

            // Landed on the Ground
            if (!isGrounded && groundHit && ShadowTwinPlayer.obj.rigidBody.velocity.y <= 0.05f)
            {
                isGrounded = true;
                _coyoteUsable = true;
                _endedJumpEarly = false;
                _latchedJumpToConsume = false;
                _wallJumpSlackUsable = false; // Reset wall jump slack when landing
                if (!_isSpawning) {
                    _landed = true;
                }
                isFalling = false;
                _isPropellingThroughPlatform = false;
                if (_isHorizontalPropelling)
                {
                    _isHorizontalPropelling = false;
                    _horizontalPropelDirectionLockTimer = 0f;
                    UnlockFlip(); // Unlock flip when landing ends horizontal propelling
                }
                _propelTimer = 0f;
                ShadowTwinPlayer.obj.ResetGravity();

                //To avoid "double grounded". Sometimes when player barely reaches up on edge it gets grounded, but still has upwards velocity, and lands again.
                _frameVelocity.y = 0; 
            } else if(moveableRigidbody != null && !isGrounded && groundHit && ShadowTwinPlayer.obj.rigidBody.velocity.y > 0.05f) {
                //This case might happen if the player is jumping and moving upwards while landing on something that is moving up, like
                //a floating platform that has been pulled
                isGrounded = true;
                _coyoteUsable = true;
                _endedJumpEarly = false;
                _wallJumpSlackUsable = false; // Reset wall jump slack when landing
                if (!_isSpawning) {
                    _landed = true;
                }
                isFalling = false;
            }
            // Left the Ground
            else if (isGrounded && !groundHit)
            {
                isGrounded = false;
                isOnMoveable = false;
                moveableRigidbody = null;
                _frameLeftGrounded = _time;
            }
        }

        HandleMicroLedges();

        Physics2D.queriesStartInColliders = _cachedQueryStartInColliders;
    }

    public float stepHeight = 0.04f;
    public float stepSmooth = 0.04f;
    public float feetCastOffset = 0; //Sometimes player collider hovers slightly above ground. If casting from feet we need to do it lower down than expected
    public float microLedgeForwardCastDistance = 0.1f;
    private void HandleMicroLedges() {
        if(!isGrounded && !_isLatchPulling) return;
        
        if(!_isLatchPulling) {
            if(_movementInput.x > 0) {
                bool wallHit = Physics2D.Raycast(_collider.bounds.center + new Vector3(_collider.size.x / 2, -_collider.size.y / 2 - feetCastOffset), Vector2.right, microLedgeForwardCastDistance, _groundLayerMasks);
                if(wallHit) {
                    bool stepHeightWallHit = Physics2D.Raycast(_collider.bounds.center + new Vector3(_collider.size.x / 2, -_collider.size.y / 2 + stepHeight), Vector2.right, microLedgeForwardCastDistance, _groundLayerMasks);
                    if(!stepHeightWallHit) {
                        ShadowTwinPlayer.obj.rigidBody.position += Vector2.up * stepSmooth;
                    }
                }
            } else if(_movementInput.x < 0) {
                bool wallHit = Physics2D.Raycast(_collider.bounds.center + new Vector3(-_collider.size.x / 2, -_collider.size.y / 2 - feetCastOffset), Vector2.left, microLedgeForwardCastDistance, _groundLayerMasks);
                if(wallHit) {
                    bool stepHeightWallHit = Physics2D.Raycast(_collider.bounds.center + new Vector3(-_collider.size.x / 2, -_collider.size.y / 2 + stepHeight), Vector2.left, microLedgeForwardCastDistance, _groundLayerMasks);
                    if(!stepHeightWallHit) {
                        ShadowTwinPlayer.obj.rigidBody.position += Vector2.up * stepSmooth;
                    }
                }
            }
        } else {
            //Might not be any movement input so have to check the player facing direction
            if(!IsFacingLeft()) {
                bool wallHit = Physics2D.Raycast(_collider.bounds.center + new Vector3(_collider.size.x / 2, -_collider.size.y / 2 - feetCastOffset), Vector2.right, microLedgeForwardCastDistance, _groundLayerMasks);
                if(wallHit) {
                    bool stepHeightWallHit = Physics2D.Raycast(_collider.bounds.center + new Vector3(_collider.size.x / 2, -_collider.size.y / 2 + stepHeight), Vector2.right, microLedgeForwardCastDistance, _groundLayerMasks);
                    if(!stepHeightWallHit) {
                        ShadowTwinPlayer.obj.rigidBody.position += Vector2.up * stepSmooth;
                    }
                }
            } else {
                bool wallHit = Physics2D.Raycast(_collider.bounds.center + new Vector3(-_collider.size.x / 2, -_collider.size.y / 2 - feetCastOffset), Vector2.left, microLedgeForwardCastDistance, _groundLayerMasks);
                if(wallHit) {
                    bool stepHeightWallHit = Physics2D.Raycast(_collider.bounds.center + new Vector3(-_collider.size.x / 2, -_collider.size.y / 2 + stepHeight), Vector2.left, microLedgeForwardCastDistance, _groundLayerMasks);
                    if(!stepHeightWallHit) {
                        ShadowTwinPlayer.obj.rigidBody.position += Vector2.up * stepSmooth;
                    }
                }
            }
        }
    }

    private readonly List<RaycastHit2D> _heldObjectCastHits = new List<RaycastHit2D>();

    /// <summary>True if the object Dee is shadow gripping is right above her head, within roof distance.</summary>
    private bool IsHeldObjectAbove() {
        Collider2D heldCollider = ShadowTwinPull.obj != null ? ShadowTwinPull.obj.HeldCollider : null;
        if (heldCollider == null)
            return false;

        ContactFilter2D heldObjectFilter = new ContactFilter2D { useTriggers = false };
        heldObjectFilter.SetLayerMask(1 << heldCollider.gameObject.layer);
        int hitCount = _collider.Cast(Vector2.up, heldObjectFilter, _heldObjectCastHits, _stats.RoofDistance);
        for (int i = 0; i < hitCount; i++) {
            if (_heldObjectCastHits[i].collider == heldCollider)
                return true;
        }
        return false;
    }

    private void HandleCeilingCollisions() {
        //Check for ceiling hits from top right and left corner of collider
        Bounds playerBounds = _collider.bounds;
        Vector2 topRight = new Vector2(playerBounds.max.x, playerBounds.max.y);
        Vector2 topLeft = new Vector2(playerBounds.min.x, playerBounds.max.y);
        
        bool ceilingHitRight = Physics2D.Raycast(topRight, Vector2.up, _stats.RoofDistance, _ceilingLayerMasks);
        bool ceilingHitLeft = Physics2D.Raycast(topLeft, Vector2.up, _stats.RoofDistance, _ceilingLayerMasks);

        // Debug visualization
        // Debug.DrawRay(topRight, Vector2.up * _stats.RoofDistance, Color.red, 2f);
        // Debug.DrawRay(topLeft, Vector2.up * _stats.RoofDistance, Color.red, 2f);

        // Check if player has minimal horizontal velocity (jumping straight up)
        bool hasMinimalHorizontalVelocity = Mathf.Abs(_frameVelocity.x) < 0.1f;

        if(ceilingHitRight && ceilingHitLeft) {
            _frameVelocity.y *= _stats.CeilingBounceBackSpeed;
        } else if(ceilingHitRight) {
            // Only apply corner nudge logic if player is moving vertically without horizontal velocity
            if(hasMinimalHorizontalVelocity) {
                bool isAirToTheLeft = !Physics2D.Raycast(topRight - new Vector2(0.25f, 0), Vector2.up, _stats.RoofDistance, _ceilingLayerMasks);
                if(isAirToTheLeft) {
                    transform.position = new Vector2(transform.position.x - 0.125f, transform.position.y);
                    _roundedCeilingCornerThisFrame = true;
                } else {
                    _frameVelocity.y *= _stats.CeilingBounceBackSpeed;
                }
            } else {
                _frameVelocity.y *= _stats.CeilingBounceBackSpeed;
            }
        } else if(ceilingHitLeft) {
            // Only apply corner nudge logic if player is moving vertically without horizontal velocity
            if(hasMinimalHorizontalVelocity) {
                bool isAirToTheRight = !Physics2D.Raycast(topLeft + new Vector2(0.25f, 0), Vector2.up, _stats.RoofDistance, _ceilingLayerMasks);
                if(isAirToTheRight) {
                    transform.position = new Vector2(transform.position.x + 0.125f, transform.position.y);
                    _roundedCeilingCornerThisFrame = true;
                } else {
                    _frameVelocity.y *= _stats.CeilingBounceBackSpeed;
                }
            } else {
                _frameVelocity.y *= _stats.CeilingBounceBackSpeed;
            }
        }
    }

    #endregion

    #region Jumping
    private bool _jumpToConsume;
    private bool _pollTransferredJumpHeld = false; //Jump held carried over from a character switch. Polled until released, since no canceled event fires for it
    private float _timeJumpWasPressed = -100;  //To avoid having buffered jump from the start
    private bool _endedJumpEarly;
    private bool _coyoteUsable;
    private bool _latchedJumpToConsume = false;
    private bool _previousJumpHeld = false;

    private bool CanUseJump => (IsEffectivelyGrounded() || CanUseCoyote) && _jumpToConsume;
    private bool HasBufferedJump => _time < _timeJumpWasPressed + _stats.JumpBuffer;
    private bool CanUseCoyote => _coyoteUsable && !IsEffectivelyGrounded() && _time < _frameLeftGrounded + _stats.CoyoteTime;
    private bool CanUseWallJumpSlack => _wallJumpSlackUsable && !_isLatchedToSurface && _time < _frameLeftWallLatch + _wallJumpSlackTime;

    private void HandleJump()
    {
        if (!_endedJumpEarly && !IsEffectivelyGrounded() && !_jumpHeldInput && ShadowTwinPlayer.obj.rigidBody.velocity.y > 0) _endedJumpEarly = true;

        if (_isLatchedToSurface && _latchedJumpToConsume)
        {
            HandleLatchJump();
            return;
        }
        
        // Check for wall jump slack - allow wall jump even after releasing lash button
        if (!_isLatchedToSurface && _latchedJumpToConsume && CanUseWallJumpSlack)
        {
            HandleLatchJump();
            return;
        }

        if (!_jumpToConsume && !HasBufferedJump) return;

        if(HasBufferedJump && IsEffectivelyGrounded() && !_jumpToConsume) {
            ExecuteRegularJump();
            return;
        }

        if (CanUseJump) ExecuteRegularJump();
    }

    private float _jumpSqueezeX = 0.8f;
    private float _jumpSqueezeY = 1.2f;
    private float _jumpSqueezeTime = 0.12f;

    private void ExecuteRegularJump()
    {
        // Dee keeps her shadow grip while jumping
        ExecuteJump(_stats.JumpPower);
        
        // Activate jump kick start
        // if(!IsPulling && Mathf.Abs(_frameVelocity.x) >= _stats.MaxSpeed) {
        //     _isJumpKickActive = true;
        //     _jumpKickTimer = _jumpKickDuration;
        //     _jumpKickDirection = isFacingLeft() ? -1f : 1f;
        // }

        if(_isDashing) {
            //Reset the high speed of the dash
            if(_frameVelocity.x > _stats.MaxSpeed) {
                _frameVelocity.x = _stats.MaxSpeed;  
            } else if(_frameVelocity.x < -_stats.MaxSpeed) {
                _frameVelocity.x = -_stats.MaxSpeed;
            }
            _isDashing = false;
        }
        
        DustParticleMgr.obj.CreateDust(PlayerManager.PlayerType.SHADOW_TWIN);

        _sharedPlayerAudio.PlayJump();

        StartCoroutine(JumpSqueeze(_jumpSqueezeX, _jumpSqueezeY, _jumpSqueezeTime));
        _jumpToConsume = false;
    }

    public void JumpSqueeze() {
        StartCoroutine(JumpSqueeze(_jumpSqueezeX, _jumpSqueezeY, _jumpSqueezeTime));
    }
    private void ExecuteJump(float jumpPower)
    {
        isOnMoveable = false;
        _endedJumpEarly = false;
        _timeJumpWasPressed = 0;
        _coyoteUsable = false;
        _frameVelocity.y = jumpPower;
    }

    private bool _justBounced = false;
    public void ApplyBounce(float bouncePower)
    {
        isOnMoveable = false;
        _endedJumpEarly = false;
        _timeJumpWasPressed = 0;
        _coyoteUsable = false;
        _frameVelocity.y = _stats.JumpPower * bouncePower;
        _justBounced = true;
        isGrounded = false;
        _animator.Play("main_character_with_cape_jump", 0, 0);
    }

    #endregion

    #region Horizontal

    [Header("Surface Latch Configuration")]
    [SerializeField] private float _latchBoxCastDistanceHorizontal = 20f;
    [SerializeField] private float _latchBoxCastDistanceVertical = 20f;
    [SerializeField] private float _latchSpeed = 30f;
    [SerializeField] private LayerMask _latchLayerMask;

    private bool _isLatchedToSurface;
    private Vector2 _latchPosition;
    private Vector2 _latchDirection;
    private bool _latchReachedThisPull;
    private LatchSurfaceType _latchSurfaceType;
    private Collider2D _latchTargetCollider;

    public enum LatchSurfaceType
    {
        None,
        Ground,
        Wall,
        Ceiling
    }

    public void UpdateAnimatorIsLatchPulling(bool value) {
        if (!_animator.isActiveAndEnabled) return;
        _animator.SetBool("isLatchPulling", value);
    }

    public void UpdateAnimatorIsPulling(bool value) {
        _animator.SetBool("isPulling", value);
    }

    #region Surface Latch

    public bool IsLatchedToSurface()
    {
        return _isLatchedToSurface;
    }

    public bool IsLatchedToWall() {
        return _isLatchedToSurface && Mathf.Abs(_latchDirection.x) > 0;
    }

    public bool IsWallJumping()
    {
        return _isWallJumping;
    }

    public float GetWallJumpDirection()
    {
        return _wallJumpDirection;
    }

    public bool IsHorizontalPropelling()
    {
        return _isHorizontalPropelling;
    }

    public LatchSurfaceType GetLatchSurfaceType()
    {
        return _latchSurfaceType;
    }

    public bool TryLatchToSurface(Vector2 direction)
    {
        if (_isLatchedToSurface || direction == Vector2.zero)
            return false;

        Vector2 origin = (Vector2)transform.position;

        bool isHorizontalLash = Mathf.Abs(direction.x) > 0;
        
        // Use different cast distances for horizontal vs vertical lashing
        float castDistance = isHorizontalLash ? _latchBoxCastDistanceHorizontal : _latchBoxCastDistanceVertical;
        
        // Adjust box size based on lash direction
        // For horizontal lashes, use a thin vertical box (2 pixels = 0.25 units)
        // For vertical lashes, use the full collider size (6 pixels)
        Vector2 boxSize;
        if (isHorizontalLash)
        {
            // Horizontal lash - thin vertical box
            boxSize = new Vector2(_collider.bounds.size.x, 0.25f);
            
            // For horizontal casts, adjust origin to be at the 5th pixel from the top of the collider
            // Collider height is 14 pixels, so 5 pixels from top = 9 pixels from center (14/2 - 5 = 2)
            // 2 pixels = 0.25 units, so offset is 2 * 0.125 = 0.25 units upward
            origin.y += 0.25f;
        }
        else
        {
            // Vertical lash - full collider size
            boxSize = new Vector2(_collider.bounds.size.x, _collider.bounds.size.y);
        }
        
        RaycastHit2D hit = Physics2D.BoxCast(origin, boxSize, 0f, direction, castDistance, _latchLayerMask);
        
        if (hit.collider != null)
        {
            if (!IsPointWithinCurrentRoom(hit.point))
            {
                return false;
            }
            
            ShadowLashBeamManager.obj.TriggerHitSurfaceAnimation();

            // Check if hit is in the Hazard layers - if so, return false without latching
            if (hit.collider.gameObject.layer == LayerMask.NameToLayer("HazardCollider") || 
                hit.collider.gameObject.layer == LayerMask.NameToLayer("HazardTrigger"))
            {
                return false;
            }
            
            Vector2 playerPos = (Vector2)transform.position;
            
            // Check if lashing upward to an upwards propelling platform ceiling
            bool isUpwardsPropellingPlatform = hit.collider.gameObject.layer == LayerMask.NameToLayer("Propeller") 
                                      && hit.collider.CompareTag("UpwardsPropeller");
            LatchSurfaceType surfaceType = DetermineLatchSurfaceType(direction, hit.normal);
            if(isUpwardsPropellingPlatform && surfaceType != LatchSurfaceType.Ceiling) {
                return false;
            }

            
            // Set flag if this is an upwards propelling platform ceiling we're lashing to
            _isLatchingToUpwardsPropellingPlatform = isUpwardsPropellingPlatform && surfaceType == LatchSurfaceType.Ceiling && direction.y > 0;
            
            // Store reference to the propelling platform if we're lashing to it
            if (_isLatchingToUpwardsPropellingPlatform)
            {
                _targetUpwardsPropellingPlatform = hit.collider.GetComponentInParent<PropellingPlatform>();
            }
            else
            {
                _targetUpwardsPropellingPlatform = null;

                bool isHorizontalPropellingPlatform = hit.collider.gameObject.layer == LayerMask.NameToLayer("Propeller") 
                                      && hit.collider.CompareTag("HorizontalPropeller");
                if(isHorizontalPropellingPlatform && surfaceType != LatchSurfaceType.Wall)
                    return false;
                    
                _isLatchingToHorizontalPropellingPlatform = isHorizontalPropellingPlatform && surfaceType == LatchSurfaceType.Wall && isHorizontalLash;

                if(_isLatchingToHorizontalPropellingPlatform) {
                    _targetHorizontalPropellingPlatform = hit.collider.GetComponentInParent<PropellingPlatform>();
                    
                    // Check if the platform direction matches the player's propel direction
                    if (_targetHorizontalPropellingPlatform != null)
                    {
                        PropellingPlatform.PlatformDirection platformDir = _targetHorizontalPropellingPlatform.GetDirection();
                        
                        // Determine player's propel direction from the lash direction
                        bool playerPropellingRight = direction.x > 0;
                        bool playerPropellingLeft = direction.x < 0;
                        
                        // Check if platform direction is opposite to player's propel direction
                        if ((platformDir == PropellingPlatform.PlatformDirection.Left && playerPropellingRight) ||
                            (platformDir == PropellingPlatform.PlatformDirection.Right && playerPropellingLeft))
                        {
                            // Platform is facing opposite direction - cannot latch
                            _targetHorizontalPropellingPlatform = null;
                            _isLatchingToHorizontalPropellingPlatform = false;
                            return false;
                        }
                    }
                } else {
                    _targetHorizontalPropellingPlatform = null;
                }
            }
            
            // Align latch position to move purely horizontally or vertically
            if (isHorizontalLash)
            {
                // Horizontal movement - keep player's Y position
                _latchPosition = new Vector2(hit.point.x, playerPos.y);
            }
            else
            {
                // Vertical movement - keep player's X position
                // For upward lashes (ceiling), adjust position so player's top is at the ceiling
                // For downward lashes (ground), keep player's center at hit point
                float yPosition = hit.point.y;
                if (direction.y > 0)
                {
                    // Lashing upward to ceiling - offset by half collider height so top touches ceiling
                    yPosition -= _collider.bounds.extents.y;
                }
                _latchPosition = new Vector2(playerPos.x, yPosition);
            }
            
            _latchDirection = direction;
            _latchSurfaceType = surfaceType;
            _latchTargetCollider = hit.collider;
            StartLatchPull();
            return true;
        }
        
        return false;
    }

    private LatchSurfaceType DetermineLatchSurfaceType(Vector2 direction, Vector2 surfaceNormal)
    {
        float angle = Vector2.Angle(Vector2.up, surfaceNormal);
        
        if (angle < 45f)
        {
            return LatchSurfaceType.Ground;
        }
        else if (angle > 135f)
        {
            return LatchSurfaceType.Ceiling;
        }
        else
        {
            return LatchSurfaceType.Wall;
        }
    }

    private void StartLatchPull()
    {
        // Change collider size during latch pull only if it's horizontal
        //Make it a little bit smaller than pixel perfect to avoid weird collision issues
        //where the collider should pass under a surface, but doesn't (due to Unity collider handling?)
        if (Mathf.Abs(_latchDirection.x) > 0)
        {
            _collider.offset = new Vector2(0, -0.06369781f);
            _collider.size = new Vector2(0.75f, 1.358261f);
        }
        
        _isLatchedToSurface = false;
        _latchReachedThisPull = false;
        _isLatchPulling = true;
        isOnMoveable = false;
        moveableRigidbody = null;
        ShadowTwinPlayer.obj.DisableGravity();
        _ghostTrail.ShowGhosts();
    }

    public void EndLatchPull(bool fadeOutBeam = false)
    {
        // Only stop the beam if we were actually pulling (not when called after no surface found)
        bool wasActuallyPulling = _isLatchPulling;
        
        // Track when we left a wall latch for wall jump slack
        if (_isLatchedToSurface && _latchSurfaceType == LatchSurfaceType.Wall)
        {
            _frameLeftWallLatch = _time;
            _lastWallLatchDirection = _latchDirection;
            _wallJumpSlackUsable = true;
        }
        
        _isLatchedToSurface = false;
        _latchPosition = Vector2.zero;
        _latchDirection = Vector2.zero;
        _latchSurfaceType = LatchSurfaceType.None;
        _latchTargetCollider = null;
        _latchReachedThisPull = false;
        _isLatchingToUpwardsPropellingPlatform = false;
        _targetUpwardsPropellingPlatform = null;
        _isLatchingToHorizontalPropellingPlatform = false;
        _targetHorizontalPropellingPlatform = null;
        _isLatchPulling = false;
        UpdateAnimatorIsLatchPulling(false);
        ShadowTwinPlayer.obj.ResetGravity();
        
        ShadowTwinLash.obj.SetIsShadowLashing(false);
        
        // Reset collider to default values
        _collider.offset = new Vector2(0, 0);
        _collider.size = new Vector2(0.75f, 1.75f);
        
        // Stop and destroy the beam only if we were actually pulling towards a surface
        if (wasActuallyPulling && ShadowLashBeamManager.obj != null)
        {
            if (fadeOutBeam)
            {
                ShadowLashBeamManager.obj.StopBeam();
            }
            else
            {
                ShadowLashBeamManager.obj.ForceStopBeam();
            }
        }
    }

    private void OnLatchReached()
    {
        CameraShakeManager.obj.ForcePushShake();
        _deeAudio.PlayAnchorReached();
        //ShockWaveManager.obj.CallShockWave(_latchPosition, 0.2f, 0.05f, 0.15f);
        _isLatchedToSurface = true;
        // Reset collider to default values
        _collider.offset = new Vector2(0, 0);
        _collider.size = new Vector2(0.75f, 1.75f);
        
        // Reset wall jump slack when latching to a new surface
        _wallJumpSlackUsable = false;
        
        // Unlock flip when latching to a surface (not propelling)
        UnlockFlip();
        
        // If latching to ceiling, check if we need to flip the player
        if (_latchSurfaceType == LatchSurfaceType.Ceiling)
        {
            // Use the latch position directly since collider bounds may not be updated yet
            // Collider is 6 pixels (0.75 units) wide
            // Check at 0.5 pixels from the appropriate edge based on facing direction
            // 0.5 pixels = 0.0625 units
            float raycastXOffset;
            float colliderHalfWidth = 0.75f / 2; // 0.375 units
            
            if (IsFacingLeft())
            {
                // Facing left, hand is at 1st pixel from right (pixel 5.5)
                // 0.5 pixels from right edge = -0.0625 from right edge
                raycastXOffset = colliderHalfWidth - 0.0625f;
            }
            else
            {
                // Facing right, hand is at 1st pixel from left (pixel 0.5)
                // 0.5 pixels from left edge = +0.0625 from left edge
                raycastXOffset = -colliderHalfWidth + 0.0625f;
            }
            
            // Raycast from the latch position (where player was just snapped to)
            Vector2 raycastOrigin = new Vector2(_latchPosition.x + raycastXOffset, _latchPosition.y + 0.875f);
            
            // Raycast upward a short distance to check if there's ceiling at the hand position
            RaycastHit2D hit = Physics2D.Raycast(
                raycastOrigin,
                Vector2.up,
                0.2f, // Short raycast distance to check just above the hand position
                _latchLayerMask
            );
            
            // If no hit at the hand position, flip the player
            if (hit.collider == null)
            {
                spriteRenderer.flipX = !spriteRenderer.flipX;
            }
        }
    }

    private void StartPropelThroughPlatform()
    {
        _isPropellingThroughPlatform = true;
        _propelTimer = _propelThroughPlatformDuration;
        // Note: _propelVelocity is set before calling this method
        ShadowTwinPlayer.obj.DisableGravity();
        ShadowTwinLash.obj.SetIsShadowLashing(false);
    }

    private void HandlePropelThroughPlatform()
    {
        _frameVelocity = _propelVelocity;
    }

    private void StartHorizontalPropelThroughPlatform()
    {
        _isHorizontalPropelling = true;
        
        // Determine propel direction from player's facing direction (set during lash)
        _horizontalPropelDirection = IsFacingLeft() ? -1f : 1f;
        
        // Set direction lock timer
        _horizontalPropelDirectionLockTimer = _horizontalPropelDirectionLockDuration;
        
        // Velocity is set from the lash velocity before calling this method
        // Ensure minimum velocity for horizontal propelling (use latch speed as minimum)
        float currentHorizontalSpeed = Mathf.Abs(_frameVelocity.x);
        if (currentHorizontalSpeed < _latchSpeed)
        {
            // Boost to latch speed to ensure good propelling feel even when very close to platform
            _frameVelocity.x = _horizontalPropelDirection * _latchSpeed;
        }
        
        ShadowTwinLash.obj.SetIsShadowLashing(false);
        // Reset collider to default values
        _collider.offset = new Vector2(0, 0);
        _collider.size = new Vector2(0.75f, 1.75f);
        
        // Disable gravity during horizontal propelling
        ShadowTwinPlayer.obj.DisableGravity();
    }

    private void HandleLatchPullVelocity()
    {
        // Check if the player's collider will hit something during the pull
        // This prevents the player from continuing to pull when their full 14px collider hits an obstacle
        // even though the thin BoxCast from the 6th pixel found a valid surface
        float distanceToTarget = Vector2.Distance(transform.position, _latchPosition);
        float checkDistance = 0.0625f;
        
        //Only check for obstacles if horizontal pull
        if(Mathf.Abs(_latchDirection.x) > 0) {
            RaycastHit2D obstacleHit = Physics2D.BoxCast(
                _collider.bounds.center, 
                _collider.bounds.size - new Vector3(0, 0.125f, 0),  //Small size reduction due to micro ledges like blocks
                0f, 
                _latchDirection, 
                checkDistance, 
                _latchLayerMask
            );
            
            // If we hit something that's not our target surface, handle the collision
            if (obstacleHit.collider != null && !obstacleHit.collider.isTrigger)
            {
                // Check if this is an obstacle (not the target surface)
                // Two cases:
                // 1. Different collider = definitely an obstacle
                // 2. Same collider = use distance check (for large surfaces like tilemaps)
                bool isObstacle = false;
                
                if (obstacleHit.collider != _latchTargetCollider)
                {
                    // Different collider - this is an obstacle
                    isObstacle = true;
                }
                else
                {
                    // Same collider - check distance to determine if we hit an obstacle part
                    // or if we're just approaching the target point
                    float hitDistance = Vector2.Distance(transform.position, obstacleHit.point);
                    if (hitDistance < distanceToTarget - 0.1f) // 0.1f tolerance for the target surface itself
                    {
                        isObstacle = true;
                    }
                }
                
                if (isObstacle)
                {
                    //Note: this scenario should only occur for horizontal shadow lashes

                    //Firstly, check upper and lower bounds of _collider
                    // Cast from the leading edge of the collider (in the direction of movement)
                    // Offset slightly inward to avoid starting inside the obstacle
                    float verticalOffset = 0.01f;
                    float horizontalOffset = 0.01f;
                    float leadingEdgeX = _collider.bounds.center.x + (_latchDirection.x > 0 ? (_collider.bounds.size.x / 2) - horizontalOffset : -(_collider.bounds.size.x / 2) + horizontalOffset);
                    
                    Vector2 upperOrigin = new Vector2(leadingEdgeX, _collider.bounds.center.y + (_collider.bounds.size.y / 2) - verticalOffset);
                    Vector2 lowerOrigin = new Vector2(leadingEdgeX, _collider.bounds.center.y - (_collider.bounds.size.y / 2) + verticalOffset);
                    RaycastHit2D upperHit = Physics2D.Raycast(upperOrigin, new Vector2(_latchDirection.x, 0), checkDistance, _latchLayerMask);
                    RaycastHit2D lowerHit = Physics2D.Raycast(lowerOrigin, new Vector2(_latchDirection.x, 0), checkDistance, _latchLayerMask);

                    //If both hits and they're hitting the same surface, latch here
                    //If they're hitting different surfaces (or different points far apart), it's a corner - try to push down
                    if(upperHit.collider != null && lowerHit.collider != null) {
                        // Check if both rays hit approximately the same point (same surface)
                        float hitPointDistance = Vector2.Distance(upperHit.point, lowerHit.point);
                        
                        // If the hit points are close together (within the collider height), it's the same surface
                        if (hitPointDistance < _collider.bounds.size.y * 0.5f) {
                            //Make sure to offset the latch point by half the _colliders size depending on direction
                            if(_latchDirection.x > 0) {
                                _latchPosition = new Vector2(transform.position.x + (_collider.bounds.size.x / 2) + 0.125f, transform.position.y);
                            } else {
                                _latchPosition = new Vector2(transform.position.x - (_collider.bounds.size.x / 2) - 0.125f, transform.position.y);
                            }
                            return;
                        }
                        // Otherwise, treat it as a corner case and fall through to the upperHit logic
                    }
                    
                    if(upperHit.collider != null) {

                        //Check if upper hit horizontal position is closer to the player than the lower hit. Then treat the obstacle as an upper corner
                        bool isUpperHitCloserToPlayer = Mathf.Abs(upperHit.point.x - transform.position.x) < Mathf.Abs(lowerHit.point.x - transform.position.x);
                        if(isUpperHitCloserToPlayer) {
                            //Treat as upper corner - fall through to upperHit logic
                            //Try to push the player down to clear the corner

                            // Raycast 2.5 pixels (0.3125 units) below the top of the collider
                            // Top of collider is at bounds.center.y + (bounds.size.y / 2)
                            // 2.5 pixels = 2.5 * 0.125 = 0.3125 units
                            float raycastYPosition = _collider.bounds.center.y + (_collider.bounds.size.y / 2) - 0.3125f;
                            Vector2 raycastOrigin = new Vector2(_collider.bounds.center.x, raycastYPosition);
                            
                            // Raycast in the direction of movement with a small distance
                            RaycastHit2D rayHit = Physics2D.Raycast(
                                raycastOrigin, 
                                new Vector2(_latchDirection.x, 0), 
                                checkDistance, 
                                _latchLayerMask
                            );
                            
                            // If nothing is hit, push the player down 2 pixels (0.25 units) and continue
                            if (rayHit.collider == null)
                            {
                                transform.position = new Vector2(transform.position.x, transform.position.y - 0.25f);
                                // Update the latch position to match the new vertical position
                                _latchPosition = new Vector2(_latchPosition.x, _latchPosition.y - 0.25f);
                                // Continue the latch pull movement
                                return;
                            }
                        }
                    } else if(lowerHit.collider != null) {

                        //First check if lower hit x position is close to latch point x
                        bool isLowerHitCloseEnoughToLatchPoint = Mathf.Abs(lowerHit.point.x - _latchPosition.x) < 0.01f;
                        
                        if(!isLowerHitCloseEnoughToLatchPoint) {
                            //Try to push the player up to clear the corner

                            // Raycast 2.5 pixels above the bottom of the collider
                            // Bottom of collider is at bounds.center.y - (bounds.size.y / 2)
                            // 2.5 pixels = 2.5 * 0.125 = 0.3125 units
                            float raycastYPosition = _collider.bounds.center.y - (_collider.bounds.size.y / 2) + 0.3125f;
                            Vector2 raycastOrigin = new Vector2(_collider.bounds.center.x, raycastYPosition);
                            
                            // Raycast in the direction of movement with a small distance
                            RaycastHit2D rayHit = Physics2D.Raycast(
                                raycastOrigin, 
                                new Vector2(_latchDirection.x, 0), 
                                checkDistance, 
                                _latchLayerMask
                            );
                            
                            // If nothing is hit, push the player up 2 pixels (0.25 units) and continue
                            if (rayHit.collider == null)
                            {
                                transform.position = new Vector2(transform.position.x, transform.position.y + 0.25f);
                                // Update the latch position to match the new vertical position
                                _latchPosition = new Vector2(_latchPosition.x, _latchPosition.y + 0.25f);
                                // Continue the latch pull movement
                                return;
                            } else {
                                UnlockFlip();
                                CameraShakeManager.obj.ForcePushShake();
                                //TODO impact SFX. Use temporary:
                                _deeAudio.PlayAnchorReached();
                                EndLatchPull(fadeOutBeam: true);
                                _frameVelocity.x *= 0.5f;
                                _frameVelocity.y *= 0;
                                return;
                            }
                        }
                    }
                }
            }
        }
        
        // Use distance check for all surfaces to make latching more robust
        // At high speeds, collision detection with tiny distances can miss the surface
        
        // Also check if we've overshot the target by checking if we're moving away from it
        Vector2 directionToTarget = (_latchPosition - (Vector2)transform.position).normalized;
        float dotProduct = Vector2.Dot(directionToTarget, _latchDirection);
        bool hasOvershot = dotProduct < 0.5f; // If direction to target is opposite to latch direction, we've overshot
        
        // For horizontal latch pulls, only check X distance (player may be pushed up/down during corner rounding)
        // For vertical latch pulls, use full 2D distance
        bool hasReachedSurface;
        if (Mathf.Abs(_latchDirection.x) > 0)
        {
            // Horizontal latch - only check X distance
            float horizontalDistance = Mathf.Abs(transform.position.x - _latchPosition.x);
            hasReachedSurface = horizontalDistance < 0.7f || hasOvershot;  //0.7=magic value that hinders the player from getting stuck on very small lower corners, like stacked blocks
        }
        else
        {
            // Vertical latch - use full 2D distance
            hasReachedSurface = distanceToTarget < 0.5f || hasOvershot;
        }

        if (hasReachedSurface)
        {
            if (!_latchReachedThisPull)
            {
                _latchReachedThisPull = true;
                
                // Snap player to the exact latch position for precision
                transform.position = _latchPosition;
                
                // Check if this is a floating platform - if so, start propelling instead of latching
                if (_isLatchingToUpwardsPropellingPlatform)
                {
                    _deeAudio.PlayShadowLashPropel();
                    _animator.SetTrigger("propelUpwards");
                    ShadowTwinPlayer.obj.ForcePushFlash();
                    // Set consistent propel velocity regardless of distance to platform
                    // This ensures the player always propels the same height
                    _propelVelocity = _frameVelocity;
                    _propelVelocity.y = _latchSpeed; // Always use latch speed for consistent propel height
                    
                    StartPropelThroughPlatform();
                    _targetUpwardsPropellingPlatform.TriggerVfx(_latchDirection);
                    // End the latch pull state
                    _latchPosition = Vector2.zero;
                    _latchDirection = Vector2.zero;
                    _latchReachedThisPull = false;
                    _isLatchPulling = false;
                    UpdateAnimatorIsLatchPulling(false);
                    _isLatchingToUpwardsPropellingPlatform = false;
                    _targetUpwardsPropellingPlatform = null; // Clear platform reference after starting propel
                    ShadowLashBeamManager.obj.ForceStopBeam();
                    // Unlock flip for vertical propelling - player can flip while propelling upwards
                    UnlockFlip();
                    return;
                }
                
                // Check if this is a horizontal propelling platform - if so, start horizontal propelling instead of latching
                if (_isLatchingToHorizontalPropellingPlatform)
                {
                    _deeAudio.PlayShadowLashPropel();
                    _animator.SetTrigger("propelHorizontal");
                    ShadowTwinPlayer.obj.ForcePushFlash();
                    // Start horizontal propelling (velocity is already in _frameVelocity from lash)
                    StartHorizontalPropelThroughPlatform();
                    _targetHorizontalPropellingPlatform.TriggerVfx(_latchDirection);
                    
                    // Flip the platform direction if it's flippable
                    _targetHorizontalPropellingPlatform.FlipDirection();
                    
                    // End the latch pull state
                    _latchPosition = Vector2.zero;
                    _latchDirection = Vector2.zero;
                    _latchReachedThisPull = false;
                    _isLatchPulling = false;
                    UpdateAnimatorIsLatchPulling(false);
                    _isLatchingToHorizontalPropellingPlatform = false;
                    _targetHorizontalPropellingPlatform = null; // Clear platform reference after starting propel
                    ShadowLashBeamManager.obj.ForceStopBeam();
                    // Keep flip locked during horizontal propelling - will unlock when _isHorizontalPropelling becomes false
                    return;
                }
                
                OnLatchReached();
                
                // Check if lash button was released - if so, drop immediately after latching
                if (ShadowTwinLash.obj.WasLashButtonReleased())
                {
                    // Button was released - end the latch and drop
                    // Reset horizontal velocity to prevent unwanted horizontal movement
                    _frameVelocity.x = 0;
                    EndLatchPull();
                    return;
                }
            }
            
            _frameVelocity = Vector2.zero;
            return;
        }

        // Use constant speed in the latch direction
        _frameVelocity = _latchDirection * _latchSpeed;
    }

    private bool CheckLatchSurfaceCollision()
    {
        Vector2 boxSize = new Vector2(_collider.bounds.size.x, _collider.bounds.size.y);
        Vector2 origin = _collider.bounds.center;
        
        RaycastHit2D hit = Physics2D.BoxCast(origin, boxSize, 0f, _latchDirection, 0.01f, _latchLayerMask);
        
        return hit.collider != null;
    }

    public void HandleLatchJump()
    {
        // Handle wall jump slack - player released lash but can still wall jump
        if (!_isLatchedToSurface && CanUseWallJumpSlack)
        {
            ExecuteWallJump();
            return;
        }
        
        if (!_isLatchedToSurface)
            return;

        if (_latchSurfaceType == LatchSurfaceType.Ceiling)
        {
            EndLatchPull();
            _jumpToConsume = false;
            _latchedJumpToConsume = false;
        }
        else if (_latchSurfaceType == LatchSurfaceType.Wall)
        {
            ExecuteWallJump();
        }
        else if (_latchSurfaceType == LatchSurfaceType.Ground)
        {
            EndLatchPull();
            ExecuteJump(_stats.JumpPower);
            DustParticleMgr.obj.CreateDust(PlayerManager.PlayerType.SHADOW_TWIN);
            _sharedPlayerAudio.PlayJump();
            StartCoroutine(JumpSqueeze(_jumpSqueezeX, _jumpSqueezeY, _jumpSqueezeTime));
            _jumpToConsume = false;
            _latchedJumpToConsume = false;
        }
    }

    private void ExecuteWallJump()
    {
        // Determine which direction to jump away from the wall
        // Use current latch direction if latched, otherwise use stored direction from slack
        Vector2 wallDirection = _isLatchedToSurface ? _latchDirection : _lastWallLatchDirection;
        float horizontalDirection = -wallDirection.x; // Jump opposite to the wall direction
        
        // Only end latch pull if we're still latched
        if (_isLatchedToSurface)
        {
            EndLatchPull();
        }
        
        // Set wall jump state
        _isWallJumping = true;
        _wallJumpTimer = _wallJumpDirectionLockDuration;
        _wallJumpBoostTimer = _wallJumpBoostDuration;
        _wallJumpDirection = horizontalDirection;
        
        // Face away from the wall. When wall jumping from the slack window the player may have
        // flipped towards the wall after releasing the lash, so enforce facing here.
        FlipPlayer(horizontalDirection);
        
        // Apply vertical jump power (reduced compared to regular jump)
        _frameVelocity.y = _wallJumpVerticalPower;
        
        // Apply horizontal jump power away from the wall
        _frameVelocity.x = horizontalDirection * _wallJumpHorizontalPower;
        
        // Reset jump state
        isOnMoveable = false;
        isGrounded = false;
        _endedJumpEarly = false;
        _timeJumpWasPressed = 0;
        _coyoteUsable = false;
        _wallJumpSlackUsable = false; // Consume the slack
        
        // Visual and audio feedback
        //DustParticleMgr.obj.CreateDust(PlayerManager.PlayerType.SHADOW_TWIN);  //TODO need to create vertical dust close to the wall
        _sharedPlayerAudio.PlayJump();
        
        _jumpToConsume = false;
        _latchedJumpToConsume = false;
    }

    #endregion

    private void HandleDirection()
    {
                // --- Hit boost logic ---
        if (_isHit)
        {
            if (_hitBoostPhase == 1) // Rising
            {
                _hitBoostTimer += Time.fixedDeltaTime;
                float t = Mathf.Clamp01(_hitBoostTimer / _hitBoostRiseTime);
                _currentHitBoost = Mathf.Lerp(0f, _hitBoostMax, t);
                if (t >= 1f)
                {
                    _hitBoostPhase = 2;
                    _hitBoostTimer = 0f;
                }
            }
            else if (_hitBoostPhase == 2) // Falling
            {
                _hitBoostTimer += Time.fixedDeltaTime;
                float t = Mathf.Clamp01(_hitBoostTimer / _hitBoostFallTime);
                _currentHitBoost = Mathf.Lerp(_hitBoostMax, 0f, t);
                if (t >= 1f)
                {
                    _isHit = false;
                    _hitBoostPhase = 0;
                    _hitBoostTimer = 0f;
                    _currentHitBoost = 0f;
                }
            }
        }

        // --- Hit reaction logic ---
        if (_isInHitReaction)
        {
            // During hit reaction, maintain the hit velocity and ignore player input
            // The velocity will naturally decay due to gravity for vertical component
            // For horizontal, we'll apply a smooth deceleration
            float decelerationRate = _hitReactionHorizontalForce / _hitReactionDuration;
            _frameVelocity.x = Mathf.MoveTowards(_frameVelocity.x, 0, decelerationRate * Time.fixedDeltaTime);
            return;
        }
        
        if(_freezePlayer) {
            _frameVelocity.x = 0;
            return;
        }

        // Dee keeps full horizontal control while gripping an object

        // During propel through platform, maintain horizontal velocity
        if(_isPropellingThroughPlatform) {
            // Horizontal velocity is already set in HandlePropelThroughPlatform
            // Just return to skip normal horizontal movement logic
            return;
        }

        // During horizontal propel, handle like dash deceleration with direction locking
        if(_isHorizontalPropelling) {
            // Check if player is pressing the same direction as propel
            bool pressingSameDirection = (_horizontalPropelDirection > 0 && _movementInput.x > 0) || 
                                        (_horizontalPropelDirection < 0 && _movementInput.x < 0);
            bool pressingOpposite = (_horizontalPropelDirection > 0 && _movementInput.x < 0) || 
                                   (_horizontalPropelDirection < 0 && _movementInput.x > 0);
            
            // During direction lock, maintain propel direction regardless of opposite input
            if (_horizontalPropelDirectionLockTimer > 0f)
            {
                // Direction is locked - always move in propel direction
                if (pressingSameDirection || _movementInput.x == 0)
                {
                    // Pressing same direction or no input - decelerate to max speed
                    _frameVelocity.x = Mathf.MoveTowards(_frameVelocity.x, _horizontalPropelDirection * _stats.MaxSpeed, _horizontalPropelDecelerationTime * Time.fixedDeltaTime);
                }
                else
                {
                    // Pressing opposite - still maintain propel direction but decelerate faster
                    _frameVelocity.x = Mathf.MoveTowards(_frameVelocity.x, _horizontalPropelDirection * _stats.MaxSpeed, _horizontalPropelDecelerationTime * Time.fixedDeltaTime);
                }
            }
            else
            {
                // Direction lock expired - allow normal input control
                if (_movementInput.x == 0)
                {
                    _frameVelocity.x = Mathf.MoveTowards(_frameVelocity.x, 0, _horizontalPropelDecelerationTime * Time.fixedDeltaTime);
                }
                else if (pressingSameDirection)
                {
                    _frameVelocity.x = Mathf.MoveTowards(_frameVelocity.x, _movementInput.x * _stats.MaxSpeed, _horizontalPropelDecelerationTime * Time.fixedDeltaTime);
                }
                else if (pressingOpposite)
                {
                    // Pressing opposite - decelerate using air deceleration
                    _frameVelocity.x = Mathf.MoveTowards(_frameVelocity.x, _movementInput.x * _stats.MaxSpeed, _stats.AirDeceleration * Time.fixedDeltaTime);
                }
            }
            
            // End horizontal propelling when velocity is low enough
            if (Mathf.Abs(_frameVelocity.x) <= _stats.MaxSpeed)
            {
                _isHorizontalPropelling = false;
                _horizontalPropelDirectionLockTimer = 0f;
                UnlockFlip(); // Unlock flip when horizontal propelling ends
                ShadowTwinPlayer.obj.ResetGravity(); // Restore gravity
            }
            return;
        }

        // During wall jump, apply boost phase then transition to normal air control
        if(_isWallJumping) {
            // Check if player is pressing the same direction as wall jump
            bool pressingSameDirection = (_wallJumpDirection > 0 && _movementInput.x > 0) || 
                                        (_wallJumpDirection < 0 && _movementInput.x < 0);
            bool pressingOpposite = (_wallJumpDirection > 0 && _movementInput.x < 0) || 
                                   (_wallJumpDirection < 0 && _movementInput.x > 0);
            
            // During boost phase, always maintain full horizontal power
            if (_wallJumpBoostTimer > 0f)
            {
                // Boost phase - maintain wall jump power regardless of input
                _frameVelocity.x = Mathf.MoveTowards(_frameVelocity.x, _wallJumpDirection * _wallJumpHorizontalPower, _stats.Acceleration * Time.fixedDeltaTime);
            }
            // After boost phase, apply normal air control
            else if (pressingSameDirection)
            {
                // Maintain the wall jump horizontal velocity when pressing same direction
                _frameVelocity.x = Mathf.MoveTowards(_frameVelocity.x, _wallJumpDirection * _stats.MaxSpeed, _stats.Acceleration * Time.fixedDeltaTime);
            }
            else if (pressingOpposite)
            {
                // Pressing opposite - use acceleration towards zero (like regular jump with input)
                _frameVelocity.x = Mathf.MoveTowards(_frameVelocity.x, _movementInput.x * _stats.MaxSpeed, _stats.AirDeceleration * Time.fixedDeltaTime);
            }
            else
            {
                // No input - use air deceleration (like regular jump without input)
                _frameVelocity.x = Mathf.MoveTowards(_frameVelocity.x, 0, _stats.AirDeceleration * Time.fixedDeltaTime);
            }
            return;
        }

        //Apply ground deceleration even no matter if player is grounded or not, since ground deceleration "feels" better in the air
        if(_isLatchPulling) {
            _frameVelocity.x = Mathf.MoveTowards(_frameVelocity.x, 0, _stats.GroundDeceleration * Time.fixedDeltaTime);
            return;
        }
             
        if(_isDashing) {
            _frameVelocity.x = Mathf.MoveTowards(_frameVelocity.x, _movementInput.x * _stats.MaxSpeed, dashDecelerationTime * Time.fixedDeltaTime);
        } else if(_isWalking) {
            _frameVelocity.x = _movementInput.x == 0 ? 0 : _movementInput.x * _walkSpeed;
        } else {
            float boost = _currentHitBoost * _hitBoostDirection;
            if (_movementInput.x == 0)
            {
                if(boost > 0) {
                    _frameVelocity.x = Mathf.MoveTowards(_frameVelocity.x, (_hitBoostDirection * _stats.MaxSpeed) + boost, _stats.Acceleration * Time.fixedDeltaTime);    
                } else {    
                    var deceleration = IsEffectivelyGrounded() ? _stats.GroundDeceleration : _stats.AirDeceleration;
                    _frameVelocity.x = isOnMoveable && moveableRigidbody != null ?
                        moveableRigidbody.velocity.x :
                        Mathf.MoveTowards(_frameVelocity.x, 0, deceleration * Time.fixedDeltaTime);
                }
            }
            else
            {
                _frameVelocity.x = Mathf.MoveTowards(_frameVelocity.x, (_movementInput.x * _stats.MaxSpeed) + (isOnMoveable && moveableRigidbody != null ? moveableRigidbody.velocity.x : 0) + boost, _stats.Acceleration * Time.fixedDeltaTime);
            }
        }

        // Apply jump kick boost to horizontal frame velocity if active
        // if (_isJumpKickActive)
        // {
        //     _frameVelocity.x += _jumpKickHorizontal * _jumpKickDirection;
        // }
    }

    #endregion

    #region Gravity

    [Tooltip("Deceleration of downward velocity while playing the to blob animation when falling")]
    [SerializeField] private float _switchToBlobFallDeceleration = 40f;

    private void HandleGravity()
    {
        // Check horizontal propelling first - set vertical velocity to 0 like dash
        if (_isHorizontalPropelling)
        {
            // Just keep horizontal movement, no vertical velocity (like dash)
            _frameVelocity.y = 0;
            return;
        }
        // Check latch pulling, before moveable logic
        else if (_isPropellingThroughPlatform)
        {
            // Handle propel through platform - maintain velocity
            HandlePropelThroughPlatform();
            return;
        }
        else if (!_isLatchedToSurface && _isLatchPulling && _latchPosition != Vector2.zero)
        {
            // Handle latch pull velocity
            HandleLatchPullVelocity();
            return;
        }
        else if (_isLatchedToSurface)
        {
            // When latched, no gravity
            _frameVelocity.y = 0;
            return;
        }
        
        if(isOnMoveable && moveableRigidbody != null) {
            _frameVelocity.y = moveableRigidbody.velocity.y;
            return;
        }
        if (IsEffectivelyGrounded() && _frameVelocity.y <= 0f)
        {
            // Don't apply grounding force if we just bounced
            if (!_justBounced)
            {
                _frameVelocity.y = _stats.GroundingForce;
            }
            else
            {
                _justBounced = false;
            }
        }
        else
        {
            //Only the blob transform keeps an animation (the switch to Eli is instant), so isTransforming means Dee is turning into the blob
            if (isTransforming && _frameVelocity.y < 0)
            {
                //Brake the fall during the to blob animation, so the blob doesn't end up lower than feels natural
                _frameVelocity.y = Mathf.MoveTowards(_frameVelocity.y, 0, _switchToBlobFallDeceleration * Time.fixedDeltaTime);
            }
            else if (_isDashing)
            {
                //Just keep horizontal movement
                _frameVelocity.y = 0;
            }
            else
            {
                // Skip gravity deceleration if we just rounded a ceiling corner to maintain jump height
                if (!_roundedCeilingCornerThisFrame)
                {
                    var inAirGravity = _stats.FallAcceleration;
                    if (_endedJumpEarly && _frameVelocity.y > 0)
                        inAirGravity *= _stats.JumpEndEarlyGravityModifier;
                    
                    // Apply floaty gravity modifier if in post-propel state
                    if (_isPostPropelFloaty)
                        inAirGravity *= _postPropelGravityModifier;

                    _frameVelocity.y = Mathf.MoveTowards(_frameVelocity.y, -_stats.MaxFallSpeed, inAirGravity * Time.fixedDeltaTime);
                }
            }
        }
    }

    #endregion

    private void ApplyMovement() {
        if(ShadowTwinPlayer.obj.rigidBody.bodyType != RigidbodyType2D.Static) {
            ShadowTwinPlayer.obj.rigidBody.velocity = _frameVelocity;
        }
    } 

    public void StopMovement() {
        _stopMovement = true;
    }

    public void EnableMovement() {
        _stopMovement = false;
    }

    public static bool IsPointWithinCurrentRoom(Vector2 point)
    {
        PolygonCollider2D roomCollider = CameraManager.GetCurrentRoomCollider();
        if (roomCollider == null)
            return true;

        return roomCollider.OverlapPoint(point);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawLine(transform.position, transform.position + Vector3.down * _stats.GrounderDistance);
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(transform.position, transform.position + Vector3.up * _stats.RoofDistance);
        
        if(_collider != null) {
            Vector3 rightFootRayStart = _collider.bounds.center + new Vector3(_collider.size.x / 2, -_collider.size.y / 2 - feetCastOffset);
            Vector3 rightStepRayStart = _collider.bounds.center + new Vector3(_collider.size.x / 2, -_collider.size.y / 2 + stepHeight);
            Vector3 leftFootRayStart = _collider.bounds.center + new Vector3(-_collider.size.x / 2, -_collider.size.y / 2 - feetCastOffset);
            Vector3 leftStepRayStart = _collider.bounds.center + new Vector3(-_collider.size.x / 2, -_collider.size.y / 2 + stepHeight);
            
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(rightFootRayStart, rightFootRayStart + Vector3.right * microLedgeForwardCastDistance);
            Gizmos.color = Color.magenta;
            Gizmos.DrawLine(rightStepRayStart, rightStepRayStart + Vector3.right * microLedgeForwardCastDistance);
            
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(leftFootRayStart, leftFootRayStart + Vector3.left * microLedgeForwardCastDistance);
            Gizmos.color = Color.magenta;
            Gizmos.DrawLine(leftStepRayStart, leftStepRayStart + Vector3.left * microLedgeForwardCastDistance);
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (_stats == null) Debug.LogWarning("Please assign a ScriptableStats asset to the Player Controller's Stats slot", this);
    }
#endif
}