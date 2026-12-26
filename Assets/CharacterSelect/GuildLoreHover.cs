using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// One event receiver per portrait. All receivers share a single non-interactive panel.
public sealed class GuildLoreHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ICanvasRaycastFilter
{
    // Scaling the illustration must not expand its input area over the hall.
    public RectTransform HitBounds { get; set; }

    public bool IsRaycastLocationValid(Vector2 point, Camera eventCamera) =>
        !HitBounds || RectTransformUtility.RectangleContainsScreenPoint(HitBounds, point, eventCamera);

    private GuildLorePanel panel;
    private Func<CharacterData> resolve;

    public void Bind(GuildLorePanel shared, Func<CharacterData> character)
    {
        panel = shared;
        resolve = character;
    }

    public void OnPointerEnter(PointerEventData e)
    {
        if (panel != null && Mouse.current != null && !e.dragging)
            panel.Enter(this, resolve);
    }

    public void OnPointerExit(PointerEventData e) => panel?.Exit(this);
    void OnDisable() => panel?.Exit(this);
}

public sealed class GuildLorePanel
{
    private readonly RectTransform canvas, box;
    private readonly Text heading, body;
    private readonly Font fallbackFont;
    private GuildLoreHover source;
    private Func<CharacterData> resolve;
    private CharacterData current;
    private float entered;

    public GuildLorePanel(Canvas root, Sprite frame, Font font)
    {
        fallbackFont = font;
        canvas = (RectTransform)root.transform;
        var border = Create<Image>("Character Lore", canvas, frame ? Color.white : new Color(.06f,.03f,.1f));
        border.sprite = frame;
        border.type = frame && frame.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
        border.pixelsPerUnitMultiplier = 4.8f;
        box = border.rectTransform;
        box.anchorMin = box.anchorMax = box.pivot = Vector2.zero;
        var group = box.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = group.interactable = false;
        heading = Create<Text>("Name", box, new Color(.89f,.74f,1f));
        body = Create<Text>("Lore", box, new Color(1,.97f,.96f));
        foreach (var text in new[] { heading, body })
        {
            text.font = font;
            text.supportRichText = false;
            text.alignment = TextAnchor.UpperLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
        }
        heading.fontStyle = FontStyle.Normal;
        heading.fontSize = 27;
        heading.resizeTextForBestFit = true;
        heading.resizeTextMinSize = 12;
        heading.resizeTextMaxSize = 27;
        heading.rectTransform.anchorMin = Vector2.up;
        heading.rectTransform.anchorMax = Vector2.one;
        heading.rectTransform.offsetMin = new Vector2(30,-45);
        heading.rectTransform.offsetMax = new Vector2(-30,-10);
        body.fontSize = 19;
        body.lineSpacing = 1.12f;
        body.resizeTextForBestFit = true;
        body.resizeTextMinSize = 12;
        body.resizeTextMaxSize = 19;
        Stretch(body.rectTransform, 21, 22, 21, 48);
        box.gameObject.SetActive(false);
    }

    static T Create<T>(string name, Transform parent, Color color) where T : Graphic
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(T));
        go.transform.SetParent(parent, false);
        go.layer = parent.gameObject.layer;
        var graphic = go.GetComponent<T>();
        graphic.color = color;
        graphic.raycastTarget = false;
        return graphic;
    }

    static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left,bottom);
        rect.offsetMax = new Vector2(-right,-top);
    }

    public void Enter(GuildLoreHover sender, Func<CharacterData> character)
    {
        Hide();
        source = sender;
        resolve = character;
        entered = Time.unscaledTime;
    }

    public void Exit(GuildLoreHover sender)
    {
        if (source == sender) Hide();
    }

    public void Hide()
    {
        source = null;
        current = null;
        resolve = null;
        if (box) box.gameObject.SetActive(false);
    }

    public void Tick(float delay, bool dragging)
    {
        if (!source) return;
        var mouse = Mouse.current;
        if (mouse == null || !Application.isFocused || dragging || mouse.leftButton.isPressed)
        {
            entered = Time.unscaledTime;
            if (box.gameObject.activeSelf) box.gameObject.SetActive(false);
            return;
        }
        var data = resolve();
        if (!data || string.IsNullOrWhiteSpace(data.lore))
        {
            Hide();
            return;
        }
        if (current && current != data)
        {
            entered = Time.unscaledTime;
            box.gameObject.SetActive(false);
        }
        current = data;
        if (Time.unscaledTime - entered < delay) return;
        var area = canvas.rect.size;
        if (!box.gameObject.activeSelf)
        {
            box.SetAsLastSibling();
            box.gameObject.SetActive(true);
            heading.font = DungeonType.ForText(data.characterName, fallbackFont);
            body.font = DungeonType.ForText(data.lore, fallbackFont);
            heading.text = data.characterName;
            body.fontSize = 19;
            body.text = ParagraphView.Format(data.lore);
            box.sizeDelta = new Vector2(Mathf.Min(370, area.x-24), 160);
            box.sizeDelta = new Vector2(box.sizeDelta.x, Mathf.Min(area.y-24, body.preferredHeight+78));
            ParagraphView.Show(body);
        }
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, mouse.position.ReadValue(), null, out var local);
        box.anchoredPosition = Position(local - canvas.rect.min, area, box.sizeDelta);
    }

    public static Vector2 Position(Vector2 cursor, Vector2 area, Vector2 size)
    {
        float x = cursor.x + 22;
        if (x + size.x > area.x - 12) x = cursor.x - size.x - 22;
        float y = cursor.y - size.y - 16;
        if (y < 12) y = cursor.y + 16;
        return new Vector2(Mathf.Clamp(x,12,area.x-size.x-12), Mathf.Clamp(y,12,area.y-size.y-12));
    }
}
