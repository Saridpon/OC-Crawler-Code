using UnityEngine;

[System.Flags]
public enum RngCategory
{
    Damage = 1, CriticalHit = 2, Accuracy = 4, Evasion = 8, StatusChance = 16,
    TargetSelection = 32, SkillOutcome = 64, FateRoulette = 128, IncomingDamage = 256
}

public enum RollMode
{
    [Tooltip("Leaves rolls alone. Use for a flat evasion or accuracy change.")] Normal,
    [Tooltip("Pulls each result toward the good end.")] Favorable,
    [Tooltip("Pulls each result toward the bad end.")] Unfavorable,
    [Tooltip("Pulls each result toward whichever end is closer.")] Extreme,
    [Tooltip("Rolls several times and keeps the best result.")] MultipleRolls
}

// What a passive, buff or Last Stand does to dice. Luck.cs documents the order in which these combine.
[CreateAssetMenu(fileName = "NewRngModifier", menuName = "Combat/RNG Modifier")]
public class RngModifierData : ScriptableObject
{
    public RollMode mode;
    [Tooltip("Only rolls in these categories are changed.")]
    public RngCategory categories = (RngCategory)511;
    [Tooltip("Favorable, Unfavorable and Extreme. 0 changes nothing, 1 is the strongest pull.")]
    [Range(0, 1)] public float strength = .5f;
    [Tooltip("Strength for damage rolls only. 0 uses Strength.")]
    [Range(0, 1)] public float damageStrength;
    [Tooltip("Multiple Rolls: how many times to roll. Favorable: roll count for Lucky while both are active, 0 leaves Lucky alone.")]
    [Range(0, 10)] public int rolls = 3;
    [Tooltip("Percentage points added to critical hit chance.")]
    [Range(-100, 100)] public int critModifier;

    [Header("Extreme only: share of rolls pulled to each end")]
    [Range(.05f, 1)] public float minimumBias = .5f;
    [Range(.05f, 1)] public float maximumBias = .5f;
    [Tooltip("Skills with fixed damage also vary by this much around their normal value, so the average stays the same. 0 leaves them fixed.")]
    [Range(0, 1)] public float fixedDamageSpread;

    [Header("Aura targets (battlefield passives only)")]
    public bool applyToAllies = true;
    public bool applyToEnemies = true;

    [Header("Defence of the owner")]
    [Range(0, 100)] public int evasionBonus;
    [Range(0, 100)] public int enemyAccuracyPenalty;

    [Header("Visual effects")]
    [Tooltip("Optional. Its Impact stage plays on the owner when Multiple Rolls picked a result.")]
    public SkillVFXData highlight;

    public float StrengthFor(RngCategory category) =>
        damageStrength > 0 && category is (RngCategory.Damage or RngCategory.IncomingDamage) ? damageStrength : strength;
}
