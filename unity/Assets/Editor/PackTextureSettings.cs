using UnityEditor;

namespace AGL3D.EditorTools
{
    /// <summary>
    /// Limite les textures du Furniture Mega Pack à 512 px dans le build Web, à chaque import.
    /// Changer <see cref="GetVersion"/> fait réimporter les textures du pack.
    /// </summary>
    public class PackTextureSettings : AssetPostprocessor
    {
        private const string Folder = "Assets/Furniture Mega Pack/";
        private const int MaxWebSize = 512;

        public override uint GetVersion() => 1;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var importer = (TextureImporter)assetImporter;
            var web = importer.GetPlatformTextureSettings("WebGL");
            web.overridden = true;
            web.maxTextureSize = MaxWebSize;
            web.format = TextureImporterFormat.Automatic;
            importer.SetPlatformTextureSettings(web);
        }
    }
}
