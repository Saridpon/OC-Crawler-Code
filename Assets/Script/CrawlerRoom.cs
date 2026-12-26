using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

// The host owns the room. It decides seats, teams and turn order, and keeps a log of every accepted
// turn and event choice. A player who returns receives the part of the log that is missing.
public sealed partial class CrawlerRoom : MonoBehaviour
{
    public static CrawlerRoom Current { get; private set; }
    public static bool Playing => Current && Current.started;
    public static bool Versus => Playing && Current.duel;
    public static bool Online => Playing && Current.networked;
    public static bool Host => !Online || Current.host;
    public static int Seed => Playing ? Current.seed : Environment.TickCount;
    public static string Notice;
    const int State=101, Edit=102, StartGame=103, Request=104, Commit=105, Decision=106, NamePacket=107,
        Crew=108, Take=109, Vote=110, Tally=111, Hello=112, Reject=113, Bye=114;
    const int Protocol=3, Seats=8, NameLimit=16;
    // Teams. Co-op uses team 0 only.
    const int Spectator=2, Absent=3;

    // Seconds without an order before the second alert, and the countdown that follows it.
    public const float NudgeAfter=15, Countdown=30;
    const float RejoinFor=120;

    readonly string[] names=new string[Seats];
    string localName="";
    public string PlayerLabel(int id) => id<0 ? "NOBODY" : string.IsNullOrEmpty(names[id]) ? $"P{id+1}" : $"P{id+1}  {names[id]}";

    static string CleanName(string value)
    {
        var result=new System.Text.StringBuilder(NameLimit);
        foreach (char c in value)
        {
            if (result.Length>=NameLimit) break;
            if (char.IsLetterOrDigit(c) || c=='_' || c=='-' ||
                (result.Length>0 && (c==' ' || char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.NonSpacingMark)))
                result.Append(c);
        }
        return result.ToString().Trim();
    }

    int[] NameMessage(int id) => new[]{NamePacket,id}.Concat((names[id] ?? "").Select(c=>(int)c)).ToArray();
    static string ReadName(int[] packet,int from) => CleanName(new string(packet.Skip(from).Select(n=>(char)n).ToArray()));

    readonly int[] picks = {0,1,2,3,0,1,2,3};
    readonly int[] owners = new int[Seats];
    readonly int[] teams = Enumerable.Repeat(Absent,Seats).ToArray();
    readonly Queue<int[]> commands = new();
    readonly Queue<int> decisions = new();
    // Host: which connection each seat uses, and the secret that proves a returning player.
    readonly int[] lines = Enumerable.Repeat(-1,Seats).ToArray();
    readonly (int a,int b)[] tokens = new (int,int)[Seats];
    readonly List<int[]> log = new();
    // Guest: own secret, and how much of the log has arrived.
    (int a,int b) token;
    int received;

    CharacterData[] roster;
    RelayLink link;
    bool host,duel,started,busy,finished,networked,rejoining,waiting;
    int seat,seed;
    int Slots => duel ? 8 : 4;
    int readyMask, revision;
    string roomCode="";
    public CombatManager Battle;
    public int Turn { get; private set; }
    // Nothing can be ordered while a turn is on its way or the connection is down.
    public bool Waiting => waiting || (networked && (link==null || rejoining));
    public int Owner(int rank) => owners[rank-1];
    public CharacterData[] Team(int side) => picks.Skip(side*4).Take(4).Select(i=>roster[i]).ToArray();
    int Build => Protocol*1000+roster.Length;

    bool Present(int id) => teams[id]!=Absent;
    bool Plays(int id) => teams[id]<Spectator;
    IEnumerable<int> Members(int team) => Enumerable.Range(0,Seats).Where(id=>teams[id]==team);
    bool Confirmed(int id) => id==0 || (readyMask & (1<<id))!=0;

    void Awake()
    {
        if (Current && Current!=this) { Destroy(gameObject); return; }
        Current=this;
        DontDestroyOnLoad(gameObject);
        roster=Resources.Load<EndlessData>("EndlessRun").roster.Members().ToArray();
        SceneManager.sceneLoaded+=Loaded;
    }

    void Loaded(Scene scene,LoadSceneMode mode)
    {
        if (scene.name=="MainMenu") Home();
        else if (scene.name=="CharacterSelect")
        {
            if (started) { Leave(); return; }
            BackButton();
        }
        else if (scene.name=="SampleScene") BackButton();
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded-=Loaded;
        HangUp();
        if (Current==this) { Current=null; CatchUp(false); }
    }

    void HangUp()
    {
        // A closed room is told apart from a lost connection, so nobody keeps trying to return.
        if (host && link!=null)
            foreach (int line in lines)
                if (line>0) { link.Send(line,new[]{Bye}); link.Drop(line); }
        link?.Dispose();
        link=null;
        if (networked) Application.runInBackground=false;
    }

    void Leave(string reason="")
    {
        Notice=reason;
        HangUp();
        CatchUp(false);
        Current=null;
        SceneManager.sceneLoaded-=Loaded;
        Destroy(gameObject);
        SceneManager.LoadSceneAsync("MainMenu");
    }

    RelayLink NewLink() => new() { Message=Receive, Connected=Introduce, Lost=Lost, Failed=Fail };

    async void Connect(string code,(int,int)? ticket=null)
    {
        if (busy) return;
        busy=networked=Application.runInBackground=true;
        host=code.Length==0;
        received=0;
        var id=Guid.NewGuid().ToByteArray();
        token=ticket ?? (BitConverter.ToInt32(id,0),BitConverter.ToInt32(id,4));
        if (host) { names[0]=localName; teams[0]=0; Settle(); }
        var transport=NewLink();
        link=transport;
        MessagePage("Connecting to Unity Relay...");
        try
        {
            string result=await transport.Open(code);
            if (!this || link!=transport) return;
            roomCode=result;
            if (host) Lobby();
        }
        catch (Exception e) { if (this && link==transport) Fail(e.Message); }
    }

    // Guest: the first message on every new connection.
    void Introduce() => link.Send(0,new[]{Hello,Build,duel?1:0,token.a,token.b,received}.Concat(localName.Select(c=>(int)c)).ToArray());

    void Fail(string error)
    {
        link?.Dispose();
        link=null;
        if (finished || rejoining) return;
        if (started && !host) StartCoroutine(Rejoin());
        else if (started) Leave(error);
        else { MessagePage(error); busy=false; }
    }

    // The battle stays on screen while the connection is rebuilt.
    IEnumerator Rejoin()
    {
        rejoining=true;
        refreshCrew?.Invoke();
        float until=Time.realtimeSinceStartup+RejoinFor;
        while (rejoining && Time.realtimeSinceStartup<until)
        {
            var transport=NewLink();
            link=transport;
            var opening=transport.Open(roomCode);
            while (!opening.IsCompleted) yield return null;
            if (opening.IsFaulted)
            {
                Debug.Log("Reconnect: "+opening.Exception.GetBaseException().Message);
                transport.Dispose();
                if (link==transport) link=null;
            }
            // Introduce runs on connection and the crew list ends the wait. A failure clears the link.
            while (rejoining && link==transport) yield return null;
            if (rejoining) yield return new WaitForSecondsRealtime(4);
        }
        if (rejoining) Leave("Could not reconnect to the room.");
    }

    // Host: a connection is gone. In the lobby the seat opens up, in battle it is kept for its player.
    void Lost(int line)
    {
        int id=Array.IndexOf(lines,line);
        if (id<0) return;
        lines[id]=-1;
        if (finished) return;
        if (started)
        {
            Release(id);
            SendCrew();
            return;
        }
        teams[id]=Absent;
        names[id]=null;
        readyMask&=~(1<<id);
        Settle();
        revision++;
        SyncLobby();
        Sfx.Play(Cue.PlayerLeft);
    }

    void Turnaway(int line,int reason)
    {
        link.Send(line,new[]{Reject,reason});
        link.Drop(line);
    }

    static string RejectText(int reason) => reason switch
    {
        1 => "The host uses another mode or game version.",
        2 => "The battle has already started.",
        3 => "The room is full.",
        _ => "Your game fell out of step. Use REJOIN to load the battle again."
    };

    void Admit(int line,int[] p)
    {
        if (p[1]!=Build || p[2]!=(duel?1:0)) { Turnaway(line,1); return; }
        int id=Array.FindIndex(teams,1,t=>t!=Absent);
        while (id>0 && (!Present(id) || tokens[id]!=(p[3],p[4]))) id=id+1<Seats ? id+1 : -1;
        if (id<0)
        {
            if (started) { Turnaway(line,2); return; }
            id=Array.IndexOf(teams,Absent,1);
            if (id<0) { Turnaway(line,3); return; }
            tokens[id]=(p[3],p[4]);
            // Newcomers balance the teams. A full party gains a spectator.
            int side=duel && Members(1).Count()<Members(0).Count() ? 1 : 0;
            teams[id]=Members(side).Count()<4 ? side : Spectator;
            Settle();
            revision++;
        }
        else if (lines[id]>0 && lines[id]!=line) link.Drop(lines[id]);
        lines[id]=line;
        names[id]=ReadName(p,6);
        Sfx.Play(Cue.PlayerJoined);
        Broadcast(NameMessage(id));
        for (int i=0;i<Seats;i++) if (i!=id && Present(i)) link.Send(line,NameMessage(i));
        if (!started) { SyncLobby(); return; }
        link.Send(line,StateMessage(id));
        link.Send(line,new[]{StartGame,seed});
        Release(id);
        for (int i=Mathf.Clamp(p[5],0,log.Count);i<log.Count;i++) link.Send(line,log[i]);
        if (Voting) link.Send(line,TallyMessage());
        SendCrew();
    }

    // Everyone on a team controls at least one hero and every hero has an owner. Keeps what is already assigned.
    void Settle()
    {
        for (int start=0;start<Slots;start+=4)
        {
            var members=Members(start/4).ToArray();
            int Count(int id) => owners.Skip(start).Take(4).Count(o=>o==id);
            var before=owners.Skip(start).Take(4).ToArray();
            for (int i=start;i<start+4;i++) if (!members.Contains(owners[i])) owners[i]=-1;
            if (members.Length==0) continue;
            foreach (int id in members)
            {
                if (Count(id)>0) continue;
                int slot=Array.IndexOf(owners,-1,start,4);
                if (slot<0) slot=Array.LastIndexOf(owners,members.OrderByDescending(Count).First(),start+3,4);
                owners[slot]=id;
            }
            for (int i=start;i<start+4;i++) if (owners[i]<0) owners[i]=members.OrderBy(Count).First();
            for (int i=0;i<4;i++)
                if (owners[start+i]!=before[i])
                    foreach (int id in new[]{owners[start+i],before[i]}) if (id>=0) readyMask&=~(1<<id);
        }
    }

    int[] StateMessage(int id) => new[]{State,duel?1:0,id,revision,readyMask}.Concat(picks).Concat(owners).Concat(teams).ToArray();

    void SyncLobby()
    {
        for (int id=1;id<Seats;id++) link?.Send(lines[id],StateMessage(id));
        // The host can get a guest while the relay is still opening the room code.
        if (!networked || roomCode.Length>0) Lobby();
    }

    void Broadcast(params int[] packet)
    {
        for (int id=1;id<Seats;id++) link?.Send(lines[id],packet);
    }

    void Receive(int line,int[] p)
    {
        if (host) HostReceive(line,p);
        else GuestReceive(p);
    }

    void HostReceive(int line,int[] p)
    {
        int id=Array.IndexOf(lines,line);
        if (p[0]==Hello && p.Length>=6 && p.Length<=6+NameLimit) { if (id<0) Admit(line,p); return; }
        // The connection decides the seat. Never take it from the message.
        if (id<1) return;
        if (!started && p[0]==Edit && p.Length==5 && p[4]==revision) Change(id,(Lobbying)p[1],p[2],p[3]);
        if (!started) return;
        if (p[0]==Request && p.Length==6 && p[1]==Turn && !commands.Any(q=>q[0]==id))
        {
            p[0]=id;
            commands.Enqueue(p);
        }
        else if (p[0]==Take && p.Length==2) StandIn(id,p[1]);
        else if (p[0]==Vote && p.Length==3) CountVote(id,p[1],p[2]);
    }

    void GuestReceive(int[] p)
    {
        if (p[0]==NamePacket && p.Length>=2 && p.Length<=NameLimit+2 && p[1]>=0 && p[1]<Seats)
        {
            names[p[1]]=ReadName(p,2);
            if (!started) refreshLobby?.Invoke();
        }
        else if (p[0]==Reject && p.Length==2)
        {
            if (p[1]<4) ClearTicket();
            Turned(RejectText(p[1]));
        }
        else if (p[0]==Bye) { ClearTicket(); if (!finished) Turned("The host closed the room."); }
        else if (!started && p[0]==State)
        {
            if (p.Length!=5+3*Seats || p[1]!=(duel?1:0) || p[2]<1 || p[2]>=Seats ||
                p.Skip(5).Take(8).Any(i=>i<0 || i>=roster.Length) ||
                p.Skip(13).Take(8).Any(id=>id<-1 || id>=Seats) ||
                p.Skip(21).Any(t=>t<0 || t>Absent)) { Turned("Room mode or roster mismatch."); return; }
            seat=p[2];
            revision=p[3];
            readyMask=p[4];
            Array.Copy(p,5,picks,0,8);
            Array.Copy(p,13,owners,0,8);
            Array.Copy(p,21,teams,0,8);
            Lobby();
        }
        else if (!started && seat>0 && p[0]==StartGame && p.Length==2) Launch(p[1]);
        else if (started && p[0]==Commit && p.Length==6) { received++; commands.Enqueue(p); }
        else if (started && p[0]==Decision && p.Length==2) { received++; decisions.Enqueue(p[1]); }
        else if (started && p[0]==Tally && p.Length==2+Seats) { tallyFor=p[1]; Array.Copy(p,2,votes,0,Seats); }
        else if (started && p[0]==Crew && p.Length==2+Seats)
        {
            online=p[1];
            Array.Copy(p,2,standIn,0,Seats);
            if (rejoining) { rejoining=false; waiting=false; }
            CrewChanged();
        }
    }

    void Turned(string reason)
    {
        rejoining=false;
        if (started) Leave(reason);
        else { link?.Dispose(); link=null; MessagePage(reason); busy=false; }
    }

    enum Lobbying { Hero, Owner, Team, Ready }

    // Seats stay attached to heroes through rank changes.
    void Change(int who,Lobbying what,int at,int value)
    {
        if (started || Refusal(who,what,at,value)!=null) return;
        if (!host) { link?.Send(0,new[]{Edit,(int)what,at,value,revision}); return; }
        switch (what)
        {
            case Lobbying.Ready:
                readyMask^=1<<who;
                SyncLobby();
                return;
            case Lobbying.Hero:
                int other=Array.IndexOf(picks,value,at/4*4,4);
                if (other>=0) picks[other]=picks[at];
                picks[at]=value;
                readyMask&=~(1<<who);
                break;
            case Lobbying.Owner:
                int old=owners[at];
                // Trade places when this was the only hero of its owner.
                if (owners.Skip(at/4*4).Take(4).Count(o=>o==old)==1) owners[Array.IndexOf(owners,value,at/4*4,4)]=old;
                owners[at]=value;
                readyMask&=~((1<<old)|(1<<value));
                break;
            default:
                teams[at]=value;
                readyMask&=~(1<<at);
                Settle();
                break;
        }
        revision++;
        SyncLobby();
    }

    // Why this edit is not allowed, or null. The player who asks and the host both check it.
    string Refusal(int who,Lobbying what,int at,int value)
    {
        const string Useless="Nothing to change.";
        if (at<0 || at>=Seats || value<0) return Useless;
        switch (what)
        {
            case Lobbying.Ready: return who==0 || !Plays(who) ? Useless : null;
            case Lobbying.Hero:
                if (at>=Slots || value>=roster.Length || picks[at]==value) return Useless;
                if (networked && owners[at]!=who) return owners[at]<0 ? "Nobody plays this rank yet." : $"{PlayerLabel(owners[at])} chooses this hero.";
                int other=Array.IndexOf(picks,value,at/4*4,4);
                return other>=0 && networked && owners[other]!=who ? $"{PlayerLabel(owners[other])} already has {roster[value].characterName}." : null;
            case Lobbying.Owner:
                if (at>=Slots || value>=Seats || owners[at]==value) return Useless;
                if (teams[value]!=at/4) return $"{PlayerLabel(value)} is not on this team.";
                return MayAssign(who,at,value) ? null : $"Ask {PlayerLabel(owners[at])} or the host for this rank.";
            default:
                if (!Present(at) || value>Spectator || !duel && value==1 || teams[at]==value) return Useless;
                if (who!=0 && who!=at) return "Only the host can move other players.";
                return value<Spectator && Members(value).Count()>=4 ? "That team is full." : null;
        }
    }

    // The host, the first player of a team and the hero's owner can hand it over. Anyone can claim a spare one.
    bool MayAssign(int who,int slot,int to) => who==0 || who==Members(slot/4).First() || owners[slot]==who ||
        to==who && owners.Skip(slot/4*4).Take(4).Count(o=>o==owners[slot])>1;

    bool Assigned => Members(0).Any() && (!duel || Members(1).Any());
    bool Ready => Assigned && (!networked || Enumerable.Range(1,Seats-1).All(id=>!Plays(id) || Confirmed(id)));

    void Launch(int sharedSeed)
    {
        if (started || host && !Ready) return;
        seed=sharedSeed;
        if (host) Broadcast(StartGame,seed);
        started=true;
        for (int id=0;id<Seats;id++) { standIn[id]=id; if (Present(id)) online|=1<<id; }
        if (networked && !host) SaveTicket();
        MatchRandom.Reset(seed);
        ClearPage();
        SceneManager.LoadSceneAsync("SampleScene");
    }

    // ---- Who controls whom while a player is away ----

    readonly int[] standIn = new int[Seats];
    int online;
    bool Here(int id) => id>=0 && (online & (1<<id))!=0;
    bool Controls(int id,int owner) => owner==id || owner>=0 && standIn[owner]==id;
    public bool Mine(int owner) => !networked || Controls(seat,owner);
    public string ControllerLabel(int owner) => owner>=0 && standIn[owner]!=owner ? $"{PlayerLabel(standIn[owner])}  FOR  P{owner+1}" :
        PlayerLabel(owner)+(networked && !Here(owner) ? "  OFFLINE" : "");
    // A hero whose player is away and that nobody has taken over.
    bool Unmanned(int owner) => networked && !Here(owner) && standIn[owner]==owner;
    bool MayStandIn(int id,int owner) => id!=owner && Here(id) && Present(owner) && Plays(owner) && Unmanned(owner) &&
        (!duel || teams[id]==teams[owner] || teams[id]==Spectator);

    void Release(int id)
    {
        if (lines[id]>0) online|=1<<id; else online&=~(1<<id);
        for (int i=0;i<Seats;i++) if (i==id || standIn[i]==id) standIn[i]=i;
    }

    void StandIn(int id,int owner)
    {
        if (owner<0 || owner>=Seats || !MayStandIn(id,owner)) return;
        standIn[owner]=id;
        SendCrew();
    }

    void TakeControl(int owner)
    {
        if (host) StandIn(0,owner);
        else link?.Send(0,new[]{Take,owner});
    }

    void SendCrew()
    {
        Broadcast(new[]{Crew,online}.Concat(standIn).ToArray());
        CrewChanged();
    }

    int seenOnline=-1;
    void CrewChanged()
    {
        if (seenOnline>=0 && online!=seenOnline) Sfx.Play((online & ~seenOnline)!=0 ? Cue.PlayerJoined : Cue.PlayerLeft);
        seenOnline=online;
        refreshCrew?.Invoke();
        if (Battle) Battle.ControlChanged();
    }

    // Everybody replays this on the same turn, so it may only use what was fixed at the start.
    public int RecruitSeat(IEnumerable<int> controllers) =>
        Members(0).OrderBy(id=>controllers.Count(c=>c==id)).DefaultIfEmpty(0).First();

    // ---- Turns ----

    public void Submit(int action,int side,int rank,int signature)
    {
        if (Waiting) return;
        waiting=true;
        var packet=new[]{host?0:Request,Turn,action,side,rank,signature};
        if (host) commands.Enqueue(packet);
        else link.Send(0,packet);
    }

    public void Finish(string outcome)
    {
        finished=true;
        ClearTicket();
        CatchUp(false);
        Result(outcome);
    }

    void Record(params int[] packet)
    {
        log.Add(packet);
        Broadcast(packet);
    }

    // A returning player replays what happened at high speed, without sound.
    public static bool CatchingUp { get; private set; }
    static void CatchUp(bool on)
    {
        if (CatchingUp==on) return;
        CatchingUp=on;
        Time.timeScale=on ? 20 : 1;
    }

    float idle;
    int idleTurn=-1;
    bool alerted, nudged;
    int ticked;
    // -1 while no countdown runs.
    public int SecondsLeft { get; private set; } = -1;

    void TurnClock()
    {
        bool open=Battle && Battle.AwaitingOrder && !CatchingUp;
        if (!open || idleTurn!=Turn)
        {
            idle=0;
            idleTurn=Turn;
            alerted=nudged=false;
            ticked=11;
            SecondsLeft=-1;
            if (!open) return;
        }
        int owner=Battle.Controller;
        bool mine=Mine(owner) && link!=null;
        if (mine && !alerted) Sfx.Play(Cue.TurnAlert);
        alerted=mine;
        // A frozen tab must not use up the whole time at once.
        idle+=Mathf.Min(Time.unscaledDeltaTime,.5f);
        float left=(Unmanned(owner) ? 0 : NudgeAfter)+Countdown-idle;
        SecondsLeft=left>Countdown ? -1 : Mathf.Max(0,Mathf.CeilToInt(left));
        if (SecondsLeft>=0 && !nudged)
        {
            nudged=true;
            if (mine) Sfx.Play(Cue.TurnWarning);
        }
        if (mine && SecondsLeft>=0 && SecondsLeft<ticked) { ticked=SecondsLeft; Sfx.Play(Cue.Tick); }
        // One second of grace for an order that is already on its way.
        if (host && left<-1 && commands.Count==0) commands.Enqueue(Battle.SkipPacket(Turn));
    }

    void Update()
    {
        link?.Poll();
        if (finished || !Online) return;
        VoteClock();
        if (!host && Battle)
        {
            int behind=commands.Count+decisions.Count;
            if (behind>2) CatchUp(true);
            else if (behind==0) CatchUp(false);
        }
        if (Battle && Battle.AwaitingOrder && commands.Count>0) Resolve(commands.Dequeue());
        TurnClock();
    }

    void Resolve(int[] p)
    {
        // Seat -1 is the turn clock.
        if (host && (p[1]!=Turn || p[0]>=0 && !Controls(p[0],Battle.Controller))) { if (p[0]==0) waiting=false; return; }
        waiting=false;
        if (p[1]!=Turn || !Battle.ApplyOrder(p[2],p[3],p[4],p[5]))
        {
            if (!host) Turned(RejectText(4));
            else if (p[0]>0 && lines[p[0]]>0)
            {
                // Only that player is out of step. The room goes on.
                int line=lines[p[0]];
                Turnaway(line,4);
                Lost(line);
            }
            return;
        }
        Turn++;
        if (host) { p[0]=Commit; Record(p); }
    }

    // ---- Votes between battles ----

    readonly int[] votes = new int[Seats], voteFor = new int[Seats];
    int ballot, tallyFor, options;
    float voteLeft;
    bool Voting => host && options>0;
    public int VoteSeconds => Mathf.Max(0,Mathf.CeilToInt(voteLeft));
    public bool CanVote => Plays(seat) && link!=null && !rejoining;
    // One entry for each seat, -1 without a vote. Null before the first vote of this ballot.
    public int[] Votes => tallyFor==ballot ? votes : null;
    public string Voters(int option) => Votes==null ? "" : string.Join("  ",Enumerable.Range(0,Seats).Where(id=>votes[id]==option).Select(id=>$"P{id+1}"));

    public void OpenVote(int count)
    {
        ballot++;
        voteLeft=Countdown;
        if (!host) return;
        options=count;
        // A faster guest may have voted already.
        for (int id=0;id<Seats;id++) if (voteFor[id]!=ballot || votes[id]>=count) votes[id]=-1;
        tallyFor=ballot;
        Broadcast(TallyMessage());
    }

    public void Cast(int option)
    {
        if (!CanVote) return;
        if (host) CountVote(0,ballot,option);
        else link.Send(0,new[]{Vote,ballot,option});
    }

    int[] TallyMessage() => new[]{Tally,ballot}.Concat(votes).ToArray();

    void CountVote(int id,int on,int option)
    {
        if (!Plays(id) || option<0 || on<ballot || on==ballot && option>=options) return;
        votes[id]=option;
        voteFor[id]=on;
        if (on==ballot) Broadcast(TallyMessage());
    }

    void VoteClock()
    {
        voteLeft-=Mathf.Min(Time.unscaledDeltaTime,.5f);
        if (!Voting) return;
        var voters=Enumerable.Range(0,Seats).Where(id=>Plays(id) && Here(id)).ToArray();
        if (voteLeft>0 && !(voters.Length>0 && voters.All(id=>votes[id]>=0))) return;
        // The last option is always the one that changes least, so silence means no.
        int winner=options-1;
        var cast=Enumerable.Range(0,Seats).Where(id=>votes[id]>=0).GroupBy(id=>votes[id]).ToArray();
        if (cast.Length>0)
        {
            int most=cast.Max(g=>g.Count());
            var tied=cast.Where(g=>g.Count()==most).ToArray();
            // Only the host draws, so this stays out of MatchRandom.
            winner=tied[UnityEngine.Random.Range(0,tied.Length)].Key;
        }
        options=0;
        decisions.Enqueue(winner);
        Record(Decision,winner);
    }

    public int NextChoice() => decisions.Count==0 ? -1 : decisions.Dequeue();

    // ---- Returning after the page or the game was closed ----

    const string TicketKey="Crawler.Rejoin";
    void SaveTicket()
    {
        PlayerPrefs.SetString(TicketKey,$"{roomCode}|{token.a}|{token.b}|{(duel?1:0)}|{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}");
        PlayerPrefs.Save();
    }
    static void ClearTicket() { PlayerPrefs.DeleteKey(TicketKey); PlayerPrefs.Save(); }

    bool ReadTicket(out string code,out (int,int) secret)
    {
        code="";
        secret=default;
        var part=PlayerPrefs.GetString(TicketKey,"").Split('|');
        if (part.Length!=5 || part[3]!=(duel?"1":"0") || !long.TryParse(part[4],out long at) ||
            DateTimeOffset.UtcNow.ToUnixTimeSeconds()-at>3*3600 ||
            !int.TryParse(part[1],out int a) || !int.TryParse(part[2],out int b)) return false;
        code=part[0];
        secret=(a,b);
        return true;
    }
}

// Keep combat draws independent of frame rate, camera effects and UI.
internal static class MatchRandom
{
    static System.Random rng;
    public static void Reset(int seed) => rng=new System.Random(seed);
    public static int Range(int min,int max) => CrawlerRoom.Playing ? rng.Next(min,max) : UnityEngine.Random.Range(min,max);
    public static float value => CrawlerRoom.Playing ? (float)rng.NextDouble() : UnityEngine.Random.value;
    public static float Range(float min,float max) => min+(max-min)*value;
}
