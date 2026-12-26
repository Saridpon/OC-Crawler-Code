using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class GuildCard : MonoBehaviour, IPointerClickHandler, IBeginDragHandler,
    IDragHandler, IEndDragHandler, IDropHandler, IPointerEnterHandler, IPointerExitHandler
{
    [Tooltip("0 = hall card. Party slots use ranks 1 to 4.")]
    [Range(0,4)] public int rank;
    public CharacterData character;
    public RawImage portrait;
    public Image hallPortrait;
    private Vector2 hallPortraitOrigin;
    public Image partyFigure;
    public Image footShadow;

    public void ShowPartyMember(CharacterData member)
    {
        var sprite = member ? member.DisplaySprite : null;
        partyFigure.sprite = sprite;
        partyFigure.enabled = footShadow.enabled = sprite != null;
        caption.enabled = !sprite;
        caption.text = member ? member.characterName : "+";
        if (!sprite) return;

        // Keep the feet on the same plane even for sprites with transparent padding.
        var slot = (RectTransform)transform;
        var rect = partyFigure.rectTransform;
        float ratio = sprite.rect.width / sprite.rect.height;
        float height = Mathf.Min(154f / (1 - member.partyFootPadding), slot.rect.width * 1.19f / ratio);
        rect.sizeDelta = new Vector2(height * ratio, height);
        rect.anchoredPosition = footShadow.rectTransform.anchoredPosition -
            Vector2.up * (height * member.partyFootPadding);
    }


    public void BindHallPortrait()
    {
        if (rank != 0 || !hallPortrait) return;
        var sprite = character ? character.DisplaySprite : null;
        hallPortrait.sprite = sprite;
        hallPortrait.enabled = sprite != null;
        if (character)
        {
            if (!caption)
            {
                caption = new GameObject("Name",typeof(RectTransform)).AddComponent<Text>();
                caption.transform.SetParent(transform,false);
                caption.font = Resources.Load<Font>("Fonts/Mitr-Medium");
                caption.alignment = TextAnchor.MiddleCenter;
                caption.raycastTarget = false;
                caption.resizeTextForBestFit = true;
                caption.resizeTextMinSize = 9;
                caption.resizeTextMaxSize = 16;
                caption.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1,-1);
            }
            caption.rectTransform.sizeDelta = new Vector2(75,30);
            caption.rectTransform.anchoredPosition = sprite ? new Vector2(0,30) : Vector2.zero;
            caption.text = character.characterName;
        }
        if (!sprite) return;

        // Fill a tall window from the top of the character, without stretching the sprite.
        float ratio = sprite.rect.width / sprite.rect.height;
        float height = Mathf.Max(180f, 76f / ratio);
        hallPortrait.rectTransform.sizeDelta = new Vector2(height * ratio, height);
    }

    public Text caption;
    public Image frame;
    private GuildSelection owner;
    private bool dragging;

    void Awake()
    {
        owner = GetComponentInParent<GuildSelection>();
        if (hallPortrait) hallPortraitOrigin = hallPortrait.rectTransform.anchoredPosition;
    }

    public void UpdateHallPortrait(float scale)
    {
        if (!hallPortrait || !character) return;
        var rect = hallPortrait.rectTransform;
        rect.localScale = Vector3.one * scale;
        rect.anchoredPosition = hallPortraitOrigin + Vector2.up * character.hallSpriteOffsetY;
    }

    public void OnPointerEnter(PointerEventData e)
    {
        if (owner && rank==0) owner.HoverCard(transform,true);
    }
    public void OnPointerExit(PointerEventData e)
    {
        if (owner && rank==0) owner.HoverCard(transform,false);
    }

    public void OnPointerClick(PointerEventData e)
    {
        if (dragging || !owner || e.dragging) return;
        if (e.button == PointerEventData.InputButton.Right && rank > 0) owner.Remove(rank);
        else if (e.button == PointerEventData.InputButton.Left)
        {
            Sfx.Play(Cue.Click);
            owner.ClickCard(this,e.clickCount);
        }
    }

    public void OnBeginDrag(PointerEventData e)
    {
        if (!owner || e.button != PointerEventData.InputButton.Left || !owner.Inspect(this)) return;
        dragging = true;
        e.eligibleForClick = false;
        Sfx.Play(Cue.Grab);
        owner.Ghost(true, e.position);
    }
    public void OnDrag(PointerEventData e)
    {
        if (dragging) owner.Ghost(true, e.position);
    }
    public void OnEndDrag(PointerEventData e)
    {
        if (dragging) owner.Ghost(false, e.position);
        dragging = false;
    }
    public void OnDrop(PointerEventData e)
    {
        if (!owner || !e.pointerDrag) return;
        var source = e.pointerDrag.GetComponent<GuildCard>();
        if (!source || !source.dragging || source.owner != owner) return;
        if (rank > 0) owner.Place(source, rank);
        else if (source.rank > 0) owner.Remove(source.rank);
    }
}
