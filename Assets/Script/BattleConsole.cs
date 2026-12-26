using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using System.Linq;
#endif

public partial class CombatManager
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    bool noCooldown, immortal;
    CharacterData dummy;
    bool Training => savedUnits != null;
    CombatUnitView[] savedUnits, savedInitiative;
    CombatUnitView savedCurrent;
    TurnEntry[] savedOrder;
    int savedRound;
    string savedDepth;

    void ConfigureDebug(CombatActor actor, CombatSide side)
    {
        if (side != CombatSide.Heroes) return;
        actor.noCooldown = noCooldown;
        actor.immortal = immortal;
        if (!Training) return;
        actor.equipped.Clear();
        actor.equipped.AddRange(actor.data.skills.Where(s=>s && s!=actor.data.lastStand && s!=actor.data.SpecialSkill).Distinct().Take(6));
    }

    System.Collections.IEnumerator WaitDummy()
    {
        yield return new WaitForSeconds(.08f);
        EndTurn();
    }

    void BuildDummy(CombatUnitView view)
    {
        var wood = new Color(.48f,.27f,.14f);
        var paint = view.Side == CombatSide.Heroes ? Lilac : new Color(.9f,.12f,.19f);
        void Part(PrimitiveType type, Vector3 position, Vector3 dimensions, Color color)
        {
            var part = GameObject.CreatePrimitive(type);
            part.GetComponent<Collider>().enabled = false;
            part.transform.SetParent(view.transform,false);
            part.transform.localPosition = position;
            part.transform.localScale = dimensions;
            var props = new MaterialPropertyBlock();
            props.SetColor("_BaseColor",color);
            props.SetColor("_Color",color);
            part.GetComponent<Renderer>().SetPropertyBlock(props);
        }
        Part(PrimitiveType.Cube,new Vector3(0,-.55f,0),new Vector3(.2f,1.46f,.2f),wood);
        Part(PrimitiveType.Cube,new Vector3(0,-1.18f,0),new Vector3(1,.2f,.65f),wood);
        Part(PrimitiveType.Cube,new Vector3(0,.08f,0),new Vector3(1.56f,.18f,.18f),wood);
        Part(PrimitiveType.Sphere,new Vector3(0,.79f,0),Vector3.one*.52f,wood);
        Part(PrimitiveType.Sphere,Vector3.zero,new Vector3(1,1,.45f),paint);
        Part(PrimitiveType.Sphere,new Vector3(0,0,-.14f),new Vector3(.67f,.67f,.24f),Color.white);
        Part(PrimitiveType.Sphere,new Vector3(0,0,-.24f),new Vector3(.33f,.33f,.1f),paint);
    }

    void EnterTraining()
    {
        savedUnits = units.ToArray();
        savedInitiative = initiative;
        savedCurrent = currentUnit;
        savedRound = queuedRound;
        savedOrder = turnOrder.ToArray();
        savedDepth = depthLabel.text;
        foreach (var u in savedUnits) u.gameObject.SetActive(false);
        foreach (var plate in plates) plate.root.gameObject.SetActive(false);
        units.Clear();
        ClearOrder();
        foreach (var e in savedOrder) { e.frame=null; e.divider=null; }
        if (!dummy)
        {
            dummy = ScriptableObject.CreateInstance<CharacterData>();
            dummy.characterName = "Dummy";
            dummy.maxHP = 1000000;
            dummy.minSpeed = dummy.maxSpeed = -100;
        }
        var data = savedCurrent.Actor.data;
        SpawnTeam(new[]{dummy,data,dummy,dummy},heroPositions,CombatSide.Heroes);
        SpawnTeam(new[]{dummy,dummy,dummy,dummy},enemyPositions,CombatSide.Enemies);
        depthLabel.text = "Training    /    F2   test end";
        BeginEncounter();
    }

    void LeaveTraining()
    {
        HideDock();
        ClearOrder();
        foreach (var u in units) Destroy(u.gameObject);
        units.Clear();
        units.AddRange(savedUnits);
        savedUnits = null;
        initiative = savedInitiative;
        currentUnit = savedCurrent;
        queuedRound = savedRound;
        turnOrder.AddRange(savedOrder);
        depthLabel.text = savedDepth;
        foreach (var u in units)
        {
            u.gameObject.SetActive(true);
            ConfigureDebug(u.Actor,u.Side);
        }
        foreach (var plate in plates) plate.root.gameObject.SetActive(units.Contains(plate.unit));
        resolving = battleEnded = false;
        RefreshOrder();
        Inspect(currentUnit);
    }

    string ChangeCharacter(string name)
    {
        var db = Resources.Load<EndlessData>("EndlessRun")?.roster;
        if (!db) return "Character database unavailable";
        var source = db.Members().FirstOrDefault(h=>string.Equals(h.characterName,name,System.StringComparison.OrdinalIgnoreCase));
        if (!source) return "Available: "+string.Join(", ",db.Members().Select(h=>h.characterName));
        var old = currentUnit.Actor;
        var data = run && !Training ? run.ReplaceMember(old.data,source) : source;
        if (!data) return "Character not in party";
        var actor = new CombatActor(data,old.position) { side=old.side, Speed=old.Speed };
        var view = Instantiate(unitPrefab,currentUnit.transform.position,currentUnit.transform.rotation,transform);
        view.gameObject.layer = currentUnit.gameObject.layer;
        view.Initialize(actor,CombatSide.Heroes,this);
        if (run && !Training) run.Prepare(view);
        else actor.equipped.AddRange(CombatActor.DrawSkills(data));
        ConfigureDebug(actor,CombatSide.Heroes);
        units[units.IndexOf(currentUnit)] = view;
        for (int i=0;i<initiative.Length;i++) if (initiative[i]==currentUnit) initiative[i]=view;
        foreach (var e in turnOrder)
            if (e.unit==currentUnit)
            {
                if (e.frame) Destroy(e.frame.gameObject);
                animating.Remove(e);
                e.frame=null;
                e.divider=null;
                e.unit=view;
            }
        Destroy(currentUnit.gameObject);
        currentUnit=view;
        Track(view);
        view.SetSelected(true);
        RefreshOrder();
        Inspect(view);
        return Status();
    }

    RectTransform terminal;
    Keyboard keyboard;
    Text prompt, output;
    string command="", previousCommand="";
    bool ConsoleVisible => terminal;
    const string Help =
        "status     /     crit [off]     /     last     /     reset     /     heal\n"+
        "hp h1 25     /     hp e2 1     /     win     /     close\nevent heal     /     event study     /     event recruit     /     event bless\nno cooldown    /    immortal    /    test battle    /    test end    /    change character Sawia    /    dice 111";

    void Update()
    {
        if (CrawlerRoom.Playing) return;
        var keys=Keyboard.current;
        if(keys==null) return;
        if(keys.f2Key.wasPressedThisFrame)
        {
            if(terminal) CloseTerminal();
            else if(CanCommand) OpenTerminal(keys);
            return;
        }
        if(!terminal) return;
        if(keys.escapeKey.wasPressedThisFrame){CloseTerminal(); return;}
        if(keys.upArrowKey.wasPressedThisFrame) command=previousCommand;
        if(keys.backspaceKey.wasPressedThisFrame && command.Length>0)
            command=command.Substring(0,command.Length-1);
        if(keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)
        {
            string line=command.Trim().ToLowerInvariant();
            command="";
            if(line.Length>0)
            {
                previousCommand=line;
                var response=Execute(line);
                if(!terminal) return;
                output.text="> "+line+"\n"+response;
            }
        }
        prompt.text="> "+command+" _";
    }

    void OpenTerminal(Keyboard keys)
    {
        keyboard=keys;
        keyboard.onTextInput+=TypeChar;
        if(EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
        terminal=Overlay("Battle console",150);
        Box(terminal,"Block",0,0,9000,9000,new Color(0,0,0,.69f)).raycastTarget=true;
        var panel=Box(terminal,"Terminal",0,0,1340,500,Ink).transform;
        Box(panel,"Accent",0,247,1340,6,Lilac);
        Label(panel,"OC CRAWLER    /    BATTLE LAB                      F2 or Esc to close",0,184,1250,64,37,Gold,true);
        var guide=Label(panel,Help,0,87,1250,111,32,Lilac,true);
        output=Label(panel,Status(),0,-45,1250,132,30,Color.white,true);
        prompt=Label(panel,"> _",0,-181,1250,64,36,Color.white,true);
        foreach(var text in new[]{guide,output,prompt})
        {
            text.font=Resources.Load<Font>("Fonts/OCCrawler");
            text.supportRichText=false;
        }
    }
    void TypeChar(char c)
    {
        if(command.Length<64 && c>=32 && c<=126) command+=c;
    }
    void OnDisable() => CloseTerminal();
    void CloseTerminal()
    {
        if(keyboard!=null) keyboard.onTextInput-=TypeChar;
        keyboard=null;
        if(terminal) Destroy(terminal.gameObject);
        terminal=null;
        command="";
    }
    string Status()
    {
        var a=currentUnit.Actor;
        return $"No cooldown {noCooldown}    Immortal {immortal}    Training {Training}\n"+$"{a.data.characterName}   H{a.position}   HP {a.currentHP}/{a.MaxHP}   Forced crit {a.forceCritical}\n"+
            string.Join("    ",units.Select(u=>(u.Side==CombatSide.Heroes?"H":"E")+u.Actor.position+" "+u.Actor.data.characterName+" "+u.Actor.currentHP));
    }
    System.Collections.IEnumerator PreviewEvent(Discovery entry)
    {
        resolving=true;
        Curtain(true);
        yield return run.PreviewDiscovery(entry);
        Curtain(false);
        resolving=false;
        Inspect(currentUnit);
    }
    string Execute(string line)
    {
        var args=line.Split(new[]{' '},System.StringSplitOptions.RemoveEmptyEntries);
        var actor=currentUnit.Actor;
        if(line=="close"){CloseTerminal();return "";}
        if(line=="help")return "crit = force next hit + crit. last = lower HP and clear cooldowns. reset = clear cooldowns.\nH1-H4 heroes, E1-E4 enemies, front first. heal = all living heroes. win = clear fight.";
        if(line=="status")return Status();
        if(resolving || battleEnded || currentUnit.Side!=CombatSide.Heroes) return "Wait for a hero turn.";
        if(line=="test battle" || line=="test")
        {
            if (Training) return "Already training. Use test end.";
            CloseTerminal();
            EnterTraining();
            return "";
        }
        if(line=="test end" || (Training && line=="win"))
        {
            if (!Training) return "No test running.";
            CloseTerminal();
            LeaveTraining();
            return "";
        }
        if (args[0]=="dice")
        {
            if (args.Length!=2 || args[1].Length!=3 || args[1].Any(c=>c<'1' || c>'4')) return "Use three numbers from 1 to 4, such as dice 133.";
            FoolsTrick.Forced=args[1].Select(c=>c-'0').ToArray();
            return "Rolls "+args[1]+" at the start of the next Robin turn.";
        }
        if (line.StartsWith("change character")) return ChangeCharacter(line.Substring(16).Trim());
        if (line=="nocooldown" || line=="no cooldown" || line=="immortal")
        {
            if (line=="immortal") immortal=!immortal;
            else noCooldown=!noCooldown;
            foreach (var u in units)
            {
                ConfigureDebug(u.Actor,u.Side);
                if (noCooldown && u.Side==CombatSide.Heroes) u.Actor.ResetCooldowns();
            }
            Inspect(currentUnit);
            return Status();
        }
        if(line=="crit" || line=="crit off")
        {
            actor.forceCritical=line=="crit";
            return actor.forceCritical ? "Next valid skill by this hero will hit and crit." : "Forced crit cleared.";
        }
        if(line is "event heal" or "event study" or "event recruit" or "event bless")
        {
            if(!run || Training) return "Event previews require a normal run.";
            var kind=line=="event heal" ? Reward.Heal : line=="event study" ? Reward.Study : line=="event bless" ? Reward.Bless : Reward.Recruit;
            var entry=run.PreviewData(kind);
            if(entry==null) return "No event configured for this type.";
            CloseTerminal();
            StartCoroutine(PreviewEvent(entry));
            return "";
        }
        if(line=="win")
        {
            CloseTerminal();
            foreach(var u in units) if(u.Side==CombatSide.Enemies) u.Actor.currentHP=0;
            EndTurn();
            return "";
        }
        if(line=="last")
        {
            var skill=actor.data.lastStand;
            int threshold=Mathf.FloorToInt(actor.MaxHP*actor.data.lastStandHPThreshold/100f);
            if(!skill || threshold<1) return "No reachable Last Stand on this hero.";
            actor.currentHP=Mathf.Min(actor.currentHP,threshold);
            actor.ResetCooldowns();
        }
        else if(line=="reset") actor.ResetCooldowns();
        else if(line=="heal")
        {
            foreach(var u in units)
                if(u.Side==CombatSide.Heroes) u.Actor.currentHP=u.Actor.MaxHP;
        }
        else if(args.Length==3 && args[0]=="hp" && args[1].Length==2 &&
            (args[1][0]=='h'||args[1][0]=='e') && int.TryParse(args[2],out int hp))
        {
            var side=args[1][0]=='h'?CombatSide.Heroes:CombatSide.Enemies;
            var target=units.FirstOrDefault(u=>u.Side==side && u.Actor.position==args[1][1]-'0');
            if(!target) return "Empty or invalid rank.";
            if(hp<1 || hp>target.Actor.MaxHP) return "Use 1 to "+target.Actor.MaxHP;
            target.Actor.currentHP=hp;
        }
        else return "Unknown command. Type help.";
        foreach(var u in units) u.React();
        Inspect(currentUnit);
        if(line=="last" && !Usable(currentUnit,actor.data.lastStand))
            return "HP set. Check skill ranks and available targets.";
        return Status();
    }
#else
    bool Training => false;
    bool ConsoleVisible => false;
#endif
}
