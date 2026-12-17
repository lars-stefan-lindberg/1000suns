using UnityEngine;

public class ShadowTwinPlayer : MonoBehaviour
{
    public static ShadowTwinPlayer obj;

    [Header("Dependencies")]
    public Rigidbody2D rigidBody;
    private BoxCollider2D _collider;
    public bool hasPowerUp = false;
    public float spawnFreezeDuration = 1.4f;
    public float _forcePushFlashSpeed = 0.17f;
    [SerializeField] private Transform _leftAvatarTarget;
    [SerializeField] private Transform _rightAvatarTarget;
    private bool _hasCrown = false;
    private float _defaultGravity;

    private Animator _animator;
    private PlayerFlash _playerFlash;
    private DeeLightManager _deeLightManager;
    private PlayerContrastFade _playerContrastFade;

    void Awake()
    {
        obj = this;
        _animator = GetComponentInChildren<Animator>();
        _collider = GetComponent<BoxCollider2D>();
        _playerFlash = GetComponentInChildren<PlayerFlash>();
        _deeLightManager = GetComponentInChildren<DeeLightManager>();
        _playerContrastFade = GetComponentInChildren<PlayerContrastFade>();
        _defaultGravity = rigidBody.gravityScale;
    }

    void OnEnable()
    {
        _animator = GetComponentInChildren<Animator>();
        SetAnimatorLayerAndHasCrown(_hasCrown);
    }

    public bool GetHasCrown() {
        return _hasCrown;
    }

    public void ResetAnimator() {
        _animator.Play("main_character_with_cape_idle", 0, 0);
    }

    public void SetStatic() {
        rigidBody.constraints = RigidbodyConstraints2D.FreezePositionX | RigidbodyConstraints2D.FreezePositionY;
        rigidBody.velocity = Vector2.zero;
        rigidBody.bodyType = RigidbodyType2D.Static;
    }

    public void ResetGravity() {
        rigidBody.gravityScale = _defaultGravity;
    }

    public void DisableGravity() {
        rigidBody.gravityScale = 0;
    }

    public void PlayGenericDeathAnimation() {
        rigidBody.bodyType = RigidbodyType2D.Static;
        _collider.enabled = false;
        _animator.SetTrigger("genericDeath");
    }

    public void PlayShadowDeathAnimation() {
        rigidBody.bodyType = RigidbodyType2D.Static;
        _collider.enabled = false;
        _animator.SetTrigger("shadowDeath");
    }

    public void PlayToTwinAnimation() {
        _animator.SetTrigger("toTwin");
    }

    public void PlayToTwinBlobAnimation() {
        _animator.SetTrigger("toTwinBlob");
    }    
    
    public void PlayToPlayerAnimation() {
        _animator.SetTrigger("toPlayer");
    }

    public void StartBeingPulled() {
        _animator.SetBool("isBeingPulled", true);
        _animator.SetTrigger("isBeingPulledTrigger");
    }

    public void StopBeingPulled() {
        _animator.SetBool("isBeingPulled", false);
    }

    [ContextMenu("PlayGetUpAnimation")]
    public void PlayGetUpAnimation() {
        _animator.SetTrigger("getUp");
        _animator.speed = 0;
    }

    [ContextMenu("StartAnimator")]
    public void StartAnimator() {
        _animator.speed = 1;
    }

    public void SetAnimatorSpeed(float speed) {
        _animator.speed = speed;
    }

    public void PlaySpawn() {
        if(rigidBody.bodyType != RigidbodyType2D.Static) {
            rigidBody.velocity = Vector2.zero;
        }
        rigidBody.bodyType = RigidbodyType2D.Dynamic;
        _collider.enabled = true;
        ShadowTwinMovement.obj.SetIsSpawning(spawnFreezeDuration);
        ShadowTwinMovement.obj.Freeze(spawnFreezeDuration);
        _animator.SetTrigger("spawn");
    }

    public void SetAnimatorLayerAndHasCrown(bool hasCrown) {
        if(hasCrown && hasPowerUp)
            _animator.SetLayerWeight(2, 1);
        else if(hasCrown)
            _animator.SetLayerWeight(1, 1);
        else
            _animator.SetLayerWeight(1, 0);
        _hasCrown = hasCrown;
    }

    public void SetBlackCape() {
        _animator.SetLayerWeight(1, 0);
        _animator.SetLayerWeight(2, 1);
    }

    public void PlayBreathingOnKnees() {
        _animator.SetBool("isBreathingOnKnees", true);
    }

    public void PlayGetUp() {
        _animator.SetBool("isBreathingOnKnees", false);
    }

    public void PlayLookUp() {
        _animator.SetTrigger("lookUp");
    }

    public void PlayReachUpwards() {
        _animator.SetTrigger("reachUpwards");
    }

    public void PlayFallToTheGround() {
        _animator.SetTrigger("fallToTheGround");
    }


    public void SetHasPowerUp(bool _hasPowerUp) {
        if(_hasPowerUp) {
            _animator.SetLayerWeight(1, 0);
            _animator.SetLayerWeight(2, 1);
            //Flash animation
            _playerFlash.FlashOnce();
        } else {
            _animator.SetLayerWeight(1, 1);
            _animator.SetLayerWeight(2, 0);
        }
        hasPowerUp = _hasPowerUp;
    }

    public void FlashOnce() {
        _playerFlash.FlashOnce();
    }

    [ContextMenu("Force push flash")]
    public void ForcePushFlash() {
        _playerFlash.FlashFor(0.1f, _forcePushFlashSpeed);
    }

    [ContextMenu("Flash")]
    public void FlashFor() {
        FlashFor(5);
    }
    public void FlashFor(float duration) {
        _playerFlash.FlashFor(duration, 0.05f);
    }

    public void FlashFor(float duration, float flashSpeed) {
        _playerFlash.FlashFor(duration, flashSpeed);
    }

    public void AbortFlash() {
        _playerFlash.AbortFlash();
    }

    public void StartFullyChargedVfx() {
        _playerFlash.StartFullyChargedVfx();
    }
    public void EndFullyChargedVfx() {
        _playerFlash.EndFullyChargedVfx();
    }

    //Not sure about this flashing effect when charging, so leaving it out for now
    public void StartChargeFlash() {
        _playerFlash.ChargeFlash();
    }

    public void SetCaveStartingCoordinates() {
        transform.position = new Vector2(174f, -67.875f);
    }

    public void SetCaveStartingCoordinatesCoop() {
        transform.position = new Vector2(166.375f, -92.875f);
    }

    public void PlayerPullLight() {
        _deeLightManager.IncreaseLightSize();
    }

    public void RestorePlayerPullLight() {
        _deeLightManager.RestoreLightSize();
    }

    public void FadeOutPlayerLight() {
        _deeLightManager.FadeOut();
    }

    public void FadeInPlayerLight() {
        _deeLightManager.FadeIn();
    }

    void OnDestroy()
    {
        obj = null; 
    }

    public float GetColliderHeight()
    {
        if (_collider == null)
            return 0f;
            
        return _collider.bounds.size.y;
    }

    public void StartContrastFade() {
        if (_playerContrastFade != null) {
            _playerContrastFade.StartContrastFade();
        }
    }

    /// <summary>Fades the sprite's contrast to its minimum so that it arrives after the given duration.</summary>
    public void StartContrastFade(float durationSeconds) {
        if (_playerContrastFade != null) {
            _playerContrastFade.StartContrastFade(durationSeconds);
        }
    }

    public void ResetContrast() {
        if (_playerContrastFade != null) {
            _playerContrastFade.ResetContrast();
        }
    }

    public Transform GetLeftAvatarTarget() {
        return _leftAvatarTarget;
    }

    public Transform GetRightAvatarTarget() {
        return _rightAvatarTarget;
    }
}
