using UnityEngine;

// One pooled particle system. Every value comes from the layer it is asked to play.
[RequireComponent(typeof(ParticleSystem))]
public class SkillVFXEmitter : MonoBehaviour
{
    [SerializeField] ParticleSystem system;
    [SerializeField] ParticleSystemRenderer meshRenderer;
    public bool Finished => !system.IsAlive(true);
    public SkillVFXLayer Layer { get; private set; }

    public void Place(Vector3 at, Quaternion facing) => transform.SetPositionAndRotation(
        at + facing * Layer.spawnOffset, facing * Quaternion.Euler(Layer.spawnRotation));

    public void Play(SkillVFXLayer layer, bool loop, Vector3 at, Quaternion facing, float scale = 1, Color? tint = null)
    {
        Layer = layer;
        transform.localScale = Vector3.one * scale;
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        Place(at, facing);
        bool still = layer.motion == SkillVFXMotion.Still;
        float life = Mathf.Max(.05f, layer.lifetime.y);

        var main = system.main;
        main.loop = loop;
        main.duration = Mathf.Max(.05f, layer.duration);
        main.startDelay = layer.delay;
        main.startLifetime = Between(layer.lifetime);
        main.startSize = Between(layer.size);
        main.startColor = new ParticleSystem.MinMaxGradient(Dye(layer.primaryColor, tint), Dye(layer.secondaryColor, tint));
        main.gravityModifier = layer.gravity;
        main.maxParticles = layer.MaxParticles;
        main.simulationSpace = layer.followSource ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
        main.startRotation3D = true;
        main.startRotationX = Angle(layer.startAngle.x, layer.randomRotation);
        main.startRotationY = Angle(layer.startAngle.y, layer.randomRotation);
        main.startRotationZ = Angle(layer.startAngle.z, layer.randomRotation);

        var emission = system.emission;
        emission.rateOverTime = layer.emissionRate;
        // A swing releases its pieces along the arc instead of all at once.
        bool sweep = layer.motion == SkillVFXMotion.Slash;
        if (sweep) emission.rateOverTime = layer.emissionRate + layer.count / main.duration;
        emission.burstCount = sweep || layer.count == 0 ? 0 : 1;
        if (emission.burstCount == 1) emission.SetBurst(0, new ParticleSystem.Burst(0, (short)layer.count));

        var shape = system.shape;
        shape.enabled = !still;
        shape.shapeType = layer.motion switch
        {
            SkillVFXMotion.Burst or SkillVFXMotion.Converge or SkillVFXMotion.Floating => ParticleSystemShapeType.Sphere,
            SkillVFXMotion.Directional or SkillVFXMotion.Eruption => ParticleSystemShapeType.Cone,
            _ => ParticleSystemShapeType.Circle
        };
        shape.radius = Mathf.Max(.0001f, layer.spawnRadius);
        shape.angle = Mathf.Min(89, layer.spread);
        shape.arc = sweep ? Mathf.Max(1, layer.spread) : 360;
        shape.arcMode = layer.motion switch
        {
            SkillVFXMotion.Orbit or SkillVFXMotion.Shockwave or SkillVFXMotion.Formation or SkillVFXMotion.Spiral => ParticleSystemShapeMultiModeValue.BurstSpread,
            SkillVFXMotion.Slash => ParticleSystemShapeMultiModeValue.Loop,
            _ => ParticleSystemShapeMultiModeValue.Random
        };
        shape.arcSpeed = sweep ? 1 / main.duration : 1;
        shape.radiusThickness = layer.motion is SkillVFXMotion.Rising or SkillVFXMotion.Floating or SkillVFXMotion.Directional or SkillVFXMotion.Eruption ? 1 : 0;
        // Swings lie in the plane facing the camera, other circles lie on the ground.
        shape.rotation = sweep ? new Vector3(0, 90, 0) : shape.shapeType switch
        {
            ParticleSystemShapeType.Circle => new Vector3(90, 0, 0),
            ParticleSystemShapeType.Cone when layer.motion == SkillVFXMotion.Eruption => new Vector3(-90, 0, 0),
            _ => Vector3.zero
        };
        shape.alignToDirection = layer.faceMovement && layer.motion == SkillVFXMotion.Formation;

        bool turning = layer.motion is SkillVFXMotion.Orbit or SkillVFXMotion.Spiral;
        main.startSpeed = layer.motion switch
        {
            SkillVFXMotion.Converge => new ParticleSystem.MinMaxCurve(-layer.speed * layer.spawnRadius / life),
            SkillVFXMotion.Burst or SkillVFXMotion.Directional or SkillVFXMotion.Eruption => new ParticleSystem.MinMaxCurve(layer.speed * .55f, layer.speed),
            SkillVFXMotion.Shockwave or SkillVFXMotion.Slash => new ParticleSystem.MinMaxCurve(layer.speed),
            _ => new ParticleSystem.MinMaxCurve(0)
        };

        var velocity = system.velocityOverLifetime;
        velocity.enabled = turning || layer.lift != 0;
        velocity.space = ParticleSystemSimulationSpace.Local;
        velocity.y = layer.lift;
        velocity.orbitalY = turning ? layer.speed * Mathf.PI * 2 : 0;
        velocity.radial = layer.motion == SkillVFXMotion.Spiral ? -layer.spawnRadius * .8f / life : 0;

        var limit = system.limitVelocityOverLifetime;
        limit.enabled = layer.drag > 0;
        limit.limit = 1000;
        limit.drag = layer.drag;

        var noise = system.noise;
        noise.enabled = layer.motion == SkillVFXMotion.Floating;
        noise.strength = layer.speed;

        var spin = system.rotationOverLifetime;
        spin.enabled = layer.rotationSpeed != Vector3.zero;
        spin.separateAxes = true;
        spin.x = Spin(layer.rotationSpeed.x, layer.randomRotation);
        spin.y = Spin(layer.rotationSpeed.y, layer.randomRotation);
        spin.z = Spin(layer.rotationSpeed.z, layer.randomRotation);

        var size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, layer.scaleOverLifetime);
        var color = system.colorOverLifetime;
        color.enabled = true;
        color.color = layer.colorOverLifetime;

        meshRenderer.mesh = layer.mesh;
        meshRenderer.sharedMaterial = layer.material;
        meshRenderer.alignment = layer.faceMovement && !still && layer.motion != SkillVFXMotion.Formation
            ? ParticleSystemRenderSpace.Velocity : ParticleSystemRenderSpace.Local;
        system.Play(true);
    }

    public void StopEmitting() => system.Stop(true, ParticleSystemStopBehavior.StopEmitting);

    static Color Dye(Color color, Color? tint)
    {
        if (tint is not Color dye) return color;
        var mixed = Color.Lerp(color, dye, dye.a);
        mixed.a = color.a;
        return mixed;
    }

    static ParticleSystem.MinMaxCurve Between(Vector2 range) => new(range.x, Mathf.Max(range.x, range.y));
    static ParticleSystem.MinMaxCurve Angle(float degrees, bool random) => random
        ? new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2) : new ParticleSystem.MinMaxCurve(degrees * Mathf.Deg2Rad);
    // Tumbling pieces turn both ways. Aligned meshes keep one direction.
    static ParticleSystem.MinMaxCurve Spin(float degrees, bool random)
    {
        float r = degrees * Mathf.Deg2Rad;
        return random ? new ParticleSystem.MinMaxCurve(-r, r) : new ParticleSystem.MinMaxCurve(r, r);
    }
}
