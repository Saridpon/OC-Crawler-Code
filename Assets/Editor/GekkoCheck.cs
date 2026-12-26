using System.Linq;
using UnityEditor;
using UnityEngine;

// Checks Mister Gekko's references, the Rage Bait chance and damage rules, and The Last Supper.
public static class GekkoCheck
{
    [MenuItem("Tools/OC Crawler/Check Mister Gekko")]
    public static void Run()
    {
        int problems = 0;
        void Expect(bool ok, string text) { if (ok) return; problems++; Debug.LogError("Mister Gekko check: " + text); }

        var gekko = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Charecter/MisterGekko.asset");
        var foe = ScriptableObject.CreateInstance<CharacterData>();
        var field = Luck.Field;
        Luck.Field = null;

        if (!gekko.characterSprite) Debug.LogWarning("Mister Gekko has no character sprite yet, so he is invisible in battle.", gekko);
        foreach (var skill in gekko.skills.Append(gekko.lastStand).Append(gekko.rageBaitSkill))
        {
            Expect(skill && skill.vfx, "a skill or its VFX is missing");
            if (skill && !skill.skillIcon) Debug.LogWarning(skill.skillName + " has no icon yet.", skill);
        }

        var rules = gekko.rageBaitSkill.rageBait;
        for (int n = 0; n < 20; n++)
            Expect(rules.Chance(n) == Mathf.Min(rules.maximumChance, rules.initialChance + n * rules.chanceIncrease), $"wrong chance after {n} redirects");

        var hero = new CombatActor(gekko, 1) { side = CombatSide.Heroes };
        hero.SkillsUsed = 1;
        Expect(hero.BaitChance == Mathf.Min(rules.maximumChance, rules.initialChance + rules.chancePerSkill), "using a skill does not raise the Rage Bait chance");
        var enemy = new CombatActor(foe, 1) { side = CombatSide.Enemies };
        int Lost() { hero.currentHP = hero.MaxHP; hero.TakeDamage(100, enemy); return hero.MaxHP - hero.currentHP; }
        int full = Lost();
        hero.BaitedBy = enemy;
        Expect(Mathf.Abs(Lost() - full * (100 - rules.damageReduction) / 100f) <= 1, "Rage Bait does not reduce redirected damage");
        hero.BaitedBy = null;
        Expect(Lost() == full, "Rage Bait reduces a direct hit");

        enemy.ApplyStatus(new SkillStatus { kind = StatusKind.Taunted, turns = 1 }, hero);
        enemy.ApplyStatus(new SkillStatus { kind = StatusKind.Madness, turns = 1 });
        Expect(enemy.Taunter == hero && !enemy.Has(StatusKind.Madness), "Lovely Tongue and R Madness are active together");

        int max = gekko.maxHP;
        float scale = gekko.lastStand.lastStandEffect.healthMultiplier;
        hero.currentHP = max / 4;
        hero.Transform(scale);
        Expect(hero.MaxHP == Mathf.RoundToInt(max * scale) && Mathf.Abs(hero.currentHP - max / 4 * scale) <= 1, "The Last Supper does not keep the HP share");
        Expect(gekko.maxHP == max, "The Last Supper changed the hero asset");

        Luck.Field = field;
        Object.DestroyImmediate(foe);
        Debug.Log($"Mister Gekko check: {problems} problems.");
    }
}
