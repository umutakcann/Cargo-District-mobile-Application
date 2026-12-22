#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace CargoDistrict.EditorTools
{
    /// <summary>
    /// Web 3.40.0'da seçilen uygulama ikonu (C · Depo) → Player Settings varsayılan ikonu.
    /// Menü: Cargo District → Uygulama ikonunu ata. Proje ilk açıldığında ikon boşsa bir kez kendiliğinden atanır.
    /// Android uyarlanabilir ikon katmanları ve iOS boyutları Unity'nin kendi ekranında ayrıca ayarlanabilir.
    /// </summary>
    [InitializeOnLoad]
    static class AppIconSetup
    {
        const string IconPath = "Assets/CargoDistrict/Art/AppIcons/C_warehouse.png";

        static AppIconSetup() { EditorApplication.delayCall += () => { if (!HasIcon()) Assign(); }; }

        static bool HasIcon()
        {
            var icons = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
            return icons != null && icons.Length > 0 && icons[0] != null;
        }

        [MenuItem("Cargo District/Uygulama ikonunu ata")]
        static void Assign()
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (tex == null) { Debug.LogWarning("Uygulama ikonu bulunamadı: " + IconPath); return; }
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { tex }, IconKind.Any);
            Debug.Log("Uygulama ikonu atandı: " + IconPath);
        }
    }
}
#endif
