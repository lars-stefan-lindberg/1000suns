using UnityEngine;

public class PlayerContrastFade : MonoBehaviour
{
    [SerializeField] private float _minContrast = -0.5f;
    [SerializeField] private float _fadeSpeed = 1f;
    
    private SpriteRenderer _spriteRenderer;
    private Material _material;
    private float _originalContrast = 1f;
    private float _targetContrast = 1f;
    private float _activeFadeSpeed = 1f;
    private bool _isFading = false;

    private void Awake() {
        _spriteRenderer = GetComponent<SpriteRenderer>();
        _material = _spriteRenderer.material;
        _originalContrast = _material.GetFloat("_Contrast");
        _activeFadeSpeed = _fadeSpeed;
    }

    private void Update() {
        if (_isFading) {
            float currentContrast = _material.GetFloat("_Contrast");
            float newContrast = Mathf.MoveTowards(currentContrast, _targetContrast, _activeFadeSpeed * Time.deltaTime);
            _material.SetFloat("_Contrast", newContrast);
            
            if (Mathf.Approximately(newContrast, _targetContrast)) {
                _isFading = false;
            }
        }
    }

    /// <summary>Fades the contrast towards the minimum contrast at the configured fade speed.</summary>
    public void StartContrastFade() {
        _targetContrast = _minContrast;
        _activeFadeSpeed = _fadeSpeed;
        _isFading = true;
    }

    /// <summary>
    /// Fades the contrast towards the minimum contrast so that it arrives after the given duration.
    /// Only this fade uses the derived speed; the configured fade speed is unchanged. A duration of 0 or less applies it instantly.
    /// </summary>
    public void StartContrastFade(float durationSeconds) {
        _targetContrast = _minContrast;
        float remainingContrast = Mathf.Abs(_material.GetFloat("_Contrast") - _minContrast);
        if (durationSeconds <= 0f || remainingContrast <= 0f) {
            _material.SetFloat("_Contrast", _minContrast);
            _isFading = false;
            return;
        }
        _activeFadeSpeed = remainingContrast / durationSeconds;
        _isFading = true;
    }

    /// <summary>Fades the contrast back to its original value at the configured fade speed.</summary>
    public void ResetContrast() {
        _targetContrast = _originalContrast;
        _activeFadeSpeed = _fadeSpeed;
        _isFading = true;
    }

    public void SetMinContrast(float minContrast) {
        _minContrast = minContrast;
    }

    public void SetFadeSpeed(float fadeSpeed) {
        _fadeSpeed = fadeSpeed;
    }
}
