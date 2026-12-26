using System.Linq;
using UnityEditor;
using UnityEngine;

// Checks the roll rules in Luck.cs, Robin's references and the Fate Roulette pool.
public static class LuckCheck
{
    [MenuItem("Tools/OC Crawler/Check Luck")]
    public static void Run()
    {
        int problems = 0;
        void Expect(bool ok, string text) { if (ok) return; problems++; Debug.LogError("Luck check: " + text); }

        var robin = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Charecter/RobinWindrider.asset");
        var foe = ScriptableObject.CreateInstance<CharacterData>();
        var field = Luck.Field;
        Luck.Field = null;
        var murphy = robin.skills.First(s => s.pattern == SkillPattern.MurphysLaw).modifier;
        var lucky = robin.skills.First(s => s.selfStatus).selfStatus.effect;
        var pool = robin.skills.First(s => s.roulette).roulette;
        var fate = new SkillStatus { kind = StatusKind.Fate, turns = CombatActor.WholeBattle, luck = robin.lastStand.lastStandEffect.luck };
        const int n = 40000;

        CombatActor Actor(CharacterData data, CombatSide side, params SkillStatus[] statuses)
        {
            var actor = new CombatActor(data, 1) { side = side };
            foreach (var status in statuses) actor.ApplyStatus(status);
            return actor;
        }
        float Share(System.Func<bool> test) => Enumerable.Range(0, n).Count(_ => test()) / (float)n;
        bool Near(float a, float b) => Mathf.Abs(a - b) < .015f;

        var enemy = Actor(foe, CombatSide.Enemies);
        var plain = Actor(robin, CombatSide.Heroes);
        var rolls = Enumerable.Range(0, n).Select(_ => Luck.Damage(plain, enemy, 0, 30)).ToArray();
        Expect(rolls.Min() == 0 && rolls.Max() == 30 && Mathf.Abs((float)rolls.Average() - 15) < .3f, "normal damage 0-30 is not even");

        var blessed = Actor(robin, CombatSide.Heroes, lucky);
        float p = Share(() => Luck.Range(blessed, RngCategory.CriticalHit, 0f, 100f, false) < 20);
        Expect(Near(p, 1 - Mathf.Pow(.8f, lucky.luck.rolls)), $"Lucky critical chance {p:P1}");
        Expect(Enumerable.Range(0, n).Average(_ => Luck.Damage(blessed, enemy, 0, 30)) > 22, "Lucky does not raise damage");
        Expect(Enumerable.Range(0, n).Average(_ => Luck.Damage(blessed, plain, 0, 30)) < 8, "Lucky does not lower damage to its own side");

        // Murphy's modifier applied as a status gives the same roll as the aura.
        var chaos = Actor(foe, CombatSide.Enemies, new SkillStatus { kind = StatusKind.Lucky, luck = murphy });
        rolls = Enumerable.Range(0, n).Select(_ => Luck.Damage(chaos, plain, 0, 30)).ToArray();
        Expect(Mathf.Abs((float)rolls.Average() - 15) < .4f, $"Extreme changes the average to {rolls.Average():F1}");
        Expect(rolls.Count(r => r is <= 3 or >= 27) > n * .32f, "Extreme does not favour the ends");
        double swing = Enumerable.Range(0, n).Average(_ => Luck.Swing(chaos, plain, 40));
        Expect(Mathf.Abs((float)swing - 40) < .4f, $"fixed damage 40 averages {swing:F1}");
        Expect(Luck.Swing(plain, enemy, 40) == 40, "fixed damage varies without an aura");
        swing = Enumerable.Range(0, n).Average(_ => Luck.Swing(chaos, blessed, 40));
        Expect(swing < 36, "Lucky does not lower incoming damage");

        var saved = Actor(robin, CombatSide.Heroes, fate);
        Expect(saved.EvasionChance == plain.EvasionChance + fate.luck.evasionBonus && saved.AccuracyPenalty == fate.luck.enemyAccuracyPenalty, "Dodge the Bullet evasion or accuracy");
        Expect(Share(saved.Evade) > Share(plain.Evade) + .15f, "Dodge the Bullet does not improve evasion");

        // Weights
        int total = pool.entries.Where(e => e.Allows(plain, false)).Sum(e => e.weight);
        var spins = Enumerable.Range(0, n).Select(_ => pool.Spin(plain)).ToLookup(e => e);
        foreach (var entry in pool.entries)
        {
            Expect(entry.status, "empty Fate Roulette entry");
            float want = entry.Allows(plain, false) ? entry.weight / (float)total : 0;
            Expect(Near(spins[entry].Count() / (float)n, want), $"{entry.status.name} lands {spins[entry].Count() / (float)n:P1}, expected {want:P1}");
        }
        Expect(Enumerable.Range(0, 5000).All(_ => pool.Spin(saved).status.category == StatusCategory.Positive), "Dodge the Bullet allowed a bad status");

        foreach (var skill in robin.skills.Append(robin.lastStand))
            Expect(skill && skill.vfx && skill.skillIcon, "a Robin skill has a missing reference");
        foreach (var pattern in new[] { SkillPattern.MurphysLaw, SkillPattern.NatureSense })
            Expect(Near(Share(() => {
                var actor = Actor(robin, CombatSide.Heroes);
                actor.equipped.AddRange(CombatActor.DrawSkills(robin));
                bool sense = actor.equipped.Any(s => s.pattern == SkillPattern.NatureSense);
                bool law = actor.equipped.Any(s => s.pattern == SkillPattern.MurphysLaw);
                Expect(actor.equipped.Count == 4 && actor.NatureSense == sense && actor.MurphysLaw == law && actor.EvasionChance == (sense ? actor.NatureSense.modifier.evasionBonus : 0), "a Robin passive does not follow the draw");
                return pattern == SkillPattern.MurphysLaw ? law : sense;
            }), 4 / 6f), pattern + " is not drawn as often as the other Robin skills");
        // Fool's Trick: all 64 rolls, even faces and complete references.
        var fool = robin.foolsTrickSkill;
        Expect(fool && fool.vfx && fool.roulette && fool.IsPassive && fool.pattern == SkillPattern.FoolsTrick && !CombatActor.SkillPool(robin).Contains(fool), "Fool's Trick is missing or in the random draw");
        var events = new int[5];
        for (int i = 0; i < 64; i++) events[(int)FoolsTrick.Resolve(i / 16 + 1, i / 4 % 4 + 1, i % 4 + 1)]++;
        Expect(events.SequenceEqual(new[] { 18, 1, 3, 12, 30 }), "Fool's Trick events are " + string.Join(" ", events));
        var faces = Enumerable.Range(0, n).SelectMany(_ => FoolsTrick.Roll()).ToLookup(d => d);
        Expect(faces.Count == 4 && faces.All(f => Near(f.Count() / (3f * n), .25f)), "a Fool's Trick die is not even");
        if (fool)
        {
            var trick = fool.trick;
            Expect(trick.vulnerable && trick.damageBuff && trick.dice && trick.dice.die && trick.dice.seven && trick.dice.digits.All(d => d), "Fool's Trick has a missing reference");
            Expect(System.Enum.GetValues(typeof(TrickEvent)).Cast<TrickEvent>().All(e => trick.Vfx(e)), "a Fool's Trick event has no effect asset");
            Expect(robin.skills.Any(s => s.CanRepeat), "Double Trouble has no skill to repeat");
        }
        var iron = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Charecter/IronHot.asset");
        Expect(Near(Share(() => {
            var actor = Actor(iron, CombatSide.Heroes);
            actor.equipped.AddRange(CombatActor.DrawSkills(iron));
            actor.HeatUp();
            bool drawn = actor.equipped.Any(s => s.pattern == SkillPattern.HeatArmor);
            Expect(actor.equipped.Count == 4 && actor.Heat == (drawn ? 10 : 0), "Heat Armor does not follow the draw");
            return drawn;
        }), 4 / 6f), "Heat Armor is not drawn as often as the other Iron hot skills");
        Expect(robin.characterSprite, "Robin has no sprite");
        Object.DestroyImmediate(foe);
        Luck.Field = field;
        Debug.Log($"Luck check: {problems} problems.");
    }
}
