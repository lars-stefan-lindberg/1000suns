using UnityEngine;

public class Player : MonoBehaviour
{
    public static Player obj;

    [Header("Dependencies")]
    public Rigidbody2D rigidBody;
    private BoxCollider2D _collider;
    public bool hasPowerUp = false;
    public float spawnFreezeDuration = 1.4f;
    private bool _hasCape = false;
    public float _forcePushFlashSpeed = 0.17f;
    public float _shadowJumpFlashSpeed = 0.1f;
    [SerializeField] private Transform _leftAvatarTarget;
    [SerializeField] private Transform _rightAvatarTarget;

    private Animator _animator;
    private PlayerFlash _playerFlash;
    private PlayerChargeFlash _playerChargeFlash;
    private PlayerLightManager _playerLightManager;
    private PlayerContrastFade _playerContrastFade;

    void Awake()
    {
        obj = this;
        _animator = GetComponentInChildren<Animator>();
        _collider = GetComponent<BoxCollider2D>();
        _playerFlash = GetComponentInChildren<PlayerFlash>();
        _playerChargeFlash = GetComponentInChildren<PlayerChargeFlash>();
        _playerLightManager = GetComponentInChildren<PlayerLightManager>();
        _playerContrastFade = GetComponentInChildren<PlayerContrastFade>();
    }

    void OnEnable()
    {
        _animator = GetComponentInChildren<Animator>();
        SetAnimatorLayerAndHasCape(_hasCape);
    }

    public bool GetHasCape() {
        return _hasCape;
    }

    public void ResetAnimator() {
        _animator.Play("main_character_with_cape_idle", 0, 0);
    }

    public void SetStatic() {
        rigidBody.constraints = RigidbodyConstraints2D.FreezePositionX | RigidbodyConstraints2D.FreezePositionY;
        rigidBody.velocity = Vector2.zero;
        rigidBody.bodyType = RigidbodyType2D.Static;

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

    [ContextMenu("PlayGetUpAnimation")]
    public void PlayGetUpAnimation() {
        _animator.SetTrigger("getUp");
        _animator.speed = 0;
    }

    [ContextMenu("PlayToBlobAnimation")] 
    public void PlayToBlobAnimation() {
        _animator.SetTrigger("toBlob");
    }

    public void PlayToShadowTwinAnimation() {
        _animator.SetTrigger("toShadowTwin");
    }

    [ContextMenu("PlayToPlayerAnimation")] 
    public void PlayToPlayerAnimation() {
        _animator.SetTrigger("toPlayer");
    }

    public void PlayPullRoots() {
        _animator.SetTrigger("pullRoots");
    }

    public void PlayForestGlyphTouch() {
        _animator.SetTrigger("touchGlyphStone");
    }

    public void PlayBalanceBeforeCaveIn() {
        _animator.SetTrigger("balanceBeforeCaveIn");
    }

    public void EndPullRoots() {
        _animator.SetTrigger("endPullRoots");
    }

    public void GetOutOfTent() {
        _animator.SetTrigger("getOutOfTent");
    }

    public void StartBeingPulled() {
        _animator.SetBool("isBeingPulled", true);
        _animator.SetTrigger("isBeingPulledTrigger");
    }

    public void StopBeingPulled() {
        _animator.SetBool("isBeingPulled", false);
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
        PlayerMovement.obj.SetIsSpawning(spawnFreezeDuration);
        PlayerMovement.obj.Freeze(spawnFreezeDuration);
        _animator.SetTrigger("spawn");
    }

    public void SetAnimatorLayerAndHasCape(bool hasCape) {
        if(hasCape && hasPowerUp)
            _animator.SetLayerWeight(2, 1);
        else if(hasCape)
            _animator.SetLayerWeight(1, 1);
        else
            _animator.SetLayerWeight(1, 0);
        _hasCape = hasCape;
    }

    public void SetBlackCape() {
        _animator.SetLayerWeight(1, 0);
        _animator.SetLayerWeight(2, 1);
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

    public void ShadowJumpFlash() {
        _playerFlash.FlashFor(0.1f, _shadowJumpFlashSpeed);
    }

    [ContextMenu("Flash")]
    public void FlashFor() {
        FlashFor(5);
        //_playerFlash.StartFlashing();
    }
    public void FlashFor(float duration) {
        _playerFlash.FlashFor(duration, 0.05f);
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
        //_playerChargeFlash.StartFlashing();
    }
    public void EndChargeFlash() {
       // _playerChargeFlash.EndFlashing();
    }

    public void SetCaveStartingCoordinates() {
        transform.position = new Vector2(160f, -63.625f);
    }

    public void SetForestStartingCoordinates() {
        transform.position = new Vector2(-31.125f, -22.875f);
    }

    public void SetCaveStartingCoordinatesCoop() {
        transform.position = new Vector2(157.375f, -93.875f);
    }

    public void PlayerPushLight() {
        //_playerLightManager.IncreaseLightSize();
    }

    public void RestorePlayerPushLight() {
        //_playerLightManager.RestoreLightSize();
    }

    public void FadeOutPlayerLight() {
        //_playerLightManager.FadeOut();
    }

    public void FadeInPlayerLight() {
        //_playerLightManager.FadeIn();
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
