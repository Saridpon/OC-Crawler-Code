using TMPro;
using UnityEngine;

public static class DungeonType
{
    private static Font source;
    private static TMP_FontAsset sdf;

    private static Font Source => source ? source : (source = Resources.Load<Font>("Fonts/OCCrawler"));

    public static Font ForText(string value, Font fallback)
    {
        var font = Source;
        if (!font || string.IsNullOrEmpty(value)) return fallback;
        return font;
    }

    public static void Apply(TMP_Text label)
    {
        if (!label || !Source) return;
        if (!sdf)
        {
            sdf = TMP_FontAsset.CreateFontAsset(Source);
            if (!sdf) return;
            sdf.name = "OC Crawler SDF";
            sdf.TryAddCharacters("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 +-/()<>:%.,!?");
        }
        label.font = sdf;
        label.fontSharedMaterial = sdf.material;
    }
}
