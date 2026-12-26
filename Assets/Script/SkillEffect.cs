
using UnityEngine;

public abstract class SkillEffect : ScriptableObject
{
    public abstract void ApplyEffect(
        CombatActor user,
        CombatActor target
    );
}
