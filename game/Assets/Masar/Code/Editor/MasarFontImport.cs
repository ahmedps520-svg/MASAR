using UnityEditor;
using UnityEngine;

namespace Masar.EditorTools
{
    /// <summary>
    /// Import settings for MASAR's UI fonts (Art/Fonts/Resources/MasarFonts). The Arabic font has no Latin letters
    /// and no brackets, slash or percent sign, so it falls back to Unity's built-in UI font for those: a label in
    /// Arabic with "Z", "(80)" or "km/h" in it draws every character. The fallback is part of the asset, so it
    /// works the same on every platform (no operating-system fonts involved).
    /// </summary>
    public sealed class MasarFontImport : AssetPostprocessor
    {
        private const string Folder = "Assets/Masar/Art/Fonts/Resources/MasarFonts/";

        private void OnPreprocessAsset()
        {
            if (!assetPath.StartsWith(Folder) || !(assetImporter is TrueTypeFontImporter font)) return;
            font.fontTextureCase = FontTextureCase.Dynamic;
            font.includeFontData = true;
            font.ascentCalculationMode = AscentCalculationMode.FaceAscender;
            font.fontNames = new string[0];
            font.fontReferences = new[] { Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") };
        }
    }
}
