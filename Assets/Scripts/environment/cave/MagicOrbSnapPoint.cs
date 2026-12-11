using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

// A point the magical orb (CaveBossOrb) snaps to, so it's easy to line up for a shot at the boss.
// A released orb inside the release radius slowly gravitates here and locks into place. A held orb inside the (usually
// smaller) held snap radius snaps here for a moment, then Dee can keep dragging it.
// While an orb is locked here, the beam points horizontally left into the boss's body.
// Setup: place the object where the orb should lock. Optionally assign a beam SpriteRenderer (a child, ideally with
// Draw Mode Tiled or Sliced) and the beam target (e.g. the boss body). The beam is stretched left to the target's X.
public class MagicOrbSnapPoint : MonoBehaviour
{
    private const float DefaultReleaseRadius = 1.75f;
    private const float DefaultHeldSnapRadius = 1f;
    private const float MinBeamLength = 0.01f;
    private const int GizmoCircleSegments = 32;
    private static readonly Color ReleaseRadiusGizmoColor = Color.yellow;
    private static readonly Color HeldSnapRadiusGizmoColor = new Color(1f, 0.5f, 0f);

    [Tooltip("A released orb inside this radius (units) slowly gravitates to this point and locks into place.")]
    [FormerlySerializedAs("_radius")]
    [SerializeField, Min(0f)] private float _releaseRadius = DefaultReleaseRadius;
    [Tooltip("An orb Dee is holding snaps to this point for a moment when it gets within this radius (units). " +
             "Usually smaller than the release radius, so dragging past the point doesn't catch the orb too early.")]
    [SerializeField, Min(0f)] private float _heldSnapRadius = DefaultHeldSnapRadius;

    [Header("Beam")]
    [Tooltip("Shown while an orb is locked here, stretched horizontally to the left from this point to the beam target's X. " +
             "Draw the sprite with the orb end on the right. With Draw Mode Tiled or Sliced the width is set to the length, otherwise the X scale is.")]
    [SerializeField] private SpriteRenderer _beam;
    [Tooltip("What the beam reaches, e.g. the boss body. Only its X is used. The beam is hidden while the target is inactive or not to the left.")]
    [SerializeField] private Transform _beamTarget;

    private static readonly List<MagicOrbSnapPoint> _snapPoints = new List<MagicOrbSnapPoint>();

    private bool _isBeamActive;

    public Vector2 Position => transform.position;

    /// <summary>
    /// True while an orb is locked into this point (the beam is switched on by the orb).
    /// </summary>
    public bool IsOrbLocked => _isBeamActive;

    /// <summary>
    /// Returns the closest enabled snap point whose release radius contains the position, or null if there's none.
    /// </summary>
    public static MagicOrbSnapPoint FindClosestInReleaseRange(Vector2 position) {
        return FindClosest(position, snapPoint => snapPoint._releaseRadius);
    }

    /// <summary>
    /// Returns the closest enabled snap point whose held snap radius contains the position, or null if there's none.
    /// </summary>
    public static MagicOrbSnapPoint FindClosestInHeldSnapRange(Vector2 position) {
        return FindClosest(position, snapPoint => snapPoint._heldSnapRadius);
    }

    private static MagicOrbSnapPoint FindClosest(Vector2 position, Func<MagicOrbSnapPoint, float> getRadius) {
        MagicOrbSnapPoint closest = null;
        float closestDistance = float.MaxValue;
        foreach (var snapPoint in _snapPoints) {
            float distance = Vector2.Distance(position, snapPoint.Position);
            if (distance <= getRadius(snapPoint) && distance < closestDistance) {
                closest = snapPoint;
                closestDistance = distance;
            }
        }
        return closest;
    }

    /// <summary>
    /// True if the position is within the held snap radius times the multiplier.
    /// </summary>
    public bool IsInHeldSnapRange(Vector2 position, float radiusMultiplier) {
        return Vector2.Distance(position, Position) <= _heldSnapRadius * radiusMultiplier;
    }

    /// <summary>
    /// Shows or hides the beam. Called by the orb when it locks into or leaves this point.
    /// </summary>
    public void SetBeamActive(bool isActive) {
        _isBeamActive = isActive;
        UpdateBeam();
    }

    void Awake() {
        if (_beam != null) _beam.gameObject.SetActive(false);
    }

    void OnEnable() {
        _snapPoints.Add(this);
    }

    void OnDisable() {
        _snapPoints.Remove(this);
        SetBeamActive(false);
    }

    // After the boss has moved this frame, so the beam doesn't lag behind it
    void LateUpdate() {
        if (_isBeamActive) UpdateBeam();
    }

    private void UpdateBeam() {
        if (_beam == null) return;

        bool isVisible = _isBeamActive && _beamTarget != null && _beamTarget.gameObject.activeInHierarchy;
        // The beam only points to the left, so it's hidden if the target isn't to the left of this point
        float length = isVisible ? Position.x - _beamTarget.position.x : 0f;
        isVisible &= length >= MinBeamLength;
        if (_beam.gameObject.activeSelf != isVisible) _beam.gameObject.SetActive(isVisible);
        if (!isVisible) return;

        // Horizontal, centered between this point and the target's X, so the beam works with the default center pivot
        Transform beamTransform = _beam.transform;
        Vector2 start = Position;
        beamTransform.position = new Vector3(start.x - length * 0.5f, start.y, beamTransform.position.z);
        beamTransform.rotation = Quaternion.identity;
        SetBeamLength(length);
    }

    private void SetBeamLength(float length) {
        if (_beam.drawMode != SpriteDrawMode.Simple) {
            _beam.size = new Vector2(length, _beam.size.y);
            return;
        }
        if (_beam.sprite == null) return;
        float spriteWidth = _beam.sprite.bounds.size.x;
        if (spriteWidth <= 0f) return;
        Vector3 scale = _beam.transform.localScale;
        _beam.transform.localScale = new Vector3(length / spriteWidth, scale.y, scale.z);
    }

    // Release radius in yellow, held snap radius in orange
    void OnDrawGizmos() {
        Vector3 center = transform.position;
        DrawGizmoCircle(center, _releaseRadius, ReleaseRadiusGizmoColor);
        DrawGizmoCircle(center, _heldSnapRadius, HeldSnapRadiusGizmoColor);
        if (_beamTarget != null) {
            Gizmos.color = new Color(1f, 1f, 0f, 0.35f);
            Gizmos.DrawLine(center, new Vector3(_beamTarget.position.x, center.y, center.z));
        }
    }

    private static void DrawGizmoCircle(Vector3 center, float radius, Color color) {
        Gizmos.color = color;
        Vector3 previousPoint = center + Vector3.right * radius;
        for (int i = 1; i <= GizmoCircleSegments; i++) {
            float angle = i * Mathf.PI * 2f / GizmoCircleSegments;
            Vector3 point = center + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            Gizmos.DrawLine(previousPoint, point);
            previousPoint = point;
        }
    }
}
