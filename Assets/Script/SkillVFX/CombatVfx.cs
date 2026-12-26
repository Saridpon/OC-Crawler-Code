using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Connects resolved skills to their visual effects. Combat results are already final when these run.
public partial class CombatManager
{
    SkillVFXPlayer vfx;
    (CombatUnitView user, SkillData skill, List<CombatUnitView> aimed) skillCue;

    void CreateSkillVfx()
    {
        var prefab = Resources.Load<SkillVFXPlayer>("SkillVFXPlayer");
        if (prefab) vfx = Instantiate(prefab, transform);
    }

    void ClearSkillVfx()
    {
        skillCue = default;
        SkillExecutor.Landed.Clear();
        SkillExecutor.Crits.Clear();
        if (vfx) vfx.Clear();
    }

    // Runs before resolution, while every rank is still where the player saw it.
    void AimVfx(CombatUnitView user, CombatUnitView target, SkillData skill)
    {
        skillCue = default;
        SkillExecutor.Landed.Clear();
        SkillExecutor.Crits.Clear();
        // These coroutines time their own effects.
        if (!vfx || !skill.vfx || skill.pattern is SkillPattern.JumpJet or SkillPattern.ChainBurst or SkillPattern.FallingBricks || skill.Flies) return;
        List<CombatUnitView> aimed;
        if (skill.iron == IronSkill.Sanctuary) aimed = units.Where(u => u.Side == user.Side && u.Actor.IsAlive).ToList();
        else if (skill.pattern is SkillPattern.AllEnemies or SkillPattern.Meltdown) aimed = units.Where(u => IsValidTarget(user, u, skill)).ToList();
        else if (skill.pattern == SkillPattern.Napalm)
            aimed = units.Where(u => u == target || u.Side == target.Side && u.Actor.IsAlive && u.Actor.position == target.Actor.position + 1).ToList();
        else aimed = new List<CombatUnitView> { target };
        skillCue = (user, skill, aimed);
    }

    // Cast, Execute, Projectile, then Impact and Buff on everyone the skill reached.
    IEnumerator PresentSkill()
    {
        var (user, skill, aimed) = skillCue;
        skillCue = default;
        if (!skill || !user || aimed.Count == 0) yield break;
        var data = skill.vfx;
        PlayVfx(skill, SkillVFXStage.Cast, user, user, aimed[0]);
        if (data.castTime > 0) yield return new WaitForSeconds(data.castTime);
        PlayVfx(skill, SkillVFXStage.Execute, user, user, aimed[0]);
        foreach (var target in aimed) vfx.Launch(data, user, target);
        if (data.travelTime > 0) yield return new WaitForSeconds(data.travelTime);
        LandedVfx(user, skill);
    }

    IEnumerator ShotVfx(CombatUnitView user, CombatUnitView target, SkillData skill, bool landed)
    {
        if (!vfx || !skill.vfx) yield break;
        PlayVfx(skill, SkillVFXStage.Execute, user, user, target);
        vfx.Launch(skill.vfx, user, target);
        yield return new WaitForSeconds(skill.vfx.travelTime);
        if (landed) PlayVfx(skill, SkillVFXStage.Impact, target, user, target);
    }

    void LandedVfx(CombatUnitView user, SkillData skill)
    {
        if (!vfx || !skill.vfx || SkillExecutor.Landed.Count == 0 && !skill.selfStatus) return;
        foreach (var actor in SkillExecutor.Landed)
        {
            var view = units.Find(u => u && u.Actor == actor);
            PlayVfx(skill, SkillVFXStage.Impact, view, user, view);
            if (SkillExecutor.Crits.Contains(actor)) PlayVfx(skill, SkillVFXStage.Critical, view, user, view);
            if (skill.vfx.buffRecipient == StatusRecipient.Target) vfx.Buff(skill, view);
        }
        if (skill.selfStatus) vfx.Play(skill.selfStatus.vfx, SkillVFXStage.Impact, user, SkillVFXPlayer.Forward(user));
        if (skill.vfx.buffRecipient == StatusRecipient.Caster) vfx.Buff(skill, user);
    }

    // Always-on skills are never cast, so they show when they trigger.
    void PassiveVfx(CombatUnitView user, SkillData skill, CombatUnitView target)
    {
        if (!vfx || !skill || !skill.vfx) return;
        PlayVfx(skill, SkillVFXStage.Execute, user, user, target);
        if (target != user) PlayVfx(skill, SkillVFXStage.Impact, target, user, target);
        vfx.Buff(skill, user);
    }

    void PlayVfx(SkillData skill, SkillVFXStage stage, CombatUnitView at, CombatUnitView from, CombatUnitView to)
    {
        if (!vfx || !skill.vfx || !at || !from || !to) return;
        vfx.Play(skill.vfx, stage, at, from == to ? SkillVFXPlayer.Forward(from) : to.transform.position - from.transform.position);
        if (stage == SkillVFXStage.Impact && skill.skillType == SkillType.Damage) vfx.Pulse(at, StatusKind.RadarMark);
    }
}
