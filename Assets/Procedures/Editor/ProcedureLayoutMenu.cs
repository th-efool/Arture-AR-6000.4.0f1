using Arture.Procedures;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools ▸ Arture ▸ Procedure Layout: choose which procedure HUD to show (stored in PlayerPrefs, also applies to device
/// builds made from this Editor only via the default). Use "Spatial (VR)" to test the headset layout on a phone/Editor.
/// </summary>
public static class ProcedureLayoutMenu
{
    private const string Root = "Tools/Arture/Procedure Layout/";

    [MenuItem(Root + "Auto (VR when a headset is running)", false, 10)]
    private static void Auto() => Set(0);

    [MenuItem(Root + "Mobile AR", false, 11)]
    private static void Mobile() => Set(1);

    [MenuItem(Root + "Spatial (VR panels)", false, 12)]
    private static void Spatial() => Set(2);

    [MenuItem(Root + "Auto (VR when a headset is running)", true)]
    private static bool AutoCheck() { Menu.SetChecked(Root + "Auto (VR when a headset is running)", PlayerPrefs.GetInt(ProcedureHud.LayoutPrefKey, 0) == 0); return true; }

    [MenuItem(Root + "Mobile AR", true)]
    private static bool MobileCheck() { Menu.SetChecked(Root + "Mobile AR", PlayerPrefs.GetInt(ProcedureHud.LayoutPrefKey, 0) == 1); return true; }

    [MenuItem(Root + "Spatial (VR panels)", true)]
    private static bool SpatialCheck() { Menu.SetChecked(Root + "Spatial (VR panels)", PlayerPrefs.GetInt(ProcedureHud.LayoutPrefKey, 0) == 2); return true; }

    private static void Set(int value)
    {
        PlayerPrefs.SetInt(ProcedureHud.LayoutPrefKey, value);
        PlayerPrefs.Save();
        if (Application.isPlaying && ProcedureController.Instance != null)
            ProcedureController.Instance.SetLayoutMode(ProcedureController.Instance.LayoutMode); // rebuilds the HUD now
    }
}
