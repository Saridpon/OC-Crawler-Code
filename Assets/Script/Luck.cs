using System;
using System.Collections.Generic;
using UnityEngine;

// Every combat roll that luck can change goes through here. All draws come from MatchRandom, so peers stay in step.
//
// Priority, applied once per calculation in this order:
//   1. Normal        one MatchRandom draw. With no modifier the draw is exactly the original one.
//   2. Extreme       Murphy's Law reshapes that draw. Several auras never add up, the strongest one counts.
//   3. MultipleRolls Lucky repeats steps 1 and 2 and keeps the best. The highest roll count counts.
//   4. Favorable / Unfavorable   Dodge the Bullet pulls the kept result toward one end. Opposite pulls cancel out.
// Damage against someone lucky then repeats the attacker's whole roll and keeps the lowest (IncomingDamage).
// No step calls another roll, so the number of draws is limited to attacker rolls x defender rolls.
//
// AI decisions, initiative and the skill loadout are not luck and still use MatchRandom directly.
public static class Luck
{
    // The live unit list of the current battle. Auras are read from it, so they end with their owner.
    public static List<CombatUnitView> Field;

    struct Plan
    {
        public float extreme, pivot, shift, spread;
        public int rolls, luckyRolls, crit;
        public RngModifierData lucky;
        public bool Changed => extreme > 0 || rolls > 1 || shift != 0;
    }

    // Strongest battlefield aura on this actor. Its own passive never counts.
    public static RngModifierData Aura(CombatActor actor)
    {
        RngModifierData best = null;
        if (Field == null) return null;
        foreach (var unit in Field)
        {
            if (!unit || unit.Actor == actor || !unit.Actor.IsAlive || !unit.Actor.MurphysLaw) continue;
            var aura = unit.Actor.MurphysLaw.modifier;
            if (!aura || !(unit.Actor.side == actor.side ? aura.applyToAllies : aura.applyToEnemies)) continue;
            if (!best || aura.strength > best.strength) best = aura;
        }
        return best;
    }

    static Plan Read(CombatActor actor, RngCategory category)
    {
        var plan = new Plan();
        Add(ref plan, Aura(actor), category);
        foreach (var luck in actor.LuckEffects) Add(ref plan, luck, category);
        if (plan.rolls > 1) plan.rolls = Mathf.Max(plan.rolls, plan.luckyRolls);
        return plan;
    }

    static void Add(ref Plan plan, RngModifierData mod, RngCategory category)
    {
        if (!mod || (mod.categories & category) == 0) return;
        plan.crit += mod.critModifier;
        float strength = mod.StrengthFor(category);
        switch (mod.mode)
        {
            case RollMode.Extreme:
                if (strength <= plan.extreme) break;
                plan.extreme = strength;
                plan.pivot = mod.minimumBias / (mod.minimumBias + mod.maximumBias);
                plan.spread = mod.fixedDamageSpread;
                break;
            case RollMode.MultipleRolls:
                if (mod.rolls <= plan.rolls) break;
                plan.rolls = mod.rolls;
                plan.lucky = mod;
                break;
            case RollMode.Favorable:
                plan.shift += strength;
                plan.luckyRolls = Mathf.Max(plan.luckyRolls, mod.rolls);
                break;
            case RollMode.Unfavorable: plan.shift -= strength; break;
        }
    }

    // Plain arithmetic instead of Pow keeps results the same on every platform.
    static float Squeeze(float x, float strength) => x * (1 - Mathf.Min(1, strength) * (1 - x));

    static float Pull(float roll, float shift, bool highIsGood) =>
        shift == 0 ? roll : shift > 0 == highIsGood ? 1 - Squeeze(1 - roll, Mathf.Abs(shift)) : Squeeze(roll, Mathf.Abs(shift));

    static float Roll(CombatActor actor, in Plan plan, bool highIsGood)
    {
        float best = 0;
        for (int i = 0; i < Mathf.Max(1, plan.rolls); i++)
        {
            float roll = MatchRandom.value;
            if (plan.extreme > 0)
                roll = roll < plan.pivot ? plan.pivot * Squeeze(roll / plan.pivot, plan.extreme)
                    : 1 - (1 - plan.pivot) * Squeeze((1 - roll) / (1 - plan.pivot), plan.extreme);
            if (i == 0 || (highIsGood ? roll > best : roll < best)) best = roll;
        }
        if (plan.rolls > 1) actor.LuckCue = plan.lucky;
        return Mathf.Clamp(Pull(best, plan.shift, highIsGood), 0, .999999f);
    }

    public static int Range(CombatActor actor, RngCategory category, int min, int max, bool highIsGood)
    {
        var plan = Read(actor, category);
        return plan.Changed ? min + (int)(Roll(actor, plan, highIsGood) * (max - min)) : MatchRandom.Range(min, max);
    }

    public static float Range(CombatActor actor, RngCategory category, float min, float max, bool highIsGood)
    {
        var plan = Read(actor, category);
        return plan.Changed ? min + Roll(actor, plan, highIsGood) * (max - min) : MatchRandom.Range(min, max);
    }

    public static int CritBonus(CombatActor actor) => Read(actor, RngCategory.CriticalHit).crit;

    // Inclusive range. Good for the attacker means high on the other side and low on its own.
    public static int Damage(CombatActor source, CombatActor target, int min, int max)
    {
        bool high = source.side != target.side;
        var attack = Read(source, RngCategory.Damage);
        var guard = source == target ? default : Read(target, RngCategory.IncomingDamage);
        if (!attack.Changed && !guard.Changed) return MatchRandom.Range(min, max + 1);
        float roll = Roll(source, attack, high);
        for (int i = 1; i < guard.rolls; i++) roll = Mathf.Min(roll, Roll(source, attack, high));
        if (guard.rolls > 1) target.LuckCue = guard.lucky;
        roll = Pull(roll, guard.shift, false);
        return min + (int)(roll * (max - min + 1));
    }

    // Fixed damage only becomes a roll while the attacker is under an aura with a spread.
    public static int Swing(CombatActor source, CombatActor target, int amount)
    {
        int spread = Mathf.RoundToInt(amount * Read(source, RngCategory.Damage).spread);
        return spread <= 0 ? amount : Damage(source, target, amount - spread, amount + spread);
    }

    // Order the options from worst to best so that luck can improve the pick.
    public static T Weighted<T>(CombatActor actor, RngCategory category, List<T> worstToBest, Func<T, int> weight)
    {
        int total = 0;
        foreach (var option in worstToBest) total += weight(option);
        if (total <= 0) return default;
        int roll = Range(actor, category, 0, total, true);
        foreach (var option in worstToBest)
            if ((roll -= weight(option)) < 0) return option;
        return default;
    }
}
