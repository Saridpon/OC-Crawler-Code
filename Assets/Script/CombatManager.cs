using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections;

public partial class CombatManager : MonoBehaviour
{
    [Header("Teams")]
    [SerializeField] private CharacterData[] heroes = new CharacterData[4];
    [SerializeField] private CharacterData[] enemies = new CharacterData[4];

    [Header("Battle Map")]
    [SerializeField] private MeshRenderer battleBackdrop;
    [Tooltip("Up to seven map lights also illuminate character sprites.")]
    [SerializeField] private Light[] battleLights;
    public Light[] BattleLights => battleLights;

    [Header("3D Spawn Positions")]
    [SerializeField] private Transform[] heroPositions = new Transform[4];
    [SerializeField] private Transform[] enemyPositions = new Transform[4];

    [Header("Prefab")]
    [SerializeField] private CombatUnitView unitPrefab;

    [Header("UI")]
    [SerializeField] private RectTransform turnStrip;
    [SerializeField] private RectTransform skillTooltip;
    [SerializeField] private TMP_Text statusText;
    [Header("Scene HUD")]
    [SerializeField] private RectTransform commandPanel, portraitAnchor, commandRow;
    [SerializeField] private Text heading, info, footer;
    [SerializeField] private Text depthLabel;
    public Text DepthLabel => depthLabel;
    [Header("Battle sprite sizes")]
    public float heroScale = .85f;
    [Tooltip("Extra hero height above the platform in world units.")]
    [Range(-.5f,1f)] public float heroYOffset;

    // Art in Assets/Sprite can use a centred pivot and a different PPU from CharacterArt.
    static bool CenteredFrame(Sprite art) => art &&
        Mathf.Abs(art.rect.width / art.rect.height - 2560f / 2016f) < .002f &&
        Mathf.Abs(art.pivot.y / art.rect.height - .5f) < .002f;

    public float HeroOffset(Sprite art, float scale)
    {
        float foot = CenteredFrame(art)
            ? (art.pivot.y - art.rect.height * (62f / 2016f)) / art.pixelsPerUnit
            : 1.28f;
        return foot * scale - 1.28f + heroYOffset;
    }

    public float HeroHeight(Sprite art) =>
        (CenteredFrame(art) ? art.rect.height * (1550f / 2016f) / art.pixelsPerUnit : 2.56f) * heroScale;

    [Range(.5f,1.3f)] public float enemyScale = .9f;
    public static float GroundOffset(float scale) => 1.28f * (scale - 1f);

    [Header("Health bar padding (world units above head)")]
    [Min(0)] public float allyHealthPadding = .8f;
    [Min(0)] public float enemyHealthPadding = .8f;
    [Min(0)] public float bossHealthPadding = 1.2f;

    [Header("Formation")]
    [SerializeField] private float formationMoveSpeed = 8f;

    private readonly List<CombatUnitView> units = new();
    private readonly List<TurnEntry> turnOrder = new();
    private CombatUnitView currentUnit;
    private SkillData selectedSkill;

    private bool battleEnded, choosingSwap, resolving;

    private void Start()
    {
        Luck.Field = units;
        var party = GuildSelection.TakeParty();
        if (CrawlerRoom.Playing)
        {
            var room=CrawlerRoom.Current;
            room.Battle=this;
            party=room.Team(0);
            if (CrawlerRoom.Versus) enemies=room.Team(1);
        }
        if (party != null) heroes = party;
        DungeonType.Apply(statusText);
        BuildHud();
        CreateBattleDust();
        CreateSkillVfx();
        depthLabel.text = "";
        battleCamera = Camera.main;
        if (battleCamera) baseFov = battleCamera.fieldOfView;
        if (battleBackdrop) baseBackdrop = battleBackdrop.transform.localScale;
        FitBattle();
        statusText.color = new Color(.92f,.79f,1);
        if (!CrawlerRoom.Versus && party != null && Resources.Load<EndlessData>("EndlessRun") is EndlessData rules)
        {
            battleEnded = true;
            run = gameObject.AddComponent<EndlessDirector>();
            run.Begin(this, rules, party);
            return;
        }
        StartBattle();
    }

    Camera battleCamera;
    float baseFov, lastAspect;
    Vector3 baseBackdrop;

    void FitBattle()
    {
        var cam = battleCamera;
        if (!cam || cam.orthographic || cam.aspect <= 0 || Mathf.Approximately(lastAspect,cam.aspect)) return;
        lastAspect = cam.aspect;
        float distance = Mathf.Max(.1f,heroPositions[3].position.z - cam.transform.position.z);
        float edge = Mathf.Max(Mathf.Abs(heroPositions[3].position.x-cam.transform.position.x),
            Mathf.Abs(enemyPositions[3].position.x-cam.transform.position.x)) + 1.55f;
        cam.fieldOfView = Mathf.Max(baseFov,2*Mathf.Rad2Deg*Mathf.Atan(edge/(distance*lastAspect)));
        if (!battleBackdrop) return;
        float height = 46 * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * .5f);
        float factor = Mathf.Max(height / 24.46f, (height * lastAspect + 3) / 73.38f);
        battleBackdrop.transform.localScale = baseBackdrop * Mathf.Max(1,factor);
    }

    [Header("Battle atmosphere")]
    [SerializeField, Range(0, 35)] float dustPerSecond = 14;
    GameObject battleDust;

    void CreateBattleDust()
    {
        if (dustPerSecond <= 0) return;
        var left = heroPositions[3].position;
        var right = enemyPositions[3].position;
        battleDust = new GameObject("Battle Dust");
        battleDust.transform.SetParent(transform, false);
        battleDust.transform.position = (left + right) * .5f + Vector3.up * .55f + Vector3.back * .6f;
        var dust = battleDust.AddComponent<ParticleSystem>();
        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = dust.main;
        main.loop = true;
        main.prewarm = true;
        main.maxParticles = 128;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 5f);
        main.startSpeed = 0;
        main.startSize = new ParticleSystem.MinMaxCurve(.022f,.065f);
        main.startRotation = Mathf.PI * .25f;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.68f,.36f,1),new Color(1,.81f,.55f));
        var emission = dust.emission;
        emission.rateOverTime = dustPerSecond;
        var shape = dust.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(Vector3.Distance(left,right)+2,1.5f,3);
        var drift = dust.velocityOverLifetime;
        drift.enabled = true;
        drift.x = new ParticleSystem.MinMaxCurve(-.18f,.18f);
        drift.y = new ParticleSystem.MinMaxCurve(.28f,.76f);
        drift.z = new ParticleSystem.MinMaxCurve(-.1f,.1f);
        var fade = dust.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white,0), new GradientColorKey(Color.white,1) },
            new[] { new GradientAlphaKey(0,0), new GradientAlphaKey(.72f,.25f), new GradientAlphaKey(0,1) });
        fade.color = gradient;
        dust.GetComponent<ParticleSystemRenderer>().sharedMaterial = Graphic.defaultGraphicMaterial;
        dust.Play();
    }

    EndlessDirector run;
    public Vector3 PartySlot(int index) => heroPositions[index].position;
    public bool Finished => battleEnded && !Training;
    public List<CombatActor> Foes => Team(CombatSide.Enemies);
    public List<CombatActor> Survivors => Team(CombatSide.Heroes).OrderBy(a => a.position).ToList();
    public void Curtain(bool closed)
    {
        foreach (var u in units) u.gameObject.SetActive(!closed);
        hud.gameObject.SetActive(!closed);
        if (battleDust) battleDust.SetActive(!closed);
        if (vfx) vfx.gameObject.SetActive(!closed);
        commandPanel.gameObject.SetActive(!closed && dock != null);
        turnStrip.gameObject.SetActive(!closed && !battleEnded);
        if (closed) skillTooltip.gameObject.SetActive(false);
        if (statusText) statusText.gameObject.SetActive(!closed);
    }
    public void StageEncounter(CharacterData[] party, CharacterData[] foes)
    {
        heroes = party;
        enemies = foes;
        BuildFormation();
        Curtain(true);
        foreach (var unit in units)
            if (unit.Side == CombatSide.Enemies) unit.gameObject.SetActive(true);
    }

    public void StartBattle()
    {
        BuildFormation();
        BeginEncounter();
    }

    private void BuildFormation()
    {
        StopAllCoroutines();
        cinematic = default;
        ClearCinema();
        ClearSkillVfx();
        resolving = choosingSwap = false;
        trickResult = 0;
        foreach (var unit in units)
        {
            if (unit != null)
                Destroy(unit.gameObject);
        }

        units.Clear();
        ClearOrder();

        currentUnit = null;
        selectedSkill = null;
        battleEnded = true;

        HideDock();

        SpawnTeam(
            heroes,
            heroPositions,
            CombatSide.Heroes
        );

        SpawnTeam(
            enemies,
            enemyPositions,
            CombatSide.Enemies
        );
    }

    public void BeginEncounter()
    {
        Curtain(false);
        battleEnded = false;
        if (CheckBattleEnd())
            return;

        StartPassiveVfx();
        RollInitiative();
        BeginTurn();
    }

    private void SpawnTeam(
        CharacterData[] team,
        Transform[] positions,
        CombatSide side)
    {
        int slot = 0;
        for (int i = 0; i < 4; i++)
        {
            if (team == null || positions == null)
                break;

            if (i >= team.Length || i >= positions.Length)
                break;

            if (team[i] == null || positions[slot] == null)
                continue;

            Spawn(team[i],side,slot+1);
            slot++;
        }
    }

    CombatUnitView Spawn(CharacterData data, CombatSide side, int rank)
    {
        var actor = new CombatActor(data,rank) { side = side };
        if (CrawlerRoom.Versus) actor.versusSeat = CrawlerRoom.Current.Owner(rank+(int)side*4);
        if ((side == CombatSide.Heroes || CrawlerRoom.Versus) && !run) actor.equipped.AddRange(CombatActor.DrawSkills(data));
        var slot = (side == CombatSide.Heroes ? heroPositions : enemyPositions)[rank-1];
        var view = Instantiate(unitPrefab,slot.position,slot.rotation);
        view.transform.SetParent(transform,true);
        view.gameObject.layer = LayerMask.NameToLayer("CombatUnit");
        view.Initialize(actor,side,this);
        units.Add(view);
        Track(view);
        if (run && !Training) run.Prepare(view);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        ConfigureDebug(actor,side);
        if (Training && data == dummy) BuildDummy(view);
#endif
        return view;
    }

    // A fallen enemy joins the back of its line and acts last from the next round on.
    public CombatUnitView Revive(CharacterData data, int health)
    {
        var side = CombatSide.Enemies;
        var line = Team(side);
        if (line.Count >= 4) return null;
        CombatRanks.Compact(line);
        var view = Spawn(data,side,line.Count+1);
        view.Actor.Speed = data.minSpeed;
        view.Actor.currentHP = Mathf.Clamp(health,1,view.Actor.MaxHP);
        view.React();
        System.Array.Resize(ref initiative,initiative.Length+1);
        initiative[^1] = view;
        // Rounds that are already queued get it too. How many are queued depends on the screen, the order does not.
        for (int round = turnOrder[0].round+1; round <= queuedRound; round++)
        {
            int end = turnOrder.FindLastIndex(e => e.round == round);
            if (end >= 0) turnOrder.Insert(end+1,new TurnEntry { unit = view, round = round });
        }
        return view;
    }

    public void Raised(CombatUnitView view)
    {
        view.Swell(1.3f);
        StartCoroutine(FloatNumber(view.transform.position,view.Actor.currentHP));
    }
    public void Say(string text) => statusText.text = text;
    public void Show(CombatActor actor, StatusEffectData status) => StartCoroutine(ShowStatus(View(actor),status,24));

    private CombatUnitView[] initiative;
    private int queuedRound;

    private void RollInitiative()
    {
        queuedRound = 0;
        initiative = units
            .Where(unit => unit.Actor.IsAlive)
            .Select(unit => new
            {
                Unit = unit,

                Speed = unit.Actor.Speed = MatchRandom.Range(
                    unit.Actor.data.minSpeed,
                    unit.Actor.data.maxSpeed + 1
                ),

                TieBreaker = MatchRandom.value
            })
            .OrderByDescending(x => x.Speed)
            .ThenBy(x => x.TieBreaker)
            .Select(x => x.Unit)
            .ToArray();
    }

    private void AppendRound()
    {
        queuedRound++;
        foreach (var unit in initiative)
            if (unit && unit.Actor.IsAlive)
                turnOrder.Add(new TurnEntry { unit = unit, round = queuedRound });
    }

    private void BeginTurn()
    {
        if (battleEnded || CheckBattleEnd())
            return;

        // Keep the original initiative even after rank changes or deaths.
        turnOrder.RemoveAll(entry => !entry.unit || !entry.unit.Actor.IsAlive);
        while (turnOrder.Count < VisibleTurns)
        {
            int before = turnOrder.Count;
            AppendRound();
            if (before == turnOrder.Count) return;
        }
        foreach (var unit in units)
            if (unit.Actor.Has(StatusKind.Sluggish)) SlowNextAction(unit);
        currentUnit = turnOrder[0].unit;

        currentUnit.Actor.TickCooldowns();
        int scrap = currentUnit.Actor.Scrap;
        currentUnit.Actor.BeginStatusTurn();
        if (currentUnit.Actor.Has(StatusKind.Regen) && currentUnit.React())
        {
            if (vfx) vfx.Pulse(currentUnit,StatusKind.Regen);
            StartCoroutine(FloatNumber(currentUnit.transform.position,currentUnit.Change));
        }
        if (currentUnit.Actor.Scrap > scrap) PassiveVfx(currentUnit, currentUnit.Actor.data.gatherScrapSkill, currentUnit);

        selectedSkill = null;
        HideDock();

        foreach (var unit in units)
        {
            unit.SetSelected(unit == currentUnit);
        }

        RefreshOrder();
        if (!currentUnit.Actor.IsAlive)
        {
            EndTurn();
            return;
        }
        if (currentUnit.Actor.Stunned)
        {
            resolving = true;
            StartCoroutine(SkipStunnedTurn());
            return;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (Training && currentUnit.Actor.data == dummy)
        {
            resolving = true;
            StartCoroutine(WaitDummy());
            return;
        }
#endif
        var trick = currentUnit.Actor.data.foolsTrickSkill;
        if (trick && trick.CanUseFromPosition(currentUnit.Actor.position))
        {
            resolving = true;
            StartCoroutine(PlayTrick(currentUnit,trick));
            return;
        }
        StartAction();
    }

    // After everything that happens at the start of a turn. Free actions never come back here.
    private void StartAction()
    {
        if (currentUnit.Actor.Has(StatusKind.Madness) && (PlayerSide(currentUnit) || !run))
        {
            resolving = true;
            StartCoroutine(MadTurn(currentUnit));
            return;
        }
        if (PlayerSide(currentUnit))
        {
            if (statusText != null)
                statusText.text = "Choose a skill or Move";

            Inspect(currentUnit);
        }
        else
        {
            if (statusText != null)
                statusText.text = "";

            if (run)
            {
                resolving = true;
                StartCoroutine(run.Strike(currentUnit, Team(CombatSide.Heroes), Team(CombatSide.Enemies), EndTurn));
            }
            else EnemyAction();
        }
    }

    private List<CombatActor> Team(CombatSide side) =>
        units.Where(u => u.Side == side && u.Actor.IsAlive).Select(u => u.Actor).ToList();

    private bool CanSwapWith(CombatUnitView ally)
    {
        if (battleEnded || resolving || !currentUnit || !ally || currentUnit == ally ||
            currentUnit.Side != ally.Side || !currentUnit.Actor.IsAlive || !ally.Actor.IsAlive ||
            !units.Contains(ally)) return false;

        var mover = currentUnit.Actor;
        int from = mover.position, to = ally.Actor.position;
        if (mover.Pinned || !mover.data.AllowsSwap(from, to)) return false;

        // Every ally between the two ranks must be free to move one slot.
        foreach (var unit in units)
        {
            if (unit.Side != currentUnit.Side || unit == currentUnit || !unit.Actor.IsAlive) continue;
            int rank = unit.Actor.position;
            if (rank >= Mathf.Min(from, to) && rank <= Mathf.Max(from, to) &&
                (unit.Actor.Pinned || !unit.Actor.data.canBeSwappedByAlly)) return false;
        }
        return true;
    }

    private bool TrySwap(CombatUnitView ally)
    {
        if (!CanSwapWith(ally)) return false;
        var actor = currentUnit.Actor;
        CombatRanks.Shift(Team(currentUnit.Side), actor, ally.Actor.position - actor.position);
        Sfx.Play(Cue.Move);
        EndTurn();
        return true;
    }

    // Move only the next queued action. Later rounds keep their rolled initiative.
    void DelayNextAction(CombatUnitView unit)
    {
        int index = turnOrder.FindIndex(e => e.unit == unit);
        if (index < 0)
        {
            AppendRound();
            index = turnOrder.FindIndex(e => e.unit == unit);
        }
        if (index <= 0) return;
        var entry = turnOrder[index];
        turnOrder.RemoveAt(index);
        int end = turnOrder.FindLastIndex(e => e.round == entry.round);
        turnOrder.Insert(end < 0 ? index : end + 1, entry);
    }

    void HitGroup(CombatUnitView user, SkillData skill)
    {
        bool landed = false;
        foreach (var unit in units.Where(u => IsValidTarget(user,u,skill)))
        {
            var actor = unit.Actor;
            bool delayed = actor.Dazed;
            SkillExecutor.Strike(user.Actor,actor,skill, () => landed = true);
            if (!delayed && actor.Dazed) DelayNextAction(unit);
        }
        // One landed hit is enough to shuffle the whole line. Missed targets move too.
        var line = units.Where(u => IsValidTarget(user,u,skill) && !u.Actor.Pinned).Select(u => u.Actor).ToList();
        if (landed && line.Count >= 2 && skill.shuffleChance > 0 && Luck.Range(user.Actor,RngCategory.SkillOutcome,0,100,false) < skill.shuffleChance)
        {
            // Random cycle guarantees that every free survivor moves.
            for (int i = line.Count-1; i > 0; i--)
            {
                int j = MatchRandom.Range(0,i);
                (line[i].position, line[j].position) = (line[j].position, line[i].position);
            }
        }
        user.Actor.StartCooldown(skill);
        user.AttackMotion();
    }

    IEnumerator ChainBurst(CombatUnitView user, CombatUnitView target, SkillData skill)
    {
        HideDock();
        yield return PlayCutIn(user.Actor.data,skill,true,false);
        PlayVfx(skill,SkillVFXStage.Cast,user,user,target);
        const int shotLimit = 15;
        int fired = 0;
        while (target && target.Actor.IsAlive && fired < shotLimit)
        {
            for (int shot=1; shot<=skill.maxHits && target.Actor.IsAlive && fired < shotLimit; shot++)
            {
                fired++;
                statusText.text = $"{skill.skillName}   {fired}/{shotLimit}";
                user.AttackMotion();
                SkillExecutor.Landed.Clear();
                SkillExecutor.Strike(user.Actor,target.Actor,skill);
                StartCoroutine(ShotVfx(user,target,skill,SkillExecutor.Landed.Count > 0));
                if (target.React()) StartCoroutine(FloatNumber(target.transform.position,target.Change));
                LuckCues(target);
                yield return new WaitForSeconds(.2f);
            }
            if (target.Actor.IsAlive || fired == shotLimit) break;
            // Ranks compact only after the action. Continue down the defeated target's side.
            var side = target.Side;
            target = units.Where(u => u && u.Side == side && u.Actor.IsAlive)
                .OrderBy(u => u.Actor.position).FirstOrDefault();
        }
        EndTurn();
    }

    int scrapChoice = 1;

    bool UseIron(CombatUnitView user, CombatUnitView target, SkillData skill, int spend)
    {
        var actor = user.Actor;
        if (!actor.data.gatherScrap || spend < skill.MinScrap || spend > skill.MaxScrap ||
            spend > actor.Scrap || !IsValidTarget(user,target,skill) ||
            !SkillExecutor.CanUse(actor,target.Actor,skill,skill == actor.data.lastStand)) return false;
        actor.GainScrap(-spend);
        actor.StartCooldown(skill);
        switch (skill.iron)
        {
            case IronSkill.Sanctuary:
                foreach (var ally in Team(user.Side)) { ally.Sanctuary(); SkillExecutor.Landed.Add(ally); }
                cinematic = (skill,true,false);
                return true;
            case IronSkill.Maiden:
                actor.ApplyStatus(new SkillStatus {kind=StatusKind.IronDefense, percent=25, turns=2});
                actor.Guard(user == target ? null : target.Actor);
                SkillExecutor.Landed.Add(target.Actor);
                break;
            case IronSkill.Knife:
                SkillExecutor.Strike(actor,target.Actor,skill,()=>Shift(user,skill.userShift));
                actor.GainScrap(1);
                break;
            case IronSkill.HeavyMetal:
                SkillExecutor.Strike(actor,target.Actor,skill,scale:1f+.12f*spend);
                break;
            default:
                var enemies = units.Where(u=>IsValidTarget(user,u,skill)).ToList();
                foreach (var enemy in enemies)
                {
                    var victim = enemy.Actor;
                    if (skill.iron == IronSkill.Magnet)
                    {
                        victim.ApplyStatus(new SkillStatus {kind=StatusKind.ArmorBreak,turns=3});
                        SkillExecutor.Landed.Add(victim);
                        continue;
                    }
                    SkillExecutor.Strike(actor,victim,skill,()=>{
                        if (skill.iron != IronSkill.CleanUp || !victim.IsAlive || Luck.Range(actor,RngCategory.StatusChance,0,100,false)>=45) return;
                        var kind = MatchRandom.Range(0,3) switch {
                            0 => StatusKind.Stun, 1 => StatusKind.Bleed, _ => StatusKind.Dazed };
                        bool delay = kind == StatusKind.Dazed && !victim.Dazed;
                        victim.ApplyStatus(new SkillStatus {kind=kind,percent=5,turns=kind==StatusKind.Bleed?2:1});
                        if (delay) DelayNextAction(enemy);
                    });
                }
                if (skill.iron == IronSkill.Magnet) actor.GainScrap(enemies.Count);
                if (skill.iron == IronSkill.Spear)
                {
                    actor.ApplyStatus(new SkillStatus {kind=StatusKind.Weaken,percent=15,turns=1});
                    Shift(user,skill.userShift);
                }
                break;
        }
        user.AttackMotion();
        return true;
    }

    int landingRank = 1;
    bool CanLand(CombatUnitView user,int rank)
    {
        if (rank<1 || rank>2 || user.Actor.Pinned) return false;
        int from=user.Actor.position;
        return units.Any(u=>u.Side==user.Side && u.Actor.IsAlive && u.Actor.position==rank)
            && !units.Any(u=>u.Side==user.Side && u.Actor.IsAlive && u.Actor.Pinned &&
                u.Actor.position>=Mathf.Min(from,rank) && u.Actor.position<=Mathf.Max(from,rank));
    }

    IEnumerator JumpJet(CombatUnitView user,CombatUnitView target,SkillData skill,int rank)
    {
        HideDock();
        var start=user.transform.position;
        var end=Vector3.Lerp(start,target.transform.position,.8f);
        PlayVfx(skill,SkillVFXStage.Cast,user,user,target);
        if (vfx) vfx.Carry(skill.vfx,user,end-start);
        for (float elapsed=0; elapsed<.32f; elapsed+=Time.deltaTime)
        {
            float t=elapsed/.32f;
            user.transform.position=Vector3.Lerp(start,end,t)+Vector3.up*(6f*t*(1-t));
            yield return null;
        }
        user.AttackMotion();
        SkillExecutor.Strike(user.Actor,target.Actor,skill);
        if (vfx) vfx.Drop(user);
        PlayVfx(skill,SkillVFXStage.Execute,user,user,target);
        LandedVfx(user,skill);
        Shift(user,rank-user.Actor.position);
        EndTurn();
    }

    private bool UseSkill(CombatUnitView target, SkillData skill)
    {
        var actor=currentUnit.Actor;
        currentUnit.ActionSkill=skill;   // new
        var user=currentUnit;
        var aimed=target;
        target=Provoke(user,target,skill.AttackType,u=>IsValidTarget(user,u,skill));
        AimVfx(user,target,skill);
        if (!ExecuteSkill(target,skill))
        {
            skillCue=default;
            target.Actor.BaitedBy=null;
            return false;
        }
        user.ShowAction();
        CountSkill(user);
        if (target!=aimed) StartCoroutine(Baited(aimed,target));
        if (skill.swell>1) user.Swell(skill.swell);
        int heat=actor.Heat;
        actor.HeatUp();
        if (actor.Heat>heat) PassiveVfx(user,System.Array.Find(actor.data.skills,s=>s && s.pattern==SkillPattern.HeatArmor),user);
        return true;
    }

    bool ExecuteSkill(CombatUnitView target, SkillData skill)
    {
        var user = currentUnit;
        bool last = user.Actor.data.lastStand == skill;
        if (PlayerSide(user) && !last && !user.Actor.equipped.Contains(skill)) return false;
        if (skill.IsPassive) return false;
        if (skill.Flies) return ExecuteFlight(user,target,skill,last);
        if (skill.lastStandEffect || skill.pattern is SkillPattern.FallingBricks or SkillPattern.FateRoulette)
            return ExecuteLuck(user,target,skill,last);
        if (skill.pattern is SkillPattern.JumpJet or SkillPattern.Napalm or SkillPattern.Meltdown)
        {
            if (!IsValidTarget(user,target,skill) || !SkillExecutor.CanUse(user.Actor,target.Actor,skill,last)) return false;
            if (skill.pattern==SkillPattern.JumpJet)
            {
                if (!CanLand(user,landingRank)) return false;
                user.Actor.StartCooldown(skill);
                resolving=true;
                StartCoroutine(JumpJet(user,target,skill,landingRank));
                return true;
            }
            user.Actor.StartCooldown(skill);
            if (skill.pattern==SkillPattern.Meltdown)
            {
                foreach (var enemy in units)
                    if (enemy.Side!=user.Side && enemy.Actor.IsAlive && !OutOfReach(user,enemy))
                        SkillExecutor.Strike(user.Actor,enemy.Actor,skill,scale:enemy.Actor.BurnCount>0 ? 2f : 1f);
                cinematic=(skill,true,false);
            }
            else
            {
                int rear=target.Actor.position+1;
                var behind=units.Find(u=>u.Side==target.Side && u.Actor.IsAlive && u.Actor.position==rear);
                SkillExecutor.Strike(user.Actor,target.Actor,skill);
                if (behind && !OutOfReach(user,behind)) SkillExecutor.Strike(user.Actor,behind.Actor,skill);
                user.AttackMotion();
            }
            return true;
        }
        if (skill.iron != IronSkill.None)
            return UseIron(user,target,skill,skill.MaxScrap>skill.MinScrap ? scrapChoice : skill.MinScrap);
        if (skill.pattern is SkillPattern.AllEnemies or SkillPattern.ChainBurst)
        {
            if (!IsValidTarget(user,target,skill) || !SkillExecutor.CanUse(user.Actor,target.Actor,skill,last))
                return false;
            if (skill.pattern == SkillPattern.AllEnemies) HitGroup(user,skill);
            else
            {
                user.Actor.StartCooldown(skill);
                resolving = true;
                StartCoroutine(ChainBurst(user,target,skill));
            }
            return true;
        }
        bool critical = false, landed = false;
        bool used = SkillExecutor.UseSkill(user.Actor, target.Actor, skill, last, () => MoveOnHit(user, target, skill), crit => { landed = true; critical = crit; });
        if (used && !landed && skill.userShiftOnMiss) Shift(user, skill.userShift);
        if (used && (last || critical)) cinematic = (skill, last, critical);
        else if (used) user.AttackMotion();
        if (landed && PlayerSide(user) && !last && (skill.maxHits > 1 || user.Actor.data.grandmasterTactics))
        {
            resolving = true;
            StartCoroutine(FinishTechnique(user,target,skill));
        }
        else if (used && !last && user.Actor.DoubleTrouble && skill.CanRepeat)
        {
            resolving = true;
            StartCoroutine(RepeatSkill(user,target,skill));
        }
        return used;
    }

    void MoveOnHit(CombatUnitView user, CombatUnitView target, SkillData skill)
    {
        Shift(target, skill.targetShift);
        Shift(user, skill.userShift);
        if (skill.overflowHealing) ShareExcess(user, skill);
    }

    IEnumerator FinishTechnique(CombatUnitView user, CombatUnitView target, SkillData skill)
    {
        // Let the click handler finish before advancing, even on a single strike.
        yield return null;
        int hits = Luck.Range(user.Actor,RngCategory.SkillOutcome,1,Mathf.Max(1,skill.maxHits)+1,true);
        // A single critical hit waits for its cut-in in ResolveHit.
        if (hits > 1 || !cinematic.skill) yield return PresentSkill();
        for (int i=1; i<hits && target.Actor.IsAlive; i++)
        {
            if (target.React()) StartCoroutine(FloatNumber(target.transform.position,target.Change));
            yield return new WaitForSeconds(.25f);
            user.AttackMotion();
            statusText.text = "Flurry   x" + (i+1);
            target.Actor.TakeDamage(Mathf.RoundToInt(skill.power * user.Actor.skillMultiplier), user.Actor);
            PlayVfx(skill,SkillVFXStage.Impact,target,user,target);
        }
        var actor = user.Actor;
        if (actor.data.grandmasterTactics)
        {
            bool complete = GrandmasterTactics.Record(actor,GrandmasterTactics.Style(skill));
            ShowSequence(actor.combo);
            statusText.text = "Combo   /   "+actor.combo;
            if (complete)
            {
                // A finishing crit uses the tactic popup instead of a queued cut-in.
                if (cinematic.skill)
                {
                    cinematic = default;
                    user.AttackMotion();
                }
                yield return PresentSkill();
                if (target.React()) StartCoroutine(FloatNumber(target.transform.position,target.Change));
                statusText.text = actor.combo + "   /   " + GrandmasterTactics.Name(actor.combo);
                yield return AnnounceTactic(actor.combo, target);
                PassiveVfx(user,actor.data.grandmasterTactics,target);
                GrandmasterTactics.Resolve(actor,target.Actor,Team(user.Side==CombatSide.Heroes ? CombatSide.Enemies : CombatSide.Heroes));
                ShowSequence(actor.combo);
            }
        }
        EndTurn();
    }

    private void Shift(CombatUnitView unit, int distance)
    {
        if (distance == 0 || !unit.Actor.IsAlive) return;
        CombatRanks.Shift(Team(unit.Side), unit.Actor, distance);
    }


    const int SkipOrder=-1, MoveOrder=-2, UltimateOrder=-3;
    static bool PlayerSide(CombatUnitView unit) => unit.Side==CombatSide.Heroes || CrawlerRoom.Versus;
    public int Controller => CrawlerRoom.Versus ? currentUnit.Actor.versusSeat : currentUnit.Actor.data.controllerSeat;
    public bool AwaitingOrder => !resolving && !battleEnded && currentUnit && PlayerSide(currentUnit);
    // What the turn clock orders when time is up.
    public int[] SkipPacket(int turn) => new[]{-1,turn,SkipOrder,(int)currentUnit.Side,currentUnit.Actor.position,TurnSignature()};

    int TurnSignature()
    {
        unchecked
        {
            int hash=17+(int)currentUnit.Side*4+currentUnit.Actor.position;
            foreach (var u in units)
            {
                hash=hash*31+u.Actor.currentHP;
                if (CrawlerRoom.Versus) hash=hash*31+u.Actor.versusSeat;
                hash=hash*31+u.Actor.LastStandUses;
                hash=hash*31+u.Actor.Scrap;
                hash=hash*31+u.Actor.Heat;
                hash=hash*31+u.Actor.Baits;
                hash=hash*31+u.Actor.SkillsUsed;
                hash=hash*31+u.Actor.BurnSignature();
                hash=hash*31+(u.Actor.Guarded ? u.Actor.Guardian.position : 0);
                hash=hash*31+u.Actor.position;
                foreach (char ch in u.Actor.data.characterName) hash=hash*31+ch;
                foreach (char ch in u.Actor.combo) hash=hash*31+ch;
                foreach (char ch in u.Actor.StatusText) hash=hash*31+ch;
                foreach (var skill in u.Actor.equipped)
                {
                    foreach (char ch in skill.skillName) hash=hash*31+ch;
                    hash=hash*31+u.Actor.GetCooldown(skill);
                }
                if (u.Actor.data.lastStand) hash=hash*31+u.Actor.GetCooldown(u.Actor.data.lastStand);
            }
            if (trickResult!=0) hash=hash*31+trickResult;
            return hash;
        }
    }

    void SubmitOrder(int action,CombatUnitView target)
    {
        CrawlerRoom.Current.Submit(action,(int)target.Side,target.Actor.position,TurnSignature());
    }

    void SkipPlayer()
    {
        if (CrawlerRoom.Online) SubmitOrder(SkipOrder,currentUnit);
        else Skip();
    }

    void Skip()
    {
        Sfx.Play(Cue.Skip);
        EndTurn();
    }

    public bool ApplyOrder(int action,int side,int rank,int signature)
    {
        if (!AwaitingOrder || signature!=TurnSignature()) return false;
        if (action==SkipOrder) { Skip(); return true; }
        var target=units.Find(u=>(int)u.Side==side && u.Actor.position==rank && u.Actor.IsAlive);
        if (!target) return false;
        if (action==MoveOrder) return TrySwap(target);
        var a=currentUnit.Actor;
        // Low byte carries the slot. Higher bytes carry the landing rank or selected Scrap cost.
        int spend = action < 0 ? 0 : action >> 8;
        if (action >= 0) action &= 255;
        var skill=action==UltimateOrder ? a.data.lastStand :
            action>=0 && action<a.equipped.Count ? a.equipped[action] : null;
        if (!skill) return false;
        if (skill.pattern==SkillPattern.JumpJet)
        {
            if (!CanLand(currentUnit,spend)) return false;
            landingRank=spend;
        }
        else if (skill.pattern==SkillPattern.Airlift)
        {
            passenger=null;
            var first=units.Find(u=>u.Side==currentUnit.Side && u.Actor.position==spend && u.Actor.IsAlive);
            if (!IsValidTarget(currentUnit,first,skill)) return false;
            passenger=first;
        }
        else if (skill.MaxScrap > skill.MinScrap)
        {
            if (spend < skill.MinScrap || spend > skill.MaxScrap || spend > a.Scrap) return false;
            scrapChoice = spend;
        }
        else if (spend != 0) return false;
        if (!IsValidTarget(currentUnit,target,skill) || !Usable(currentUnit,skill)) { passenger=null; return false; }
        selectedSkill=skill;
        if (!UseSkill(target,skill)) return false;
        if (!resolving) EndTurn();
        return true;
    }

    public void OnUnitClicked(CombatUnitView target)
    {
        if (!target || !target.Actor.IsAlive) return;
        if (!CanCommand) { Peek(target); return; }
        if (!choosingSwap && selectedSkill && selectedSkill.pattern==SkillPattern.Airlift && PickPassenger(target)) return;
        if (CrawlerRoom.Online && ((choosingSwap && CanSwapWith(target)) || Legal(target)))
        {
            int action=choosingSwap ? MoveOrder : selectedSkill==currentUnit.Actor.data.lastStand
                ? UltimateOrder : currentUnit.Actor.equipped.IndexOf(selectedSkill);
            if (action>=0 && selectedSkill.pattern==SkillPattern.JumpJet) action |= landingRank << 8;
            else if (action>=0 && selectedSkill.pattern==SkillPattern.Airlift) action |= passenger.Actor.position << 8;
            else if (action>=0 && selectedSkill.MaxScrap>selectedSkill.MinScrap) action |= scrapChoice << 8;
            SubmitOrder(action,target);
            return;
        }
        if (choosingSwap && TrySwap(target)) return;
        if (Legal(target))
        {
            if (UseSkill(target, selectedSkill) && !resolving) EndTurn();
            return;
        }
        Inspect(target);
    }

    private bool IsValidTarget(
        CombatUnitView user,
        CombatUnitView target,
        SkillData skill)
    {
        if (user == null || target == null || skill == null)
            return false;

        if (!target.Actor.IsAlive || (skill.skillType == SkillType.Heal && !skill.HasStatuses && target.Actor.currentHP >= target.Actor.MaxHP &&
            !(skill.overflowHealing && units.Any(u => u.Side == target.Side && u.Actor.IsAlive && u.Actor.currentHP < u.Actor.MaxHP))))
            return false;
        if (skill.statuses != null && System.Array.Exists(skill.statuses, s => s != null && s.recipient == StatusRecipient.Target && target.Actor.Conflicts(s.kind)))
            return false;

        if (!skill.CanTargetPosition(target.Actor.position))
            return false;

        if (skill.pattern==SkillPattern.JumpJet && !CanLand(user,1) && !CanLand(user,2)) return false;
        if (skill.pattern==SkillPattern.Airlift) return CanBoard(user,target) && target!=passenger &&
            units.Any(u=>u!=target && CanBoard(user,u) && (!passenger || u==passenger));
        if (skill.iron == IronSkill.CleanUp && target.Actor.position > scrapChoice) return false;
        if (skill.iron == IronSkill.Maiden)
            return user.Side == target.Side && (user != target || !units.Any(u=>u!=user && u.Side==user.Side && u.Actor.IsAlive));
        if (skill.pattern == SkillPattern.Exchange)
            return user.Side == target.Side && user != target && !user.Actor.Pinned &&
                !target.Actor.Pinned && target.Actor.data.canBeSwappedByAlly;

        switch (skill.targetSide)
        {
            case SkillTargetSide.Enemy:
                return Foe(user, target);

            case SkillTargetSide.Ally:
                return user.Side == target.Side;

            case SkillTargetSide.Self:
                return user == target;
        }

        return false;
    }

    private void EnemyAction()
    {
        if (currentUnit == null || battleEnded)
            return;

        CharacterData data = currentUnit.Actor.data;

        // Combine main and random skills.
        List<SkillData> availableSkills = new();

        availableSkills.AddRange(data.skills);
        availableSkills.AddRange(data.randomSkills);

        if (currentUnit.Actor.CanUseLastStand())
            availableSkills.Add(data.lastStand);

        var options = availableSkills.Where(skill => skill != null &&
            !currentUnit.Actor.IsOnCooldown(skill) &&
            units.Any(target => IsValidTarget(currentUnit, target, skill)))
            .OrderBy(_ => MatchRandom.value).ToList();
        // A taunted unit attacks if it can.
        if (currentUnit.Actor.Taunter != null) options = options.OrderBy(skill => skill.targetSide == SkillTargetSide.Enemy ? 0 : 1).ToList();

        foreach (var skill in options)
        {
            if (!skill.CanUseFromPosition(currentUnit.Actor.position)) continue;
            var targets = units.Where(unit => IsValidTarget(currentUnit, unit, skill)).ToList();
            var pick = targets[MatchRandom.Range(0, targets.Count)];
            if (skill.pattern == SkillPattern.Airlift)
            {
                targets.Remove(pick);
                passenger = targets[MatchRandom.Range(0, targets.Count)];
            }
            if (!UseSkill(pick, skill)) continue;
            // A skill that plays its own coroutine also ends the turn itself.
            if (!resolving) EndTurn();
            return;
        }

        // Prefer the closest legal ally whose rank unlocks a usable skill.
        var partner = units.Where(CanSwapWith)
            .Where(ally => options.Any(skill => skill.CanUseFromPosition(ally.Actor.position)))
            .OrderBy(ally => System.Math.Abs(ally.Actor.position - currentUnit.Actor.position))
            .FirstOrDefault();
        if (TrySwap(partner)) return;
        EndTurn();
    }

    private IEnumerator SkipStunnedTurn()
    {
        if (statusText) statusText.text = currentUnit.Actor.data.characterName + "   /   STUNNED";
        Sfx.Play(Cue.Stun);
        yield return new WaitForSeconds(.8f);
        EndTurn();
    }

    private void EndTurn()
    {
        resolving = true;
        currentUnit.Actor.EndStatusTurn();
        foreach (var unit in units) unit.Actor.BaitedBy = null;
        StartCoroutine(ResolveHit());
    }

    // Cut-in, effects and numbers of the skill that was just resolved.
    IEnumerator PresentHit()
    {
        if (cinematic.skill)
        {
            var cue = cinematic;
            cinematic = default;
            HideDock();
            yield return PlayCutIn(currentUnit.Actor.data, cue.skill, cue.last, cue.critical);
            currentUnit.AttackMotion();
            yield return new WaitForSeconds(.11f);
            yield return PresentSkill();
            StartCoroutine(Impact(cue.last));
        }
        else
        {
            var shown = skillCue.skill;
            yield return PresentSkill();
            if (shown && shown.screenShake && SkillExecutor.Landed.Count > 0) StartCoroutine(Impact(false));
        }
        bool hit = ShowHits();
        if (hit || selectedSkill) yield return new WaitForSeconds(.42f);
    }

    private IEnumerator ResolveHit()
    {
        yield return PresentHit();
        choosingSwap = false;
        selectedSkill = null;
        HideDock();
        foreach (var unit in units.Where(u => !u.Actor.IsAlive).ToList())
        {
            Sfx.Play(Cue.Death);
            if (run && !Training) yield return run.Fallen(unit.Actor);
        }
        foreach (var unit in units)
        {
            unit.EndAction();
            if (unit.Actor.IsAlive) unit.UpdateView();
            else
            {
                unit.gameObject.SetActive(false);
                Destroy(unit.gameObject);
            }
        }
        units.RemoveAll(u => !u.Actor.IsAlive);
        foreach (var unit in units) unit.Actor.ForgetTaunt();
        StartCoroutine(SettleFormation());
    }

    // Misses, luck and HP changes since the last call. True when there is something to read.
    bool ShowHits()
    {
        bool hit = false;
        foreach (var unit in units)
        {
            if (LuckCues(unit)) hit = true;
            if (!unit.React()) continue;
            hit = true;
            StartCoroutine(FloatNumber(unit.transform.position, unit.Change));
        }
        return hit;
    }

    private IEnumerator SettleFormation()
    {
        var moves = new List<(Transform unit, Transform slot)>();
        foreach (var side in new[] { CombatSide.Heroes, CombatSide.Enemies })
        {
            var slots = side == CombatSide.Heroes ? heroPositions : enemyPositions;
            CombatRanks.Compact(Team(side));
            foreach (var unit in units)
            {
                if (unit.Side != side) continue;
                var slot = slots[unit.Actor.position - 1];
                if (unit.transform.position != slot.position)
                    moves.Add((unit.transform, slot));
            }
        }

        while (moves.Count > 0)
        {
            float step = Mathf.Max(0.1f, formationMoveSpeed) * Time.deltaTime;
            for (int i = moves.Count - 1; i >= 0; i--)
            {
                var (unit, slot) = moves[i];
                unit.position = Vector3.MoveTowards(unit.position, slot.position, step);
                if (unit.position == slot.position)
                {
                    unit.SetPositionAndRotation(slot.position, slot.rotation);
                    moves.RemoveAt(i);
                }
            }
            yield return null;
        }

        resolving = false;
        if (CheckBattleEnd()) yield break;
        turnOrder.RemoveAt(0);
        BeginTurn();
    }

    private bool CheckBattleEnd()
    {
        bool heroesAlive = units.Any(unit =>
            unit.Side == CombatSide.Heroes &&
            unit.Actor.IsAlive
        );

        bool enemiesAlive = units.Any(unit =>
            unit.Side == CombatSide.Enemies &&
            unit.Actor.IsAlive
        );

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (Training && (!heroesAlive || !enemiesAlive))
        {
            LeaveTraining();
            return true;
        }
#endif
        if (heroesAlive && enemiesAlive)
            return false;

        battleEnded = true;

        HideDock();
        peeked = null;
        Sfx.Play(heroesAlive || CrawlerRoom.Versus ? Cue.Victory : Cue.Defeat);

        turnStrip.gameObject.SetActive(false);

        if (statusText != null)
        {
            if (heroesAlive && !enemiesAlive)
                statusText.text = "Victory!";
            else if (!heroesAlive && enemiesAlive)
                statusText.text = "Defeat!";
            else
                statusText.text = "Draw!";
        }

        foreach (var unit in units)
            unit.SetSelected(false);
        if (CrawlerRoom.Versus)
            CrawlerRoom.Current.Finish(heroesAlive ? "TEAM A WINS" : enemiesAlive ? "TEAM B WINS" : "DRAW");

        return true;
    }

}
