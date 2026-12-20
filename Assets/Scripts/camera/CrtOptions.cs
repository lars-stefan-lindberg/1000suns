using System;
using UnityEngine;

/// <summary>
/// Player-facing setting for the CRT screen filter, persisted in PlayerPrefs.
/// Read by <see cref="CrtRendererFeature"/> every frame.
/// </summary>
public static class CrtOptions
{
    private const string EnabledPrefsKey = "Video.CRT";
    private const int DisabledPrefsValue = 0;
    private const int EnabledPrefsValue = 1;
    private const bool DefaultEnabled = true;

    private static bool _isLoaded;
    private static bool _isEnabled;

    /// <summary>Raised whenever the CRT filter is switched on or off.</summary>
    public static event Action<bool> EnabledChanged;

    /// <summary>Whether the player has the CRT filter switched on.</summary>
    public static bool IsEnabled
    {
        get
        {
            EnsureLoaded();
            return _isEnabled;
        }
    }

    /// <summary>Switches the CRT filter on or off and saves the choice.</summary>
    public static void SetEnabled(bool isEnabled)
    {
        EnsureLoaded();
        if (_isEnabled == isEnabled)
        {
            return;
        }

        _isEnabled = isEnabled;
        PlayerPrefs.SetInt(EnabledPrefsKey, isEnabled ? EnabledPrefsValue : DisabledPrefsValue);
        PlayerPrefs.Save();
        EnabledChanged?.Invoke(isEnabled);
    }

    /// <summary>Flips the CRT filter between on and off.</summary>
    public static void ToggleEnabled()
    {
        SetEnabled(!IsEnabled);
    }

    /// <summary>Restores the default CRT filter state.</summary>
    public static void ResetToDefault()
    {
        SetEnabled(DefaultEnabled);
    }

    private static void EnsureLoaded()
    {
        if (_isLoaded)
        {
            return;
        }

        int defaultPrefsValue = DefaultEnabled ? EnabledPrefsValue : DisabledPrefsValue;
        _isEnabled = PlayerPrefs.GetInt(EnabledPrefsKey, defaultPrefsValue) == EnabledPrefsValue;
        _isLoaded = true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        // Supports Enter Play Mode Options with domain reload disabled.
        _isLoaded = false;
        EnabledChanged = null;
    }
}
