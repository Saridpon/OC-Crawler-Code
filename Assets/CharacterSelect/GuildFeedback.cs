using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using System.Collections;
using System.Collections.Generic;

public partial class GuildSelection
{
    [Header("Selection sprite sizes")]
    public float previewScale = 1.12f;
    public float hallPortraitScale = 1.18f;
    public float partyScale = 1.10f;

    [Header("Hall motion")]
    [Range(0,1)] public float motion = 1;
    readonly Dictionary<GuildCard,Text> badges = new();
    readonly CharacterData[] occupants = new CharacterData[4];
    readonly float[] landed = {-1,-1,-1,-1};
    readonly List<(Transform target,Vector3 scale,Selectable button)> controls = new();
    Transform hovered;
    RectTransform hall, centre, expedition, header;
    Vector2 lastSize;
    Vector3 departScale;
    Vector2 idleOrigin, whiteOrigin, blackOrigin;
    float reveal;
    int pinned = -1, dropRank;
    bool leaving;
    GuildCard filledByClick;

    public void ClickCard(GuildCard card,int clicks)
    {
        if (leaving) return;
        if (clicks==1) filledByClick=null;
        if (clicks>1 && filledByClick==card) return;
        if (card.rank > 0 && !roster.At(card.rank))
        {
            filledByClick=card;
            if (selected) Place(selected,card.rank);
            return;
        }
        if (!Inspect(card) || clicks!=2) return;
        if (card.rank>0) Remove(card.rank);
        else if (roster.RankOf(card.character)==0 && roster.FreeRank>0) Place(card,roster.FreeRank);
    }

    void UpdateHint()
    {
        dropRank = 0;
        int count = System.Array.FindAll(occupants,x=>x!=null).Length;
        hint.text = count==4 ? "Party ready   /   Drag to swap   /   Right-click to remove" :
            count+" / 4     Select a hero and tap an empty rank";
    }

    void DragHint(Vector2 point)
    {
        dropRank = 0;
        foreach (var slot in cards)
        {
            if (slot.rank==0 || !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)slot.transform,point,null)) continue;
            dropRank = slot.rank;
            var target = roster.At(dropRank);
            string action = !target ? "Place "+displayed.characterName :
                target==displayed ? "Keep "+target.characterName :
                (roster.RankOf(displayed)>0 ? "Swap with " : "Replace ")+target.characterName;
            hint.text = action+"    /    Rank "+dropRank;
            return;
        }
        hint.text = "Drop on a rank to place "+displayed.characterName;
    }

    public void HoverCard(Transform card,bool enter)
    {
        if (enter) hovered=card;
        else if (hovered==card) hovered=null;
    }

    void Watch(Transform target,Selectable button=null,int index=-1)
    {
        controls.Add((target,target.localScale,button));
        var trigger = target.gameObject.AddComponent<EventTrigger>();
        void Listen(EventTriggerType type,bool enter)
        {
            var entry = new EventTrigger.Entry {eventID=type};
            entry.callback.AddListener(_=>{
                if (enter) hovered=target;
                else if (hovered==target) hovered=null;
                if (index>=0 && displayed && button.interactable && !ghost.gameObject.activeSelf)
                    ShowAbility(enter ? index : pinned);
            });
            trigger.triggers.Add(entry);
        }
        Listen(EventTriggerType.PointerEnter,true);
        Listen(EventTriggerType.PointerExit,false);
    }

    void SetupFeedback()
    {
        hall = transform.Find("Character Hall") as RectTransform;
        header = transform.Find("Guild Header") as RectTransform;
        centre = transform.Find("Abyss Frame") as RectTransform;
        expedition = transform.Find("Expedition") as RectTransform;
        if (hall && hall.Find("Instructions") is Transform guide)
            guide.GetComponent<Text>().text = "DOUBLE-CLICK TO ADD   /   DRAG TO RANK";
        foreach (var card in cards)
        {
            if (card.rank!=0) continue;
            controls.Add((card.transform,card.transform.localScale,null));
            var disc = new GameObject("Party rank",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            disc.transform.SetParent(card.transform,false);
            disc.raycastTarget=false;
            disc.color=new Color(.39f,.06f,.77f,.98f);
            var rect=disc.rectTransform;
            rect.anchorMin=rect.anchorMax=Vector2.one;
            rect.anchoredPosition=new Vector2(-17,-18);
            rect.sizeDelta=new Vector2(27,27);
            var number = new GameObject("Number",typeof(RectTransform),typeof(Text)).GetComponent<Text>();
            number.transform.SetParent(rect,false);
            number.rectTransform.sizeDelta=rect.sizeDelta;
            number.font=Resources.Load<Font>("Fonts/Mitr-Medium");
            number.fontSize=18;
            number.alignByGeometry=true;
            number.verticalOverflow=VerticalWrapMode.Overflow;
            number.alignment=TextAnchor.MiddleCenter;
            number.raycastTarget=false;
            badges.Add(card,number);
        }
        for (int i=0;i<skillButtons.Length;i++) Watch(skillButtons[i].transform,skillButtons[i],i);
        departScale=depart.transform.localScale;
        Watch(depart.transform,depart);
        ghost.raycastTarget=false;
        if (idlePreview) idleOrigin=idlePreview.rectTransform.anchoredPosition;
        if (whiteSilhouette) whiteOrigin=whiteSilhouette.rectTransform.anchoredPosition;
        if (blackSilhouette) blackOrigin=blackSilhouette.rectTransform.anchoredPosition;
        FitHall();
    }

    void FitHall()
    {
        var area=((RectTransform)transform).rect.size;
        if (area==lastSize || !hall || !centre || !header || !expedition) return;
        lastSize=area;
        bool stacked=area.y>area.x*.93f;
        float scale=stacked ? Mathf.Min(area.x/1100f,area.y/1790f) : Mathf.Min(area.x/1600f,area.y/910f,1.16f);
        void Put(RectTransform panel,float x,float y,float ratio=1)
        {
            panel.anchoredPosition=new Vector2(x,y)*scale;
            panel.localScale=new Vector3(scale*ratio,scale*ratio,1);
        }
        if(stacked)
        {
            Put(header,0,846,.66f);
            Put(hall,0,401);
            Put(centre,-319,-430);
            Put(expedition,192,-430,.93f);
        }
        else
        {
            float gap=Mathf.Clamp((area.x/scale-1600)*.23f,0,135);
            Put(header,0,407);
            Put(hall,-505-gap,-32);
            Put(centre,0,-32);
            Put(expedition,505+gap,-32,.93f);
        }
    }

    void AnimateHall()
    {
        if (leaving) return;
        FitHall();
        float time=Time.unscaledTime;
        float follow=1-Mathf.Exp(-19*Time.unscaledDeltaTime);
        bool drag=ghost.gameObject.activeSelf;
        foreach (var (target,scale,button) in controls)
        {
            bool hot=target==hovered && (!button || button.interactable) && !drag;
            float lift=hot ? (button==depart ? .032f : .075f) : 0;
            if (button==depart && depart.interactable) lift+=.012f*(1+Mathf.Sin(time*4));
            target.localScale=Vector3.Lerp(target.localScale,scale*(1+lift*motion),follow);
        }
        float intro=1-Mathf.SmoothStep(0,1,(time-reveal)/.34f);
        float breath=Mathf.Sin(time*2.7f)*.012f*motion;
        var size=new Vector3(1-breath*.45f,1+breath,1)*(1-.09f*intro*motion)*previewScale;
        // Read every frame so the hero asset can be tuned while the scene plays.
        if (displayed) size*=displayed.centreSpriteScale;
        var offset=displayed ? displayed.centreSpriteOffset : Vector2.zero;
        if (idlePreview) idlePreview.rectTransform.anchoredPosition=idleOrigin+offset;
        if (whiteSilhouette) whiteSilhouette.rectTransform.anchoredPosition=whiteOrigin+offset;
        if (blackSilhouette) blackSilhouette.rectTransform.anchoredPosition=blackOrigin+offset;
        if (idlePreview) idlePreview.transform.localScale=size;
        if (whiteSilhouette) whiteSilhouette.transform.localScale=size*(1+.08f*intro*motion);
        if (blackSilhouette) blackSilhouette.transform.localScale=size*(1+.04f*intro*motion);
        preview.transform.localScale=Vector3.one*(1+.055f*intro*motion);
        foreach(var c in cards)
        {
            if(c.rank==0)
            {
                c.UpdateHallPortrait(hallPortraitScale);
                continue;
            }
            bool hot=drag && c.rank==dropRank;
            c.frame.color=Color.Lerp(c.frame.color,new Color(.7f,.35f,1,hot ? .39f : drag ? .10f : 0),follow);
            float age=Mathf.Clamp01((time-landed[c.rank-1])/.39f);
            float jump=Mathf.Sin(age*Mathf.PI)*(1-age);
            float wave=.012f*Mathf.Sin(time*3+c.rank);
            c.partyFigure.transform.localScale=new Vector3(1,1+motion*wave,1)*partyScale*(1+motion*(jump*.26f+(hot ? .06f : 0)));
            c.caption.transform.localScale=Vector3.one*(1+(hot ? .23f : 0)*motion);
        }
    }

    IEnumerator LeaveHall(CharacterData[] team)
    {
        leaving=true;
        lorePanel?.Hide();
        depart.interactable=false;
        hint.text="The descent begins";
        var veil=new GameObject("Departure",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
        veil.transform.SetParent(transform,false);
        veil.rectTransform.anchorMin=Vector2.zero;
        veil.rectTransform.anchorMax=Vector2.one;
        veil.rectTransform.sizeDelta=Vector2.zero;
        for(float t=0;t<.36f;t+=Time.unscaledDeltaTime)
        {
            float p=Mathf.SmoothStep(0,1,t/.36f);
            veil.color=new Color(.024f,.008f,.046f,p);
            depart.transform.localScale=departScale*(1-.08f*motion*p);
            if (centre) centre.localScale*=1+.17f*motion*Time.unscaledDeltaTime;
            yield return null;
        }
        veil.color=Color.black;
        pending=team;
        SceneManager.LoadSceneAsync(battleScene);
    }
}
