using UnityEngine;

// Last Stand rules. The HP threshold is Last Stand HP Threshold on the hero's CharacterData.
[CreateAssetMenu(fileName = "NewLastStand", menuName = "Combat/Last Stand")]
public class LastStandData : ScriptableObject
{
    [Tooltip("Luck strength, damage strength, Lucky roll count, evasion and enemy accuracy penalty.")]
    public RngModifierData luck;
    [Tooltip("Fate Roulette can only land on Positive statuses while this is active.")]
    public bool rouletteBeneficialOnly = true;
    [Tooltip("Upcoming turns of the user. 0 lasts for the whole battle.")]
    [Min(0)] public int duration;
    [Tooltip("Uses per battle. It cannot be used again while still active.")]
    [Min(1)] public int maxActivations = 1;
    [Tooltip("On: the user acts again after activating it. Off: it takes the turn.")]
    public bool freeAction = true;

    [Header("Transformation, until the battle ends or the user dies")]
    [Tooltip("Multiplies maximum and current HP. 3.5 adds 250%, 2.5 makes it 250% of the original, 1 is off.")]
    [Min(1)] public float healthMultiplier = 1f;
    [Range(1, 2)] public float spriteScale = 1f;
    [Tooltip("Seconds the sprite takes to grow.")]
    [Min(0)] public float growTime = .8f;
}
