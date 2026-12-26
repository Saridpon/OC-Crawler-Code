using System.Collections.Generic;
using UnityEngine;

// Resolve once per landed skill, after the last punch and before the turn advances.
public static class GrandmasterTactics
{
    public static string Description(SkillData skill) =>
        string.IsNullOrWhiteSpace(skill.description)
            ? "Land 3 skills to trigger a tactic.\nM = Melee   /   R = Ranged"
            : skill.description;

    public const string Guide = "MMM +22 DMG   RRM Heal 20%   RMM Push 2   MMR Dodge\nRRR +25 Crit   RMR -30 ACC   MRR Volley   MRM Stun";
    // Study events can teach Sawia a legacy skill with no explicit style.
    public static CombatStyle Style(SkillData skill)
    {
        if (skill.style != CombatStyle.None) return skill.style;
        return skill.CanTargetPosition(4) ? CombatStyle.Ranged : CombatStyle.Melee;
    }

    public static string Name(string code) => code switch
    {
        "MMM" => "Crushing Finish",
        "RRM" => "Second Wind",
        "RMM" => "Driving Blow",
        "MMR" => "Covering Fire",
        "RRR" => "Dead Aim",
        "RMR" => "Smoke Shot",
        "MRR" => "Volley",
        "MRM" => "Concussion",
        _ => ""
    };

    public static bool Record(CombatActor user, CombatStyle style)
    {
        if (!user.data.grandmasterTactics || style == CombatStyle.None || user.combo.Length >= 3) return false;
        user.combo += style == CombatStyle.Melee ? "M" : "R";
        return user.combo.Length == 3;
    }

    public static void Resolve(CombatActor user, CombatActor target, List<CombatActor> enemies)
    {
        if (user.combo.Length != 3) return;
        string code = user.combo;
        user.combo = "";
        void Status(CombatActor actor, StatusKind kind, int amount, int turns) =>
            actor.ApplyStatus(new SkillStatus { kind = kind, percent = amount, turns = turns });
        switch (code)
        {
            case "MMM": target.TakeDamage(Mathf.RoundToInt(22 * user.skillMultiplier), user); break;
            case "RRM": user.Heal(Mathf.CeilToInt(.2f * user.MaxHP)); break;
            case "RMM": CombatRanks.Shift(enemies,target,2); break;
            case "MMR": Status(user,StatusKind.Dodge,0,1); break;
            case "RRR": Status(user,StatusKind.CritUp,25,3); break;
            case "RMR": Status(target,StatusKind.Blind,30,3); break;
            case "MRR":
                foreach (var enemy in enemies)
                    if (enemy.IsAlive && (enemy == target || enemy.Has(StatusKind.RadarMark) || !enemy.Evade()))
                        enemy.TakeDamage(Mathf.RoundToInt(10 * user.skillMultiplier),user);
                break;
            case "MRM": Status(target,StatusKind.Stun,0,1); break;
        }
    }
}
