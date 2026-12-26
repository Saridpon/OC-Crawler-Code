
using UnityEngine;

public static class SkillExecutor
{
    // Who the current skill reached, for presentation only. CombatManager clears it.
    public static readonly System.Collections.Generic.List<CombatActor> Landed = new();

    public static readonly System.Collections.Generic.List<CombatActor> Crits = new();

    // Healing of the last hit that did not fit on its target.
    public static int Excess;

    static void ApplyStatuses(CombatActor user, CombatActor target, SkillData skill)
    {
        if (skill.targetStatus) target.ApplyStatus(skill.targetStatus.effect, user);
        if (skill.statuses == null) return;
        foreach (var effect in skill.statuses)
        {
            if (effect == null || Luck.Range(user,RngCategory.StatusChance,0,100,false) >= effect.chance) continue;
            var receiver = effect.recipient == StatusRecipient.Caster ? user : target;
            receiver.ApplyStatus(effect, user);
        }
    }

    public static bool CanUse(CombatActor user, CombatActor target, SkillData skill, bool isLastStand)
    {
        if (user == null || target == null || skill == null || !user.IsAlive || !target.IsAlive || user.Stunned)
            return false;
        if (isLastStand != (user.data.lastStand == skill) || (isLastStand && !user.CanUseLastStand()))
            return false;
        if (skill.pattern == SkillPattern.Exchange &&
            (user == target || user.Pinned || target.Pinned || !target.data.canBeSwappedByAlly)) return false;
        return !user.IsOnCooldown(skill) && skill.CanUseFromPosition(user.position)
            && skill.CanTargetPosition(target.position)
            && (skill.targetSide != SkillTargetSide.Enemy || user != target);
    }

    public static bool UseSkill(
        CombatActor user,
        CombatActor target,
        SkillData skill,
        bool isLastStand = false,
        System.Action onHit = null,
        System.Action<bool> onLanded = null)
    {
        if (!CanUse(user,target,skill,isLastStand)) return false;
        if (isLastStand && skill.ultimateTechnique)
        {
            if (user != target) return false;
            user.StartCooldown(skill);
            user.Heal(Mathf.CeilToInt(user.MaxHP * .5f));
            ApplyStatuses(user,target,skill);
            Landed.Add(target);
            onLanded?.Invoke(false);
            return true;
        }
        Apply(user,target,skill,onHit,onLanded);
        user.StartCooldown(skill);
        return true;
    }

    // The effect of a single target skill without its cooldown.
    public static void Apply(CombatActor user, CombatActor target, SkillData skill,
        System.Action onHit = null, System.Action<bool> onLanded = null)
    {
        if (skill.selfStatus && skill.selfStatusBeforeAttack) user.ApplyStatus(skill.selfStatus.effect);
        Strike(user,target,skill,onHit,onLanded);
        if (skill.selfStatus && !skill.selfStatusBeforeAttack) user.ApplyStatus(skill.selfStatus.effect);
    }

    // Multi-target and burst actions pay their action cost only once.
    public static void Strike(CombatActor user, CombatActor target, SkillData skill,
        System.Action onHit = null, System.Action<bool> onLanded = null, float scale = 1f)
    {
        if (skill.pattern == SkillPattern.Exchange)
        {
            (user.position,target.position) = (target.position,user.position);
            ApplyStatuses(user,target,skill);
            Landed.Add(target);
            onLanded?.Invoke(false);
            return;
        }
        // Landing a hit or a critical is bad luck for the user when the attack falls on its own side.
        bool backfires = skill.skillType == SkillType.Damage && user.side == target.side;
        float hitRoll = Luck.Range(user,RngCategory.Accuracy,0f,100f,backfires);

        bool forced = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        forced = user.forceCritical;
        user.forceCritical = false;
#endif
        // A mark only removes the miss. Block, guard, DEF and resistance still apply in TakeDamage.
        bool marked = target.Has(StatusKind.RadarMark) && (skill.skillType == SkillType.Damage || skill.targetSide == SkillTargetSide.Enemy);
        bool guaranteed = marked || skill.pattern == SkillPattern.Meltdown || (target.Block && skill.skillType == SkillType.Damage);
        if (!guaranteed && ((skill.targetSide == SkillTargetSide.Enemy && target.Evade()) ||
            (!forced && hitRoll >= Mathf.Clamp(user.data.accuracy + skill.accuracyModifier - user.AccuracyLoss -
                (skill.targetSide == SkillTargetSide.Enemy ? target.AccuracyPenalty : 0),0,100))))
        {
            target.MissCue = true;
            Debug.Log(skill.skillName + " Missed!");
            return;
        }

        float critChance = Mathf.Clamp(
            user.data.crit + user.BonusCrit + skill.bonusCritChance + Luck.CritBonus(user) + (marked ? target.MarkCrit : 0),
            0f,
            100f
        );

        bool isCrit = skill.skillType != SkillType.Status &&
            (forced || Luck.Range(user,RngCategory.CriticalHit,0f,100f,backfires) < critChance);

        int amount = Mathf.RoundToInt((!skill.RandomDamage ? skill.power :
            skill.skillType == SkillType.Heal ? Luck.Range(user,RngCategory.SkillOutcome,skill.minDamage,skill.maxDamage+1,true) :
            Luck.Damage(user,target,skill.minDamage,skill.maxDamage))
            * user.skillMultiplier * scale);

        if (isCrit)
        {
            amount = Mathf.RoundToInt(
                amount * skill.critMultiplier
            );
        }

        if (skill.skillType == SkillType.Damage)
            target.TakeDamage(amount, user, skill.RandomDamage);

        else if (skill.skillType == SkillType.Heal)
            Excess = target.Heal(amount);

        if (skill.specialEffect != null)
        {
            skill.specialEffect.ApplyEffect(user, target);
        }

        ApplyStatuses(user,target,skill);
        Landed.Add(target);
        if (isCrit) Crits.Add(target);

        onHit?.Invoke();
        onLanded?.Invoke(isCrit);

        Debug.Log(
            $"{user.data.characterName} used {skill.skillName} " +
            $"Power: {amount} Crit: {isCrit}"
        );

    }
}
