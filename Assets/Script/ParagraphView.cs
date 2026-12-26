using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Tooltips disappear on pointer exit, so scroll while hovering the source icon.
public sealed class ParagraphView : MonoBehaviour
{
    Text label;
    RectTransform viewport, thumb;
    Font original, fallback;
    TextAnchor alignment;
    int size;
    float excess;

    public static void Show(Text text, RectTransform panel = null)
    {
        if (!text.TryGetComponent<ParagraphView>(out var view))
        {
            view = text.gameObject.AddComponent<ParagraphView>();
            view.Build(text);
        }
        view.Refresh(panel);
    }

    void Build(Text text)
    {
        label = text;
        original = text.font;
        alignment = text.alignment;
        size = text.fontSize;
        var r = text.rectTransform;
        viewport = new GameObject("Reading area",typeof(RectTransform),typeof(RectMask2D)).GetComponent<RectTransform>();
        viewport.SetParent(r.parent,false);
        viewport.SetSiblingIndex(r.GetSiblingIndex());
        viewport.anchorMin = r.anchorMin;
        viewport.anchorMax = r.anchorMax;
        viewport.pivot = r.pivot;
        viewport.sizeDelta = r.sizeDelta;
        viewport.anchoredPosition = r.anchoredPosition;
        r.SetParent(viewport,false);
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.pivot = new Vector2(.5f,1);
        r.sizeDelta = r.anchoredPosition = Vector2.zero;
        var bar = new GameObject("Scroll position",typeof(RectTransform)).AddComponent<Image>();
        bar.raycastTarget = false;
        bar.color = new Color(.8f,.6f,1,.85f);
        thumb = bar.rectTransform;
        thumb.SetParent(viewport,false);
        thumb.anchorMin = thumb.anchorMax = thumb.pivot = Vector2.one;
    }

    public static string Format(string value) =>
        (value ?? "").Replace("\r\n","\n").Replace('\r','\n').Replace("\\n","\n");

    void Refresh(RectTransform panel)
    {
        label.text = Format(label.text);
        if (!DungeonType.ForText(label.text,null) && !fallback)
            fallback = Font.CreateDynamicFontFromOSFont(new[]{"Tahoma","Noto Sans Thai","Thonburi","Arial"},size);
        label.font = DungeonType.ForText(label.text,fallback ? fallback : original);
        var r = label.rectTransform;
        r.sizeDelta = r.anchoredPosition = Vector2.zero;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.resizeTextForBestFit = false;
        label.fontSize = Mathf.Min(size,Mathf.Max(14,label.resizeTextMinSize));
        if (panel)
        {
            // The stretched viewport reserves the heading and footer margins.
            label.fontSize = Mathf.Min(size,19);
            float margins = panel.rect.height - viewport.rect.height;
            float available = ((RectTransform)panel.parent).rect.height - panel.anchoredPosition.y - 20f;
            float desired = margins + Mathf.Ceil(label.preferredHeight) + 6f;
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                Mathf.Clamp(desired,146f,Mathf.Max(146f,available)));
        }
        float height = viewport.rect.height;
        bool scroll = label.preferredHeight > height + .5f;
        thumb.gameObject.SetActive(scroll);
        excess = 0;
        label.alignment = scroll ? TextAnchor.UpperLeft : alignment;
        if (!scroll)
        {
            if (panel) return;
            label.fontSize = size;
            label.resizeTextForBestFit = true;
            return;
        }
        if (height >= 60) label.fontSize = Mathf.Min(size,19);
        r.sizeDelta = new Vector2(-12,0);
        excess = Mathf.Max(0,Mathf.Ceil(label.preferredHeight)+2-height);
        r.sizeDelta = new Vector2(-12,excess);
        thumb.sizeDelta = new Vector2(3,Mathf.Max(6,height*height/(height+excess)));
        thumb.anchoredPosition = Vector2.zero;
    }

    void Update()
    {
        if (excess <= 0 || Mouse.current == null) return;
        float delta = Mouse.current.scroll.ReadValue().y;
        if (delta == 0) return;
        float y = Mathf.Clamp(label.rectTransform.anchoredPosition.y - Mathf.Sign(delta)*label.fontSize,0,excess);
        label.rectTransform.anchoredPosition = Vector2.up*y;
        thumb.anchoredPosition = Vector2.down*((viewport.rect.height-thumb.rect.height)*y/excess);
    }

    void OnDestroy()
    {
        if (fallback) Destroy(fallback);
    }
}
