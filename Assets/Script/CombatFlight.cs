using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Skills delivered by an aircraft. Each result is applied when the drop lands, inside one coroutine.
// Every MatchRandom draw follows the step order below, never the frame rate, so peers stay in step.
// Waits come from the VFX settings. Nothing waits for the aircraft object, so a missing effect cannot stall a turn.
public partial class CombatManager
{
    // First ally picked for Airlift. The second one is the target.
    CombatUnitView passenger;

    static bool CanBoard(CombatUnitView user, CombatUnitView ally) =>
        ally && ally.Side == user.Side && ally.Actor.IsAlive && !ally.Actor.Pinned &&
        (ally == user || ally.Actor.data.canBeSwappedByAlly);

    // True when the click only chose or cleared the first seat.
    bool PickPassenger(CombatUnitView target)
    {
        if (target == passenger) passenger = null;
        else if (!passenger && Legal(target)) passenger = target;
        else return false;
        statusText.text = passenger ? "Choose the second ally    /    " + passenger.Actor.data.characterName
            : "Choose the first ally    /    " + selectedSkill.skillName;
        return true;
    }

    bool ExecuteFlight(CombatUnitView user, CombatUnitView target, SkillData skill, bool last)
    {
        if (!IsValidTarget(user,target,skill) || !SkillExecutor.CanUse(user.Actor,target.Actor,skill,last)) return false;
        var first = passenger;
        if (skill.pattern == SkillPattern.Airlift && !first) return false;
        user.Actor.StartCooldown(skill);
        resolving = true;
        StartCoroutine(skill.pattern switch
        {
            SkillPattern.Barrage => Barrage(user,target,skill,last),
            SkillPattern.Cluster => Cluster(user,target,skill,last),
            SkillPattern.Airlift => Airlift(user,first,target,skill,last),
            _ => Airstrike(user,target,skill,last)
        });
        return true;
    }

    static AircraftFlightData FlightOf(SkillData skill) => skill.vfx ? skill.vfx.flight : null;
    static float Pace(SkillData skill) => FlightOf(skill) ? FlightOf(skill).flightSpeed : 1;

    static WaitForSeconds FlightTime(SkillData skill, float from, float to)
    {
        var flight = FlightOf(skill);
        return new WaitForSeconds(flight ? Mathf.Max(0,flight.TimeOf(to) - flight.TimeOf(from)) : 0);
    }

    AircraftFlight Fly(SkillData skill, AircraftFlightData flight, CombatUnitView user, Vector3 over, bool repeat = false) =>
        vfx ? vfx.Fly(skill.vfx,flight,user,over,repeat) : null;

    IEnumerator CallAircraft(CombatUnitView user, CombatUnitView target, SkillData skill, bool last)
    {
        HideDock();
        if (last) yield return PlayCutIn(user.Actor.data,skill,true,false);
        statusText.text = skill.skillName;
        user.AttackMotion();
        PlayVfx(skill,SkillVFXStage.Cast,user,user,target);
        if (skill.vfx) yield return new WaitForSeconds(skill.vfx.castTime / Pace(skill));
    }

    // The only place where an aircraft skill damages, heals or applies a status.
    void Land(CombatUnitView user, CombatUnitView target, SkillData skill, Vector3 numberOffset = default)
    {
        SkillExecutor.Landed.Clear();
        SkillExecutor.Crits.Clear();
        SkillExecutor.Strike(user.Actor,target.Actor,skill);
        LandedVfx(user,skill);
        if (target.React()) StartCoroutine(FloatNumber(target.transform.position + numberOffset,target.Change));
        LuckCues(target,numberOffset);
    }

    // Fast hits spread their numbers so each one can be read.
    static Vector3 Spread(int index) => new((index * 2 % 5 - 2) * .34f, index % 3 * .36f, 0);

    IEnumerator Airstrike(CombatUnitView user, CombatUnitView target, SkillData skill, bool last)
    {
        yield return CallAircraft(user,target,skill,last);
        var aircraft = Fly(skill,FlightOf(skill),user,target.Body.center);
        yield return FlightTime(skill,0,FlightOf(skill) ? FlightOf(skill).releaseAt : 0);
        float fall = skill.vfx ? skill.vfx.travelTime / Pace(skill) : 0;
        if (aircraft)
        {
            vfx.Release(skill.vfx,aircraft,target.Body.center - aircraft.MuzzlePoint);
            vfx.Shoot(skill.vfx,aircraft,target,fall);
        }
        yield return new WaitForSeconds(fall);
        Land(user,target,skill);
        yield return new WaitForSeconds(.2f);
        EndTurn();
    }

    IEnumerator Barrage(CombatUnitView user, CombatUnitView target, SkillData skill, bool last)
    {
        yield return CallAircraft(user,target,skill,last);
        var aircraft = Fly(skill,FlightOf(skill),user,target.Body.center,true);
        yield return FlightTime(skill,0,FlightOf(skill) ? FlightOf(skill).releaseAt : 0);
        float interval = skill.hitInterval / Pace(skill);
        int hits = 0;
        for (int shot = 0; shot < skill.maxHits && target.Actor.IsAlive; shot++)
        {
            if (aircraft)
            {
                vfx.Release(skill.vfx,aircraft,target.Body.center - aircraft.MuzzlePoint);
                vfx.Shoot(skill.vfx,aircraft,target,interval,new Vector3((shot * 3 % 5 - 2) * .16f,(shot * 2 % 5 - 2) * .2f,0));
            }
            yield return new WaitForSeconds(interval);
            Land(user,target,skill,Spread(shot));
            hits += SkillExecutor.Landed.Count;
            statusText.text = $"{skill.skillName}   {shot+1}/{skill.maxHits}   /   {hits} HIT";
        }
        if (aircraft) aircraft.Leave();
        yield return new WaitForSeconds(.2f);
        EndTurn();
    }

    IEnumerator Cluster(CombatUnitView user, CombatUnitView target, SkillData skill, bool last)
    {
        yield return CallAircraft(user,target,skill,last);
        var rain = skill.bricks;
        int count = Luck.Range(user.Actor,RngCategory.SkillOutcome,rain.minCount,rain.maxCount+1,true);
        statusText.text = $"{skill.skillName}   x{count}";
        var focus = Vector3.zero;
        var foes = units.Where(u => u.Side != user.Side).ToList();
        foreach (var foe in foes) focus += foe.Body.center / foes.Count;
        var aircraft = Fly(skill,FlightOf(skill),user,focus,true);
        yield return FlightTime(skill,0,FlightOf(skill) ? FlightOf(skill).releaseAt : 0);

        // One bomb leaves on each step and lands a fixed number of steps later.
        float interval = Mathf.Max(.03f,rain.delay / Pace(skill));
        int lag = Mathf.Max(1,Mathf.CeilToInt((skill.vfx ? skill.vfx.travelTime / Pace(skill) : 0) / interval));
        var struck = new List<CombatUnitView>();
        var falling = new List<(CombatUnitView victim, SkillVFXPlayer.Loop bomb, int due)>();
        int released = 0;
        bool Fighting() => Team(CombatSide.Heroes).Count > 0 && Team(CombatSide.Enemies).Count > 0;
        for (int step = 0; released < count || falling.Count > 0; step++)
        {
            var next = released < count && Fighting() ? RandomVictim(user,skill,struck) : null;
            if (!next) released = count;
            else
            {
                released++;
                struck.Add(next);
                SkillVFXPlayer.Loop bomb = null;
                if (aircraft)
                {
                    vfx.Release(skill.vfx,aircraft,Vector3.down);
                    bomb = vfx.Shoot(skill.vfx,aircraft,next,lag * interval);
                }
                falling.Add((next,bomb,step + lag));
            }
            if (falling.Count > 0 && falling[0].due == step)
            {
                var victim = falling[0].victim;
                falling.RemoveAt(0);
                if (victim.Actor.IsAlive) Land(user,victim,skill,Spread(step));
                else PlayVfx(skill,SkillVFXStage.Impact,victim,user,victim);
                // Bombs already in the air turn away from a defeated target.
                for (int i = 0; i < falling.Count && Fighting(); i++)
                {
                    if (falling[i].victim.Actor.IsAlive) continue;
                    var other = RandomVictim(user,skill,struck);
                    if (!other) break;
                    struck.Add(other);
                    if (vfx) vfx.Redirect(falling[i].bomb,skill.vfx,other);
                    falling[i] = (other,falling[i].bomb,falling[i].due);
                }
            }
            yield return new WaitForSeconds(interval);
        }
        if (aircraft) aircraft.Leave();
        var finale = skill.vfx ? skill.vfx.finale : null;
        if (finale)
        {
            Fly(skill,finale,user,focus);
            yield return new WaitForSeconds(finale.TimeOf(finale.releaseAt));
            StartCoroutine(Impact(true));
        }
        yield return new WaitForSeconds(.25f);
        EndTurn();
    }

    IEnumerator Airlift(CombatUnitView user, CombatUnitView first, CombatUnitView second, SkillData skill, bool last)
    {
        yield return CallAircraft(user,second,skill,last);
        Vector3 from = first.transform.position, to = second.transform.position;
        Fly(skill,FlightOf(skill),user,(first.Body.center + second.Body.center) * .5f);
        var flight = FlightOf(skill);
        yield return FlightTime(skill,0,flight ? flight.arriveAt : 0);
        PlayVfx(skill,SkillVFXStage.Execute,first,first,second);
        PlayVfx(skill,SkillVFXStage.Execute,second,second,first);
        yield return FlightTime(skill,flight ? flight.arriveAt : 0,flight ? flight.releaseAt : 0);
        if (vfx)
        {
            vfx.Carry(skill.vfx,first,to - from);
            vfx.Carry(skill.vfx,second,from - to);
        }
        float duration = skill.vfx ? skill.vfx.travelTime / Pace(skill) : 0;
        for (float elapsed = 0; elapsed < duration; elapsed += Time.deltaTime)
        {
            float t = Mathf.SmoothStep(0,1,elapsed / duration), arc = 4 * t * (1 - t);
            // One passes high and in front, the other low and behind.
            first.transform.position = Vector3.Lerp(from,to,t) + new Vector3(0,1.7f,-.7f) * arc;
            second.transform.position = Vector3.Lerp(to,from,t) + new Vector3(0,.7f,.5f) * arc;
            yield return null;
        }
        first.transform.position = to;
        second.transform.position = from;
        // Only the rank changes. HP, statuses and cooldowns stay on their actor.
        (first.Actor.position,second.Actor.position) = (second.Actor.position,first.Actor.position);
        if (vfx) { vfx.Drop(first); vfx.Drop(second); }
        PlayVfx(skill,SkillVFXStage.Impact,first,first,second);
        PlayVfx(skill,SkillVFXStage.Impact,second,second,first);
        yield return new WaitForSeconds(.2f);
        EndTurn();
    }
}
