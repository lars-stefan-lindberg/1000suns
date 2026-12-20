using UnityEditor;

/// <summary>
/// Tools menu toggle for the CRT filter. The setting is Editor-only and stored in EditorPrefs,
/// so it never changes the renderer asset or affects builds.
/// </summary>
public static class CrtFilterEditorMenu
{
    private const string MenuPath = "Tools/CRT Filter";

    /// <summary>Flips the Editor-only CRT filter setting.</summary>
    [MenuItem(MenuPath)]
    private static void ToggleCrtFilter()
    {
        CrtRendererFeature.IsEnabledInEditor = !CrtRendererFeature.IsEnabledInEditor;
    }

    /// <summary>Keeps the menu check mark in sync with the stored setting.</summary>
    [MenuItem(MenuPath, true)]
    private static bool ValidateToggleCrtFilter()
    {
        Menu.SetChecked(MenuPath, CrtRendererFeature.IsEnabledInEditor);
        return true;
    }
}
