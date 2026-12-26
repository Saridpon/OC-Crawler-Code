
using System.Collections.Generic;
using UnityEngine;

public class CombatActor
{
    public CharacterData data;

    public readonly List<SkillData> equipped = new(4);

    public static List<SkillData> SkillPool(CharacterData data)
    {
        var skillPool = new List<SkillData>();
        foreach (var group in new[] { data.skills, data.randomSkills })
        {
            if (group == null) continue;
            foreach (var skill in group)
                if (skill && skill != data.lastStand && skill != data.SpecialSkill && !skillPool.Contains(skill))
                    skillPool.Add(skill);
        }
        return skillPool;
    }

    public static SkillData[] DrawSkills(CharacterData data)
    {
        var skillPool = SkillPool(data);
        // Randomize membership only. Keep the hall order for the combat bar.
        var hallOrder = new List<SkillData>(skillPool);
        for (int i = skillPool.Count - 1; i > 0; i--)
        {
            int j = MatchRandom.Range(0, i + 1);
            (skillPool[i], skillPool[j]) = (skillPool[j], skillPool[i]);
        }
        var drawn = skillPool.GetRange(0, Mathf.Min(4, skillPool.Count));
        if (data.gatherScrap)
        {
            // Keep at least two attacks available from rank two, including one front attack.
            foreach (var kind in new[] { IronSkill.CleanUp, IronSkill.HeavyMetal })
            {
                var skill = skillPool.Find(s => s.iron == kind);
                if (skill && !drawn.Contains(skill))
                    drawn[drawn.FindLastIndex(s => s.iron != IronSkill.CleanUp)] = skill;
            }
        }
        if (data.grandmasterTactics)
        {
            var melee = skillPool.FindAll(s => s.style == CombatStyle.Melee);
            var ranged = skillPool.FindAll(s => s.style == CombatStyle.Ranged);
            if (melee.Count >= 2 && ranged.Count >= 2)
                drawn = new List<SkillData> { melee[0], melee[1], ranged[0], ranged[1] };
        }
        return hallOrder.FindAll(drawn.Contains).ToArray();
    }

    public int currentHP;
    public int position;
    public int versusSeat;
    public CombatSide side;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public bool forceCritical, noCooldown, immortal;
    public void ResetCooldowns() { cooldowns.Clear(); LastStandUses=0; }
#endif
    public float skillMultiplier = 1f;

    private readonly Dictionary<SkillData, int> cooldowns = new();

    public bool IsAlive => currentHP > 0;

    public CombatActor(CharacterData character, int startPosition)
    {
        data = character;
        SkillData Passive(SkillPattern pattern) => character.skills == null ? null :
            System.Array.Find(character.skills, skill => skill && skill.pattern == pattern);
        heatArmor = Passive(SkillPattern.HeatArmor);
        murphysLaw = Passive(SkillPattern.MurphysLaw);
        natureSense = Passive(SkillPattern.NatureSense);
        currentHP = character.maxHP;
        position = startPosition;
        UpdateStatusText();
    }

    // Last Stand transformation. CharacterData keeps the original value.
    public float HealthScale { get; private set; } = 1f;
    public int MaxHP => HealthScale > 1 ? Mathf.RoundToInt(data.maxHP * HealthScale) : data.maxHP;
    // HP to carry into the next encounter, at the same percentage.
    public int RestingHP => HealthScale > 1 ? Mathf.Clamp(Mathf.CeilToInt(currentHP / HealthScale),0,data.maxHP) : currentHP;
    public void Transform(float scale)
    {
        if (!IsAlive || HealthScale > 1 || scale <= 1) return;
        HealthScale = scale;
        currentHP = Mathf.Clamp(Mathf.RoundToInt(currentHP * scale),1,MaxHP);
        UpdateStatusText();
    }

    // Initiative rolled for this battle. Sluggish lowers it without changing the roll.
    public int Speed;
    public int Pace => Speed - Amount(StatusKind.Sluggish);
    public CombatActor Taunter => active.TryGetValue(StatusKind.Taunted, out var taunt) && taunt.source != null && taunt.source.IsAlive ? taunt.source : null;
    public void ForgetTaunt()
    {
        if (active.ContainsKey(StatusKind.Taunted) && Taunter == null && active.Remove(StatusKind.Taunted)) UpdateStatusText();
    }
    public float FriendlyFire => Amount(StatusKind.Madness) / 100f;
    // Lovely Tongue and R Madness never share a target.
    public bool Conflicts(StatusKind kind) => kind == StatusKind.Madness
        ? active.ContainsKey(StatusKind.Taunted) || active.ContainsKey(StatusKind.Sluggish)
        : kind is StatusKind.Taunted or StatusKind.Sluggish && active.ContainsKey(StatusKind.Madness);

    public RageBaitRules RageBait => data.rageBaitSkill ? data.rageBaitSkill.rageBait : null;
    public int Baits, SkillsUsed;
    public int BaitChance => RageBait.Chance(Baits,SkillsUsed);
    // The attacker whose current action was redirected here.
    public CombatActor BaitedBy;

    public const int WholeBattle = int.MaxValue;
    readonly SkillData heatArmor, murphysLaw, natureSense;
    // Passives work only when drawn. Actors without a loadout use every skill they have.
    bool Drawn(SkillData passive) => passive && (equipped.Count == 0 || equipped.Contains(passive));
    public SkillData MurphysLaw => Drawn(murphysLaw) ? murphysLaw : null;
    public SkillData NatureSense => Drawn(natureSense) ? natureSense : null;
    // Rebuilt with the status list. Nothing here touches CharacterData.
    readonly List<RngModifierData> statusLuck = new();
    public IEnumerable<RngModifierData> LuckEffects
    {
        get
        {
            var sense = NatureSense;
            if (sense && sense.modifier) yield return sense.modifier;
            foreach (var luck in statusLuck) yield return luck;
        }
    }
    // Presentation only.
    public bool EvadeCue, MissCue;
    public RngModifierData LuckCue;
    public bool BeneficialFateOnly => active.ContainsKey(StatusKind.Fate) && data.lastStand &&
        data.lastStand.lastStandEffect && data.lastStand.lastStandEffect.rouletteBeneficialOnly;
    public int AccuracyPenalty
    {
        get { int total = 0; foreach (var luck in LuckEffects) total += luck.enemyAccuracyPenalty; return total; }
    }
    public int EvasionChance
    {
        get { int total = Amount(StatusKind.Evasion); foreach (var luck in LuckEffects) total += luck.evasionBonus; return total; }
    }

    public int LastStandUses { get; private set; }
    public bool UltimateUsed => data.lastStand && data.lastStand.BattleLimit > 0 && LastStandUses >= data.lastStand.BattleLimit;

    public bool CanUseLastStand()
    {
        if (UltimateUsed || HealthScale > 1 || active.ContainsKey(StatusKind.Fate) || !IsAlive || data.lastStand == null || IsOnCooldown(data.lastStand))
            return false;

        float hpPercent =
            (float)currentHP / MaxHP * 100f;

        return hpPercent <= data.lastStandHPThreshold;
    }

    public bool HeatArmor => Drawn(heatArmor);
    public int Heat { get; private set; }
    public void HeatUp() { if (HeatArmor) Heat = Mathf.Min(40,Heat+10); }
    // Each application expires independently, including on stunned turns.
    List<(int damage,int turns)> burns;
    public int BurnCount => burns?.Count ?? 0;
    public int BurnSignature()
    {
        int hash=0;
        if (burns != null)
            foreach (var b in burns) hash=unchecked((hash*31+b.damage)*31+b.turns);
        return hash;
    }
    public string combo = "";
    public int Scrap { get; private set; }
    public void GainScrap(int count) => Scrap = Mathf.Clamp(Scrap + count, 0, 6);
    public bool Block { get; private set; }
    public CombatActor Guardian { get; private set; }
    CombatActor protectedAlly;
    public bool Guarded => Guardian != null && Guardian.IsAlive && Guardian.protectedAlly == this &&
        Guardian.active.ContainsKey(StatusKind.IronDefense);
    public void Guard(CombatActor ally)
    {
        if (protectedAlly != null && protectedAlly.Guardian == this)
        {
            protectedAlly.Guardian = null;
            protectedAlly.UpdateStatusText();
        }
        protectedAlly = ally;
        if (ally == null) return;
        ally.Guardian = this;
        ally.UpdateStatusText();
    }
    public void Sanctuary()
    {
        Block = true;
        ApplyStatus(new SkillStatus { kind=StatusKind.Sanctuary, percent=30, turns=3 });
    }
    public int ScrapDefense => data.gatherScrap ? 10 + 7 * Scrap : 0;
    public bool Pinned => active.ContainsKey(StatusKind.Pinned);
    public int BonusCrit => Amount(StatusKind.CritUp);
    public int AccuracyLoss => Amount(StatusKind.Blind);
    public int MarkCrit => Amount(StatusKind.RadarMark);
    public bool Dazed => active.ContainsKey(StatusKind.Dazed);
    public bool HasEvasion => active.ContainsKey(StatusKind.Evasion);
    public bool Evade()
    {
        if (active.Remove(StatusKind.Dodge))
        {
            UpdateStatusText();
            return EvadeCue = MissCue = true;
        }
        int chance = EvasionChance;
        if (chance <= 0 || Luck.Range(this,RngCategory.Evasion,0,100,false) >= chance) return false;
        return EvadeCue = MissCue = true;
    }

    // Double Trouble: the next single target skill of this turn repeats. EndStatusTurn clears it.
    public bool DoubleTrouble { get; private set; }
    public void ArmDoubleTrouble()
    {
        DoubleTrouble = true;
        UpdateStatusText();
    }

    // Per-actor copies keep runtime timers out of shared skill assets.
    sealed class ActiveStatus
    {
        public int percent, turns;
        public bool tick;
        public RngModifierData luck;
        public CombatActor source;
    }
    readonly Dictionary<StatusKind, ActiveStatus> active = new();
    public string StatusText { get; private set; } = "";
    public bool Has(StatusKind kind) => kind == StatusKind.Burn ? BurnCount > 0 : active.ContainsKey(kind);
    public bool Stunned => active.ContainsKey(StatusKind.Stun);
    int Amount(StatusKind kind) => active.TryGetValue(kind, out var effect) ? effect.percent : 0;
    public float DamageOut => (1f + Amount(StatusKind.DamageAmp)/100f) *
        Mathf.Max(0f, 1f - Amount(StatusKind.Weaken)/100f);
    float DamageIn => (1f + Amount(StatusKind.Vulnerable)/100f) *
        (active.ContainsKey(StatusKind.ArmorBreak) ? 1f : Mathf.Max(0f, 1f - Amount(StatusKind.DamageReduction)/100f));

    public void ApplyStatus(SkillStatus effect, CombatActor source = null)
    {
        if (!IsAlive || effect == null || effect.turns <= 0 || Conflicts(effect.kind)) return;
        if (effect.kind == StatusKind.Burn)
        {
            burns ??= new List<(int damage,int turns)>();
            burns.Add((Mathf.Max(0,effect.percent),effect.turns));
            UpdateStatusText();
            return;
        }
        active[effect.kind] = new ActiveStatus { percent = Mathf.Max(0,effect.percent), turns = effect.turns, luck = effect.luck, source = source };
        UpdateStatusText();
    }

    public void BeginStatusTurn()
    {
        // A buff cast during this action first ticks on the next turn.
        if (data.gatherScrap) GainScrap(active.ContainsKey(StatusKind.IronDefense) ? 2 : 1);
        foreach (var effect in active.Values) effect.tick = true;
        if (active.Remove(StatusKind.Dodge)) UpdateStatusText();
        // Heals first, so it can save a unit from the damage below.
        Heal(Amount(StatusKind.Regen));
        int bleed = Amount(StatusKind.Bleed);
        if (bleed > 0) LoseHP(bleed);
        if (BurnCount > 0)
        {
            int total=0;
            for (int i=burns.Count-1;i>=0;i--)
            {
                var b=burns[i];
                total+=b.damage;
                if (b.turns==1) burns.RemoveAt(i);
                else burns[i]=(b.damage,b.turns-1);
            }
            LoseHP(total);
            UpdateStatusText();
        }
    }

    // A stun given at the start of its own turn already costs that turn.
    public void CountStunNow() => active[StatusKind.Stun].tick = true;

    public void EndStatusTurn()
    {
        if (active.Count == 0 && !DoubleTrouble) return;
        DoubleTrouble = false;
        foreach (var kind in new List<StatusKind>(active.Keys))
        {
            var effect = active[kind];
            if (effect.tick && effect.turns != WholeBattle && --effect.turns <= 0) active.Remove(kind);
        }
        if (protectedAlly != null && !active.ContainsKey(StatusKind.IronDefense)) Guard(null);
        UpdateStatusText();
    }

    // The battle HUD draws one icon for each of these. StatusText stays the online checksum.
    public struct StatusTag
    {
        public string tag;
        public int value, turns, stacks; // 0 turns: no countdown
        public bool buff;
    }
    public readonly List<StatusTag> Tags = new();

    // Also the name of the entry in Resources/StatusIcons.
    public static string TagOf(StatusKind kind) => kind switch
    {
        StatusKind.DamageAmp => "AMP",
        StatusKind.Weaken => "WEAK",
        StatusKind.DamageReduction => "DEF",
        StatusKind.Vulnerable => "VULN",
        StatusKind.Bleed => "BLEED",
        StatusKind.Pinned => "PIN",
        StatusKind.Dodge => "DODGE",
        StatusKind.CritUp => "CRIT",
        StatusKind.Blind => "BLIND",
        StatusKind.Dazed => "DAZED",
        StatusKind.Evasion => "EVADE",
        StatusKind.IronDefense => "IRON",
        StatusKind.Sanctuary => "RESIST",
        StatusKind.ArmorBreak => "DEF 0",
        StatusKind.Lucky => "LUCKY",
        StatusKind.Fate => "FATE",
        StatusKind.Regen => "REGEN",
        StatusKind.RadarMark => "MARK",
        StatusKind.Sluggish => "SLOW",
        StatusKind.Taunted => "BAITED",
        StatusKind.Madness => "MAD",
        StatusKind.Burn => "BURN",
        _ => "STUN"
    };

    void UpdateStatusText()
    {
        statusLuck.Clear();
        Tags.Clear();
        var tags = new List<string>();
        if (BurnCount>0)
        {
            tags.Add($"<color=#FF924D>BURN x{BurnCount}</color>");
            int total=0;
            foreach (var b in burns) total+=b.damage;
            Tags.Add(new StatusTag { tag="BURN", value=total, stacks=BurnCount });
        }
        if (Block) { tags.Add("BLOCK"); Tags.Add(new StatusTag { tag="BLOCK", buff=true }); }
        if (Guarded) { tags.Add("GUARDED"); Tags.Add(new StatusTag { tag="GUARDED", buff=true }); }
        if (HealthScale > 1) { tags.Add("<color=#82FFCA>FEAST</color>"); Tags.Add(new StatusTag { tag="FEAST", buff=true }); }
        if (DoubleTrouble) { tags.Add("<color=#82FFCA>DOUBLE</color>"); Tags.Add(new StatusTag { tag="DOUBLE", buff=true }); }
        foreach (var pair in active)
        {
            if (pair.Value.luck) statusLuck.Add(pair.Value.luck);
            string tag = TagOf(pair.Key);
            bool buff = pair.Key is StatusKind.DamageAmp or StatusKind.DamageReduction or StatusKind.Dodge or StatusKind.CritUp or StatusKind.Evasion or StatusKind.IronDefense or StatusKind.Sanctuary or StatusKind.Lucky or StatusKind.Fate or StatusKind.Regen;
            tags.Add($"<color={(buff ? "#82FFCA" : "#FF9696")}>{tag}{(pair.Value.turns == WholeBattle ? "" : " "+pair.Value.turns)}</color>");
            Tags.Add(new StatusTag { tag=tag, buff=buff, value=pair.Value.percent, turns=pair.Value.turns == WholeBattle ? 0 : pair.Value.turns });
        }
        StatusText = string.Join("  ", tags);
    }

    // rolled is true when the amount already came from Luck.Damage.
    public void TakeDamage(int amount, CombatActor source = null, bool rolled = false)
    {
        if (source != null && !rolled) amount = Luck.Swing(source,this,amount);
        if (!Block && Guarded) { Guardian.ReceiveDamage(amount, source); return; }
        ReceiveDamage(amount, source);
    }

    void ReceiveDamage(int amount, CombatActor source)
    {
        if (Block) { Block=false; UpdateStatusText(); return; }
        bool broken = active.ContainsKey(StatusKind.ArmorBreak);
        float defense = broken ? 0 : data.protection;
        float damage = amount * ((source?.DamageOut ?? 1f) * DamageIn * (1f - defense / 100f));
        damage *= 1f - Heat / 100f;
        damage *= 1f - ScrapDefense / 100f;
        damage *= 1f - Amount(StatusKind.Sanctuary)/100f;
        if (!broken) damage *= 1f - Amount(StatusKind.IronDefense)/100f;
        if (source != null && source == BaitedBy && RageBait != null) damage *= 1f - RageBait.damageReduction/100f;
        int finalDamage = Mathf.Max(0, Mathf.RoundToInt(damage));
        LoseHP(finalDamage);
    }

    void LoseHP(int damage)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (immortal) return;
#endif
        currentHP = Mathf.Max(0, currentHP - damage);
        if (IsAlive) return;
        HealthScale = 1;
        if (protectedAlly != null) Guard(null);
    }

    // Returns the healing that did not fit.
    public int Heal(int amount)
    {
        int healed = currentHP + Mathf.Max(0, amount);
        currentHP = Mathf.Min(MaxHP, healed);
        return healed - currentHP;
    }

    public bool IsOnCooldown(SkillData skill)
    {
        return GetCooldown(skill) > 0;
    }

    public int GetCooldown(SkillData skill)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (noCooldown) return 0;
#endif
        return cooldowns.TryGetValue(skill, out int turns)
            ? turns : 0;
    }

    public void RestoreLastStandCooldown(int remaining)
    {
        if (data.lastStand && data.lastStand.BattleLimit == 0 && remaining > 0)
            cooldowns[data.lastStand] = remaining;
    }

    public void StartCooldown(SkillData skill)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (noCooldown) return;
#endif
        if (skill && skill == data.lastStand && skill.BattleLimit > 0)
        {
            LastStandUses++;
            return;
        }
        if (skill != null && skill.cooldown > 0)
            cooldowns[skill] = skill.cooldown;
    }

    public void BindFirstSkill()
    {
        foreach (var skill in equipped)
        {
            if (!skill || skill.IsPassive) continue;
            cooldowns[skill] = Mathf.Max(2, GetCooldown(skill));
            break;
        }
    }

    public void TickCooldowns()
    {
        var skills = new List<SkillData>(cooldowns.Keys);

        foreach (var skill in skills)
        {
            cooldowns[skill]--;

            if (cooldowns[skill] <= 0)
                cooldowns.Remove(skill);
        }
    }
}

/// Ranks always run from the front (1) to the rear (4) on either side.
public static class CombatRanks
{
    public static void Compact(List<CombatActor> team)
    {
        team.RemoveAll(a => !a.IsAlive);
        team.Sort((a, b) => a.position.CompareTo(b.position));
        for (int i = 0; i < team.Count; i++)
            team[i].position = i + 1;
    }

    // Forced movement slides the line independently of voluntary swap permissions.
    public static void Shift(List<CombatActor> team, CombatActor actor, int distance)
    {
        if (distance == 0 || !team.Contains(actor) || !actor.IsAlive) return;
        Compact(team);
        int destination = System.Math.Clamp(actor.position - 1 + distance, 0, team.Count - 1);
        if (actor.Pinned) return;
        int start = actor.position - 1;
        for (int i = start; i != destination;)
        {
            int next = i + (destination > i ? 1 : -1);
            if (team[next].Pinned) { destination = i; break; }
            i = next;
        }
        team.Remove(actor);
        team.Insert(destination, actor);
        for (int i = 0; i < team.Count; i++)
            team[i].position = i + 1;
    }
}
