using UnityEditor;
using UnityEngine;

public sealed class OCFrameImporter : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        bool enemy = assetPath.StartsWith("Assets/EnemyArt/");
        if ((!enemy && !assetPath.StartsWith("Assets/CharacterArt/")) ||
            !assetPath.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase)) return;
        var importer = (TextureImporter)assetImporter;
        importer.GetSourceTextureWidthAndHeight(out int w, out int h);
        if (!CharacterData.IsOCFrame(w,h))
        {
            Debug.LogWarning($"OC art needs 2560 x 2016 or 2048 x 1612. Check {assetPath}");
            return;
        }
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.maxTextureSize = 4096;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        if (enemy)
        {
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePixelsPerUnit = w * (350f / 2048f);
            float ground = h * (1570f / 1612f);
            settings.spritePivot = new Vector2(.5f,(h-ground+1.28f*settings.spritePixelsPerUnit)/h);
        }
        else
        {
            // Match the 2560 px / 100 PPU hero frames in Assets/Sprite.
            settings.spriteAlignment = (int)SpriteAlignment.Center;
            settings.spritePixelsPerUnit = w / 25.6f;
            settings.spritePivot = Vector2.one * .5f;
        }
        importer.SetTextureSettings(settings);
    }
}
