using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Skills whose outcome is decided by luck, and the cues that show it.
public partial class CombatManager
{
    bool ExecuteLuck(CombatUnitView user, CombatUnitView target, SkillData skill, bool last)
    {
        if (!IsValidTarget(user,target,skill) || !SkillExecutor.CanUse(user.Actor,target.Actor,skill,last)) return false;
        user.Actor.StartCooldown(skill);
        resolving = true;
        StartCoroutine(skill.lastStandEffect ? PlayLastStand(user,skill) :
            skill.pattern == SkillPattern.FallingBricks ? FallingBricks(user,target,skill) : SpinFate(user,skill));
        return true;
    }

    // One TargetSelection draw, or null without a draw when nobody can be hit.
    CombatUnitView RandomVictim(CombatUnitView user, SkillData skill, List<CombatUnitView> struck)
    {
        var rain = skill.bricks;
        // Worst to best: the user, allies, then enemies with the weakest last.
        var options = units.Where(u => u.Actor.IsAlive && skill.CanTargetPosition(u.Actor.position) &&
                (rain.repeatTargets || !struck.Contains(u)) && !OutOfReach(user,u) &&
                (u == user ? rain.selfDamage : u.Side != user.Side || rain.friendlyFire))
            .OrderBy(u => u == user ? 0 : u.Side == user.Side ? 1 : 2)
            .ThenByDescending(u => u.Actor.currentHP).ThenBy(u => u.Actor.position).ToList();
        return options.Count == 0 ? null : options[Luck.Range(user.Actor,RngCategory.TargetSelection,0,options.Count,true)];
    }

    IEnumerator FallingBricks(CombatUnitView user, CombatUnitView target, SkillData skill)
    {
        HideDock();
        var rain = skill.bricks;
        user.AttackMotion();
        PlayVfx(skill,SkillVFXStage.Cast,user,user,target);
        yield return new WaitForSeconds(skill.vfx ? skill.vfx.castTime : .2f);
        int count = Luck.Range(user.Actor,RngCategory.SkillOutcome,rain.minCount,rain.maxCount+1,true);
        statusText.text = count == 0 ? skill.skillName+"   /   Nothing falls" : $"{skill.skillName}   x{count}";
        if (count == 0) yield return new WaitForSeconds(.7f);
        var struck = new List<CombatUnitView>();
        for (int i=0; i<count && Team(CombatSide.Heroes).Count>0 && Team(CombatSide.Enemies).Count>0; i++)
        {
            var victim = RandomVictim(user,skill,struck);
            if (!victim) break;
            struck.Add(victim);
            if (vfx && skill.vfx)
            {
                vfx.Launch(skill.vfx,user,victim);
                yield return new WaitForSeconds(skill.vfx.travelTime);
            }
            SkillExecutor.Landed.Clear();
            SkillExecutor.Strike(user.Actor,victim.Actor,skill);
            if (SkillExecutor.Landed.Count > 0) PlayVfx(skill,SkillVFXStage.Impact,victim,user,victim);
            if (victim.React()) StartCoroutine(FloatNumber(victim.transform.position,victim.Change));
            LuckCues(victim);
            yield return new WaitForSeconds(rain.delay);
        }
        EndTurn();
    }

    IEnumerator SpinFate(CombatUnitView user, SkillData skill)
    {
        HideDock();
        SkillExecutor.Landed.Add(user.Actor);
        yield return PresentSkill();
        var result = skill.roulette ? skill.roulette.Spin(user.Actor) : null;
        if (result == null) statusText.text = skill.skillName+"   /   Fate stays silent";
        else
        {
            var status = result.status;
            user.Actor.ApplyStatus(status.effect);
            statusText.text = $"Fate   /   {status.displayName}   /   {result.rarity}";
            yield return ShowStatus(user,status);
        }
        EndTurn();
    }

    IEnumerator ShowStatus(CombatUnitView unit, StatusEffectData status, int size = 30)
    {
        if (!status) yield break;
        if (vfx) vfx.Play(status.vfx,SkillVFXStage.Impact,unit,SkillVFXPlayer.Forward(unit));
        yield return Announce(status.displayName,unit,status.category switch {
            StatusCategory.Positive => Gold, StatusCategory.Negative => Lilac, _ => Color.white },size);
    }

    // A free action never calls EndTurn, so the same unit acts again with its turn untouched.
    IEnumerator PlayLastStand(CombatUnitView user, SkillData skill)
    {
        HideDock();
        var rules = skill.lastStandEffect;
        if (rules.luck) user.Actor.ApplyStatus(new SkillStatus { kind=StatusKind.Fate, luck=rules.luck,
            turns=rules.duration == 0 ? CombatActor.WholeBattle : rules.duration });
        SkillExecutor.Landed.Add(user.Actor);
        yield return PlayCutIn(user.Actor.data,skill,true,false);
        user.Actor.Transform(rules.healthMultiplier);
        user.Grow(rules.spriteScale,rules.growTime);
        yield return PresentSkill();
        yield return Impact(true);
        if (!rules.freeAction)
        {
            EndTurn();
            yield break;
        }
        user.EndAction();
        selectedSkill = null;
        resolving = false;
        if (PlayerSide(user)) Inspect(user);
        else EnemyAction();
    }

    void StartPassiveVfx()
    {
        if (!vfx) return;
        foreach (var unit in units)
        {
            if (unit.Actor.NatureSense) vfx.Buff(unit.Actor.NatureSense,unit);
            if (unit.Actor.MurphysLaw)
                foreach (var other in units) vfx.Buff(unit.Actor.MurphysLaw,other);
        }
    }

    // Shows a miss, an evaded attack and a lucky pick after the result is known. True on a miss.
    bool LuckCues(CombatUnitView unit, Vector3 offset = default)
    {
        var actor = unit.Actor;
        if (actor.EvadeCue && actor.NatureSense)
        {
            unit.Sidestep();
            PlayVfx(actor.NatureSense,SkillVFXStage.Execute,unit,unit,unit);
        }
        if (actor.LuckCue && vfx) vfx.Play(actor.LuckCue.highlight,SkillVFXStage.Impact,unit,SkillVFXPlayer.Forward(unit));
        bool missed = actor.MissCue;
        if (missed) Sfx.Play(Cue.Miss);
        if (missed) StartCoroutine(Announce("MISS",unit,Color.white,44,offset));
        actor.EvadeCue = actor.MissCue = false;
        actor.LuckCue = null;
        return missed;
    }
}
