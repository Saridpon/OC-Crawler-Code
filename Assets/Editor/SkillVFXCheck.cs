using System.Linq;
using UnityEditor;
using UnityEngine;

// Lists skills and effect layers that would show nothing in battle.
public static class SkillVFXCheck
{
    [MenuItem("Tools/OC Crawler/Check Skill VFX")]
    public static void Run()
    {
        int problems = 0, skills = 0;
        void Report(string text, Object at) { problems++; Debug.LogWarning(text, at); }

        foreach (var skill in Load<SkillData>())
        {
            skills++;
            if (!skill.vfx) Report(skill.name + " has no Skill VFX assigned.", skill);
        }
        foreach (var vfx in Load<SkillVFXData>())
        {
            if (vfx.stages.Length == 0) Report(vfx.name + " has no stages.", vfx);
            foreach (var twice in vfx.stages.GroupBy(x => x.stage).Where(x => x.Count() > 1))
                Report($"{vfx.name} lists {twice.Key} twice. Only the first one plays.", vfx);
            foreach (var stage in vfx.stages)
            {
                if (stage.layers.Length == 0 && !stage.effectPrefab && !stage.sound) Report($"{vfx.name} {stage.stage} is empty.", vfx);
                foreach (var layer in stage.layers)
                {
                    if (!layer.mesh || !layer.material) Report($"{vfx.name} {stage.stage} '{layer.label}' needs a mesh and a material.", vfx);
                    if (layer.count == 0 && layer.emissionRate <= 0) Report($"{vfx.name} {stage.stage} '{layer.label}' has no particles.", vfx);
                }
            }
        }
        if (!Resources.Load<SkillVFXPlayer>("SkillVFXPlayer")) Report("Resources/SkillVFXPlayer prefab is missing.", null);
        Debug.Log($"Skill VFX check: {skills} skills, {problems} problems.");
    }

    static T[] Load<T>() where T : Object => AssetDatabase.FindAssets("t:" + typeof(T).Name)
        .Select(x => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(x))).ToArray();
}
