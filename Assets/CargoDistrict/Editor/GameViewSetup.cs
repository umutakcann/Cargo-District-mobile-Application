using UnityEditor;
using UnityEngine;

namespace CargoDistrict.EditorTools
{
    /// <summary>Oyun yatay 1920x1080'dir: proje ilk açıldığında Game penceresi bir kez bu boyuta alınır; sonra seçim sana kalır.</summary>
    [InitializeOnLoad]
    static class GameViewSetup
    {
        const string Key = "CargoDistrict.GameView1080";
        static GameViewSetup()
        {
            if (Application.isBatchMode || EditorUserSettings.GetConfigValue(Key) == "1") return;
            EditorApplication.delayCall += () => { Set(); EditorUserSettings.SetConfigValue(Key, "1"); };
        }

        [MenuItem("Cargo District/Oyun penceresi 1920x1080")]
        static void Set()
        {
            PlayModeWindow.SetCustomRenderingResolution(1920, 1080, "Cargo District");
            PlayModeWindow.GetRenderingResolution(out var w, out var h);
            Debug.Log($"Game penceresi: {w}x{h}");
        }
    }
}