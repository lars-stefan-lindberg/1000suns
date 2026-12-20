using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Drives a URP Light2D ceiling light beam through a repeating cycle:
/// hidden at its origin -> new random thickness -> eased fade in while wandering left or right ->
/// eased fade out -> snap back to origin while invisible -> random hidden pause -> repeat.
/// Both the regular and the volumetric Light2D intensity fade together.
/// </summary>
[RequireComponent(typeof(Light2D))]
public class DynamicCeilingLightBeam : MonoBehaviour
{
    private const float HiddenFadeAmount = 0f;
    private const float LeftDirection = -1f;
    private const float RightDirection = 1f;
    private const float CoinFlipThreshold = 0.5f;
    private const float MinimumWanderSpeed = 0.0001f;

    [Header("Intensity")]
    [Tooltip("Volumetric intensity of the Light2D when the beam is fully eased in.")]
    [SerializeField] private float _fullVolumeIntensity = 0.02f;
    [Tooltip("Regular Light2D intensity when the beam is fully eased in. Fades together with the volumetric intensity.")]
    [SerializeField] private float _fullLightIntensity = 1f;
    [Tooltip("Seconds it takes to ease the beam in. Lower is faster.")]
    [SerializeField] private float _fadeInDuration = 2f;
    [Tooltip("Seconds it takes to ease the beam out. Lower is faster.")]
    [SerializeField] private float _fadeOutDuration = 2f;

    [Header("Thickness (local X scale)")]
    [SerializeField] private float _minThickness = 0.2f;
    [SerializeField] private float _maxThickness = 0.5f;

    [Header("Wander")]
    [Tooltip("Minimum horizontal distance (local units) the beam drifts during one cycle.")]
    [SerializeField] private float _minWanderDistance = 0.3f;
    [Tooltip("Maximum horizontal distance (local units) the beam drifts during one cycle.")]
    [SerializeField] private float _maxWanderDistance = 1f;
    [Tooltip("Minimum drift speed in units per second. Together with distance this sets the visible duration.")]
    [SerializeField] private float _minWanderSpeed = 0.1f;
    [Tooltip("Maximum drift speed in units per second. Together with distance this sets the visible duration.")]
    [SerializeField] private float _maxWanderSpeed = 0.2f;

    [Header("Timing")]
    [Tooltip("Minimum seconds the beam stays invisible at its origin between cycles.")]
    [SerializeField] private float _minHiddenDuration = 1f;
    [Tooltip("Maximum seconds the beam stays invisible at its origin between cycles.")]
    [SerializeField] private float _maxHiddenDuration = 3f;
    [Tooltip("The first cycle starts after a random delay between 0 and this value, so beams don't sync up.")]
    [SerializeField] private float _maxStartOffset = 4f;

    private Light2D _light;
    private Vector3 _originLocalPosition;
    private Coroutine _cycleRoutine;

    private void Awake() {
        _light = GetComponent<Light2D>();
        _originLocalPosition = transform.localPosition;
        ResetToHiddenOrigin();
    }

    private void OnEnable() {
        ResetToHiddenOrigin();
        _cycleRoutine = StartCoroutine(RunCycles());
    }

    private void OnDisable() {
        if (_cycleRoutine != null) {
            StopCoroutine(_cycleRoutine);
            _cycleRoutine = null;
        }
        ResetToHiddenOrigin();
    }

    private IEnumerator RunCycles() {
        yield return WaitForSeconds(Random.Range(0f, Mathf.Max(0f, _maxStartOffset)));

        while (true) {
            yield return RunSingleCycle();
            ResetToHiddenOrigin();
            yield return WaitForSeconds(RandomRangeOrdered(_minHiddenDuration, _maxHiddenDuration));
        }
    }

    private IEnumerator RunSingleCycle() {
        ApplyThickness(RandomRangeOrdered(_minThickness, _maxThickness));

        float direction = Random.value < CoinFlipThreshold ? LeftDirection : RightDirection;
        float wanderDistance = RandomRangeOrdered(_minWanderDistance, _maxWanderDistance);
        float wanderSpeed = Mathf.Max(MinimumWanderSpeed, RandomRangeOrdered(_minWanderSpeed, _maxWanderSpeed));
        float visibleDuration = wanderDistance / wanderSpeed;

        // If the wander is shorter than both fades combined, shrink the fades proportionally so they still fit.
        float fadeIn = Mathf.Max(0f, _fadeInDuration);
        float fadeOut = Mathf.Max(0f, _fadeOutDuration);
        float totalFadeDuration = fadeIn + fadeOut;
        if (totalFadeDuration > visibleDuration && totalFadeDuration > 0f) {
            float fadeScale = visibleDuration / totalFadeDuration;
            fadeIn *= fadeScale;
            fadeOut *= fadeScale;
        }
        float fadeOutStartTime = visibleDuration - fadeOut;

        float elapsed = 0f;
        while (elapsed < visibleDuration) {
            elapsed += Time.deltaTime;
            float clampedElapsed = Mathf.Min(elapsed, visibleDuration);

            float offsetX = direction * wanderSpeed * clampedElapsed;
            transform.localPosition = _originLocalPosition + new Vector3(offsetX, 0f, 0f);

            ApplyFade(EvaluateFade(clampedElapsed, fadeIn, fadeOutStartTime, fadeOut));
            yield return null;
        }
    }

    /// <summary>Returns the eased 0..1 fade multiplier for the given time inside a visible phase.</summary>
    private static float EvaluateFade(float time, float fadeInDuration, float fadeOutStartTime, float fadeOutDuration) {
        if (time < fadeInDuration) {
            return Mathf.SmoothStep(0f, 1f, time / fadeInDuration);
        }
        if (time > fadeOutStartTime && fadeOutDuration > 0f) {
            return Mathf.SmoothStep(1f, 0f, (time - fadeOutStartTime) / fadeOutDuration);
        }
        return 1f;
    }

    private void ApplyThickness(float thickness) {
        Vector3 scale = transform.localScale;
        scale.x = thickness;
        transform.localScale = scale;
    }

    private void ResetToHiddenOrigin() {
        if (_light == null) {
            return;
        }
        ApplyFade(HiddenFadeAmount);
        transform.localPosition = _originLocalPosition;
    }

    /// <summary>Scales both the regular and the volumetric Light2D intensity by the given 0..1 fade amount.</summary>
    private void ApplyFade(float fadeAmount) {
        _light.intensity = _fullLightIntensity * fadeAmount;
        _light.volumeIntensity = _fullVolumeIntensity * fadeAmount;
    }

    private static IEnumerator WaitForSeconds(float seconds) {
        float remaining = seconds;
        while (remaining > 0f) {
            remaining -= Time.deltaTime;
            yield return null;
        }
    }

    private static float RandomRangeOrdered(float a, float b) {
        return Random.Range(Mathf.Min(a, b), Mathf.Max(a, b));
    }
}
