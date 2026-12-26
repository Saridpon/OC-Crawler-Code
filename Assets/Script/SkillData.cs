
using UnityEngine;

public enum SkillType
{
    Damage,
    Heal,
    Status
}

public enum StatusKind { DamageAmp, Weaken, DamageReduction, Vulnerable, Stun, Bleed, Pinned, Dodge, CritUp, Blind, Dazed, Evasion, ArmorBreak, IronDefense, Sanctuary, Burn, Lucky, Fate, Regen, RadarMark, Sluggish, Taunted, Madness }
public enum IronSkill { None, CleanUp, Maiden, Knife, HeavyMetal, Spear, Magnet, Sanctuary }
public enum SkillPattern { Single, AllEnemies, Exchange, ChainBurst, HeatArmor, JumpJet, Napalm, Meltdown, FallingBricks, FateRoulette, MurphysLaw, NatureSense, Airstrike, Barrage, Cluster, Airlift, RageBait, FoolsTrick }
public enum CombatStyle { None, Melee, Ranged }
public enum StatusRecipient { Target, Caster }
// Area and random attacks choose no single target, so they are not listed.
[System.Flags] public enum AttackTypes { Single = 1, Burst = 2, Splash = 4, Debuff = 8 }

[System.Serializable]
public class SkillStatus
{
    public StatusKind kind;
    [Range(0,100)] public int chance = 100;
    public StatusRecipient recipient;
    [Tooltip("Percent, flat damage for Bleed, or HP healed each turn for Regen. Radar Mark uses it as extra critical chance, Sluggish as speed points lost, Madness as friendly fire damage in percent. Ignored for Stun, Dodge, Pinned and Taunted.")]
    [Min(0)] public int percent = 25;
    [Tooltip("Number of upcoming turns of the affected unit.")]
    [Min(1)] public int turns = 1;
    [Tooltip("Lucky and Fate only: how rolls change while the status lasts.")]
    public RngModifierData luck;

    public string Summary()
    {
        string name = kind switch
        {
            StatusKind.DamageAmp => "Damage dealt +",
            StatusKind.Weaken => "Damage dealt -",
            StatusKind.DamageReduction => "Damage taken -",
            StatusKind.Vulnerable => "Damage taken +",
            StatusKind.Bleed => "Bleed ",
            StatusKind.Pinned => "Pinned",
            StatusKind.Dodge => "Dodge",
            StatusKind.CritUp => "Crit +",
            StatusKind.Burn => "Burn +",
            StatusKind.Blind => "Accuracy -",
            StatusKind.Dazed => "Dazed",
            StatusKind.Evasion => "Evade +",
            StatusKind.Lucky => "Lucky",
            StatusKind.Fate => "Fate",
            StatusKind.Regen => "Heal each turn +",
            StatusKind.RadarMark => "Cannot be missed, crit against it +",
            StatusKind.Sluggish => "Speed -",
            StatusKind.Taunted => "Can only attack the caster",
            StatusKind.Madness => "Attacks its own team, damage ",
            _ => "Stun"
        };
        string amount = kind is StatusKind.Stun or StatusKind.Pinned or StatusKind.Dodge or StatusKind.Dazed or StatusKind.Lucky or StatusKind.Fate or StatusKind.Taunted ? "" :
            percent + (kind is StatusKind.Bleed or StatusKind.Burn or StatusKind.Regen ? " HP" : kind == StatusKind.Sluggish ? "" : "%");
        return (chance < 100 ? chance+"% " : "") + $"{recipient} {name}{amount} ({turns}T)";
    }
}

[System.Serializable]
public class FallingBricks
{
    [Min(0)] public int minCount = 0;
    [Min(0)] public int maxCount = 5;
    [Tooltip("Allies can be hit. The user is controlled by Self Damage.")]
    public bool friendlyFire = true;
    public bool selfDamage = true;
    [Tooltip("The same character can be hit more than once per use.")]
    public bool repeatTargets = true;
    [Tooltip("Seconds between impacts.")]
    [Min(0)] public float delay = .2f;
}

[System.Serializable]
public class RageBaitRules
{
    [Range(0,100)] public int initialChance = 1;
    [Range(0,100)] public int maximumChance = 40;
    [Tooltip("Percentage points added after each successful redirect. Resets every battle.")]
    [Range(0,100)] public int chanceIncrease = 8;
    [Tooltip("Percentage points added each time the owner uses a skill. 0 = only redirects raise the chance.")]
    [Range(0,100)] public int chancePerSkill = 8;
    [Tooltip("Percent less damage taken from a redirected attack.")]
    [Range(0,100)] public int damageReduction = 30;
    [Tooltip("Attacks that can be redirected. Burst: Mag Dump, Flurry and Barrage. Splash: Napalm and Plague. Debuff: skills without damage. Area and random attacks never are.")]
    public AttackTypes attacks = AttackTypes.Single | AttackTypes.Burst | AttackTypes.Splash;

    public int Chance(int activations, int skillsUsed = 0) => Mathf.Min(maximumChance, initialChance + chanceIncrease * activations + chancePerSkill * skillsUsed);
}

public enum SkillTargetSide
{
    Enemy,
    Ally,
    Self
}

[CreateAssetMenu(fileName = "NewSkill",
    menuName = "Combat/Skill Data")]
public class SkillData : ScriptableObject
{
    [Header("Skill Info")]
    public string skillName;
    public Sprite skillIcon;
    public Sprite actionSprite;
    [Tooltip("Visual effects only. Leave empty for none.")]
    public SkillVFXData vfx;

    [TextArea(6, 24)]
    public string description;

    [Header("Skill Type")]
    public SkillType skillType;
    public CombatStyle style;
    public SkillPattern pattern;
    public IronSkill iron;
    public int MinScrap => iron switch {
        IronSkill.Maiden => 2,
        IronSkill.CleanUp or IronSkill.HeavyMetal or IronSkill.Spear => 1,
        _ => 0
    };
    public int MaxScrap => iron == IronSkill.CleanUp ? 3 : iron == IronSkill.HeavyMetal ? 6 : MinScrap;
    [Range(-100,100)] public int accuracyModifier;
    [Tooltip("All Enemies only: chance per use to shuffle the target line, if at least one target was hit.")]
    [Range(0,100)] public int shuffleChance;
    [Tooltip("Flurry and Chain Burst: most hits. Barrage: number of shots.")]
    [Range(1,30)] public int maxHits = 1;
    [Tooltip("Barrage only: seconds between shots.")]
    [Min(0)] public float hitInterval = .08f;
    public bool ultimateTechnique;
    // Passives are never cast. They are drawn like any other skill, only CharacterData.SpecialSkill is always on.
    public bool IsPassive => pattern is SkillPattern.HeatArmor or SkillPattern.MurphysLaw or SkillPattern.NatureSense or SkillPattern.RageBait or SkillPattern.FoolsTrick;
    // One hit on one chosen target, so Double Trouble can use it again on someone else.
    // shortcut: skills with their own sequence (bursts, swaps, aircraft, Scrap) do not repeat, extend this if a hero with them gets Fool's Trick.
    public bool CanRepeat => targetSide != SkillTargetSide.Self && pattern == SkillPattern.Single && iron == IronSkill.None && maxHits == 1;
    // Last Stand uses per battle, 0 when only the cooldown limits it.
    public int BattleLimit => lastStandEffect ? lastStandEffect.maxActivations : ultimateTechnique ? 1 : 0;
    public string Interval => BattleLimit == 1 ? "Once per battle" : BattleLimit > 1 ? BattleLimit + " per battle" : "";
    public SkillTargetSide targetSide;
    // The aircraft delivers these, so CombatFlight.cs times their result.
    public bool Flies => pattern is SkillPattern.Airstrike or SkillPattern.Barrage or SkillPattern.Cluster or SkillPattern.Airlift;
    public string HitsLabel => pattern == SkillPattern.Barrage ? $" x{maxHits}" :
        pattern == SkillPattern.Cluster ? $" x{bricks.minCount}-{bricks.maxCount}" : "";
    // 0 when Rage Bait can never redirect this skill.
    public AttackTypes AttackType =>
        targetSide != SkillTargetSide.Enemy || skillType == SkillType.Heal ||
        pattern is SkillPattern.AllEnemies or SkillPattern.Meltdown or SkillPattern.FallingBricks or SkillPattern.Cluster ? 0 :
        skillType == SkillType.Status ? AttackTypes.Debuff :
        pattern == SkillPattern.Napalm ? AttackTypes.Splash :
        maxHits > 1 ? AttackTypes.Burst : AttackTypes.Single;
    // Null when the skill aims at the units it lists.
    public string SpecialTargets => pattern switch
    {
        SkillPattern.FallingBricks => "Random, both sides",
        SkillPattern.Cluster => bricks.friendlyFire || bricks.selfDamage ? "Random, both sides" : "Random enemies",
        SkillPattern.Airlift => "Two allies",
        _ => null
    };

    [Header("Power")]
    [Min(0)] public int power = 10;

    [Tooltip("A new roll between Min Damage and Max Damage on every hit replaces Power while Max Damage is above 0. Heal skills heal by this roll.")]
    [Min(0)] public int minDamage;
    [Min(0)] public int maxDamage;
    public bool RandomDamage => maxDamage > 0;

    [Range(0, 100)]
    public float bonusCritChance = 0f;

    [Min(1f)]
    public float critMultiplier = 1.5f;

    [Header("Usable Positions")]
    public bool[] usablePositions =
        new bool[4] { true, true, true, true };

    [Header("Target Positions")]
    public bool[] targetPositions =
        new bool[4] { true, true, true, true };

    [Header("Rank changes on hit (negative toward front, positive toward back)")]
    [Range(-3, 3)] public int targetShift;
    [Range(-3, 3)] public int userShift;
    [Tooltip("The user also changes rank when the attack misses.")]
    public bool userShiftOnMiss;

    [Header("Cooldown")]
    [Min(0)] public int cooldown = 0;

    [Header("Statuses applied after a successful hit")]
    public SkillStatus[] statuses = System.Array.Empty<SkillStatus>();
    [Tooltip("Optional shared status given to the target on a hit.")]
    public StatusEffectData targetStatus;
    public bool HasStatuses => targetStatus || statuses != null && System.Array.Exists(statuses, s => s != null && s.turns > 0);

    [Header("Luck")]
    [Tooltip("Murphy's Law and Nature Sense only.")]
    public RngModifierData modifier;
    [Tooltip("Fate Roulette and Fool's Trick only.")]
    public FateRoulettePool roulette;
    [Tooltip("Falling Bricks and Cluster: how many hits, who they can reach and the delay. Damage per hit is Min Damage and Max Damage above.")]
    public FallingBricks bricks = new();
    [Tooltip("Makes a Last Stand a free action with this effect.")]
    public LastStandData lastStandEffect;
    [Tooltip("The user always gets this status, even if the attack misses.")]
    public StatusEffectData selfStatus;
    [Tooltip("On: this attack already benefits from Self Status. Off: it starts after the attack.")]
    public bool selfStatusBeforeAttack;

    public string EffectText()
    {
        string result = description ?? "";
        if (statuses != null)
            foreach (var effect in statuses)
                if (effect != null && effect.turns > 0)
                    result += (result.Length == 0 ? "" : "  /  ") + effect.Summary();
        if (shuffleChance > 0) result += $"  /  {shuffleChance}% chance to shuffle the enemy line when it hits";
        if (Flies && RandomDamage) result += $"  /  {skillType} {minDamage}-{maxDamage}{HitsLabel}";
        if (targetStatus) result += $"  /  {targetStatus.displayName}: {targetStatus.effect.Summary()}";
        if (pattern == SkillPattern.RageBait) result += $"  /  Chance {rageBait.initialChance}% +{rageBait.chanceIncrease}% per redirect, +{rageBait.chancePerSkill}% per skill used, up to {rageBait.maximumChance}%. Redirected damage -{rageBait.damageReduction}%";
        if (overflowHealing) result += $"  /  Excess healing x{overflowMultiplier:0.##} to a random injured ally";
        if (lastStandEffect && lastStandEffect.healthMultiplier > 1) result += $"  /  Maximum and current HP x{lastStandEffect.healthMultiplier:0.##} until the battle ends";
        if (pattern == SkillPattern.FoolsTrick) result += trick.Summary();
        if (selfStatus) result += $"  /  Gain {selfStatus.displayName} ({selfStatus.effect.turns}T)";
        return result;
    }

    [Header("Special passive: Rage Bait")]
    public RageBaitRules rageBait = new();

    [Header("Special passive: Fool's Trick")]
    public FoolsTrickRules trick = new();

    [Header("Overflow healing (Heal skills)")]
    [Tooltip("Healing above the target's maximum HP goes to one random injured ally of the user.")]
    public bool overflowHealing;
    [Tooltip("Share of the leftover healing that the ally receives.")]
    [Min(0)] public float overflowMultiplier = 1f;

    [Header("Extra motion")]
    [Tooltip("Shakes the camera when this skill lands. Critical hits always do.")]
    public bool screenShake;
    [Tooltip("The user briefly grows to this size. 1 is off.")]
    [Range(1, 1.5f)] public float swell = 1f;

    [Header("Special Effect")]
    public SkillEffect specialEffect;

    public bool CanUseFromPosition(int position)
    {
        return IsAllowed(usablePositions, position);
    }

    public bool CanTargetPosition(int position)
    {
        return IsAllowed(targetPositions, position);
    }

    private bool IsAllowed(bool[] positions, int position)
    {
        return positions != null &&
               position >= 1 &&
               position <= 4 &&
               positions.Length >= position &&
               positions[position - 1];
    }

    private void OnValidate()
    {
        if (usablePositions == null)
            usablePositions = new bool[4];

        if (targetPositions == null)
            targetPositions = new bool[4];

        if (usablePositions.Length != 4)
            System.Array.Resize(ref usablePositions, 4);

        if (targetPositions.Length != 4)
            System.Array.Resize(ref targetPositions, 4);
        maxDamage = Mathf.Max(maxDamage, maxDamage > 0 ? minDamage : 0);
        if (bricks != null) bricks.maxCount = Mathf.Max(bricks.minCount, bricks.maxCount);
    }
}
