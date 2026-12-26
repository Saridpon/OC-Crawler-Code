using System.Linq;
using UnityEngine;

public enum FateRarity { Common, Uncommon, Rare, Epic, Legendary }

[System.Serializable]
public class FateEntry
{
    public StatusEffectData status;
    [Tooltip("Turn off to keep this status in the list but never roll it.")]
    public bool canBeRolled = true;
    [Tooltip("Chance = this weight / total weight of every eligible entry. Give strong statuses a low weight.")]
    [Min(0)] public int weight = 10;
    [Tooltip("Shown to the player. The chance comes from Weight only.")]
    public FateRarity rarity;

    [Header("Optional restrictions")]
    [Tooltip("Skip while the user already has this status.")]
    public bool skipWhileActive;
    [Range(0, 100)] public int minHPPercent;
    [Range(0, 100)] public int maxHPPercent = 100;

    public bool Allows(CombatActor user, bool beneficialOnly)
    {
        if (!status || !canBeRolled || weight <= 0) return false;
        if (beneficialOnly && status.category != StatusCategory.Positive) return false;
        if (skipWhileActive && user.Has(status.effect.kind)) return false;
        float hp = 100f * user.currentHP / user.MaxHP;
        return hp >= minHPPercent && hp <= maxHPPercent;
    }

    // Worst to best for the user. A low weight marks a stronger effect.
    public float Favor => status.category switch
    {
        StatusCategory.Positive => 1 + 1f / weight,
        StatusCategory.Negative => -1 - 1f / weight,
        _ => 0
    };
}

// To let Fate Roulette pick a new status, no code is needed here:
//   1. Create > Combat > Status Effect and fill in the effect. (A brand new StatusKind needs its rule in CombatActor first.)
//   2. Add an entry to the pool asset, assign the status, set Weight and Rarity, and keep Can Be Rolled on.
// To exclude a status, turn off Can Be Rolled or set Weight to 0.
[CreateAssetMenu(fileName = "NewFatePool", menuName = "Combat/Fate Roulette Pool")]
public class FateRoulettePool : ScriptableObject
{
    [Tooltip("Add a status here to make it available. Turn off Can Be Rolled, or use Weight 0, to exclude it.")]
    public FateEntry[] entries = System.Array.Empty<FateEntry>();

    public FateEntry Spin(CombatActor user)
    {
        var eligible = entries.Where(e => e.Allows(user, user.BeneficialFateOnly)).OrderBy(e => e.Favor).ToList();
        return Luck.Weighted(user, RngCategory.FateRoulette, eligible, e => e.weight);
    }
}
