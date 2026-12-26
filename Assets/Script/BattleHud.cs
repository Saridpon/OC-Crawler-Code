using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public partial class CombatManager
{
    RectTransform hud, dock;
    CanvasGroup panelFade;
    readonly List<GameObject> commandGraphics = new();
    CombatUnitView subject;
    sealed class Plate
    {
        public CombatUnitView unit;
        public RectTransform root, fill, loss, badges;
        public Text hp, mark;
        public Image background;
        public string shown = "";
        public List<string> tags = new();
        public float markHeight = 39;
    }
    readonly List<Plate> plates = new();
    StatusIconData statusIcons;
    readonly List<(Image rim, SkillData skill, bool swap, bool ready, Color tint)> slots = new();
    Image picked;
    readonly Text[] comboLetters = new Text[3];

    void ShowSequence(string code)
    {
        for (int i=0; i<comboLetters.Length; i++)
        {
            var letter = comboLetters[i];
            if (!letter) continue;
            letter.text = i < code.Length ? code[i].ToString() : "-";
            letter.color = i >= code.Length ? new Color(.56f,.48f,.65f) :
                code[i]=='M' ? Gold : new Color(.45f,.88f,1);
        }
    }
    float opened;
    Font face;
    Material locked;
    void OnDestroy()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (dummy) Destroy(dummy);
#endif
        ClearCinema();
        if (locked) Destroy(locked);
        if (hud) Destroy(hud.gameObject);
    }
    static readonly Color Ink = new(.052f,.03f,.085f,.98f), Lilac = new(.72f,.47f,1), Gold = new(1,.79f,.41f);
    bool CanCommand => !ConsoleVisible && AwaitingOrder &&
        (!CrawlerRoom.Online || (CrawlerRoom.Current.Mine(Controller) && !CrawlerRoom.Current.Waiting));
    bool Legal(CombatUnitView target) => CanCommand && !choosingSwap && selectedSkill &&
        IsValidTarget(currentUnit,target,selectedSkill);

    T Node<T>(Transform parent,string id,float x,float y,float w,float h) where T: Graphic
    {
        var item = new GameObject(id,typeof(RectTransform)).AddComponent<T>();
        item.transform.SetParent(parent,false);
        if (parent==portraitAnchor || parent==commandRow) commandGraphics.Add(item.gameObject);
        item.rectTransform.anchorMin = item.rectTransform.anchorMax = Vector2.one*.5f;
        item.rectTransform.sizeDelta = new Vector2(w,h);
        item.rectTransform.anchoredPosition = new Vector2(x,y);
        item.raycastTarget = false;
        return item;
    }
    Image Box(Transform parent,string id,float x,float y,float w,float h,Color color)
    {
        var item = Node<Image>(parent,id,x,y,w,h);
        item.color = color;
        return item;
    }
    Text Label(Transform parent,string value,float x,float y,float w,float h,int size,Color color,bool left=false)
    {
        var item = Node<Text>(parent,"Label",x,y,w,h);
        item.font = face;
        item.color = color;
        item.alignment = left ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
        item.resizeTextForBestFit = true;
        item.resizeTextMinSize = 11;
        item.resizeTextMaxSize = item.fontSize = size;
        item.text = value;
        item.gameObject.AddComponent<Shadow>();
        return item;
    }
    void Click(Graphic g,UnityEngine.Events.UnityAction action)
    {
        g.raycastTarget = true;
        var b = g.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.targetGraphic = g;
        b.onClick.AddListener(action);
    }
    Image turnBanner, turnAccent;
    Text turnState, turnHero, turnOwner;
    CombatUnitView bannerUnit;
    string bannerPhase, activeMarker;
    int bannerRank;
    Image countdown;
    Text countdownText;

    // Online only. The room keeps the time, this shows it to everyone.
    void UpdateCountdown()
    {
        int left=CrawlerRoom.Online ? CrawlerRoom.Current.SecondsLeft : -1;
        bool visible=left>=0 && turnBanner.gameObject.activeSelf;
        if (countdown.gameObject.activeSelf!=visible) countdown.gameObject.SetActive(visible);
        if (!visible) return;
        countdown.rectTransform.localScale=new Vector3(left/CrawlerRoom.Countdown,1,1);
        countdownText.text=$"SKIP IN {left}";
        countdown.color=countdownText.color=left<=10 ? new Color(1,.3f,.32f) : Gold;
    }

    // Someone left, returned or took over a hero.
    public void ControlChanged()
    {
        bannerUnit=null;
        if (AwaitingOrder && hud.gameObject.activeInHierarchy) Inspect(currentUnit);
    }

    void UpdateTurnBanner()
    {
        bool visible=!battleEnded && currentUnit && turnStrip.gameObject.activeInHierarchy;
        if (turnBanner.gameObject.activeSelf!=visible) turnBanner.gameObject.SetActive(visible);
        UpdateCountdown();
        if (!visible) { bannerUnit=null; return; }
        bool player=PlayerSide(currentUnit);
        bool mine=player && (!CrawlerRoom.Online || CrawlerRoom.Current.Mine(Controller));
        string phase=!player ? "ENEMY TURN" : currentUnit.Actor.Stunned ? "STUNNED" : currentUnit.Actor.Has(StatusKind.Madness) ? "MADNESS" :
            resolving ? "IN ACTION" : CrawlerRoom.Online && CrawlerRoom.Current.Waiting ? "SENDING" :
            CrawlerRoom.Versus && !CrawlerRoom.Online ? "NOW PLAYING" : mine ? "YOUR TURN" : "WAITING FOR";
        int rank=currentUnit.Actor.position;
        if (bannerUnit==currentUnit && bannerPhase==phase && bannerRank==rank) return;
        bannerUnit=currentUnit;
        bannerPhase=phase;
        bannerRank=rank;
        var accent=mine ? Gold : player && currentUnit.Side==CombatSide.Heroes ? Lilac : new Color(1,.44f,.47f);
        turnAccent.color=accent;
        turnState.color=accent;
        turnState.text=phase;
        turnHero.text=currentUnit.Actor.data.characterName;
        string team=CrawlerRoom.Versus ? (currentUnit.Side==CombatSide.Heroes ? "A" : "B") : "";
        string owner=!player ? "AI" : CrawlerRoom.Playing ? CrawlerRoom.Current.ControllerLabel(Controller) : "YOU";
        turnOwner.text=(team.Length==0 ? "" : "TEAM "+team+"   /   ")+owner+"   /   RANK "+rank;
        activeMarker=player && CrawlerRoom.Playing ? $"P{Controller+1}  /  TURN" : ">  TURN  <";
    }

    void BuildHud()
    {
        panelFade = commandPanel.GetComponent<CanvasGroup>();
        if (!panelFade) panelFade = commandPanel.gameObject.AddComponent<CanvasGroup>();
        var shader = Resources.Load<Shader>("LockedSkill");
        if (shader && shader.isSupported) locked = new Material(shader);
        face = Resources.Load<Font>("Fonts/OCCrawler");
        statusIcons = Resources.Load<StatusIconData>("StatusIcons");
        hud = new GameObject("Battle HUD",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster)).GetComponent<RectTransform>();
        var layer = hud.GetComponent<Canvas>();
        layer.renderMode = RenderMode.ScreenSpaceOverlay;
        layer.sortingOrder = 25;
        var scaler = hud.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600,900);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        turnBanner=Box(hud,"Current turn",0,-116,682,80,Ink);
        turnBanner.rectTransform.anchorMin=turnBanner.rectTransform.anchorMax=new Vector2(.32f,1);
        turnAccent=Box(turnBanner.transform,"Turn accent",-337,0,7,80,Gold);
        turnState=Label(turnBanner.transform,"",-211,0,231,65,31,Gold);
        turnHero=Label(turnBanner.transform,"",118,16,421,40,33,Color.white);
        turnOwner=Label(turnBanner.transform,"",118,-20,421,31,24,Lilac);
        countdown=Box(turnBanner.transform,"Countdown",0,-43,682,6,Gold);
        countdownText=Label(countdown.transform,"",0,-19,400,30,25,Gold);
        turnBanner.gameObject.SetActive(false);
    }
    readonly Dictionary<CombatUnitView,int> displayedHealth = new();
    void Track(CombatUnitView unit)
    {
        var root = Box(hud,"Rank",0,0,134,47,Ink);
        Click(root,()=>OnUnitClicked(unit));
        RectTransform Bar(string id,Color color)
        {
            var bar = Box(root.transform,id,0,0,128,17,color).rectTransform;
            bar.pivot = new Vector2(0,.5f);
            bar.anchoredPosition = new Vector2(-64,-12);
            return bar;
        }
        var loss = Bar("Recent damage",new Color(.88f,.47f,.12f));
        var fill = Bar("Health",unit.Side==CombatSide.Heroes ? new Color(.09f,.5f,.3f) : new Color(.74f,.11f,.22f));
        var data = unit.Actor.data;
        Label(root.transform,run && PlayerSide(unit) ? data.characterName+"  Lv "+data.level : data.characterName,0,10,126,23,20,Color.white);
        var hp = Label(root.transform,"",0,-12,122,19,16,Color.white);
        var mark = Label(root.transform,"",0,39,145,27,21,Gold);
        var badges = Box(root.transform,"Statuses",0,0,0,0,Color.clear).rectTransform;
        plates.Add(new Plate { unit=unit, root=root.rectTransform, fill=fill, loss=loss, badges=badges, hp=hp, mark=mark, background=root });
    }

    // One icon per status, wrapped in rows above the health bar. Without a picture the tile shows its name.
    void ShowBadges(Plate plate)
    {
        var unit = plate.unit;
        if (plate.shown == unit.Actor.StatusText) return;
        plate.shown = unit.Actor.StatusText;
        foreach (var status in unit.Actor.Tags)
            if (!plate.tags.Contains(status.tag)) Sfx.Play(status.buff ? Cue.Buff : Cue.Debuff);
        plate.tags = unit.Actor.Tags.ConvertAll(t=>t.tag);
        foreach (Transform old in plate.badges)
        {
            old.gameObject.SetActive(false);
            Destroy(old.gameObject);
        }
        const float side = 30, gap = 4, widest = 146;
        float y = 43, width = 0;
        var row = new List<RectTransform>();
        void Place()
        {
            float x = -width*.5f;
            foreach (var tile in row)
            {
                tile.anchoredPosition = new Vector2(x+tile.sizeDelta.x*.5f,y);
                x += tile.sizeDelta.x+gap;
            }
            row.Clear();
            width = 0;
            y += side+gap;
        }
        foreach (var status in unit.Actor.Tags)
        {
            string tag = status.tag;
            var entry = statusIcons ? statusIcons.Find(tag) : null;
            string count = status.stacks>0 ? "x"+status.stacks : status.turns>0 ? status.turns.ToString() : "";
            var tint = status.buff ? new Color(.51f,1,.79f) : new Color(1,.59f,.59f);
            var rim = Box(plate.badges,tag,0,0,side,side,tint);
            var tile = Box(rim.transform,"Inset",0,0,side-4,side-4,Ink);
            if (entry != null && entry.icon)
            {
                var picture = Box(tile.transform,"Icon",0,0,side-4,side-4,Color.white);
                picture.sprite = entry.icon;
                picture.preserveAspect = true;
                if (count.Length>0) Label(tile.transform,count,7,-8,22,18,17,Color.white).gameObject.AddComponent<Outline>();
            }
            else
            {
                var name = Label(tile.transform,count.Length>0 ? tag+" "+count : tag,0,0,side,side,17,tint);
                name.resizeTextForBestFit = false;
                name.horizontalOverflow = HorizontalWrapMode.Overflow;
                float wide = Mathf.Max(side,Mathf.Ceil(name.preferredWidth)+12);
                rim.rectTransform.sizeDelta = new Vector2(wide,side);
                tile.rectTransform.sizeDelta = new Vector2(wide-4,side-4);
            }
            BindTooltip(rim,()=>{
                // Read again on hover, the numbers can change while the icon stays.
                var now = unit.Actor.Tags.Find(t=>t.tag==tag);
                heading.text = (entry != null ? entry.title : tag)+"    /    "+unit.Actor.data.characterName;
                info.text = entry != null ? entry.Info(now.value) : "";
                footer.text = (now.buff ? "BUFF" : "DEBUFF")+(now.stacks>0 ? $"    /    {now.stacks} stacks" :
                    now.turns>0 ? $"    /    {now.turns} {(now.turns==1 ? "turn" : "turns")} left" : "");
            });
            Click(rim,()=>OnUnitClicked(unit));
            float size = rim.rectTransform.sizeDelta.x;
            if (row.Count>0 && width+gap+size>widest) Place();
            width += size+(row.Count>0 ? gap : 0);
            row.Add(rim.rectTransform);
        }
        if (row.Count>0) Place();
        plate.markHeight = unit.Actor.Tags.Count>0 ? y : 39;
    }
    void HideDock()
    {
        commandPanel.gameObject.SetActive(false);
        foreach (var graphic in commandGraphics)
        {
            graphic.SetActive(false);
            Destroy(graphic);
        }
        commandGraphics.Clear();
        updateResourcePanel = null;
        scrapChoice = 1;
        passenger = null;
        dock = null;
        slots.Clear();
        picked = null;
        subject = null;
    }
    void HeatPanel(CombatUnitView unit,float width,float height,bool own)
    {
        var actor=unit.Actor;
        var panel=Box(commandRow,"Heat Armor",0,(commandRow.rect.height-height)/2,width,height,Ink);
        float w=width*.5f;
        bool heat=actor.HeatArmor;
        Label(panel.transform,heat ? $"HEAT   {actor.Heat}% / 40%" : "JUMP JET LANDING",-w*.5f,heat ? height*.16f : 0,w-6,height*.62f,19,Gold);
        for (int i=0;heat && i<4;i++)
            Box(panel.transform,"Heat "+i,-w+(i+.5f)*w/4,-height*.24f,w/4-5,height*.18f,
                actor.Heat>i*10 ? new Color(1,.34f,.08f) : new Color(.29f,.19f,.26f));
        var hint=Label(panel.transform,heat ? "+10% RESIST / SKILL" : "LAND 1 / LAND 2",w*.5f,0,w-6,height*.8f,16,Lilac);
        var choices=new Image[2];
        void Refresh()
        {
            bool jump=own && selectedSkill && selectedSkill.pattern==SkillPattern.JumpJet;
            hint.gameObject.SetActive(!jump);
            for (int i=0;i<2;i++)
            {
                choices[i].gameObject.SetActive(jump);
                choices[i].color=landingRank==i+1 ? new Color(.76f,.23f,.06f) : new Color(.24f,.14f,.36f);
            }
        }
        landingRank=CanLand(unit,1) ? 1 : 2;
        for (int i=0;i<2;i++)
        {
            int rank=i+1;
            var button=choices[i]=Box(panel.transform,"Land "+rank,(i+.5f)*w/2,0,w*.48f,height*.87f,Ink);
            bool valid=CanLand(unit,rank);
            Label(button.transform,"LAND "+rank,0,0,w*.46f,height*.8f,17,valid ? Color.white : Color.gray);
            if (valid) Click(button,()=>{landingRank=rank;Refresh();});
        }
        updateResourcePanel=Refresh;
        Refresh();
    }

    void ScrapPanel(CombatActor actor, float width, float height, bool own)
    {
        var panel = Box(commandRow,"Gather Scrap",0,(commandRow.rect.height-height)/2,width,height,Ink);
        var text = Label(panel.transform,"",0,height*.22f,width-6,height*.52f,19,Gold);
        var track = Box(panel.transform,"Spend",0,-height*.22f,width-32,height*.44f,new Color(.24f,.14f,.36f));
        var knob = Box(track.transform,"Handle",0,0,18,height*.44f,Gold);
        var slider = track.gameObject.AddComponent<Slider>();
        slider.handleRect = knob.rectTransform;
        slider.targetGraphic = knob;
        slider.wholeNumbers = true;
        slider.minValue = 1;
        slider.maxValue = Mathf.Max(1,actor.Scrap);
        slider.SetValueWithoutNotify(scrapChoice);
        track.raycastTarget = slider.interactable = own && actor.Scrap > 1;
        void Refresh()
        {
            int cost = selectedSkill ? Mathf.Clamp(scrapChoice,selectedSkill.MinScrap,selectedSkill.MaxScrap) : 0;
            string preview = selectedSkill && selectedSkill.iron==IronSkill.CleanUp ? $"Ranks 1-{cost}" :
                selectedSkill && selectedSkill.iron==IronSkill.HeavyMetal ? $"+{12*cost}% DMG" : $"Resist {actor.ScrapDefense}%";
            text.text = $"Scrap {actor.Scrap}/6   /   Spend {cost}   /   {preview}";
        }
        slider.onValueChanged.AddListener(v=>{ scrapChoice=(int)v; Refresh(); });
        updateResourcePanel = () => {
            bool variable = own && selectedSkill && selectedSkill.MaxScrap>selectedSkill.MinScrap;
            slider.maxValue = variable ? Mathf.Min(actor.Scrap,selectedSkill.MaxScrap) : 1;
            scrapChoice = 1;
            slider.SetValueWithoutNotify(1);
            track.raycastTarget = slider.interactable = variable && slider.maxValue>1;
            track.gameObject.SetActive(variable);
            Refresh();
        };
        updateResourcePanel();
    }
    System.Action updateResourcePanel;

    void Inspect(CombatUnitView unit)
    {
        HideDock();
        bool own = unit == currentUnit && CanCommand;
        // An action that is still playing keeps its choice and its status line.
        if (!resolving)
        {
            selectedSkill = null;
            choosingSwap = false;
            statusText.text = own ? "Choose a skill or inspect a unit" : "Inspecting    /    Click empty space to return";
        }
        if (own) peeked = null;
        subject = unit;
        opened = Time.time;
        var a = unit.Actor;
        var data = a.data;
        if (CrawlerRoom.Playing && unit==currentUnit && !resolving)
            statusText.text = $"{CrawlerRoom.Current.ControllerLabel(Controller)}   /   {data.characterName}   /   " + (own ? "Choose a skill" : "Waiting for player");
        dock = commandPanel;
        dock.gameObject.SetActive(true);
        panelFade.alpha = 0;
        var area = portraitAnchor.rect.size;
        var frame = Box(portraitAnchor,"Inspect hero",0,0,area.x-6,area.y-6,Ink);
        Click(frame,ReturnToActive);
        float artSize = Mathf.Min(area.x-10,area.y-34);
        DrawPortrait(frame,unit,artSize,12);
        Label(frame.transform,run && PlayerSide(unit) && !Training ? data.characterName+"   "+run.Progress(data) : data.characterName,
            0,16-area.y*.5f,area.x-12,24,20,Gold);
        bool hero = PlayerSide(unit);
        var skills = hero ? a.equipped.ToArray() :
            data.skills.Concat(data.randomSkills).Where(s=>s && s!=data.lastStand).ToArray();
        float rowWidth = commandRow.rect.width;
        const int columns = 4;
        bool tactics = hero && data.grandmasterTactics;
        int rows = hero ? (skills.Length > 4 ? 3 : 2) : Mathf.Max(2, Mathf.CeilToInt((skills.Length+1f)/columns));
        // The heat panel also holds the Jump Jet landing choice.
        bool heatPanel = hero && (a.HeatArmor || a.equipped.Exists(s=>s && s.pattern==SkillPattern.JumpJet));
        float reserve = (data.gatherScrap || heatPanel) ? commandRow.rect.height*.23f : 0;
        if (data.gatherScrap) ScrapPanel(a,rowWidth,reserve,own);
        else if (heatPanel) HeatPanel(unit,rowWidth,reserve,own);
        float step = Mathf.Min((commandRow.rect.height-reserve) / rows, rowWidth / columns);
        float GridX(int i)
        {
            if (!hero) return (i % columns - 1.5f) * step;
            if (i >= skills.Length) return (i - skills.Length - (data.SpecialSkill ? 1.5f : 1f))*step;
            int perRow = skills.Length > 4 ? 3 : skills.Length;
            return (i % perRow - (perRow-1)*.5f)*step;
        }
        float GridY(int i)
        {
            int row = !hero ? i / columns : i >= skills.Length ? rows-1 : rows==3 ? i/3 : 0;
            return ((rows-1)*.5f - row)*step - reserve*.5f;
        }
        void Add(string title,SkillData skill,Color tint,bool swap=false,bool last=false)
        {
            int i = slots.Count;
            float side = step*.90f;
            bool usable = Usable(unit,skill);
            bool ready = last && usable;
            var rim = Box(commandRow,title,GridX(i),GridY(i),side,side,tint);
            var tile = Box(rim.transform,"Inset",0,0,side-4,side-4,Ink);
            if (skill && skill.skillIcon)
            {
                var icon = Box(tile.transform,"Icon",0,0,side-7,side-7,last && !ready ? Color.gray : Color.white);
                icon.sprite = skill.skillIcon;
                if (last && !ready && locked) icon.material = locked;
                icon.preserveAspect = true;
            }
            else Label(tile.transform,last ? "LAST\nSTAND" : title,0,0,side-5,side-10,17,last ? Color.gray : tint);
            int remaining = skill ? a.GetCooldown(skill) : 0;
            if (remaining > 0)
            {
                var shade = Box(tile.transform,"Cooldown",0,0,side-4,side-4,new Color(.015f,.008f,.035f,.72f));
                Label(shade.transform,remaining.ToString(),0,0,side-6,side-6,38,Color.white);
            }
            else if (last)
            {
                var strip = Box(tile.transform,"State",0,10-side*.5f,side-4,16,ready ? new Color(.1f,.32f,.8f) : Color.black);
                Label(strip.transform,a.UltimateUsed ? "USED" : ready ? "READY" : skill ? "LOCKED" : "NONE",0,0,side-5,16,13,Color.white);
            }
            else if (skill && !usable && !(hero && skill.IsPassive))
            {
                rim.gameObject.AddComponent<CanvasGroup>().alpha = .42f;
            }
            slots.Add((rim,skill,swap,ready,tint));
            void Preview()
            {
                if (!dock || subject!=unit) return;
                if (skill) Describe(unit,skill);
                else
                {
                    heading.text = title;
                    info.text = last ? "No Last Stand equipped." : swap ? "Move to the selected rank. Allies in between shift one rank." : "End this turn without acting.";
                    footer.text = own ? "" : "Inspection only";
                }
            }
            if (last && ready)
            {
                var glow = rim.gameObject.AddComponent<Outline>();
                glow.effectColor = new Color(.14f,.62f,1,.63f);
                glow.effectDistance = new Vector2(5,5);
            }
            BindTooltip(rim,Preview);
            Click(rim,()=>{
                if (!CanCommand || subject!=unit || ((skill || last) && !Usable(unit,skill))) return;
                bool cancel = picked==rim;
                picked = cancel ? null : rim;
                selectedSkill = null;
                passenger = null;
                choosingSwap = false;
                if (!own) return;
                statusText.text = "Choose a skill or inspect a unit";
                updateResourcePanel?.Invoke();
                if (cancel) return;
                if (skill && Usable(unit,skill))
                {
                    selectedSkill = skill;
                    updateResourcePanel?.Invoke();
                    statusText.text = (skill.pattern==SkillPattern.Airlift ? "Choose the first ally    /    " : "Choose target    /    ")+skill.skillName;
                }
                else if (swap)
                {
                    choosingSwap = units.Any(CanSwapWith);
                    statusText.text = choosingSwap ? "Choose a destination rank" : "No available rank";
                }
                else if (!last && !skill && CanCommand && unit == currentUnit) SkipPlayer();
            });
        }
        foreach (var s in skills) Add((tactics ? (GrandmasterTactics.Style(s) == CombatStyle.Melee ? "M\n" : "R\n") : "") + s.skillName,s,data.randomSkills != null && data.randomSkills.Contains(s) ? Lilac : Gold);
        var mint = new Color(.38f,.92f,.7f);
        if (hero)
        {
            if (tactics)
            {
                int i = skills.Length+3;
                var panel = Box(commandRow,"Grandmaster Tactics",GridX(i),GridY(i),step*.9f,step*.9f,Ink);
                float cell = step*.28f;
                Label(panel.transform,"TACTICS",0,step*.22f,step*.88f,step*.26f,16,Gold);
                for (int j=0;j<3;j++)
                {
                    var slot = Box(panel.transform,"Combo "+(j+1),(j-1)*cell,-step*.12f,
                        cell-1,step*.4f,new Color(.18f,.095f,.28f));
                    comboLetters[j] = Label(slot.transform,"",0,0,cell,step*.4f,25,Color.white);
                }
                ShowSequence(a.combo);
                BindTooltip(panel,()=>{
                    heading.text = data.grandmasterTactics.skillName+"   /   "+a.combo.PadRight(3,'-');
                    info.text = GrandmasterTactics.Description(data.grandmasterTactics);
                    footer.text = a.combo.Length == 2 ? "M: "+GrandmasterTactics.Name(a.combo+"M")+"   /   R: "+GrandmasterTactics.Name(a.combo+"R") : "M = Melee   /   R = Ranged";
                });
            }
            else if (data.SpecialSkill)
            {
                var passive=data.SpecialSkill;
                var bait=passive==data.rageBaitSkill ? a.RageBait : null;
                bool scrap=passive==data.gatherScrapSkill;
                string state=bait!=null ? a.BaitChance+"%" : scrap ? "SCRAP" : a.DoubleTrouble ? "DOUBLE" : "3D4";
                int i=skills.Length+3;
                var rim=Box(commandRow,passive.skillName,GridX(i),GridY(i),step*.9f,step*.9f,Gold);
                var tile=Box(rim.transform,"Passive",0,0,step*.9f-4,step*.9f-4,Ink);
                if (passive.skillIcon)
                {
                    var icon=Box(tile.transform,"Icon",0,step*.08f,step*.56f,step*.56f,Color.white);
                    icon.sprite=passive.skillIcon;
                    icon.preserveAspect=true;
                }
                else if (!scrap) Label(tile.transform,passive.skillName,0,step*.1f,step*.8f,step*.5f,16,Gold);
                Label(tile.transform,state,0,-step*.27f,step*.8f,step*.25f,16,Gold);
                BindTooltip(rim,()=>{
                    heading.text=passive.skillName+"   /   "+(scrap ? a.Scrap+" / 6" : state);
                    info.text=passive.EffectText();
                    footer.text=bait!=null ? $"SPECIAL PASSIVE   /   {a.Baits} redirected this battle" :
                        "SPECIAL PASSIVE   /   "+(scrap ? $"Resist {a.ScrapDefense}%" : a.DoubleTrouble ? "Double Trouble is ready" : "Rolls every turn");
                });
            }
            Add("Move",null,mint,true);
            Add("Skip",null,mint);
            Add("Last Stand",data.lastStand,Color.gray,false,true);
        }
        if (run && !Training && unit.Side == CombatSide.Enemies)
        {
            var sigil = Box(commandRow,"Instinct",GridX(skills.Length),GridY(skills.Length),step-6,step-6,Lilac);
            var action = run.EnemyIcon(a);
            if (CharacterData.IsEnemyFrame(action))
            {
                var icon = Node<RawImage>(sigil.transform,"Enemy action",0,0,step-10,step-10);
                icon.texture = action.texture;
                icon.uvRect = new Rect(384f/2048,32f/1612,1280f/2048,1280f/1612);
            }
            else
            {
                var image = Box(sigil.transform,"Enemy action",0,0,step-10,step-10,Color.white);
                image.sprite = action;
                image.preserveAspect = true;
                if (!action) { image.color = Ink; Label(image.transform,data.characterName,0,0,step-14,step-14,20,Lilac); }
            }
            if (skills.Length == 0) Label(commandRow,"Enemy ability",step*.5f,GridY(0),step*2.8f,42,22,Lilac,true);
            BindTooltip(sigil,()=>{
                heading.text = data.characterName+"    /    Rank "+a.position;
                info.text = run.ReadEnemy(a);
                footer.text = "Inspection only";
            });
        }
    }

    // The unit being read while someone else acts. It stays open until the click on empty space or your own turn.
    CombatUnitView peeked;

    void Peek(CombatUnitView unit)
    {
        if (battleEnded || ConsoleVisible || !hud.gameObject.activeInHierarchy) return;
        peeked = unit;
        Inspect(unit);
    }

    public void ReturnToActive()
    {
        if (!CanCommand && peeked)
        {
            peeked = null;
            if (AwaitingOrder) Inspect(currentUnit);
            else HideDock();
        }
        if (CanCommand && hud.gameObject.activeInHierarchy &&
            (subject != currentUnit || choosingSwap || picked || selectedSkill))
            Inspect(currentUnit);
    }

    Graphic hovered;

    void BindTooltip(Graphic source, System.Action preview)
    {
        source.raycastTarget = true;
        var trigger = source.gameObject.AddComponent<EventTrigger>();
        var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_=>{
            if (ConsoleVisible || !source.isActiveAndEnabled) return;
            hovered = source;
            preview();
            skillTooltip.gameObject.SetActive(true);
            ParagraphView.Show(info, skillTooltip);
        });
        var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
        exit.callback.AddListener(_=>skillTooltip.gameObject.SetActive(false));
        trigger.triggers.Add(enter);
        trigger.triggers.Add(exit);
    }

    void DrawPortrait(Image frame, CombatUnitView unit, float artSize, float y)
    {
        var data = unit.Actor.data;
        if (data.selectionPortrait)
        {
            var raw = Node<RawImage>(frame.transform,"Portrait",0,y,artSize,artSize);
            raw.texture = data.selectionPortrait;
            raw.uvRect = data.portraitUV;
        }
        else if (data.DisplaySprite)
        {
            var art = Box(frame.transform,"Sprite",0,y,artSize,artSize,Color.white);
            art.sprite = data.DisplaySprite;
            art.preserveAspect = true;
        }
        else Label(frame.transform,data.characterName,0,y,artSize,artSize,14,Color.white);
    }

    // One entry per action, including repeated actors across adjacent rounds.
    sealed class TurnEntry
    {
        public CombatUnitView unit;
        public int round;
        public Image frame, divider;
        public CanvasGroup fade;
        public Text rank;
        public float x, scale, alpha;
    }

    readonly List<TurnEntry> animating = new();
    int VisibleTurns => 1 + Mathf.Max(0, Mathf.FloorToInt(
        (turnStrip.rect.width - turnStrip.rect.height) / (turnStrip.rect.height * .62f + 6)));

    void ClearOrder()
    {
        foreach (var entry in animating) Destroy(entry.frame.gameObject);
        animating.Clear();
        turnOrder.Clear();
    }

    void RefreshOrder()
    {
        turnStrip.gameObject.SetActive(true);
        var size = turnStrip.rect.size;
        float side = size.y;
        foreach (var old in animating)
        {
            old.alpha = 0;
            old.scale = .4f;
            old.x = (side - size.x) * .5f - 36;
        }
        float left = -size.x * .5f;
        int count = Mathf.Min(VisibleTurns,turnOrder.Count);
        int breaks = count > 0 ? turnOrder[count-1].round - turnOrder[0].round : 0;
        float spare = size.x - side - (count-1)*(side*.62f+6);
        float extra = Mathf.Clamp(spare / Mathf.Max(1,breaks),0,12);
        for (int i = 0; i < count; i++)
        {
            var entry = turnOrder[i];
            var unit = entry.unit;
            entry.scale = i == 0 ? 1 : .62f;
            entry.alpha = i == 0 ? 1 : .57f;
            bool startsRound = i > 0 && entry.round != turnOrder[i-1].round;
            if (startsRound) left += extra;
            entry.x = left + side * entry.scale * .5f;
            left += side * entry.scale + 6;
            if (!entry.frame)
            {
                entry.frame = Box(turnStrip,unit.Actor.data.characterName,entry.x+26,0,side,side,Ink);
                entry.fade = entry.frame.gameObject.AddComponent<CanvasGroup>();
                entry.fade.alpha = 0;
                entry.fade.blocksRaycasts = false;
                entry.frame.transform.localScale = Vector3.one * .46f;
                var tile = Box(entry.frame.transform,"Inset",0,0,side-8,side-8,Ink);
                DrawPortrait(tile,unit,side-8,0);
                var badge = Box(tile.transform,"Rank",side*.5f-16,16-side*.5f,24,24,Ink);
                entry.rank = Label(badge.transform,"",0,0,24,24,20,Color.white);
                animating.Add(entry);
            }
            if (startsRound)
            {
                if (!entry.divider)
                    entry.divider = Box(entry.frame.transform,"Round Divider",0,0,4,side*1.15f,Gold);
                entry.divider.rectTransform.anchoredPosition =
                    Vector2.left * (side*.5f + (6+extra)*.5f/entry.scale);
            }
            if (entry.divider) entry.divider.enabled = startsRound;
            entry.rank.text = unit.Actor.position.ToString();
            entry.frame.color = i == 0 ? Gold : unit.Side == CombatSide.Heroes ? Lilac : new Color(1,.3f,.38f);
        }
    }

    void AnimateOrder()
    {
        float t = 1 - Mathf.Exp(-15 * Time.unscaledDeltaTime);
        for (int i = animating.Count-1; i >= 0; i--)
        {
            var entry = animating[i];
            var rect = entry.frame.rectTransform;
            rect.anchoredPosition = Vector2.Lerp(rect.anchoredPosition,new Vector2(entry.x,0),t);
            rect.localScale = Vector3.Lerp(rect.localScale,Vector3.one * entry.scale,t);
            entry.fade.alpha = Mathf.Lerp(entry.fade.alpha,entry.alpha,t);
            if (entry.alpha == 0 && entry.fade.alpha < .01f)
            {
                Destroy(entry.frame.gameObject);
                animating.RemoveAt(i);
            }
        }
    }

    bool Usable(CombatUnitView u,SkillData s) => s && !s.IsPassive && u.Actor.Scrap >= s.MinScrap && !u.Actor.IsOnCooldown(s) &&
        (s!=u.Actor.data.lastStand || u.Actor.CanUseLastStand()) && s.CanUseFromPosition(u.Actor.position) &&
        units.Any(t=>IsValidTarget(u,t,s));
    void Describe(CombatUnitView u,SkillData s)
    {
        var a=u.Actor;
        string ranks(bool[] mask) => string.Join(" ",Enumerable.Range(1,4).Where(i=>mask!=null && i<=mask.Length && mask[i-1]));
        if (s.IsPassive)
        {
            heading.text = s.skillName;
            info.text = s.EffectText();
            footer.text = "PASSIVE   /   Works while in the loadout";
            return;
        }
        float scale = a.skillMultiplier * (s.skillType == SkillType.Damage ? a.DamageOut : 1f);
        string power = s.RandomDamage ? $"{Mathf.RoundToInt(s.minDamage*scale)}-{Mathf.RoundToInt(s.maxDamage*scale)}" : Mathf.RoundToInt(s.power*scale).ToString();
        power += s.HitsLabel;
        heading.text = s.skillName+"    /    "+s.skillType+(s.skillType == SkillType.Status ? "" : " "+power);
        info.text = (a.skillMultiplier > 1 && !string.IsNullOrEmpty(s.description) ? "Base effect    /    " : "") + s.EffectText();
        string gate = s==a.data.lastStand ? "    /    HP <= "+a.data.lastStandHPThreshold+"%" : "";
        string targetLabel = s.SpecialTargets != null ? s.SpecialTargets : s.pattern==SkillPattern.Meltdown ? "All enemies" : s.pattern==SkillPattern.Napalm ? "Target + behind" : s.iron == IronSkill.Sanctuary ? "Party" : s.iron == IronSkill.CleanUp ? "AOE 1 / 1-2 / 1-3" :
            (s.pattern == SkillPattern.AllEnemies ? "AOE" : s.targetSide.ToString()) + " " + ranks(s.targetPositions);
        string interval = s.BattleLimit > 0 ? s.Interval : $"Cooldown {s.cooldown}";
        footer.text = $"From {ranks(s.usablePositions)}    /    {targetLabel}    /    {interval}"+gate+
            (u!=currentUnit ? "    /    Inspect" : Usable(u,s) ? "" : "    /    Unavailable");
    }
    void LateUpdate()
    {
        FitBattle();
        if (skillTooltip.gameObject.activeSelf && (!hovered || !hovered.isActiveAndEnabled || ConsoleVisible))
            skillTooltip.gameObject.SetActive(false);
        if (!hud || !hud.gameObject.activeInHierarchy) return;
        AnimateOrder();
        UpdateTurnBanner();
        // The action that just started closed the panel.
        if (peeked && !battleEnded && !CanCommand && !film && (!dock || subject!=peeked))
        {
            Inspect(peeked);
            opened = Time.time-1;
        }
        float pulse = .5f+.5f*Mathf.Sin(Time.time*6);
        var cam = Camera.main;
        bool picking = CanCommand && (choosingSwap || selectedSkill);
        for (int i=plates.Count-1;i>=0;i--)
        {
            var plate = plates[i];
            var (unit,root,fill,loss) = (plate.unit,plate.root,plate.fill,plate.loss);
            if (!unit)
            {
                displayedHealth.Remove(unit);
                Destroy(root.gameObject);
                plates.RemoveAt(i);
                continue;
            }
            var a=unit.Actor;
            var position = cam.WorldToScreenPoint(unit.transform.position+Vector3.up*unit.LabelHeight);
            root.position = position;
            float spacing = cam.WorldToScreenPoint(unit.transform.position+Vector3.right*2.5f).x-position.x;
            root.localScale=Vector3.one*Mathf.Min(1,spacing/(134*hud.lossyScale.x));
            bool legal=choosingSwap ? CanSwapWith(unit) : Legal(unit);
            unit.Dimmed = picking && !legal && unit!=currentUnit && unit!=passenger;
            if (film && !impactCamera) continue;
            float ratio=(float)a.currentHP/a.MaxHP;
            fill.localScale=Vector3.Lerp(fill.localScale,new Vector3(ratio,1,1),Time.deltaTime*10);
            // The orange part shows what the last hit took and drains slowly.
            loss.localScale=new Vector3(Mathf.Max(fill.localScale.x,Mathf.MoveTowards(loss.localScale.x,ratio,Time.deltaTime*.45f)),1,1);
            if (!displayedHealth.TryGetValue(unit,out int shown) || shown!=a.currentHP)
            {
                displayedHealth[unit]=a.currentHP;
                plate.hp.text=$"{a.currentHP} / {a.MaxHP}";
            }
            plate.mark.text=passenger && unit==passenger ? "SEAT 1" : unit==currentUnit ? (legal ? "TURN / TARGET" : activeMarker) :
                legal ? "TARGET" : unit==subject ? "VIEW" : "";
            plate.mark.color=legal ? Color.green : unit==currentUnit ? Gold : Lilac;
            plate.background.color=unit==currentUnit ? Color.Lerp(Ink,new Color(.52f,.29f,.06f),.6f+.3f*pulse) : Ink;
            ShowBadges(plate);
            plate.mark.rectTransform.anchoredPosition=Vector2.up*(plate.markHeight+4*pulse);
        }
        if (!dock) return;
        panelFade.alpha=Mathf.SmoothStep(0,1,(Time.time-opened)*8);
        foreach(var slot in slots)
        {
            bool chosen = slot.rim==picked;
            float scale = chosen ? 1.075f : slot.ready ? 1+.045f*pulse : 1;
            var tr=slot.rim.rectTransform;
            tr.localScale=Vector3.Lerp(tr.localScale,Vector3.one*scale,Time.deltaTime*17);
            tr.GetChild(0).localScale=Vector3.one*(chosen ? .90f : slot.ready ? .94f : 1);
            slot.rim.color=chosen ? Color.white : slot.ready ? Color.Lerp(new Color(.14f,.43f,1),Color.cyan,pulse) : slot.tint;
        }
    }

    // Outlined, so it stays readable over sprites, effects and other labels.
    Text Popup(string text,float w,float h,int size,Color color)
    {
        var label = Label(hud,text,0,0,w,h,size,color);
        var outline = label.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(.05f,.02f,.09f,.95f);
        outline.effectDistance = new Vector2(2.5f,2.5f);
        return label;
    }

    IEnumerator FloatNumber(Vector3 position,int amount)
    {
        Sfx.Play(amount>0 ? Cue.Heal : Cue.Hit);
        var label = Popup(amount.ToString("+0;-0;0"),155,60,48,
            amount>0 ? new Color(.49f,1,.72f) : new Color(1,.62f,.54f));
        Vector3 start = Camera.main.WorldToScreenPoint(position);
        for(float t=0;t<.6f;t+=Time.deltaTime)
        {
            float p=t/.6f;
            label.transform.position=start+Vector3.up*((1-(1-p)*(1-p))*88*hud.lossyScale.y);
            label.transform.localScale=Vector3.one*(1+.3f*Mathf.Sin(p*Mathf.PI));
            label.canvasRenderer.SetAlpha(1-Mathf.SmoothStep(0,1,(p-.55f)/.45f));
            yield return null;
        }
        Destroy(label.gameObject);
    }

    public IEnumerator ExitMarch()
    {
        HideDock();
        foreach(var plate in plates) plate.root.gameObject.SetActive(false);
        var veil=Box(hud,"Fade",0,0,9000,9000,Color.clear);
        hud.GetComponent<Canvas>().sortingOrder=55;
        var starts=units.Select(u=>u.transform.position).ToArray();
        var cam=Camera.main;
        float edge=cam.ViewportToWorldPoint(new Vector3(1,.5f,starts[0].z-cam.transform.position.z)).x+2;
        float distance=edge-starts.Min(p=>p.x);
        for(float t=0;t<2.6f;t+=Time.deltaTime)
        {
            float p=t/2.6f;
            for(int i=0;i<units.Count;i++)
            {
                float stride=Mathf.Abs(Mathf.Sin(t*12+i*1.7f));
                units[i].transform.position=starts[i]+new Vector3(distance*p*(.68f+.32f*p),.16f*stride,0);
            }
            veil.color=Color.black*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.87f,1,p));
            yield return null;
        }
        hud.GetComponent<Canvas>().sortingOrder=25;
        Destroy(veil.gameObject);
    }
}

