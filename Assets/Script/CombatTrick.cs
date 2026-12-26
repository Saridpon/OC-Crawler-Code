using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Fool's Trick in battle: one roll at the start of the owner's turn, called only by BeginTurn. Draws follow a fixed step order, and waits come from the data, never from the dice objects.
public partial class CombatManager
{
    // Dice and event of the last roll, for the online turn signature. 0 before the first one.
    int trickResult;

    IEnumerator PlayTrick(CombatUnitView user, SkillData skill)
    {
        HideDock();
        var trick = skill.trick;
        var dice = FoolsTrick.Roll();
        var result = FoolsTrick.Resolve(dice[0],dice[1],dice[2]);
        trickResult = (int)result*1000 + dice[0]*100 + dice[1]*10 + dice[2];

        PlayVfx(skill,SkillVFXStage.Cast,user,user,user);
        statusText.text = skill.skillName;
        var centre = (heroPositions[0].position + enemyPositions[0].position)*.5f;
        var show = vfx && trick.dice ? vfx.Roll(trick.dice,dice,centre) : null;
        if (trick.dice) yield return new WaitForSeconds(trick.dice.RollTime);
        statusText.text = $"{dice[0]}  {dice[1]}  {dice[2]}   /   {FoolsTrick.Name(result)}";
        if (show) show.Highlight(result);
        if (trick.dice) yield return new WaitForSeconds(trick.dice.highlightTime);

        var look = trick.Vfx(result);
        if (vfx) vfx.PlayAt(look,SkillVFXStage.Execute,centre);
        if (look) yield return new WaitForSeconds(look.castTime);
        switch (result)
        {
            case TrickEvent.SnakeEyes:
                foreach (var unit in units.Where(u => u.Actor.IsAlive))
                {
                    var fate = skill.roulette ? skill.roulette.Spin(unit.Actor) : null;
                    if (fate == null) continue;
                    unit.Actor.ApplyStatus(fate.status.effect);
                    if (vfx) vfx.Play(look,SkillVFXStage.Impact,unit,SkillVFXPlayer.Forward(unit));
                    StartCoroutine(ShowStatus(unit,fate.status,22));
                }
                break;
            case TrickEvent.ChaosJackpot:
                var alive = units.Where(u => u.Actor.IsAlive).ToList();
                foreach (var unit in alive)
                {
                    Give(unit,trick.vulnerable,trick.chaosVulnerableMultiplier,trick.chaosTurns);
                    Give(unit,trick.damageBuff,trick.chaosDamageMultiplier,trick.chaosTurns);
                    if (vfx) vfx.Play(look,SkillVFXStage.Impact,unit,SkillVFXPlayer.Forward(unit));
                    StartCoroutine(ShowStatus(unit,trick.vulnerable,22));
                }
                yield return new WaitForSeconds(.75f);
                foreach (var unit in alive) StartCoroutine(ShowStatus(unit,trick.damageBuff,22));
                break;
            case TrickEvent.LuckySeven:
                Give(user,trick.damageBuff,trick.jackpotMultiplier,trick.jackpotTurns);
                if (vfx) vfx.Play(look,SkillVFXStage.Impact,user,SkillVFXPlayer.Forward(user));
                StartCoroutine(Announce($"DAMAGE x{trick.jackpotMultiplier:0.##}",user,Gold,44));
                break;
            case TrickEvent.DoubleTrouble:
                user.Actor.ArmDoubleTrouble();
                break;
        }
        if (look) yield return new WaitForSeconds(look.travelTime);
        if (show) show.Leave();
        if (user.Actor.Stunned)
        {
            user.Actor.CountStunNow();
            yield return SkipStunnedTurn();
            yield break;
        }
        resolving = false;
        StartAction();
    }

    static void Give(CombatUnitView unit, StatusEffectData status, float multiplier, int turns)
    {
        if (status) unit.Actor.ApplyStatus(new SkillStatus { kind=status.effect.kind, luck=status.effect.luck,
            percent=Mathf.RoundToInt((multiplier-1)*100), turns=turns });
    }

    // Chosen after the first hit, so it is always someone alive. No draw when nobody else can be reached.
    CombatUnitView SecondTarget(CombatUnitView user, CombatUnitView first, SkillData effect)
    {
        var options = units.Where(u => u != first && u.Side == first.Side && IsValidTarget(user,u,effect))
            .OrderByDescending(u => u.Actor.currentHP).ThenBy(u => u.Actor.position).ToList();
        return options.Count == 0 ? null : options[Luck.Range(user.Actor,RngCategory.TargetSelection,0,options.Count,true)];
    }

    // Double Trouble: the chosen skill first, then a free copy on someone else. The turn ends once.
    IEnumerator RepeatSkill(CombatUnitView user, CombatUnitView first, SkillData skill)
    {
        // Let the click handler finish, as in FinishTechnique.
        yield return null;
        yield return PresentHit();
        selectedSkill = null;
        HideDock();
        var second = SecondTarget(user,first,skill);
        if (second)
        {
            var trick = user.Actor.data.foolsTrickSkill.trick;
            statusText.text = FoolsTrick.Name(TrickEvent.DoubleTrouble)+"   /   "+skill.skillName;
            yield return new WaitForSeconds(trick.secondDelay);
            user.AttackMotion();
            if (vfx && skill.vfx)
            {
                var aim = second.transform.position-user.transform.position;
                vfx.Play(skill.vfx,SkillVFXStage.Cast,user,aim,trick.spectralTint);
                yield return new WaitForSeconds(skill.vfx.castTime);
                vfx.Play(skill.vfx,SkillVFXStage.Execute,user,aim,trick.spectralTint);
                vfx.Launch(skill.vfx,user,second,trick.spectralTint);
                yield return new WaitForSeconds(skill.vfx.travelTime);
            }
            SkillExecutor.Landed.Clear();
            SkillExecutor.Crits.Clear();
            SkillExecutor.Apply(user.Actor,second.Actor,skill,() => MoveOnHit(user,second,skill));
            if (SkillExecutor.Landed.Count == 0 && skill.userShiftOnMiss) Shift(user,skill.userShift);
            LandedVfx(user,skill);
        }
        EndTurn();
    }
}
