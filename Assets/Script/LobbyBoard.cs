using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

// The multiplayer select screen. It is built once, and every edit from any player refreshes it.
public sealed partial class CrawlerRoom
{
    Action refreshLobby;
    static readonly Color Azure=new(.33f,.79f,1), Rose=new(1,.41f,.55f), Mint=new(.43f,.96f,.73f);
    static readonly Color Quiet=new(.105f,.063f,.17f), Lit=new(.36f,.2f,.56f);
    LobbyPiece held;
    RectTransform dragCard;
    Action<CharacterData> dragFace, showHero;
    Text dragName, lobbyHint;
    string warning;
    float warnedAt;

    Action<string,bool> LobbyButton(float x,float y,float w,float h,Action click)
    {
        var button=MakeButton("",x,y,w,click,true,h,out var label);
        button.name="Lobby action";
        return (caption,enabled)=>{
            label.text=caption;
            button.interactable=enabled;
            button.image.color=enabled ? Purple : Ink;
            label.color=enabled ? Cream : Violet;
        };
    }

    Color Accent(int team) => team==Spectator ? Violet : team==1 ? Rose : Azure;
    string TeamName(int team) => team==Spectator ? "SPECTATORS" : !duel ? "PARTY" : team==0 ? "TEAM A" : "TEAM B";

    void Lobby()
    {
        if (refreshLobby!=null) { refreshLobby(); return; }
        Page();
        held=null;
        warning=null;
        Line(duel?"VERSUS":"CO-OP",-590,361,300,70,52,Cream);
        if (!networked) Line("LOCAL PLAY",0,361,530,64,40,Violet);
        else
        {
            Line($"ROOM   {roomCode}",-80,361,364,64,40,Violet);
            Button copy=null;
            Text caption=null;
            copy=MakeButton("COPY",200,361,160,()=>StartCoroutine(CopyRoomCode(copy,caption)),true,54,out caption);
        }
        var you=Line("",540,361,410,54,26,Cream);
        refreshLobby=()=>you.text=!networked ? (duel?"PASS AND PLAY":"ONE PLAYER") :
            $"YOU   {PlayerLabel(seat)}   /   {teams.Count(t=>t!=Absent)} OF {Seats}";

        TeamColumn(0,-540);
        if (duel) TeamColumn(1,540);
        bool compact=duel || networked;
        HeroHall(compact ? 6 : 4,compact ? 236 : 520);
        if (duel) HeroDetail(0,44,640,networked ? 226 : 300);
        else HeroDetail(540,317,410,585);
        if (networked)
        {
            if (duel) Zone(Spectator,0,-227,640,76,4);
            else
            {
                Zone(0,0,-29,640,126,2);
                Zone(Spectator,0,-187,640,150,2);
            }
        }

        Panel(0,-290,1410,2,Purple);
        ButtonAt("LEAVE",-630,-346,200,()=>Leave());
        lobbyHint=Line("",-60,-346,890,84,23,Cream);
        var launch=LobbyButton(570,-346,330,68,()=>{
            if (host) Launch(Guid.NewGuid().GetHashCode());
            else Ask(Lobbying.Ready,seat,0);
        });
        refreshLobby+=()=>{
            if (host) launch(Ready ? "START BATTLE" : !Assigned ? "TEAM IS EMPTY" : "WAITING FOR READY",Ready);
            else launch(!Plays(seat) ? "SPECTATING" : Confirmed(seat) ? "UNREADY" : "READY",Plays(seat));
            lobbyHint.text=warning!=null && Time.unscaledTime<warnedAt+4 ? warning : held ? HeldHint() :
                !networked ? "Drag a hero onto a rank. Drag between ranks to trade places." :
                duel && !Assigned ? "Share the room code. Drag a player to the empty team." :
                !Plays(seat) ? "You are watching. Click a team to join it." :
                !host && Confirmed(seat) ? "Ready. Waiting for the host." :
                "Drag heroes onto your ranks. Drag a player to a team, to spectators, or onto a rank to share control.";
        };
        // Last, so it stays above everything.
        var card=Panel(0,0,104,104,Violet);
        dragCard=card.rectTransform;
        dragFace=Portrait(0,0,96,96,dragCard);
        dragName=Line("",0,0,100,90,22,Cream);
        dragName.transform.SetParent(dragCard,false);
        dragCard.gameObject.SetActive(false);
        showHero(roster[picks[Mathf.Max(0,Array.IndexOf(owners,seat,0,Slots))]]);
        refreshLobby();
    }

    string HeldHint() => held.kind==LobbyPiece.Kind.Player ? $"{PlayerLabel(held.index)}   /   Choose a team, spectators or a rank." :
        $"{HeldHero(held).characterName}   /   Choose a rank.";
    CharacterData HeldHero(LobbyPiece piece) => roster[piece.kind==LobbyPiece.Kind.Hero ? piece.index : picks[piece.index]];

    LobbyPiece Piece(Graphic surface,LobbyPiece.Kind kind,int index)
    {
        surface.raycastTarget=true;
        var piece=surface.gameObject.AddComponent<LobbyPiece>();
        piece.kind=kind;
        piece.index=index;
        piece.Clicked=ClickPiece;
        piece.Dropped=Combine;
        piece.Hovered=p=>{ if (p && !held && p.kind<=LobbyPiece.Kind.Rank) showHero(HeldHero(p)); };
        piece.Grabbed=p=>{
            if (p.kind==LobbyPiece.Kind.Zone) return false;
            Hold(p);
            bool person=p.kind==LobbyPiece.Kind.Player;
            dragFace(person ? null : HeldHero(p));
            dragName.text=person ? PlayerLabel(p.index) : "";
            dragCard.gameObject.SetActive(true);
            return true;
        };
        piece.Dragged=point=>dragCard.position=point;
        piece.Released=()=>{ dragCard.gameObject.SetActive(false); Hold(null); };
        return piece;
    }

    void Hold(LobbyPiece piece)
    {
        held=piece;
        if (piece) { warning=null; Sfx.Play(Cue.Grab); }
        refreshLobby?.Invoke();
    }

    // Clicking a piece and then a target does the same as dragging.
    void ClickPiece(LobbyPiece piece)
    {
        if (held==piece) { Hold(null); return; }
        if (held && (piece.kind==LobbyPiece.Kind.Rank || held.kind==LobbyPiece.Kind.Player && piece.kind==LobbyPiece.Kind.Zone))
        {
            var source=held;
            Hold(null);
            Combine(source,piece);
        }
        else if (piece.kind==LobbyPiece.Kind.Zone) Ask(Lobbying.Team,seat,piece.index);
        else Hold(piece);
    }

    void Combine(LobbyPiece source,LobbyPiece target)
    {
        var (from,to)=(source.kind,target.kind);
        if (from==LobbyPiece.Kind.Player)
        {
            if (to==LobbyPiece.Kind.Player) Ask(Lobbying.Team,source.index,teams[target.index]);
            else if (to==LobbyPiece.Kind.Zone) Ask(Lobbying.Team,source.index,target.index);
            else if (to==LobbyPiece.Kind.Rank)
            {
                int side=target.index/4;
                if (teams[source.index]!=side) Ask(Lobbying.Team,source.index,side);
                else Ask(Lobbying.Owner,target.index,source.index);
            }
        }
        else if (to==LobbyPiece.Kind.Rank) Ask(Lobbying.Hero,target.index,from==LobbyPiece.Kind.Hero ? source.index : picks[source.index]);
        else if (from==LobbyPiece.Kind.Rank && to==LobbyPiece.Kind.Player) Ask(Lobbying.Owner,source.index,target.index);
    }

    void Ask(Lobbying what,int at,int value)
    {
        warning=Refusal(seat,what,at,value);
        if (warning==null)
        {
            Sfx.Play(what==Lobbying.Ready ? Cue.Ready : Cue.Drop);
            Change(seat,what,at,value);
            return;
        }
        warnedAt=Time.unscaledTime;
        refreshLobby?.Invoke();
    }

    // Portrait, or the full sprite of a hero without one.
    Action<CharacterData> Portrait(float x,float y,float w,float h,Transform parent=null)
    {
        var art=Node<RawImage>("Hero",x,y,w,h);
        var fallback=Panel(x,y,w,h,Color.white);
        fallback.preserveAspect=true;
        if (parent) { art.transform.SetParent(parent,false); fallback.transform.SetParent(parent,false); }
        return hero=>{
            art.enabled=hero && hero.selectionPortrait;
            fallback.enabled=hero && !hero.selectionPortrait && hero.DisplaySprite;
            if (art.enabled) { art.texture=hero.selectionPortrait; art.uvRect=hero.portraitUV; }
            if (fallback.enabled) fallback.sprite=hero.DisplaySprite;
        };
    }

    void HeroHall(int columns,float height)
    {
        int rows=Mathf.CeilToInt(roster.Length/(float)columns);
        float w=640f/columns, h=Mathf.Min(height/rows,w*1.25f);
        for (int i=0;i<roster.Length;i++)
        {
            int id=i;
            float x=(i%columns-(columns-1)*.5f)*w, y=317-h*(i/columns+.5f), side=Mathf.Min(w-14,h-34);
            var card=Panel(x,y,w-6,h-6,Quiet);
            Portrait(x,y+11,side,side)(roster[id]);
            Line(roster[id].characterName,x,y-h*.5f+17,w-14,24,17,Cream);
            var piece=Piece(card,LobbyPiece.Kind.Hero,id);
            refreshLobby+=()=>card.color=held==piece ? Violet : Array.IndexOf(picks,id,0,Slots)>=0 ? Lit : Quiet;
        }
    }

    void TeamColumn(int side,float x)
    {
        bool zone=duel && networked;
        float top=317;
        if (zone) { Zone(side,x,top-58,410,116,2); top-=124; }
        else
        {
            Panel(x,top-25,410,50,Quiet);
            Panel(x,top-2,410,4,Accent(side));
            Line(!duel ? "PARTY RANKS" : TeamName(side)+(networked ? "" : $"   /   PLAYER {side+1}"),x,top-26,390,44,27,Accent(side));
            top-=56;
        }
        float step=(top+278)/4;
        for (int rank=0;rank<4;rank++) RankRow(side*4+rank,x,top-step*(rank+.5f),step-8,Accent(side));
    }

    void RankRow(int slot,float x,float y,float h,Color accent)
    {
        var row=Panel(x,y,410,h,Ink);
        var stripe=Panel(x-202,y,6,h,accent);
        Line((slot%4+1).ToString(),x-175,y,40,58,32,accent);
        float side=Mathf.Min(h-10,104);
        var face=Portrait(x-148+side*.5f,y,side,side);
        float left=x-138+side, width=x+200-left;
        var name=Line("",left+width*.5f,y+(networked ? 15 : 0),width,38,26,Cream);
        var owner=Line("",left+width*.5f,y-18,width,28,18,accent);
        var piece=Piece(row,LobbyPiece.Kind.Rank,slot);
        refreshLobby+=()=>{
            int id=owners[slot];
            bool mine=!networked || id==seat;
            row.color=held==piece ? Violet : mine ? Lit : Quiet;
            stripe.color=mine ? accent : Purple;
            face(id<0 ? null : roster[picks[slot]]);
            name.text=id<0 ? "OPEN" : roster[picks[slot]].characterName;
            owner.text=!networked ? "" : id<0 ? "WAITING FOR A PLAYER" : PlayerLabel(id)+(id==seat ? "   YOU" : "");
        };
    }

    // A team or the spectators. Shows its players and takes a dropped one.
    void Zone(int team,float x,float y,float w,float h,int columns)
    {
        var area=Panel(x,y,w,h,Quiet);
        Panel(x,y+h*.5f-2,w,4,Accent(team));
        var title=Line("",x,y+h*.5f-19,w-20,28,20,Accent(team));
        Piece(area,LobbyPiece.Kind.Zone,team);
        int limit=team==Spectator ? 8 : 4;
        int rows=team==Spectator && columns==4 ? 1 : Mathf.CeilToInt(limit/(float)columns);
        float cw=(w-10)/columns, ch=(h-40)/rows;
        refreshLobby+=()=>title.text=$"{TeamName(team)}   {Members(team).Count()}"+(team==Spectator ? "" : " / 4");
        for (int i=0;i<rows*columns;i++)
        {
            int at=i;
            float cx=x+(i%columns-(columns-1)*.5f)*cw, cy=y+h*.5f-36-ch*(i/columns+.5f);
            var chip=Panel(cx,cy,cw-6,ch-4,Purple);
            var label=Line("",cx,cy,cw-14,ch-6,19,Cream);
            var piece=Piece(chip,LobbyPiece.Kind.Player,0);
            refreshLobby+=()=>{
                var here=Members(team).Skip(at).ToArray();
                // shortcut: the last chip only counts further spectators, give them a second row if rooms grow.
                bool more=at==rows*columns-1 && here.Length>1;
                chip.gameObject.SetActive(here.Length>0);
                label.gameObject.SetActive(here.Length>0);
                if (here.Length==0) return;
                int id=piece.index=here[0];
                chip.color=held==piece ? Violet : id==seat ? Lit : Purple;
                label.text=PlayerLabel(id)+(more ? $"   +{here.Length-1}" : id==0 ? "   HOST" : team==Spectator ? "" : Confirmed(id) ? "   READY" : "   ...");
                label.color=id>0 && team!=Spectator && Confirmed(id) ? Mint : Cream;
            };
        }
    }

    // Stats and skills of the hero under the pointer. Point at a skill to read it.
    void HeroDetail(float x,float top,float w,float h)
    {
        bool tall=h>400;
        var box=Panel(x,top-h*.5f,w,h,new Color(.075f,.035f,.13f,.95f));
        var name=Line("",tall ? x : x-w*.25f,top-22,tall ? w-20 : w*.5f-20,38,28,Cream);
        var stats=Line("",tall ? x : x+w*.25f,top-(tall ? 58 : 22),tall ? w-20 : w*.5f-16,34,18,Violet);
        float y=top-(tall ? 82 : 46), side=tall ? (w-16)/4 : (w-16)/8;
        var tiles=new (Image rim,Image icon,Text label)[8];
        var skills=new SkillData[8];
        CharacterData shown=null;
        var title=Line("",x,y-side*(tall ? 2 : 1)-20,w-20,32,22,Mint);
        float textTop=y-side*(tall ? 2 : 1)-38, foot=48;
        float textHeight=textTop-(top-h)-foot;
        // ParagraphView scrolls long text, so it gets a frame of its own.
        var effect=Line("",x,textTop-textHeight*.5f,w-24,textHeight,19,Cream);
        var ranks=Line("",x,top-h+foot*.5f,w-20,foot-4,16,Violet);
        void Read(int i)
        {
            var skill=skills[i];
            for (int n=0;n<8;n++) tiles[n].rim.color=n==i ? Cream : Purple;
            title.text=!skill ? "" : skill.skillName+(i==6 ? "   /   LAST STAND" : i==7 ? "   /   SPECIAL" : "");
            effect.text=!skill ? "" : i==7 && shown.grandmasterTactics ? GrandmasterTactics.Description(skill) : skill.EffectText();
            ParagraphView.Show(effect);
            ranks.text=!skill ? "" : i==7 ? "Always active" : GuildSelection.RankText(skill,i==6 ? shown.lastStandHPThreshold : 0);
        }
        for (int i=0;i<8;i++)
        {
            int id=i;
            float cx=tall ? x+(i%4-1.5f)*side : x+(i-3.5f)*side, cy=y-side*(tall ? i/4+.5f : .5f);
            var rim=Panel(cx,cy,side-6,side-6,Purple);
            Panel(cx,cy,side-10,side-10,Ink);
            var icon=Panel(cx,cy,side-12,side-12,Color.white);
            icon.preserveAspect=true;
            tiles[i]=(rim,icon,Line("",cx,cy,side-14,side-14,15,Cream));
            rim.raycastTarget=true;
            var hover=rim.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
            var enter=new UnityEngine.EventSystems.EventTrigger.Entry{eventID=UnityEngine.EventSystems.EventTriggerType.PointerEnter};
            enter.callback.AddListener(_=>{ if (skills[id]) Read(id); });
            hover.triggers.Add(enter);
        }
        showHero=hero=>{
            if (hero==shown) return;
            shown=hero;
            name.text=hero.characterName;
            stats.text=$"HP {hero.maxHP}   SPD {hero.minSpeed}-{hero.maxSpeed}   ACC {hero.accuracy:0}   CRIT {hero.crit:0}";
            for (int i=0;i<8;i++)
            {
                var skill=skills[i]=i==6 ? hero.lastStand : i==7 ? hero.SpecialSkill : i<hero.skills.Length ? hero.skills[i] : null;
                bool art=skill && skill.skillIcon;
                tiles[i].icon.enabled=art;
                if (art) tiles[i].icon.sprite=skill.skillIcon;
                tiles[i].label.text=skill && !art ? skill.skillName : "";
            }
            Read(Mathf.Max(0,Array.FindIndex(skills,s=>s)));
        };
        box.name="Hero detail";
    }
}
