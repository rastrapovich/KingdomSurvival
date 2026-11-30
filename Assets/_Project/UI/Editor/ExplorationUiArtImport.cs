using UnityEditor;

namespace KingdomSurvival.UI.Editor
{
    // Импорт значков и маршрутов «След фонаря» (UI/Resources/ExplorationUI):
    // текстура UI с альфой, sRGB, без mipmap, Bilinear, без сжатия — тонкие
    // линии и оправы не размываются; весь холст сохраняется (кольцо и знак
    // делят центр 0,5; 0,5). Сами PNG в Git не хранятся.
    public sealed class ExplorationUiArtImport : AssetPostprocessor
    {
        private const string Folder = "Assets/_Project/UI/Resources/ExplorationUI/";

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder))
                return;
            TextureImporter importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.filterMode = UnityEngine.FilterMode.Bilinear;
            importer.wrapMode = assetPath.Contains("_tile") ? UnityEngine.TextureWrapMode.Repeat : UnityEngine.TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
        }
    }
}
