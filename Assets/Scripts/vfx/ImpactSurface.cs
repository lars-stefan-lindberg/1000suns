using UnityEngine;

/// <summary>
/// Sets the impact category, or custom impact colours, for this object and its children.
/// Takes priority over the object's tag. Eli's force push projectile also stops on any object with this component.
/// </summary>
[DisallowMultipleComponent]
public class ImpactSurface : MonoBehaviour
{
    [Tooltip("Picks the impact colours from the palette. Ignored when custom colours are used.")]
    [SerializeField] private ImpactSurfaceCategory _category = ImpactSurfaceCategory.Default;
    [Tooltip("Use the two colours below for this object instead of the palette.")]
    [SerializeField] private bool _useCustomColors = false;
    [SerializeField] private Color _customColorA = Color.white;
    [SerializeField] private Color _customColorB = Color.white;

    /// <summary>
    /// The palette category used when custom colours are off.
    /// </summary>
    public ImpactSurfaceCategory Category => _category;

    /// <summary>
    /// Gets this object's custom colours. Returns false if custom colours are off.
    /// </summary>
    public bool TryGetCustomColors(out Color colorA, out Color colorB)
    {
        colorA = _customColorA;
        colorB = _customColorB;
        return _useCustomColors;
    }
}
