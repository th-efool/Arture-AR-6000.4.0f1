using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Arture.Spatial.Editor
{
    /// <summary>Play-mode menu to eyeball every indicator kind without talking to the assistant.</summary>
    public static class SpatialDemoMenu
    {
        private const string Root = "Tools/Arture/Spatial Demo/";

        [MenuItem(Root + "Text beside Impeller", priority = 1)]
        private static void Text() => Log(SpatialTools.ShowText(new JObject
        {
            ["title"] = "Impeller",
            ["text"] = "Rotates at motor speed and throws water outward into the volute. Check the vanes for erosion and the hub for cracks before refitting.",
            ["component"] = "Impeller",
            ["type"] = "info"
        }));

        [MenuItem(Root + "Arrow: tighten coupling guard", priority = 2)]
        private static void Arrow() => Log(SpatialTools.ShowSymbol(new JObject
        {
            ["symbol"] = "arrow", ["variant"] = "tighten", ["component"] = "CouplingGuard", ["label"] = "Tighten"
        }));

        [MenuItem(Root + "Arrow: push terminal box", priority = 3)]
        private static void Push() => Log(SpatialTools.ShowSymbol(new JObject
        {
            ["symbol"] = "arrow", ["variant"] = "push", ["component"] = "MotorTerminalBox"
        }));

        [MenuItem(Root + "Sign: electrical on motor", priority = 4)]
        private static void Sign() => Log(SpatialTools.ShowSymbol(new JObject
        {
            ["symbol"] = "sign", ["variant"] = "electrical", ["component"] = "ElectricMotor"
        }));

        [MenuItem(Root + "Sign: stop", priority = 5)]
        private static void Stop() => Log(SpatialTools.ShowSymbol(new JObject { ["symbol"] = "sign", ["variant"] = "stop", ["component"] = "machine" }));

        [MenuItem(Root + "Hand: twist discharge flange", priority = 6)]
        private static void Hand() => Log(SpatialTools.ShowSymbol(new JObject
        {
            ["symbol"] = "hand", ["variant"] = "twist", ["component"] = "DischargeFlange", ["label"] = "Loosen bolts"
        }));

        [MenuItem(Root + "Images: centrifugal pump", priority = 20)]
        private static async void Images() => Log(await SpatialTools.ShowImageAsync(new JObject { ["query"] = "centrifugal pump impeller", ["caption"] = "Impellers" }));

        [MenuItem(Root + "Web: confirm card (example.com)", priority = 21)]
        private static void Web() => Log(SpatialTools.OpenWeb(new JObject { ["url"] = "https://example.com", ["reason"] = "Demo of the confirmation card." }));

        [MenuItem(Root + "List", priority = 40)]
        private static void List() => Log(SpatialTools.List(new JObject()));

        [MenuItem(Root + "Clear all", priority = 41)]
        private static void Clear() => Log(SpatialTools.Dismiss(new JObject { ["all"] = true }));

        [MenuItem(Root + "Text beside Impeller", true)]
        [MenuItem(Root + "Arrow: tighten coupling guard", true)]
        [MenuItem(Root + "Arrow: push terminal box", true)]
        [MenuItem(Root + "Sign: electrical on motor", true)]
        [MenuItem(Root + "Sign: stop", true)]
        [MenuItem(Root + "Hand: twist discharge flange", true)]
        [MenuItem(Root + "Images: centrifugal pump", true)]
        [MenuItem(Root + "Web: confirm card (example.com)", true)]
        [MenuItem(Root + "List", true)]
        [MenuItem(Root + "Clear all", true)]
        private static bool PlayingOnly() => Application.isPlaying;

        private static void Log(JObject result) => Debug.Log("[SpatialDemo] " + result.ToString(Newtonsoft.Json.Formatting.None));
    }
}
