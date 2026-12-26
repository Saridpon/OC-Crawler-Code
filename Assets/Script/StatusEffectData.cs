using UnityEngine;

public enum StatusCategory { Positive, Negative, Neutral }

// A named status that skills and Fate Roulette can share.
[CreateAssetMenu(fileName = "NewStatusEffect", menuName = "Combat/Status Effect")]
public class StatusEffectData : ScriptableObject
{
    public string displayName;
    public StatusCategory category;
    [Tooltip("What is applied. Chance and Recipient are ignored here, the skill decides who receives it.")]
    public SkillStatus effect = new();
    [Tooltip("Optional. Its Impact stage plays when Fate Roulette lands on this status.")]
    public SkillVFXData vfx;
}
