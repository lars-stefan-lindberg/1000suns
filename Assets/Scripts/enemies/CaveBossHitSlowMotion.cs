using System.Collections;
using UnityEngine;

// Slows down time and the music for a sure hit on the cave boss's heart, to heighten the impact.
// Starts when Eli force pushes an orb out of a snap point and CaveBossFight predicts the orb will reach the heart before it
// goes back in. Slow motion eases in shortly after the push, holds until the heart is hit, lingers briefly, then eases out.
// If the orb stops flying without hitting the heart, it eases out right away.
// Physics keeps stepping at the normal real-time rate (fixed delta time is scaled along), so movement stays smooth.
// While the game is paused (time scale 0) the timers stop and the pause menu keeps control of the time scale.
// Put it on the same object as CaveBossFight.
[RequireComponent(typeof(CaveBossFight))]
public class CaveBossHitSlowMotion : MonoBehaviour
{
    private const float NormalTimeScale = 1f;
    private const float NormalMusicPitch = 1f;
    private const float PausedTimeScale = 0f;
    private const float FullWeight = 1f;
    private const float NoWeight = 0f;
    private const float DefaultStartDelay = 0.08f;
    private const float DefaultSlowTimeScale = 0.5f;
    private const float DefaultMusicPitch = 0.8f;
    private const float DefaultEaseInDuration = 0.15f;
    private const float DefaultLingerAfterHitDuration = 0.3f;
    private const float DefaultEaseOutDuration = 0.35f;
    private const float DefaultMaxSlowDuration = 2.5f;

    [Tooltip("Seconds (game time) after the force push hits the orb before the slow motion starts easing in.")]
    [SerializeField, Min(0f)] private float _startDelay = DefaultStartDelay;
    [Tooltip("Time scale at full slow motion (1 = normal speed).")]
    [SerializeField, Range(0.05f, 1f)] private float _slowTimeScale = DefaultSlowTimeScale;
    [Tooltip("Music pitch multiplier at full slow motion. Lower values slow the music down and lower its pitch.")]
    [SerializeField, Range(0.1f, 1f)] private float _musicPitch = DefaultMusicPitch;
    [Tooltip("Real-time seconds to ease into full slow motion.")]
    [SerializeField, Min(0f)] private float _easeInDuration = DefaultEaseInDuration;
    [Tooltip("Real-time seconds the slow motion is held after the heart has been hit, before easing out.")]
    [SerializeField, Min(0f)] private float _lingerAfterHitDuration = DefaultLingerAfterHitDuration;
    [Tooltip("Real-time seconds to ease back to normal speed.")]
    [SerializeField, Min(0f)] private float _easeOutDuration = DefaultEaseOutDuration;
    [Tooltip("Safety limit: real-time seconds after easing in starts, the slow motion eases out even if the heart hasn't been hit.")]
    [SerializeField, Min(0f)] private float _maxSlowDuration = DefaultMaxSlowDuration;

    private CaveBossFight _fight;
    private Coroutine _slowMotionRoutine;
    private CaveBossOrb _trackedOrb;
    private bool _hasHitHeart;
    private bool _hasFlightEnded;
    private bool _isApplied;
    private float _baseFixedDeltaTime;

    private static bool IsGamePaused => Time.timeScale == PausedTimeScale;

    void Awake() {
        _fight = GetComponent<CaveBossFight>();
    }

    void OnEnable() {
        CaveBossOrb.LaunchedFromSnapPoint += OnOrbLaunchedFromSnapPoint;
        CaveBossOrb.FlightEnded += OnOrbFlightEnded;
        _fight.StageCleared += OnStageCleared;
    }

    void OnDisable() {
        CaveBossOrb.LaunchedFromSnapPoint -= OnOrbLaunchedFromSnapPoint;
        CaveBossOrb.FlightEnded -= OnOrbFlightEnded;
        _fight.StageCleared -= OnStageCleared;
        StopSlowMotion();
    }

    private void OnOrbLaunchedFromSnapPoint(CaveBossOrb orb) {
        if (_slowMotionRoutine != null || !_fight.WillOrbHitHeart(orb)) return;
        _trackedOrb = orb;
        _hasHitHeart = false;
        _hasFlightEnded = false;
        _slowMotionRoutine = StartCoroutine(SlowMotion());
    }

    // Raised before the orb's own FlightEnded, so a hit is known when the flight ends
    private void OnStageCleared(int clearedStageIndex) {
        if (_slowMotionRoutine != null) _hasHitHeart = true;
    }

    private void OnOrbFlightEnded(CaveBossOrb orb) {
        if (orb == _trackedOrb) _hasFlightEnded = true;
    }

    private IEnumerator SlowMotion() {
        yield return new WaitForSeconds(_startDelay);
        // Missed during the delay (e.g. a tentacle got in the way), so there's nothing to emphasize
        if (_hasFlightEnded && !_hasHitHeart) {
            _slowMotionRoutine = null;
            RestoreNormalTime();
            yield break;
        }

        _baseFixedDeltaTime = Time.fixedDeltaTime;
        _isApplied = true;
        yield return Ease(NoWeight, FullWeight, _easeInDuration);

        // Holds until the heart is hit, the orb stops without hitting it, or the safety limit is reached
        float heldTime = _easeInDuration;
        while (!_hasHitHeart && !_hasFlightEnded && heldTime < _maxSlowDuration) {
            ApplyWeight(FullWeight);
            if (!IsGamePaused) heldTime += Time.unscaledDeltaTime;
            yield return null;
        }

        if (_hasHitHeart) {
            for (float lingeredTime = 0f; lingeredTime < _lingerAfterHitDuration; lingeredTime += IsGamePaused ? 0f : Time.unscaledDeltaTime) {
                ApplyWeight(FullWeight);
                yield return null;
            }
        }

        yield return Ease(FullWeight, NoWeight, _easeOutDuration);
        _slowMotionRoutine = null;
        RestoreNormalTime();
    }

    // Eases the slow motion weight over real time, with the timer stopped while the game is paused
    private IEnumerator Ease(float fromWeight, float toWeight, float duration) {
        for (float elapsed = 0f; elapsed < duration; elapsed += IsGamePaused ? 0f : Time.unscaledDeltaTime) {
            ApplyWeight(Mathf.Lerp(fromWeight, toWeight, Mathf.SmoothStep(0f, 1f, elapsed / duration)));
            yield return null;
        }
        ApplyWeight(toWeight);
    }

    // 0 = normal speed, 1 = full slow motion. Skipped while paused, so the pause menu keeps its time scale of 0;
    // after resuming (time scale 1) the slow motion is applied again on the next frame
    private void ApplyWeight(float weight) {
        if (IsGamePaused) return;
        float timeScale = Mathf.Lerp(NormalTimeScale, _slowTimeScale, weight);
        Time.timeScale = timeScale;
        Time.fixedDeltaTime = _baseFixedDeltaTime * timeScale;
        if (MusicManager.obj != null) MusicManager.obj.SetPitch(Mathf.Lerp(NormalMusicPitch, _musicPitch, weight));
    }

    // Ends the slow motion right away and restores time and music
    private void StopSlowMotion() {
        if (_slowMotionRoutine != null) {
            StopCoroutine(_slowMotionRoutine);
            _slowMotionRoutine = null;
        }
        RestoreNormalTime();
    }

    // Leaves a paused time scale to the pause menu, which sets it back to 1 on resume
    private void RestoreNormalTime() {
        _trackedOrb = null;
        if (!_isApplied) return;
        _isApplied = false;
        if (!IsGamePaused) Time.timeScale = NormalTimeScale;
        Time.fixedDeltaTime = _baseFixedDeltaTime;
        if (MusicManager.obj != null) MusicManager.obj.SetPitch(NormalMusicPitch);
    }
}
