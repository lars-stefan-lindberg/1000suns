using System;
using System.Collections;
using DG.Tweening;
using FunkyCode;
using UnityEngine;
using Random = UnityEngine.Random;

// The cave boss's weak spot, driven by CaveBossFight. Hides deep inside the body (Hidden Depth to the left of an exposure
// position, where the body sprite covers it). While the cycle runs, it first moves into line with the next exposure
// position while still hidden, then slides straight out horizontally, stays out for a moment and slides straight back in.
// While any part of it is out of its hiding spot the hitbox and kill trigger are on. Whether an orb hits the heart or
// bounces off the body is decided by which collider the orb touches first, so the heart counts as hit as long as its
// front sticks out of the body collider (keep that collider on the visible edge of the body).
// A backdrop body part loosely follows it, lagging a bit behind, keeping its scene offset from the heart.
// If an orb is locked into the snap point paired with the current exposure position (same height, beam showing),
// the exposure is extended once.
// Setup: put this on the heart object (sprite + trigger collider on a layer the orbs collide with, e.g. Enemies),
// sorted behind the body sprite. Make heart and backdrop children of the boss's shaking visual so hits shake them.
public class CaveBossHeart : MonoBehaviour
{
    [Serializable]
    public class ExposurePosition {
        [Tooltip("Where the heart comes out to.")]
        public Transform point;
        [Tooltip("Optional. Snap point at the same height. While an orb is locked there, the exposure here is extended once.")]
        public MagicOrbSnapPoint alignedSnapPoint;
    }

    // Per stage timing, set up in CaveBossFight's stages
    [Serializable]
    public class ExposureSettings {
        [Tooltip("Seconds the heart stays hidden before coming out, picked randomly per exposure. " +
                 "Includes moving into line with the next position.")]
        [Min(0f)] public float minHiddenDuration = DefaultMinHiddenDuration;
        [Min(0f)] public float maxHiddenDuration = DefaultMaxHiddenDuration;
        [Tooltip("Seconds the heart stays out, picked randomly per exposure.")]
        [Min(0.1f)] public float minExposedDuration = DefaultMinExposedDuration;
        [Min(0.1f)] public float maxExposedDuration = DefaultMaxExposedDuration;
        [Tooltip("Seconds added to the exposure, once per exposure, while an orb is locked into the aligned snap point.")]
        [Min(0f)] public float alignedOrbExtension = DefaultAlignedOrbExtension;

        public float GetHiddenDuration() => Random.Range(Mathf.Min(minHiddenDuration, maxHiddenDuration), Mathf.Max(minHiddenDuration, maxHiddenDuration));
        public float GetExposedDuration() => Random.Range(Mathf.Min(minExposedDuration, maxExposedDuration), Mathf.Max(minExposedDuration, maxExposedDuration));
    }

    private const float DefaultMinHiddenDuration = 3f;
    private const float DefaultMaxHiddenDuration = 5f;
    private const float DefaultMinExposedDuration = 3f;
    private const float DefaultMaxExposedDuration = 4f;
    private const float DefaultAlignedOrbExtension = 1.5f;
    private const float DefaultHiddenDepth = 6f;
    private const float DefaultRepositionMoveDuration = 0.6f;
    private const float DefaultExposeMoveDuration = 0.45f;
    private const float DefaultRetreatMoveDuration = 0.35f;
    private const float DefaultBackdropSmoothTime = 0.18f;
    private const float MinMoveDuration = 0.01f;
    // Exposure amount (0 = hidden, 1 = fully out) above which the heart counts as out
    private const float OutThreshold = 0.001f;
    private const int NoPosition = -1;

    [Header("Positions")]
    [SerializeField] private ExposurePosition[] _exposurePositions;
    [Tooltip("When on, the heart never comes out at the same position twice in a row.")]
    [SerializeField] private bool _avoidRepeatingPosition = true;
    [Tooltip("Distance (units) to the left of an exposure position where the heart hides. Far enough that the body " +
             "covers the heart and the backdrop completely.")]
    [SerializeField, Min(0f)] private float _hiddenDepth = DefaultHiddenDepth;

    [Header("Colliders")]
    [Tooltip("Trigger collider the orbs have to hit. On while the heart is out of its hiding spot.")]
    [SerializeField] private Collider2D _hitbox;
    [Tooltip("Trigger collider of a KillTrigger (child, e.g. on HazardTrigger). On while the heart is out of its hiding spot.")]
    [SerializeField] private Collider2D _killTrigger;

    [Header("Movement")]
    [Tooltip("Seconds to move into line with the next exposure position while hidden.")]
    [SerializeField, Min(MinMoveDuration)] private float _repositionMoveDuration = DefaultRepositionMoveDuration;
    [SerializeField] private Ease _repositionEase = Ease.InOutSine;
    [SerializeField, Min(MinMoveDuration)] private float _exposeMoveDuration = DefaultExposeMoveDuration;
    [SerializeField] private Ease _exposeEase = Ease.OutBack;
    [SerializeField, Min(MinMoveDuration)] private float _retreatMoveDuration = DefaultRetreatMoveDuration;
    [SerializeField] private Ease _retreatEase = Ease.InCubic;

    [Header("Backdrop")]
    [Tooltip("Body part that loosely follows the heart as a backdrop. Optional.")]
    [SerializeField] private Transform _backdrop;
    [Tooltip("Roughly how long (seconds) the backdrop lags behind the heart. Higher = looser.")]
    [SerializeField, Min(0.01f)] private float _backdropSmoothTime = DefaultBackdropSmoothTime;

    [Header("Light")]
    [Tooltip("Optional. Faded out while the heart is inside the body so its glow doesn't give it away.")]
    [SerializeField] private LightSprite2D _light;

    private Vector3 _backdropOffset;
    private Vector3 _backdropVelocity;
    private float _lightAlpha;
    private Coroutine _cycleRoutine;
    private Tween _moveTween;
    private int _lastPositionIndex = NoPosition;
    // Hiding spot and exposed spot of the current position, in the heart's parent space
    private Vector3 _hiddenLocalPosition;
    private Vector3 _exposedLocalPosition;
    // From the moment the heart starts coming out until it starts going back in
    private bool _isComingOutOrOut;
    // Game time (Time.time) the heart is fully out, and the time it starts going back in, for the current exposure
    private float _fullyOutTime;
    private float _retreatStartTime;

    /// <summary>True while any part of the heart is out of its hiding spot. Hits still need the front to be outside the body collider.</summary>
    public bool IsHittable => _hitbox != null && _hitbox.enabled;

    void Awake() {
        if (_backdrop != null) _backdropOffset = ToBackdropSpace(transform.position) - _backdrop.localPosition;
        if (_light != null) _lightAlpha = _light.color.a;
        StartHiddenAtClosestPosition();
    }

    void OnDisable() {
        EndExposureCycle();
    }

    void OnDestroy() {
        _moveTween?.Kill();
    }

    // After the heart's tween has moved it this frame, so the backdrop and colliders match the new position
    void LateUpdate() {
        float exposure = GetExposureAmount();
        SetCollidersEnabled(exposure > OutThreshold);
        if (_light != null) {
            Color color = _light.color;
            color.a = _lightAlpha * exposure;
            _light.color = color;
        }
        if (_backdrop != null) {
            Vector3 target = ToBackdropSpace(transform.position) - _backdropOffset;
            target.z = _backdrop.localPosition.z;
            _backdrop.localPosition = Vector3.SmoothDamp(_backdrop.localPosition, target, ref _backdropVelocity, _backdropSmoothTime);
        }
    }

    /// <summary>
    /// Starts (or restarts) the hide-expose cycle with the given timing. The heart first stays hidden for a moment.
    /// </summary>
    public void BeginExposureCycle(ExposureSettings settings) {
        if (_cycleRoutine != null) StopCoroutine(_cycleRoutine);
        _isComingOutOrOut = false;
        _cycleRoutine = StartCoroutine(ExposureCycle(settings));
    }

    /// <summary>
    /// Stops the cycle and sends the heart straight back into its hiding spot, e.g. when it's hit.
    /// </summary>
    public void EndExposureCycle() {
        if (_cycleRoutine != null) {
            StopCoroutine(_cycleRoutine);
            _cycleRoutine = null;
        }
        _isComingOutOrOut = false;
        MoveTo(_hiddenLocalPosition, _retreatMoveDuration, _retreatEase);
    }

    /// <summary>
    /// True if the hitbox is active and overlaps the collider, e.g. an orb that touched the body and the heart at once.
    /// </summary>
    public bool IsOverlappingHitbox(Collider2D other) {
        if (!IsHittable || other == null || !other.enabled) return false;
        ColliderDistance2D distance = _hitbox.Distance(other);
        return distance.isValid && distance.isOverlapped;
    }

    /// <summary>True if the collider is the heart's hitbox.</summary>
    public bool IsHitbox(Collider2D other) => _hitbox != null && other == _hitbox;

    private IEnumerator ExposureCycle(ExposureSettings settings) {
        if (_exposurePositions == null || _exposurePositions.Length == 0) {
            Debug.LogError("CaveBossHeart: no exposure positions set.", this);
            yield break;
        }
        while (true) {
            float hiddenEndTime = Time.time + settings.GetHiddenDuration();
            // Lines up with the next position while still hidden, so coming out and going back in are purely horizontal
            ExposurePosition position = _exposurePositions[PickPositionIndex()];
            SetCurrentPosition(position);
            yield return MoveTo(_hiddenLocalPosition, _repositionMoveDuration, _repositionEase);
            while (Time.time < hiddenEndTime)
                yield return null;

            // The exposure time counts from the moment the heart starts coming out, so the retreat time is known up front
            _isComingOutOrOut = true;
            _fullyOutTime = Time.time + _exposeMoveDuration;
            _retreatStartTime = _fullyOutTime + settings.GetExposedDuration();
            bool isExtended = false;
            Tween exposeTween = MoveTween(_exposedLocalPosition, _exposeMoveDuration, _exposeEase);
            while (Time.time < _retreatStartTime || exposeTween.IsActive()) {
                if (!isExtended && IsAlignedOrbLocked(position)) {
                    _retreatStartTime += settings.alignedOrbExtension;
                    isExtended = true;
                }
                yield return null;
            }

            _isComingOutOrOut = false;
            yield return MoveTo(_hiddenLocalPosition, _retreatMoveDuration, _retreatEase);
        }
    }

    /// <summary>
    /// While the heart is coming out or out (before it starts going back in), returns the seconds (game time) until it
    /// starts going back in and until it's fully out (0 if it already is). False while it's hidden or going back in.
    /// </summary>
    public bool TryGetExposureTiming(out float secondsUntilRetreat, out float secondsUntilFullyOut) {
        secondsUntilRetreat = Mathf.Max(0f, _retreatStartTime - Time.time);
        secondsUntilFullyOut = Mathf.Max(0f, _fullyOutTime - Time.time);
        return _isComingOutOrOut;
    }

    /// <summary>
    /// Where the hitbox will be once the heart is fully out: the X of its edge facing an orb that flies in the given
    /// direction (-1 left, 1 right) and its vertical range. False while the hitbox is off (heart hidden).
    /// </summary>
    public bool TryGetExposedHitboxFront(int approachDirection, out float frontX, out float minY, out float maxY) {
        frontX = minY = maxY = 0f;
        if (!IsHittable) return false;
        Bounds hitboxBounds = _hitbox.bounds;
        float remainingMoveX = ToWorldSpace(_exposedLocalPosition).x - transform.position.x;
        frontX = (approachDirection < 0 ? hitboxBounds.max.x : hitboxBounds.min.x) + remainingMoveX;
        minY = hitboxBounds.min.y;
        maxY = hitboxBounds.max.y;
        return true;
    }

    /// <summary>
    /// While the heart is shown (coming out, out or going back in), returns the world height of its current exposure
    /// position. False while it's fully hidden.
    /// </summary>
    public bool TryGetShownHeight(out float height) {
        height = ToWorldSpace(_exposedLocalPosition).y;
        return _isComingOutOrOut || IsHittable;
    }

    // Places heart and backdrop in the hiding spot of the position closest to the heart's scene height
    private void StartHiddenAtClosestPosition() {
        if (_exposurePositions == null || _exposurePositions.Length == 0) return;
        ExposurePosition closest = null;
        float closestDistance = float.MaxValue;
        foreach (var position in _exposurePositions) {
            if (position.point == null) continue;
            float distance = Mathf.Abs(position.point.position.y - transform.position.y);
            if (distance < closestDistance) {
                closest = position;
                closestDistance = distance;
            }
        }
        if (closest == null) return;
        SetCurrentPosition(closest);
        transform.localPosition = _hiddenLocalPosition;
        if (_backdrop != null) {
            Vector3 backdropPosition = ToBackdropSpace(transform.position) - _backdropOffset;
            backdropPosition.z = _backdrop.localPosition.z;
            _backdrop.localPosition = backdropPosition;
        }
        SetCollidersEnabled(false);
    }

    private void SetCurrentPosition(ExposurePosition position) {
        _exposedLocalPosition = ToHeartSpace(position.point.position);
        _hiddenLocalPosition = ToHeartSpace(position.point.position + Vector3.left * _hiddenDepth);
    }

    // 0 at the hiding spot, 1 at the exposed spot, measured horizontally
    private float GetExposureAmount() {
        if (Mathf.Approximately(_exposedLocalPosition.x, _hiddenLocalPosition.x)) return 0f;
        return Mathf.Clamp01(Mathf.InverseLerp(_hiddenLocalPosition.x, _exposedLocalPosition.x, transform.localPosition.x));
    }

    private static bool IsAlignedOrbLocked(ExposurePosition position) {
        return position.alignedSnapPoint != null && position.alignedSnapPoint.IsOrbLocked;
    }

    private int PickPositionIndex() {
        int count = _exposurePositions.Length;
        if (!_avoidRepeatingPosition || count < 2 || _lastPositionIndex == NoPosition) {
            _lastPositionIndex = Random.Range(0, count);
            return _lastPositionIndex;
        }
        // Picks from the other positions only
        int index = Random.Range(0, count - 1);
        if (index >= _lastPositionIndex) index++;
        _lastPositionIndex = index;
        return index;
    }

    private YieldInstruction MoveTo(Vector3 localPosition, float duration, Ease ease) {
        return MoveTween(localPosition, duration, ease).WaitForCompletion();
    }

    private Tween MoveTween(Vector3 localPosition, float duration, Ease ease) {
        _moveTween?.Kill();
        localPosition.z = transform.localPosition.z;
        _moveTween = transform.DOLocalMove(localPosition, duration).SetEase(ease);
        return _moveTween;
    }

    private Vector3 ToWorldSpace(Vector3 localPosition) {
        return transform.parent != null ? transform.parent.TransformPoint(localPosition) : localPosition;
    }

    private void SetCollidersEnabled(bool isEnabled) {
        if (_hitbox != null && _hitbox.enabled != isEnabled) _hitbox.enabled = isEnabled;
        if (_killTrigger != null && _killTrigger.enabled != isEnabled) _killTrigger.enabled = isEnabled;
    }

    private Vector3 ToHeartSpace(Vector3 worldPosition) {
        return transform.parent != null ? transform.parent.InverseTransformPoint(worldPosition) : worldPosition;
    }

    private Vector3 ToBackdropSpace(Vector3 worldPosition) {
        return _backdrop.parent != null ? _backdrop.parent.InverseTransformPoint(worldPosition) : worldPosition;
    }
}
