using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Finds statuses without an entry or hover info, and lists the ones that still show plain text.
public static class StatusIconCheck
{
    [MenuItem("Tools/OC Crawler/Check Status Icons")]
    public static void Run()
    {
        var data = Resources.Load<StatusIconData>("StatusIcons");
        if (!data) { Debug.LogError("Assets/Resources/StatusIcons.asset is missing."); return; }
        int problems = 0;
        var tags = Enum.GetValues(typeof(StatusKind)).Cast<StatusKind>().Select(CombatActor.TagOf).Concat(new[] { "BLOCK", "GUARDED", "FEAST", "DOUBLE" }).ToArray();
        foreach (var tag in tags)
        {
            var entry = data.Find(tag);
            if (entry != null && !string.IsNullOrWhiteSpace(entry.title) && !string.IsNullOrWhiteSpace(entry.info)) continue;
            problems++;
            Debug.LogError("Status " + tag + " needs an entry with a title and info.", data);
        }
        foreach (var entry in data.statuses.Where(s => !tags.Contains(s.tag)))
        {
            problems++;
            Debug.LogError("No status uses the tag '" + entry.tag + "'.", data);
        }
        Debug.Log($"Status icon check: {problems} problems. Plain text: " + string.Join(", ", data.statuses.Where(s => !s.icon).Select(s => s.tag)), data);
    }
}
