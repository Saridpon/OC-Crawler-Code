using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;

public partial class ExpeditionStage : MonoBehaviour
{
    Transform canvas;
    Text depth, title, story;
    Image band;
    public int Choice { get; private set; }

    public void Build(EndlessData data)
    {
        BuildLights(data);
        var mapLights = GetComponent<CombatManager>().BattleLights;
        for (int i = 0; mapLights != null && i < Mathf.Min(7, mapLights.Length); i++)
        {
            lamps[i] = mapLights[i];
            if (lamps[i]) baseIntensity[i] = lamps[i].intensity;
        }
        canvas = new GameObject("Descent",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster)).transform;
        var c = canvas.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = 40;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600,900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        var manager = GetComponent<CombatManager>();
        depth = manager.DepthLabel;
        band = Panel(canvas,"Interlude",0,0,2600,245);
        title = Label(band.transform,"Chapter",0,57,1220,72,58);
        story = Label(band.transform,"Whisper",0,-8,1190,62,29);
    }

    T Element<T>(Transform parent,string id,float x,float y,float w,float h) where T:Graphic
    {
        var g = new GameObject(id,typeof(RectTransform)).AddComponent<T>();
        g.transform.SetParent(parent,false);
        g.rectTransform.sizeDelta = new Vector2(w,h);
        g.rectTransform.anchoredPosition = new Vector2(x,y);
        g.raycastTarget = false;
        return g;
    }
    Image Panel(Transform parent,string id,float x,float y,float w,float h)
    {
        var image = Element<Image>(parent,id,x,y,w,h);
        image.color = new Color(.048f,.016f,.085f,.93f);
        return image;
    }
    Text Label(Transform parent,string id,float x,float y,float w,float h,int size)
    {
        var t = Element<Text>(parent,id,x,y,w,h);
        t.font = Resources.Load<Font>("Fonts/OCCrawler");
        t.alignment = TextAnchor.MiddleCenter;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 14;
        t.resizeTextMaxSize = t.fontSize = size;
        t.color = new Color(1,.92f,.83f);
        t.gameObject.AddComponent<Shadow>();
        return t;
    }
    public void Hud(string name)
    {
        depth.text = name;
        band.gameObject.SetActive(false);
    }
    void Caption(string name,string text,float y)
    {
        Hud("");
        band.gameObject.SetActive(true);
        band.rectTransform.anchoredPosition = Vector2.up*y;
        title.text = name;
        story.text = text;
        ParagraphView.Show(story);
    }

    public IEnumerator Walk(List<CharacterData> team,string name,string text,float duration)
    {
        float captionY = discovery ? 282 : 226;
        Caption(name,text,captionY);
        var curtain = Panel(canvas,"Arrival",0,0,9000,9000);
        var walkers = new List<Transform>();
        foreach(var h in team)
        {
            var actor = new GameObject(h.characterName).AddComponent<SpriteRenderer>();
            actor.sprite = h.characterSprite;
            LightSprite(actor);
            walkers.Add(actor.transform);
        }
        var battle = GetComponent<CombatManager>();
        // Keep the floor and waiting enemies in the same world space.
        var cameraRig = Camera.main.transform;
        var home = cameraRig.position;
        var approach = new Vector3(-1.5f,0,-1.8f);
        int steps = 0;
        for(float t=0;t<duration;t+=Time.deltaTime)
        {
            if (t*10/Mathf.PI > steps && t < duration-.3f) { steps++; Sfx.Play(Cue.Walk); }
            float p = Mathf.SmoothStep(0,1,t/duration);
            curtain.color = Color.black*(1-Mathf.SmoothStep(0,1,t/.38f));
            band.rectTransform.anchoredPosition = Vector2.up*(captionY+55*(1-Mathf.SmoothStep(0,1,t/.48f)));
            cameraRig.position = home + approach*(1-p);
            band.color = new Color(.048f,.016f,.085f,Mathf.Min(.93f,p*6));
            for(int i=0;i<walkers.Count;i++)
            {
                float step = Mathf.Sin(t*10+i*2)*Mathf.Clamp01((1-p)*10);
                walkers[i].localScale = Vector3.one * battle.heroScale;
                walkers[i].position = battle.PartySlot(i) + new Vector3(-7*(1-p),
                    battle.HeroOffset(team[i].characterSprite,battle.heroScale)+.13f*Mathf.Abs(step),0);
                walkers[i].rotation = Quaternion.Euler(0,0,step*3);
            }
            yield return null;
        }
        Destroy(curtain.gameObject);
        cameraRig.position = home;
        foreach(var w in walkers)
            if (discovery) w.SetParent(discovery,true);
            else Destroy(w.gameObject);
        band.gameObject.SetActive(false);
    }

    void ChoicePortrait(Transform parent,CharacterData hero)
    {
        Panel(parent,"Portrait frame",-58,0,64,64);
        if (hero.selectionPortrait)
        {
            var face = Element<RawImage>(parent,"Portrait",-58,0,60,60);
            face.texture = hero.selectionPortrait;
            face.uvRect = hero.portraitUV;
        }
        else
        {
            var art = Element<Image>(parent,"Portrait",-58,0,60,60);
            art.sprite = hero.DisplaySprite;
            art.preserveAspect = true;
        }
    }

    public IEnumerator Choose(string name,string text,string[] options,CharacterData[] portraits = null,SkillData[] skills = null)
    {
        var room = CrawlerRoom.Online ? CrawlerRoom.Current : null;
        Caption(name,text,discovery ? -258 : 0);
        if (room) room.OpenVote(options.Length);
        Choice = -1;
        int page = 0;
        while(Choice < 0)
        {
            var row = new GameObject("Choices",typeof(RectTransform)).transform;
            row.SetParent(band.transform,false);
            int pages = (options.Length+4)/5;
            int start = page*5, count = Mathf.Min(5,options.Length-start);
            int total = count+(pages>1 ? 1 : 0);
            bool next = false;
            var tallies = new List<(Text label,int option,Image plate)>();
            for(int i=0;i<total;i++)
            {
                int index = start+i;
                bool more = i==count;
                string label = more ? "More" : options[index];
                var hero = !more && portraits != null && index < portraits.Length ? portraits[index] : null;
                bool portrait = hero && (hero.selectionPortrait || hero.DisplaySprite);
                var skill = !more && skills != null && index < skills.Length ? skills[index] : null;
                bool hasArt = portrait || (skill && skill.skillIcon);
                var plate = Panel(row,label,(i-(total-1)*.5f)*200,-80,190,portraits == null && skills == null ? 56 : 72);
                plate.color = new Color(.39f,.095f,.75f);
                plate.raycastTarget = true;
                if (portrait) ChoicePortrait(plate.transform,hero);
                else if (hasArt)
                {
                    var icon = Element<Image>(plate.transform,"Skill icon",-58,0,60,60);
                    icon.sprite = skill.skillIcon;
                    icon.preserveAspect = true;
                }
                Label(plate.transform,"Label",hasArt ? 34 : 0,0,hasArt ? 112 : 180,56,28).text = label;
                var button = plate.gameObject.AddComponent<Button>();
                button.targetGraphic = plate;
                button.interactable = more || !room || room.CanVote;
                button.onClick.AddListener(()=>{
                    Sfx.Play(more ? Cue.Click : room ? Cue.Vote : Cue.Drop);
                    if (more) next=true;
                    else if (room) room.Cast(index);
                    else if (Choice<0) Choice=index;
                });
                if (room && !more) tallies.Add((Label(plate.transform,"Votes",0,portraits == null && skills == null ? -41 : -49,190,24,20),index,plate));
            }
            while(!next && Choice<0)
            {
                if (room)
                {
                    Choice=room.NextChoice();
                    title.text=$"{name}   /   {(room.CanVote ? "VOTE" : "WATCHING THE VOTE")} {room.VoteSeconds}";
                    foreach (var (label,option,plate) in tallies)
                    {
                        label.text=room.Voters(option);
                        plate.color=label.text.Length>0 ? new Color(.62f,.24f,.95f) : new Color(.39f,.095f,.75f);
                    }
                }
                yield return null;
            }
            Destroy(row.gameObject);
            page = (page+1)%pages;
        }
        band.gameObject.SetActive(false);
    }
    void OnDestroy() { DisposeLights(); }
}
