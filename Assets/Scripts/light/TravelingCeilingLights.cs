using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Moves a set of Light2Ds horizontally across a room at constant speed, staggered evenly in time
/// (with two lights, the next one starts from the left as the previous one passes the middle).
/// Each light's cycle: travel left -> right while its intensity eases between min and max ->
/// fade out at the right -> jump back to the left while invisible -> fade in -> travel again.
/// Fading the regular intensity also fades the volumetric light, since URP multiplies the two.
/// </summary>
public class TravelingCeilingLights : MonoBehaviour
{
    private const float HiddenIntensity = 0f;
    private const float MinimumSpeed = 0.01f;

    [Header("Lights")]
    [Tooltip("Lights to move. They are staggered evenly over one cycle.")]
    [SerializeField] private Light2D[] _lights;

    [Header("Path (only the X position of the markers is used)")]
    [SerializeField] private Transform _travelStart;
    [SerializeField] private Transform _travelEnd;
    [Tooltip("Constant travel speed in world units per second.")]
    [SerializeField] private float _travelSpeed = 1.5f;

    [Header("Intensity (regular, not volumetric)")]
    [SerializeField] private float _minIntensity = 4f;
    [SerializeField] private float _maxIntensity = 12.87f;
    [Tooltip("Blend from min (0) to max (1) intensity over travel progress (0 = left, 1 = right).")]
    [SerializeField] private AnimationCurve _intensityOverTravel = new AnimationCurve(
        new Keyframe(0f, 0f, 0f, 0f),
        new Keyframe(0.5f, 1f, 0f, 0f),
        new Keyframe(1f, 0f, 0f, 0f));

    [Header("Fades")]
    [Tooltip("Seconds to fade in from 0 at the left before travelling.")]
    [SerializeField] private float _fadeInDuration = 2f;
    [Tooltip("Seconds to fade out to 0 at the right after travelling.")]
    [SerializeField] private float _fadeOutDuration = 2f;

    private float _enabledTime;

    private void OnEnable() {
        _enabledTime = Time.time;
        UpdateLights();
    }

    private void Update() {
        UpdateLights();
    }

    private void UpdateLights() {
        if (_lights == null || _lights.Length == 0 || _travelStart == null || _travelEnd == null) {
            return;
        }

        float travelDuration = Mathf.Abs(_travelEnd.position.x - _travelStart.position.x) / Mathf.Max(MinimumSpeed, _travelSpeed);
        float fadeIn = Mathf.Max(0f, _fadeInDuration);
        float fadeOut = Mathf.Max(0f, _fadeOutDuration);
        float cycleDuration = fadeIn + travelDuration + fadeOut;
        float staggerDuration = cycleDuration / _lights.Length;
        float elapsed = Time.time - _enabledTime;

        for (int i = 0; i < _lights.Length; i++) {
            if (_lights[i] == null) {
                continue;
            }

            // The first light starts already faded in at the left; later lights wait for their stagger slot and fade in.
            float lightTime = elapsed + fadeIn - i * staggerDuration;
            if (lightTime < 0f) {
                SetLightState(_lights[i], 0f, HiddenIntensity);
                continue;
            }
            EvaluateCycle(lightTime % cycleDuration, fadeIn, travelDuration, fadeOut, out float progress, out float intensity);
            SetLightState(_lights[i], progress, intensity);
        }
    }

    /// <summary>Returns the travel progress (0..1) and intensity for a time inside one cycle.</summary>
    private void EvaluateCycle(float cycleTime, float fadeIn, float travelDuration, float fadeOut, out float progress, out float intensity) {
        if (cycleTime < fadeIn) {
            progress = 0f;
            intensity = IntensityAt(0f) * Mathf.SmoothStep(0f, 1f, cycleTime / fadeIn);
            return;
        }

        float travelTime = cycleTime - fadeIn;
        if (travelTime < travelDuration) {
            progress = travelDuration > 0f ? travelTime / travelDuration : 1f;
            intensity = IntensityAt(progress);
            return;
        }

        float fadeOutTime = travelTime - travelDuration;
        progress = 1f;
        intensity = fadeOut > 0f ? IntensityAt(1f) * Mathf.SmoothStep(1f, 0f, fadeOutTime / fadeOut) : HiddenIntensity;
    }

    private float IntensityAt(float progress) {
        return Mathf.Lerp(_minIntensity, _maxIntensity, _intensityOverTravel.Evaluate(progress));
    }

    private void SetLightState(Light2D light, float progress, float intensity) {
        Vector3 position = light.transform.position;
        position.x = Mathf.Lerp(_travelStart.position.x, _travelEnd.position.x, progress);
        light.transform.position = position;
        light.intensity = intensity;
    }

    private void OnDrawGizmosSelected() {
        if (_travelStart == null || _travelEnd == null) {
            return;
        }
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(_travelStart.position, _travelEnd.position);
    }
}
