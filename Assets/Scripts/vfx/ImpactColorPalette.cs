using System;
using System.Linq;
using UnityEngine;

/// <summary>
/// Two impact particle colours per impact surface category. Particles pick a random colour between the two.
/// </summary>
[CreateAssetMenu(fileName = "ImpactColorPalette", menuName = "1000 Suns/Impact Color Palette")]
public class ImpactColorPalette : ScriptableObject
{
    [Serializable]
    private class Entry
    {
        public ImpactSurfaceCategory category;
        public Color colorA = Color.white;
        public Color colorB = Color.white;
    }

    [Tooltip("One entry per category; missing categories are added automatically. Categories without an entry use the Default entry.")]
    [SerializeField] private Entry[] _entries = Array.Empty<Entry>();

    /// <summary>
    /// Gets the two colours for a category, falling back to the Default category. Returns false if neither has an entry.
    /// </summary>
    public bool TryGetColors(ImpactSurfaceCategory category, out Color colorA, out Color colorB)
    {
        Entry entry = FindEntry(category) ?? FindEntry(ImpactSurfaceCategory.Default);
        if(entry == null) {
            colorA = colorB = default;
            return false;
        }

        colorA = entry.colorA;
        colorB = entry.colorB;
        return true;
    }

    private Entry FindEntry(ImpactSurfaceCategory category)
    {
        return _entries?.FirstOrDefault(entry => entry != null && entry.category == category);
    }

    // Keeps one entry per category, so new categories show up in the Inspector ready to be tuned.
    // New entries start with the Default entry's colours
    private void OnValidate()
    {
        _entries ??= Array.Empty<Entry>();
        Entry defaultEntry = FindEntry(ImpactSurfaceCategory.Default);
        ImpactSurfaceCategory[] missingCategories = ((ImpactSurfaceCategory[])Enum.GetValues(typeof(ImpactSurfaceCategory)))
            .Where(category => FindEntry(category) == null)
            .ToArray();
        if(missingCategories.Length == 0)
            return;

        _entries = _entries.Concat(missingCategories.Select(category => new Entry {
            category = category,
            colorA = defaultEntry?.colorA ?? Color.white,
            colorB = defaultEntry?.colorB ?? Color.white,
        })).ToArray();
    }
}
