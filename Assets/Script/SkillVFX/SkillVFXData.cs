using System;
using UnityEngine;

public enum SkillVFXStage { Cast, Execute, Projectile, Impact, Buff, Expiration, Critical, Aircraft, Pulse }
public enum SkillVFXAnchor { Body, Feet, Overhead }
public enum SkillVFXPath { FromCaster, FromSky }
public enum SkillVFXMotion
{
    [Tooltip("Explodes outward from a sphere.")] Burst,
    [Tooltip("Sprays toward the target in a cone.")] Directional,
    [Tooltip("Spawns on a flat disc and moves with Lift. Negative Lift falls.")] Rising,
    [Tooltip("Evenly spaced circle that rotates around the unit.")] Orbit,
    [Tooltip("Rotates while closing in on the centre. Add Lift for a tornado.")] Spiral,
    [Tooltip("Starts on a sphere and is pulled into the centre.")] Converge,
    [Tooltip("Evenly spaced ring that expands along its plane.")] Shockwave,
    [Tooltip("Evenly spaced circle that holds its place, such as a shield wall.")] Formation,
    [Tooltip("Drifts in a sphere with turbulence.")] Floating,
    [Tooltip("Shoots up from the ground. Use Gravity to bring pieces down.")] Eruption,
    [Tooltip("Spawns one after another along an arc, as a weapon swing.")] Slash,
    [Tooltip("Stays on the spawn point. Use for a single large mesh.")] Still
}

[Serializable]
public class SkillVFXLayer
{
    public string label = "Layer";
    [Header("Look")]
    public Mesh mesh;
    public Material material;
    [Tooltip("Each particle picks a colour between primary and secondary.")]
    [ColorUsage(true, true)] public Color primaryColor = Color.white;
    [ColorUsage(true, true)] public Color secondaryColor = Color.white;
    [Tooltip("Multiplies the colour above from birth to death. Fade the alpha here.")]
    public Gradient colorOverLifetime = new();
    [Tooltip("Multiplies the size from birth to death.")]
    public AnimationCurve scaleOverLifetime = AnimationCurve.Linear(0, 1, 1, 0);

    [Header("Amount and timing")]
    [Tooltip("Particles released together at the start.")]
    [Range(0, 60)] public int count = 8;
    [Tooltip("Extra particles per second during Duration.")]
    [Range(0, 80)] public float emissionRate;
    [Tooltip("Seconds before this layer starts.")]
    [Min(0)] public float delay;
    [Tooltip("Emission time in seconds, or one loop of a buff.")]
    [Min(.05f)] public float duration = .3f;
    [Tooltip("Shortest and longest particle life in seconds.")]
    public Vector2 lifetime = new(.4f, .6f);
    [Tooltip("Smallest and largest particle in world units. A hero is about 2.5 units tall.")]
    public Vector2 size = new(.15f, .25f);

    [Header("Movement")]
    public SkillVFXMotion motion;
    [Tooltip("Units per second. Orbit and Spiral use turns per second, Converge uses 1 to arrive exactly at the end of life.")]
    public float speed = 2;
    [Tooltip("Constant upward speed. Negative falls.")]
    public float lift;
    public float gravity;
    [Min(0)] public float drag;
    [Tooltip("Cone angle, or arc length for Slash, in degrees.")]
    [Range(0, 360)] public float spread = 25;
    [Tooltip("Degrees per second on each axis.")]
    public Vector3 rotationSpeed;
    [Tooltip("Start every particle at a random angle.")]
    public bool randomRotation = true;
    [Tooltip("Angle of each particle when Random Rotation is off. X -90 stands a sword or crystal upright.")]
    public Vector3 startAngle;
    [Tooltip("Point the mesh along its movement.")]
    public bool faceMovement;

    [Header("Spawn")]
    public SkillVFXAnchor anchor;
    [Min(0)] public float spawnRadius = .3f;
    [Tooltip("X sideways, Y up, Z toward the target.")]
    public Vector3 spawnOffset;
    [Tooltip("Rotates the whole layer. Z points toward the target.")]
    public Vector3 spawnRotation;
    [Tooltip("Particles stay attached to the moving unit or projectile. Off leaves a trail.")]
    public bool followSource;

    public int MaxParticles => Mathf.Clamp(count + Mathf.CeilToInt(emissionRate * Mathf.Min(duration, lifetime.y)) + count * Mathf.CeilToInt(lifetime.y / duration), 1, 160);
}

[Serializable]
public class SkillVFXStageData
{
    public SkillVFXStage stage;
    public SkillVFXLayer[] layers = Array.Empty<SkillVFXLayer>();
    [Tooltip("Optional prefab spawned with this stage, for anything the layers cannot do.")]
    public GameObject effectPrefab;
    [Tooltip("Optional Legacy animation clip played on Effect Prefab.")]
    public AnimationClip animationClip;
    [Tooltip("Seconds before a one-shot prefab is removed. Buff and Projectile prefabs last as long as their stage.")]
    [Min(.1f)] public float prefabLifetime = 2;
    public AudioClip sound;
    [Range(0, 1)] public float volume = .8f;
}

[CreateAssetMenu(fileName = "NewSkillVFX", menuName = "Combat/Skill VFX")]
public class SkillVFXData : ScriptableObject
{
    [Header("Timing")]
    [Tooltip("Seconds from Cast to Execute.")]
    [Range(0, 1)] public float castTime = .18f;
    [Tooltip("Seconds from Execute to Impact. The Projectile stage plays in this time.")]
    [Range(0, 1)] public float travelTime = .1f;

    [Header("Projectile path")]
    public SkillVFXPath path;
    [Tooltip("Height of the arc in world units.")]
    public float arcHeight;

    [Header("Buff")]
    [Tooltip("The Buff stage plays while the unit has this status. Expiration plays when it ends. Heat Armor and Gather Scrap follow Heat and Scrap instead.")]
    public StatusKind buffStatus;
    [Tooltip("Who carries the Buff stage.")]
    public StatusRecipient buffRecipient;
    [Tooltip("Optional. Its Buff and Expiration stages follow its own Buff Status, for a skill that gives two statuses.")]
    public SkillVFXData secondBuff;

    [Header("Aircraft (only for skills that call one)")]
    [Tooltip("The flight that delivers this skill. Its release point sets when the skill hits.")]
    public AircraftFlightData flight;
    [Tooltip("Optional last flyby after everything has landed.")]
    public AircraftFlightData finale;
    [Tooltip("Size of the Impact stage, such as an explosion. 1 is the size set in the layers.")]
    [Range(.25f, 3)] public float impactScale = 1;

    [Header("Stages (leave out what the skill does not need)")]
    public SkillVFXStageData[] stages = Array.Empty<SkillVFXStageData>();

    public SkillVFXStageData Find(SkillVFXStage stage)
    {
        foreach (var entry in stages) if (entry.stage == stage) return entry;
        return null;
    }
}
