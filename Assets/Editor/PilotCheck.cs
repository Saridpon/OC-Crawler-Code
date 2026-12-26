using System.Linq;
using UnityEditor;
using UnityEngine;

// Checks Mr. Pilot's references, ranks, healing over time and the Radar Mark hit rules.
public static class PilotCheck
{
    [MenuItem("Tools/OC Crawler/Check Mr Pilot")]
    public static void Run()
    {
        int problems = 0;
        void Expect(bool ok, string text) { if (ok) return; problems++; Debug.LogError("Mr. Pilot check: " + text); }

        var pilot = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Charecter/MrPilot.asset");
        var foe = ScriptableObject.CreateInstance<CharacterData>();
        var field = Luck.Field;
        Luck.Field = null;
        SkillData Skill(string name) => pilot.skills.First(s => s.name == name);

        Expect(pilot.characterSprite, "no character sprite");
        foreach (var skill in pilot.skills.Append(pilot.lastStand))
        {
            Expect(skill && skill.skillIcon && skill.vfx && skill.vfx.flight, "a skill has a missing icon, VFX or flight");
            Expect(skill.Flies && Enumerable.Range(1, 4).All(r => skill.CanUseFromPosition(r) && skill.CanTargetPosition(r)), skill.name + " does not cover ranks 1-4");
        }
        Expect(Skill("Barrage").maxHits == 15, "Barrage is not 15 shots");
        Expect(pilot.lastStand.bricks.minCount == 5 && pilot.lastStand.bricks.maxCount == 20, "Cluster is not 5-20 hits");

        CombatActor Actor(CharacterData data, CombatSide side) => new(data, 1) { side = side };
        var hot = Skill("AerialSupport").targetStatus.effect;
        var hurt = Actor(foe, CombatSide.Heroes);
        hurt.currentHP = 1;
        hurt.ApplyStatus(hot);
        int ticks = 0;
        for (; ticks < 20 && hurt.Has(StatusKind.Regen); ticks++) { hurt.BeginStatusTurn(); hurt.EndStatusTurn(); }
        Expect(ticks == hot.turns && hurt.currentHP == 1 + hot.turns * hot.percent, $"support healed {hurt.currentHP - 1} in {ticks} turns");

        const int n = 3000;
        var user = Actor(pilot, CombatSide.Heroes);
        user.ApplyStatus(new SkillStatus { kind = StatusKind.Blind, percent = 60, turns = 9 });
        var target = Actor(foe, CombatSide.Enemies);
        int Hits()
        {
            SkillExecutor.Landed.Clear();
            Debug.unityLogger.logEnabled = false;
            try { for (int i = 0; i < n; i++) { target.currentHP = foe.maxHP; SkillExecutor.Strike(user, target, Skill("Barrage")); } }
            finally { Debug.unityLogger.logEnabled = true; }
            return SkillExecutor.Landed.Count;
        }
        Expect(Hits() < n * .6f, "a blinded user does not miss an unmarked target");
        target.ApplyStatus(Skill("RadarScanner").targetStatus.effect);
        Expect(Hits() == n, "an attack missed a marked target");
        SkillExecutor.Landed.Clear();
        SkillExecutor.Crits.Clear();

        Luck.Field = field;
        Object.DestroyImmediate(foe);
        Debug.Log($"Mr. Pilot check: {problems} problems.");
    }
}
