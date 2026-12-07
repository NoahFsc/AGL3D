using UnityEditor;

namespace AGL3D.Editeur
{
    /// <summary>
    /// Limite les textures du Furniture Mega Pack à 512 px dans le build Web, à chaque import.
    /// Changer <see cref="GetVersion"/> fait réimporter les textures du pack.
    /// </summary>
    public class TexturesPacks : AssetPostprocessor
    {
        private const string Dossier = "Assets/Furniture Mega Pack/";
        private const int TailleMaxWeb = 512;

        public override uint GetVersion() => 1;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Dossier)) return;
            var importer = (TextureImporter)assetImporter;
            var web = importer.GetPlatformTextureSettings("WebGL");
            web.overridden = true;
            web.maxTextureSize = TailleMaxWeb;
            web.format = TextureImporterFormat.Automatic;
            importer.SetPlatformTextureSettings(web);
        }
    }
}
