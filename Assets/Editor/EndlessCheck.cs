using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Finds formations that cannot run, enemies that never stand in their own ranks, and missing statuses or sounds.
public static class EndlessCheck
{
    [MenuItem("Tools/OC Crawler/Check Enemies and Sounds")]
    public static void Run()
    {
        var data = Resources.Load<EndlessData>("EndlessRun");
        var bank = Resources.Load<SoundBank>("Sounds");
        if (!data || !bank) { Debug.LogError("Resources/EndlessRun or Resources/Sounds is missing."); return; }
        int problems = 0;
        void Need(bool ok, string text) { if (ok) return; problems++; Debug.LogError(text, data); }
        foreach (var group in data.encounters.Concat(data.bosses))
        {
            Need(data.Valid(group), $"{group.name}: one to four known monster names are needed.");
            if (!data.Valid(group)) continue;
            Need(group.ranks.Any(id => data.monsters.First(m => m.name == id).isBoss) == data.bosses.Contains(group), $"{group.name}: bosses belong in Bosses only.");
            for (int i = 0; i < group.ranks.Length; i++)
            {
                var m = data.monsters.First(x => x.name == group.ranks[i]);
                Need(m.stand == 0 || ((int)m.stand & 1 << i) != 0, $"{group.name}: {m.name} starts in rank {i + 1}, outside its own ranks.");
            }
        }
        foreach (var m in data.monsters)
        {
            Need(m.curses.All(c => c) && m.deathBuffs.All(b => b), $"{m.name}: empty status.");
            Need(m.instinct is not (Instinct.Curse or Instinct.Stagger) || m.curses.Length > 0, $"{m.name}: needs Curses.");
        }
        foreach (Boon boon in Enum.GetValues(typeof(Boon))) Need(data.blessings.Any(b => b.boon == boon), $"No blessing gives {boon}.");
        foreach (Cue cue in Enum.GetValues(typeof(Cue)))
            Need(bank.cues.Any(c => c.cue == cue && c.clips.Length > 0 && c.clips.All(x => x)), $"Sounds: {cue} has no clip.");
        Debug.Log($"Enemy and sound check: {problems} problems. Still without a sprite: " + string.Join(", ", data.monsters.Where(m => !m.idle).Select(m => m.name)), data);
    }
}
