#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace CargoDistrict.EditorTools
{
    /// <summary>Giriş ekranı görselleri ve arayüz ikonları özgün boyutunda, bulanıklaşmadan içe aktarılır.</summary>
    class UiArtImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            var icon = assetPath.Contains("/Resources/Icons/ui_"); if (!icon && !assetPath.Contains("/Resources/Art/")) return;
            var t = (TextureImporter)assetImporter; if (!t.importSettingsMissing) return; // elle değiştirilen ayara dokunma
            t.npotScale = TextureImporterNPOTScale.None; t.wrapMode = TextureWrapMode.Clamp; t.mipmapEnabled = icon; t.alphaIsTransparency = !assetPath.EndsWith(".jpg");
            t.textureCompression = TextureImporterCompression.Uncompressed; t.maxTextureSize = 4096; t.filterMode = icon ? FilterMode.Trilinear : FilterMode.Bilinear;
        }
    }
}
#endif
