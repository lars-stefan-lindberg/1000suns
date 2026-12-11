using System;
using System.Collections;
using FMODUnity;
using FunkyCode;
using UnityEngine;

public class FloatyPlatform : MonoBehaviour
{
    private BoxCollider2D _collider;
    [SerializeField] private BoxCollider2D _childCollider;
    [SerializeField] private SpriteRenderer _spriteRenderer;
    [SerializeField] private PlatformEffector2D _platformEffector;
    [SerializeField] private EventReference _impactSfx;
    [SerializeField] private LightSprite2D _lightSprite;
    private Rigidbody2D _rigidBody;
    private Pullable _pullable;

    public float idleMoveSpeed;
    //private float _idleVerticalTargetPosition;
    public bool isPlayer1OnPlatform = false;
    public bool isPlayer2OnPlatform = false;
    public float startingVerticalPosition;
    public float idleVerticalDistance = 0.25f;

    public float blockingCastDistance = 0.1f;
    public float basePushPower = 5f;
    public float deceleration = 20f;
    private LayerMask _blockingCastLayerMask;
    private LayerMask _soundTriggeringLayerMask;
    public bool movePlatform = false;
    public bool isFallingPlatform = false;
    public bool isFallingOnMovePlatform = false;
    public float timeBeforeFall = 1f;
    public float fallTimer = 0f;
    private bool _startFallCountDown = false;

    private const int RIGHT_DIRECTION = 1;
    [Tooltip("When a force push projectile pushes the platform, start the fall countdown so it falls and respawns, even if it isn't a falling platform.")]
    [SerializeField] private bool _fallsAfterProjectilePush = true;
    // Set when a projectile push started the countdown, so the platform falls even when isFallingPlatform is off
    private bool _isFallCountDownFromProjectilePush = false;
    
    private const float CAMERA_HEIGHT = 22.5f;
    private const float RESPAWN_MARGIN = 8f; // Extra margin below camera view

    //private float _idleTargetVerticalPosition = 0;
    private float _prisonerPushPower = 2f;

    private FallingPlatformFlash _fallingPlatformFlash;

    private bool _respawning = false;
    private bool _isFallingOnMovePlatformFallStarted = false;
    public float spawnTime = 1f;
    public float spawnTimer = 0f;
    private Vector2 _startingPosition;

    private Color _fadeStartColor;
    [Range(0.1f, 10f), SerializeField] private float _fadeSpeed = 5f;

    private void Awake()
    {
        _collider = GetComponent<BoxCollider2D>();
        _rigidBody = GetComponent<Rigidbody2D>();
        _blockingCastLayerMask = LayerMask.GetMask(new[] { "Ground", "Default", "JumpThroughs", "Enemies", "Block", "HazardCollider" });
        _soundTriggeringLayerMask = LayerMask.GetMask(new[] { "Ground", "JumpThroughs", "Block", "HazardCollider" });
        startingVerticalPosition = transform.position.y;
        //_idleVerticalTargetPosition = startingVerticalPosition - idleVerticalDistance;
        _fallingPlatformFlash = GetComponentInChildren<FallingPlatformFlash>();
        _startingPosition = transform.position;
        _fadeStartColor = new Color(_spriteRenderer.color.r, _spriteRenderer.color.g, _spriteRenderer.color.b, 0);
        _pullable = GetComponentInChildren<Pullable>();
    }

    void OnDisable() {
        Reset();
    }

    public float _playerOffset = 0.1f;
    void OnTriggerEnter2D(Collider2D collider)
    {
        if(collider.transform.CompareTag("FloatingPlatform"))
        {
            FloatyPlatform floatyPlatform = collider.GetComponentInParent<FloatyPlatform>();
            bool isAbove = floatyPlatform.transform.position.y > transform.position.y;
            if(isAbove && floatyPlatform.isPlayer1OnPlatform && floatyPlatform.IsFalling()) {
                collider.enabled = false;
                floatyPlatform._collider.enabled = false;
                RegisterPlayer1OnPlatform();
            }
            if(isAbove && floatyPlatform.isPlayer2OnPlatform && floatyPlatform.IsFalling()) {
                collider.enabled = false;
                floatyPlatform._collider.enabled = false;
                RegisterPlayer2OnPlatform();
            }
        }
        if(collider.transform.CompareTag("Player"))
        {
            PlayerIdentity player = collider.GetComponent<PlayerIdentity>();
            if (player != null)
            {
                if (player.id == 1 || player.id == 3) //Eli or blob
                    _isPlayer1CollisionTriggered = true;
                else if (player.id == 2)
                    _isPlayer2CollisionTriggered = true;
            }
        }
        if(collider.transform.CompareTag("Enemy")) {
            Prisoner prisoner = collider.gameObject.GetComponent<Prisoner>();
            if(prisoner.isGrounded) {
                bool hitFromRight = collider.transform.position.x > transform.position.x;
                MovePlatform(!hitFromRight, _prisonerPushPower);
            }
        }
    }

    void OnTriggerExit2D(Collider2D collider)
    {
        if (collider.transform.CompareTag("Player"))
        {
            PlayerIdentity player = collider.GetComponent<PlayerIdentity>();
            if (player != null)
            {
                if (player.id == 1 || player.id == 3) //Eli or blob
                {
                    isPlayer1OnPlatform = false;
                    _isPlayer1CollisionTriggered = false;
                    if(player.id == 1)
                        PlayerMovement.obj.UnregisterMoveable();
                    else if(player.id == 3)
                        PlayerBlobMovement.obj.UnregisterMoveable();
                }
                else if (player.id == 2)
                {
                    isPlayer2OnPlatform = false;
                    _isPlayer2CollisionTriggered = false;
                    ShadowTwinMovement.obj.UnregisterMoveable();
                }
            }
        }
    }

    public bool IsFalling() {
        return fallTimer >= timeBeforeFall;
    }

    // The countdown has run out on a platform that is allowed to fall from it
    private bool HasFallCountDownEnded() {
        return (isFallingPlatform || _isFallCountDownFromProjectilePush) && fallTimer >= timeBeforeFall;
    }

    /// <summary>
    /// Pushes the platform in the projectile's direction with the same power as a force push made while standing on it,
    /// and starts the fall countdown so a platform pushed out of reach falls and respawns.
    /// </summary>
    public void PushFromProjectile(Projectile projectile) {
        // Eli's own push already moves the platform he stands on; a held platform is steered by Dee
        bool isEliOnThisPlatform = PlayerPush.obj != null && PlayerPush.obj.platform == this;
        bool isPulled = _pullable != null && _pullable.IsPulled;
        if(isEliOnThisPlatform || isPulled || _respawning || _isFallingOnMovePlatformFallStarted || HasFallCountDownEnded())
            return;

        // MovePlatform takes the pusher's facing, and the platform moves away from it
        bool isPushedToTheRight = projectile.horizontalDirection == RIGHT_DIRECTION;
        bool hasMoved = MovePlatform(isPushedToTheRight, projectile.power);

        // Platforms that fall as soon as they move already start falling from MovePlatform
        if(hasMoved && _fallsAfterProjectilePush && !isFallingOnMovePlatform) {
            _isFallCountDownFromProjectilePush = true;
            StartFallCountDown();
        }
    }

    private void RegisterPlayer1OnPlatform() {
        isPlayer1OnPlatform = true;
        if(isFallingPlatform)
            _startFallCountDown = true;
        else if(isFallingOnMovePlatform)
            _fallingPlatformFlash.StartFlashingConstantSpeed();
    }

    public void StartFallCountDown() {
        _startFallCountDown = true;
    }

    private void RegisterPlayer2OnPlatform() {
        isPlayer2OnPlatform = true;
        if(isFallingPlatform)
            _startFallCountDown = true;
        else if(isFallingOnMovePlatform)
            _fallingPlatformFlash.StartFlashingConstantSpeed();
    }

    public void PlayImpactSfx() {
        SoundFXManager.obj.PlayAtPosition(_impactSfx, transform.position);
    }

    public bool somethingToTheRight = false;
    public bool somethingToTheLeft = false;
    public bool somethingAbove = false;
    public bool somethingBelow = false;
    private bool _startFlashing = true;

    private bool _isPlayer1CollisionTriggered = false;
    private bool _isPlayer2CollisionTriggered = false;
    private bool _isBeingPulled = false;
    private bool _hasSnappedToGrid = false;
    private const float PIXEL_SIZE = 0.125f;

    private void Update()
    {
        if(_isPlayer1CollisionTriggered) {
            if(PlayerMovement.obj.isGrounded && IsPlayer1AbovePlatform()) {
                _isPlayer1CollisionTriggered = false;
                RegisterPlayer1OnPlatform();
            }
        } else if(_isPlayer2CollisionTriggered) {
            if(ShadowTwinMovement.obj.isGrounded && IsPlayer2AbovePlatform()) {
                _isPlayer2CollisionTriggered = false;
                RegisterPlayer2OnPlatform();
            }
        }

        bool isPullablePulled = _pullable != null && _pullable.IsPulled;
        bool wasJustPulled = isPullablePulled && !_isBeingPulled;
        bool wasJustReleased = !isPullablePulled && _isBeingPulled;
        if(wasJustPulled) {
            _isBeingPulled = true;
            movePlatform = true;
            _hasSnappedToGrid = false; // Reset snap flag when pulled
            if(_startFallCountDown || isFallingOnMovePlatform) {
                _fallingPlatformFlash.PauseFlashing();
            }
        } else if(wasJustReleased) {
            _isBeingPulled = false;
            if(_startFallCountDown || isFallingOnMovePlatform) {
                _fallingPlatformFlash.ResumeFlashing();
            }
        }

        if(wasJustPulled) {
            _rigidBody.bodyType = RigidbodyType2D.Dynamic;
            _platformEffector.enabled = false;
        }
        else if(wasJustReleased) {
            _rigidBody.bodyType = RigidbodyType2D.Kinematic;
            _platformEffector.enabled = true;
        }

        if(!_isBeingPulled) {
            if(_startFallCountDown) {
                fallTimer += Time.deltaTime;
                if(_startFlashing) {
                    _startFlashing = false;
                    _fallingPlatformFlash.StartFlashing(timeBeforeFall);
                }
            }
            
            // Check if platform is outside camera view and should respawn
            if(HasFallCountDownEnded() || (isFallingOnMovePlatform && _isFallingOnMovePlatformFallStarted)) {
                if(ShouldRespawn()) {
                    StartRespawning();
                }
            }
            
            if(HasFallCountDownEnded()) {
                _fallingPlatformFlash.StopFlashing();
                _rigidBody.bodyType = RigidbodyType2D.Dynamic;
                _rigidBody.gravityScale = 1;
                return;
            }
            if(_isFallingOnMovePlatformFallStarted) {
                //Skip the rest of the logic if the platform is falling
                return;
            }
            
            // Only check for walls when not being pulled
            RaycastHit2D hitRight = Physics2D.BoxCast(_collider.bounds.center, _collider.size, 0, Vector2.right, blockingCastDistance, _blockingCastLayerMask);
            RaycastHit2D hitLeft = Physics2D.BoxCast(_collider.bounds.center, _collider.size, 0, Vector2.left, blockingCastDistance, _blockingCastLayerMask);
            RaycastHit2D hitAbove = Physics2D.BoxCast(_collider.bounds.center, _collider.size, 0, Vector2.up, blockingCastDistance, _blockingCastLayerMask);
            RaycastHit2D hitBelow = Physics2D.BoxCast(_collider.bounds.center, _collider.size, 0, Vector2.down, blockingCastDistance, _blockingCastLayerMask);
            
            somethingToTheRight = hitRight.collider != null;
            somethingToTheLeft = hitLeft.collider != null;
            somethingAbove = hitAbove.collider != null;
            somethingBelow = hitBelow.collider != null;

            if (hitRight.collider != null && _rigidBody.velocity.x > 0) {
                movePlatform = false;
                if (((1 << hitRight.collider.gameObject.layer) & _soundTriggeringLayerMask) != 0) {
                    SoundFXManager.obj.PlayAtPosition(_impactSfx, transform.position);
                }
            }
            if (hitLeft.collider != null && _rigidBody.velocity.x < 0) {
                movePlatform = false;
                if (((1 << hitLeft.collider.gameObject.layer) & _soundTriggeringLayerMask) != 0) {
                    SoundFXManager.obj.PlayAtPosition(_impactSfx, transform.position);
                }
            }
            if (hitAbove.collider != null && _rigidBody.velocity.y > 0) {
                movePlatform = false;
                if (((1 << hitAbove.collider.gameObject.layer) & _soundTriggeringLayerMask) != 0) {
                    SoundFXManager.obj.PlayAtPosition(_impactSfx, transform.position);
                }
            }
            if (hitBelow.collider != null && _rigidBody.velocity.y < 0) {
                movePlatform = false;
                if (((1 << hitBelow.collider.gameObject.layer) & _soundTriggeringLayerMask) != 0) {
                    SoundFXManager.obj.PlayAtPosition(_impactSfx, transform.position);
                }
            }
        }
        else
        {
            // Check for walls when being pulled
            RaycastHit2D hitRight = Physics2D.BoxCast(_collider.bounds.center, _collider.size, 0, Vector2.right, blockingCastDistance, _blockingCastLayerMask);
            RaycastHit2D hitLeft = Physics2D.BoxCast(_collider.bounds.center, _collider.size, 0, Vector2.left, blockingCastDistance, _blockingCastLayerMask);
            RaycastHit2D hitAbove = Physics2D.BoxCast(_collider.bounds.center, _collider.size, 0, Vector2.up, blockingCastDistance, _blockingCastLayerMask);
            RaycastHit2D hitBelow = Physics2D.BoxCast(_collider.bounds.center, _collider.size, 0, Vector2.down, blockingCastDistance, _blockingCastLayerMask);
            
            somethingToTheRight = hitRight.collider != null;
            somethingToTheLeft = hitLeft.collider != null;
            somethingAbove = hitAbove.collider != null;
            somethingBelow = hitBelow.collider != null;

            if (hitRight.collider != null && _rigidBody.velocity.x > 0 && ((1 << hitRight.collider.gameObject.layer) & _soundTriggeringLayerMask) != 0) {
                SoundFXManager.obj.PlayAtPosition(_impactSfx, transform.position);
            }
            if (hitLeft.collider != null && _rigidBody.velocity.x < 0 && ((1 << hitLeft.collider.gameObject.layer) & _soundTriggeringLayerMask) != 0) {
                SoundFXManager.obj.PlayAtPosition(_impactSfx, transform.position);
            }
            if (hitAbove.collider != null && _rigidBody.velocity.y > 0 && ((1 << hitAbove.collider.gameObject.layer) & _soundTriggeringLayerMask) != 0) {
                SoundFXManager.obj.PlayAtPosition(_impactSfx, transform.position);
            }
            if (hitBelow.collider != null && _rigidBody.velocity.y < 0 && ((1 << hitBelow.collider.gameObject.layer) & _soundTriggeringLayerMask) != 0) {
                SoundFXManager.obj.PlayAtPosition(_impactSfx, transform.position);
            }
            // When being pulled, ensure movePlatform is true so velocity isn't zeroed
            movePlatform = true;
        }

        if (movePlatform)
        {
            // If the platform is being pulled, let the external pull logic control velocity.
            if (!_isBeingPulled)
            {
                _rigidBody.velocity = Vector2.MoveTowards(_rigidBody.velocity, Vector2.zero, deceleration * Time.deltaTime);

                if(isFallingOnMovePlatform && !_isFallingOnMovePlatformFallStarted && !_respawning) {
                    _fallingPlatformFlash.StopFlashing();
                    _rigidBody.bodyType = RigidbodyType2D.Dynamic;
                    _rigidBody.gravityScale = 1;
                    _isFallingOnMovePlatformFallStarted = true;
                }
            }
        }
        else
        {
            _rigidBody.velocity = new Vector2(0, 0);
        }

        if(!_isBeingPulled && Mathf.Approximately(_rigidBody.velocity.sqrMagnitude, 0f))
        {
            movePlatform = false;
            
            // Snap to pixel grid when platform comes to a full stop
            if(!_hasSnappedToGrid)
            {
                SnapToPixelGrid();
                _hasSnappedToGrid = true;
            }
        }

        if(_respawning) {
            spawnTimer += Time.deltaTime;
            if(spawnTimer >= spawnTime) {
                _respawning = false;
                transform.position = _startingPosition;
                StartCoroutine(FadeInSprite());
                _childCollider.enabled = true; //If it was set to false from another platform
                _collider.enabled = true;
            }
        }
        // if (!isPlayerOnPlatform && _rigidBody.velocity.x == 0)
        //     MoveIdlePlatform();
    }

    private bool IsPlayer1AbovePlatform()
    {
        return Player.obj.transform.position.y > transform.position.y;
    }

    private bool IsPlayer2AbovePlatform()
    {
        return ShadowTwinPlayer.obj.transform.position.y > transform.position.y;
    }

    // private void MoveIdlePlatform()
    // {
    //     if (transform.position.y >= startingVerticalPosition)
    //         _idleTargetVerticalPosition = _idleVerticalTargetPosition;
    //     if (transform.position.y <= _idleVerticalTargetPosition)
    //         _idleTargetVerticalPosition = startingVerticalPosition;
    //     transform.position = new Vector2(transform.position.x, Mathf.MoveTowards(transform.position.y, _idleTargetVerticalPosition, idleMoveSpeed * Time.deltaTime));
    // }

    /// <summary>
    /// Moves the platform away from a pusher facing the given way (facing left moves it right).
    /// Returns false when something blocks the platform in that direction.
    /// </summary>
    public bool MovePlatform(bool isFacingLeft, float force)
    {
        if(isFacingLeft) {
            somethingToTheRight = Physics2D.BoxCast(_collider.bounds.center, _collider.size, 0, Vector2.right, blockingCastDistance, _blockingCastLayerMask);
            if(somethingToTheRight)
                return false;
        }
        if(!isFacingLeft) {
            somethingToTheLeft = Physics2D.BoxCast(_collider.bounds.center, _collider.size, 0, Vector2.left, blockingCastDistance, _blockingCastLayerMask);
            if(somethingToTheLeft)
                return false;
        }

        movePlatform = true;
        float power = force * basePushPower;
        //To avoid decreasing the velocity
        if(power >= _rigidBody.velocity.magnitude)
            _rigidBody.velocity = new Vector2(isFacingLeft ? power : -power, 0);
        return true;
    }

    private void StartRespawning() {
        _lightSprite.enabled = false;
        _respawning = true;
        fallTimer = 0f;
        _startFallCountDown = false;
        _isFallCountDownFromProjectilePush = false;
        spawnTimer = 0f;
        _rigidBody.velocity = new Vector3(0,0,0);
        _rigidBody.gravityScale = 0;
        _rigidBody.bodyType = RigidbodyType2D.Kinematic;
        SetAlpha(0f);
        isPlayer1OnPlatform = false;
        isPlayer2OnPlatform = false;
        _fallingPlatformFlash.StopFlashing();
        _startFlashing = true;
        _isFallingOnMovePlatformFallStarted = false;
    }

    //Can be used to reset the platforms state, like when exiting the room
    public void Reset() {
        _lightSprite.enabled = true;
        _respawning = false;
        fallTimer = 0f;
        _startFallCountDown = false;
        _isFallCountDownFromProjectilePush = false;
        _rigidBody.velocity = new Vector3(0,0,0);
        _rigidBody.gravityScale = 0;
        _rigidBody.bodyType = RigidbodyType2D.Kinematic;
        SetAlpha(1f);
        isPlayer1OnPlatform = false;
        isPlayer2OnPlatform = false;
        _fallingPlatformFlash.StopFlashing();
        _startFlashing = true;
        _isFallingOnMovePlatformFallStarted = false;
        transform.position = _startingPosition;
        _childCollider.enabled = true; //If it was set to false from another platform
        _collider.enabled = true;
    }

    public IEnumerator FadeInSprite() {
        _fadeStartColor.a = 0f;
        while(_spriteRenderer.color.a < 1f) {
            _fadeStartColor.a += Time.deltaTime * _fadeSpeed;
            _spriteRenderer.color = _fadeStartColor;
            yield return null;
        }
        _lightSprite.enabled = true;
    }

    public void SetAlpha(float alpha) {
        _spriteRenderer.color = new Color(_spriteRenderer.color.r, _spriteRenderer.color.g, _spriteRenderer.color.b, alpha);
    }

    private Coroutine _disableColliderCoroutine;

    public void TemporarilyDisableCollider(float duration)
    {
        // If already running, stop the previous coroutine
        if (_disableColliderCoroutine != null)
        {
            StopCoroutine(_disableColliderCoroutine);
        }
        _disableColliderCoroutine = StartCoroutine(DisableColliderForDuration(duration));
    }

    private IEnumerator DisableColliderForDuration(float duration)
    {
        _childCollider.enabled = false;
        yield return new WaitForSeconds(duration);
        _childCollider.enabled = true;
        _disableColliderCoroutine = null;
    }

    private bool ShouldRespawn()
    {
        if(_respawning)
            return false;
            
        Camera mainCamera = Camera.main;
        if (mainCamera == null) return false;
        
        float cameraBottomEdge = mainCamera.transform.position.y - (CAMERA_HEIGHT / 2f);
        float respawnThreshold = cameraBottomEdge - RESPAWN_MARGIN;
        
        return transform.position.y < respawnThreshold;
    }

    private void SnapToPixelGrid()
    {
        Vector3 currentPosition = transform.position;
        float snappedY = Mathf.Round(currentPosition.y / PIXEL_SIZE) * PIXEL_SIZE;
        transform.position = new Vector3(currentPosition.x, snappedY, currentPosition.z);
    }

    // private void OnDrawGizmosSelected()
    // {
    //     Gizmos.color = Color.yellow;
    //     Gizmos.DrawWireCube(_collider.bounds.center, new Vector2(_collider.size.x * (1 + blockingCastDistance), _collider.size.y));
    // }
}
