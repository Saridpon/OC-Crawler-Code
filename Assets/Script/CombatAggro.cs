using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Who an attack is allowed or forced to hit. Priority:
//   1. Madness            the unit attacks a random teammate, nobody chooses.
//   2. Taunted            attacks only reach the taunter. Rage Bait is not rolled.
//   3. Rage Bait          one roll per action, before accuracy, critical and damage.
// The new target is never rolled again, so a redirect cannot loop.
public partial class CombatManager
{
    static bool Foe(CombatUnitView user, CombatUnitView target) =>
        user.Actor.Has(StatusKind.Madness) ? user.Side == target.Side && user != target :
        user.Side != target.Side && !OutOfReach(user,target);

    static bool OutOfReach(CombatUnitView user, CombatUnitView target) =>
        user.Side != target.Side && user.Actor.Taunter != null && user.Actor.Taunter != target.Actor;

    // Returns who the attack really hits. Call Baited once the attack goes through.
    public CombatUnitView Provoke(CombatUnitView attacker, CombatUnitView target, AttackTypes type, System.Func<CombatUnitView,bool> reaches = null)
    {
        if (type == 0 || attacker.Side == target.Side || attacker.Actor.Taunter != null || target.Actor.RageBait != null) return target;
        foreach (var bait in units)
        {
            var rules = bait.Actor.RageBait;
            if (rules == null || bait.Side != target.Side || !bait.Actor.IsAlive || (rules.attacks & type) == 0 || reaches != null && !reaches(bait)) continue;
            if (Luck.Range(bait.Actor,RngCategory.SkillOutcome,0,100,false) >= bait.Actor.BaitChance) continue;
            bait.Actor.BaitedBy = attacker.Actor;
            return bait;
        }
        return target;
    }

    // Every skill the owner uses feeds Rage Bait. The flare only shows while the chance still grows.
    void CountSkill(CombatUnitView user)
    {
        var actor = user.Actor;
        int before = actor.RageBait != null ? actor.BaitChance : 0;
        actor.SkillsUsed++;
        if (actor.RageBait == null || actor.BaitChance == before) return;
        var skill = actor.data.rageBaitSkill;
        if (!vfx || !skill.vfx) return;
        vfx.Play(skill.vfx,SkillVFXStage.Pulse,user,SkillVFXPlayer.Forward(user));
        vfx.Buff(skill,user);
    }

    public CombatUnitView View(CombatActor actor) => units.Find(u => u.Actor == actor);

    public IEnumerator Baited(CombatUnitView aimed, CombatUnitView bait)
    {
        bait.Actor.Baits++;
        return BaitCue(aimed,bait,bait.Actor.data.rageBaitSkill);
    }

    IEnumerator BaitCue(CombatUnitView aimed, CombatUnitView bait, SkillData skill)
    {
        statusText.text = $"{skill.skillName}   /   {aimed.Actor.data.characterName}  >  {bait.Actor.data.characterName}";
        if (vfx) vfx.Launch(skill.vfx,aimed,bait);
        PassiveVfx(bait,skill,bait);
        bait.Swell(skill.swell);
        yield return Announce(skill.skillName,bait,Gold);
    }

    // The slowed unit acts after everyone in that round who is now at least as fast.
    // Only the next action moves, so the result does not depend on how many turns a screen shows.
    void SlowNextAction(CombatUnitView unit)
    {
        int index = turnOrder.FindIndex(e => e.unit == unit);
        if (index < 0)
        {
            AppendRound();
            index = turnOrder.FindIndex(e => e.unit == unit);
        }
        if (index < 0) return;
        var entry = turnOrder[index];
        int last = turnOrder.FindLastIndex(e => e.round == entry.round && e.unit.Actor.Pace >= unit.Actor.Pace);
        if (last <= index) return;
        turnOrder.RemoveAt(index);
        turnOrder.Insert(last,entry);
    }

    // One hit with one of the unit's own attacks. Monsters use EndlessDirector.Strike instead.
    IEnumerator MadTurn(CombatUnitView user)
    {
        var actor = user.Actor;
        statusText.text = actor.data.characterName + "   /   MADNESS";
        yield return new WaitForSeconds(.8f);
        var attacks = (actor.equipped.Count > 0 ? actor.equipped : actor.data.skills.Concat(actor.data.randomSkills))
            .Where(s => Usable(user,s) && s.skillType == SkillType.Damage && s.targetSide == SkillTargetSide.Enemy).ToList();
        var victims = units.Where(u => attacks.Any(s => IsValidTarget(user,u,s))).ToList();
        if (victims.Count > 0)
        {
            var victim = victims[MatchRandom.Range(0,victims.Count)];
            attacks.RemoveAll(s => !IsValidTarget(user,victim,s));
            var skill = attacks[MatchRandom.Range(0,attacks.Count)];
            user.ActionSkill = skill;
            SkillExecutor.Landed.Clear();
            SkillExecutor.Crits.Clear();
            if (vfx && skill.vfx) skillCue = (user,skill,new List<CombatUnitView> { victim });
            actor.GainScrap(-skill.MinScrap);
            actor.StartCooldown(skill);
            SkillExecutor.Strike(actor,victim.Actor,skill,scale:actor.FriendlyFire);
            user.AttackMotion();
        }
        EndTurn();
    }

    // Healing that did not fit on the user. It never overflows again.
    void ShareExcess(CombatUnitView user, SkillData skill)
    {
        int amount = Mathf.RoundToInt(SkillExecutor.Excess * skill.overflowMultiplier);
        if (amount <= 0) return;
        var injured = units.Where(u => u != user && u.Side == user.Side && u.Actor.IsAlive && u.Actor.currentHP < u.Actor.MaxHP)
            .OrderByDescending(u => (float)u.Actor.currentHP / u.Actor.MaxHP).ThenBy(u => u.Actor.position).ToList();
        if (injured.Count == 0) return;
        var ally = injured[Luck.Range(user.Actor,RngCategory.TargetSelection,0,injured.Count,true)];
        ally.Actor.Heal(amount);
        SkillExecutor.Landed.Add(ally.Actor);
        skillCue.aimed?.Add(ally);
    }
}
