using System.Collections.Generic;
using UnityEngine;

// Presentation only. It never draws from MatchRandom and never writes combat state.
public class SkillVFXPlayer : MonoBehaviour
{
    [SerializeField] SkillVFXEmitter emitterPrefab;
    [Tooltip("Turn every skill effect on or off.")]
    [SerializeField] bool effectsEnabled = true;
    [Tooltip("Moves effects toward the camera so they draw in front of the sprites.")]
    [SerializeField] float towardCamera = .5f;
    [Tooltip("Oldest effects stop first above this number of particle systems.")]
    [SerializeField, Range(8, 128)] int maxEmitters = 72;
    [Tooltip("Height above the target where FromSky projectiles start.")]
    [SerializeField] float skyHeight = 4.5f;
    [Header("Aircraft skills")]
    [SerializeField] AircraftFlight aircraftPrefab;
    [SerializeField] AircraftProjectile projectilePrefab;

    // A buff on a unit, or a projectile in flight.
    public class Loop
    {
        public readonly List<SkillVFXEmitter> emitters = new();
        public GameObject prop;
        public AircraftProjectile sprite;
        public AircraftFlight aircraft;
        public bool upright;
        public CombatUnitView unit;
        public SkillData skill;
        public SkillVFXData data;
        public Vector3 from, to, facing;
        public float elapsed, duration, arc;
        public bool flying;
    }

    readonly Stack<SkillVFXEmitter> pool = new();
    readonly List<SkillVFXEmitter> playing = new();
    readonly List<Loop> loops = new();

    public void Play(SkillVFXData data, SkillVFXStage stage, CombatUnitView unit, Vector3 aim, Color? tint = null)
    {
        var entry = Entry(data, stage);
        if (entry == null || !unit) return;
        aim.y = 0;
        foreach (var layer in entry.layers)
            Burst(layer, Point(unit, layer.anchor), aim, stage == SkillVFXStage.Impact ? data.impactScale : 1, tint);
        if (entry.effectPrefab)
            Destroy(Prop(entry, Point(unit, SkillVFXAnchor.Body), aim), entry.prefabLifetime);
        Sound(entry);
    }

    // A stage at a place on the battlefield instead of on a unit. Anchors do not apply here, use Spawn Offset.
    public void PlayAt(SkillVFXData data, SkillVFXStage stage, Vector3 at)
    {
        var entry = Entry(data, stage);
        if (entry == null) return;
        at += Vector3.back * towardCamera;
        foreach (var layer in entry.layers) Burst(layer, at, Vector3.right);
        if (entry.effectPrefab) Destroy(Prop(entry, at, Vector3.right), entry.prefabLifetime);
        Sound(entry);
    }

    // The dice remove themselves after Leave, or in Clear.
    public DiceRoll Roll(DiceRollData data, int[] numbers, Vector3 at)
    {
        if (!effectsEnabled || !isActiveAndEnabled || !data) return null;
        var roll = new GameObject("Dice").AddComponent<DiceRoll>();
        roll.transform.SetParent(transform, false);
        roll.transform.position = at + data.offset;
        roll.Begin(data, numbers);
        return roll;
    }

    void Burst(SkillVFXLayer layer, Vector3 at, Vector3 aim, float scale = 1, Color? tint = null)
    {
        var emitter = Spawn(layer, false, at, aim, scale, tint);
        if (emitter) playing.Add(emitter);
    }

    // The aircraft carries the Aircraft stage until it leaves the screen, then cleans itself up.
    public AircraftFlight Fly(SkillVFXData data, AircraftFlightData flight, CombatUnitView user, Vector3 target, bool repeat = false)
    {
        if (!effectsEnabled || !isActiveAndEnabled || !flight || !aircraftPrefab || !user) return null;
        var aircraft = Instantiate(aircraftPrefab, transform);
        aircraft.Begin(flight, target + Vector3.back * towardCamera, (int)Forward(user).x, repeat);
        Sfx.Play(flight.sound, flight.volume);
        var entry = Entry(data, SkillVFXStage.Aircraft);
        if (entry != null) Begin(entry, aircraft.VfxPoint, aircraft.Heading).aircraft = aircraft;
        return aircraft;
    }

    // Execute stage at the aircraft, such as a muzzle flash.
    public void Release(SkillVFXData data, AircraftFlight aircraft, Vector3 aim)
    {
        var entry = Entry(data, SkillVFXStage.Execute);
        if (entry == null || !aircraft) return;
        foreach (var layer in entry.layers) Burst(layer, aircraft.MuzzlePoint, aim);
        Sound(entry);
    }

    // Drops or fires the sprite and the Projectile stage from the aircraft.
    public Loop Shoot(SkillVFXData data, AircraftFlight aircraft, CombatUnitView target, float seconds, Vector3 scatter = default)
    {
        if (!aircraft || !target) return null;
        var flight = data.flight;
        var entry = Entry(data, SkillVFXStage.Projectile);
        if (entry == null && !flight.projectileSprite && flight.trailTime <= 0) return null;
        var to = LandingPoint(data, target) + scatter;
        var from = aircraft.MuzzlePoint;
        from.z = to.z;
        var loop = entry != null ? Begin(entry, from, to - from) : new Loop();
        if (entry == null) loops.Add(loop);
        loop.flying = true;
        loop.upright = flight.keepUpright;
        loop.facing = Forward(target);
        loop.from = from;
        loop.to = to;
        loop.arc = data.arcHeight;
        loop.duration = Mathf.Max(.02f, seconds);
        loop.sprite = Instantiate(projectilePrefab, from, Quaternion.identity, transform);
        loop.sprite.Begin(flight, to - from);
        return loop;
    }

    // A bomb in the air turns toward a new target.
    public void Redirect(Loop loop, SkillVFXData data, CombatUnitView target)
    {
        if (loop != null && target) loop.to = LandingPoint(data, target);
    }

    Vector3 LandingPoint(SkillVFXData data, CombatUnitView target) =>
        Point(target, data.flight.landingAnchor) + Vector3.Scale(data.flight.landingOffset, new Vector3(Forward(target).x, 1, 1));

    // Plays the Pulse stage of whichever skill keeps this status on the unit.
    public void Pulse(CombatUnitView unit, StatusKind kind)
    {
        foreach (var loop in loops)
        {
            if (!loop.skill || loop.unit != unit || loop.data.buffStatus != kind || Passive(unit.Actor, loop.skill)) continue;
            Play(loop.data, SkillVFXStage.Pulse, unit, Forward(unit));
            return;
        }
    }

    public void Launch(SkillVFXData data, CombatUnitView user, CombatUnitView target, Color? tint = null)
    {
        var entry = Entry(data, SkillVFXStage.Projectile);
        if (entry == null || !user || !target) return;
        var to = Point(target, SkillVFXAnchor.Body);
        var from = data.path == SkillVFXPath.FromSky
            ? to + new Vector3((user.transform.position.x - to.x) * .25f, skyHeight, 0)
            : Point(user, SkillVFXAnchor.Body);
        var loop = Begin(entry, from, to - from, tint);
        loop.flying = true;
        loop.from = from;
        loop.to = to;
        loop.arc = data.arcHeight;
        loop.duration = Mathf.Max(.02f, data.travelTime);
    }

    // Projectile stage carried by a unit that moves itself.
    public void Carry(SkillVFXData data, CombatUnitView unit, Vector3 aim)
    {
        var entry = Entry(data, SkillVFXStage.Projectile);
        if (entry != null && unit) Begin(entry, Point(unit, SkillVFXAnchor.Body), aim).unit = unit;
    }

    public void Drop(CombatUnitView unit)
    {
        for (int i = loops.Count - 1; i >= 0; i--)
            if (!loops[i].skill && loops[i].unit == unit) End(i);
    }

    public void Buff(SkillData skill, CombatUnitView unit)
    {
        Buff(skill, skill.vfx, unit);
        if (skill.vfx.secondBuff) Buff(skill, skill.vfx.secondBuff, unit);
    }

    void Buff(SkillData skill, SkillVFXData data, CombatUnitView unit)
    {
        var entry = Entry(data, SkillVFXStage.Buff);
        if (entry == null || !unit || !unit.Actor.IsAlive || !Holds(unit.Actor, skill, data)) return;
        for (int i = loops.Count - 1; i >= 0; i--)
        {
            var old = loops[i];
            if (!old.skill || old.unit != unit) continue;
            if (old.data == data) return;
            // One loop for each status. A newer skill takes over the look.
            if (old.data.buffStatus == data.buffStatus && !Passive(unit.Actor, old.skill) && !Passive(unit.Actor, skill)) End(i);
        }
        var loop = Begin(entry, Point(unit, SkillVFXAnchor.Body), Forward(unit));
        loop.unit = unit;
        loop.skill = skill;
        loop.data = data;
    }

    static bool Passive(CombatActor actor, SkillData skill) =>
        skill.IsPassive || skill == actor.data.gatherScrapSkill;

    static bool Holds(CombatActor actor, SkillData skill, SkillVFXData data) =>
        skill.pattern == SkillPattern.HeatArmor ? actor.Heat > 0 :
        skill.pattern == SkillPattern.MurphysLaw ? Luck.Aura(actor) :
        skill.pattern == SkillPattern.NatureSense ? actor.NatureSense == skill :
        skill.pattern == SkillPattern.RageBait ? actor.Baits + actor.SkillsUsed > 0 :
        skill == actor.data.gatherScrapSkill ? actor.Scrap > 0 :
        actor.Has(data.buffStatus);

    public static Vector3 Forward(CombatUnitView unit) => unit.Side == CombatSide.Heroes ? Vector3.right : Vector3.left;

    public void Clear()
    {
        foreach (var loop in loops)
        {
            foreach (var emitter in loop.emitters) Store(emitter);
            if (loop.prop) Destroy(loop.prop);
        }
        foreach (var aircraft in GetComponentsInChildren<AircraftFlight>(true)) Destroy(aircraft.gameObject);
        foreach (var projectile in GetComponentsInChildren<AircraftProjectile>(true)) Destroy(projectile.gameObject);
        foreach (var roll in GetComponentsInChildren<DiceRoll>(true)) Destroy(roll.gameObject);
        loops.Clear();
        foreach (var emitter in playing) Store(emitter);
        playing.Clear();
    }

    SkillVFXStageData Entry(SkillVFXData data, SkillVFXStage stage) =>
        effectsEnabled && isActiveAndEnabled && data ? data.Find(stage) : null;

    Loop Begin(SkillVFXStageData entry, Vector3 at, Vector3 aim, Color? tint = null)
    {
        var loop = new Loop { facing = aim };
        foreach (var layer in entry.layers)
        {
            var emitter = Spawn(layer, true, at, aim, 1, tint);
            if (emitter) loop.emitters.Add(emitter);
        }
        if (entry.effectPrefab) loop.prop = Prop(entry, at, aim);
        Sound(entry);
        loops.Add(loop);
        return loop;
    }

    void End(int index)
    {
        var loop = loops[index];
        loops.RemoveAt(index);
        foreach (var emitter in loop.emitters)
        {
            // A finished projectile vanishes into its impact, its trail fades out.
            emitter.StopEmitting();
            if (loop.flying && emitter.Layer.followSource) Store(emitter);
            else playing.Add(emitter);
        }
        if (loop.prop) Destroy(loop.prop);
        if (loop.sprite) loop.sprite.Finish();
    }

    SkillVFXEmitter Spawn(SkillVFXLayer layer, bool loop, Vector3 at, Vector3 aim, float scale = 1, Color? tint = null)
    {
        if (!layer.mesh || !layer.material) return null;
        if (pool.Count == 0 && playing.Count > 0 && transform.childCount >= maxEmitters)
        {
            Store(playing[0]);
            playing.RemoveAt(0);
        }
        var emitter = pool.Count > 0 ? pool.Pop() : Instantiate(emitterPrefab, transform);
        emitter.gameObject.SetActive(true);
        emitter.Play(layer, loop, at, Facing(aim), scale, tint);
        return emitter;
    }

    void Store(SkillVFXEmitter emitter)
    {
        emitter.gameObject.SetActive(false);
        pool.Push(emitter);
    }

    GameObject Prop(SkillVFXStageData entry, Vector3 at, Vector3 aim)
    {
        var prop = Instantiate(entry.effectPrefab, at, Facing(aim), transform);
        if (!entry.animationClip) return prop;
        if (!prop.TryGetComponent<Animation>(out var player)) player = prop.AddComponent<Animation>();
        player.AddClip(entry.animationClip, entry.animationClip.name);
        player.Play(entry.animationClip.name);
        return prop;
    }

    static void Sound(SkillVFXStageData entry) => Sfx.Play(entry.sound, entry.volume);

    static Quaternion Facing(Vector3 aim) =>
        aim.sqrMagnitude < .0001f ? Quaternion.LookRotation(Vector3.right) : Quaternion.LookRotation(aim, Mathf.Abs(aim.normalized.y) > .99f ? Vector3.right : Vector3.up);

    Vector3 Point(CombatUnitView unit, SkillVFXAnchor anchor)
    {
        var body = unit.Body;
        float y = anchor switch
        {
            SkillVFXAnchor.Feet => body.min.y + .05f,
            SkillVFXAnchor.Overhead => body.max.y + .15f,
            _ => body.center.y
        };
        return new Vector3(body.center.x, y, body.center.z - towardCamera);
    }

    void LateUpdate()
    {
        for (int i = loops.Count - 1; i >= 0; i--)
        {
            var loop = loops[i];
            if (loop.flying)
            {
                loop.elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(loop.elapsed / loop.duration);
                var at = Vector3.Lerp(loop.from, loop.to, t) + Vector3.up * (4 * loop.arc * t * (1 - t));
                var facing = Facing(loop.to - loop.from + Vector3.up * (4 * loop.arc * (1 - 2 * t)));
                if (loop.upright) facing = Facing(loop.facing);
                foreach (var emitter in loop.emitters) emitter.Place(at, facing);
                if (loop.sprite) loop.sprite.Place(at, loop.to - loop.from + Vector3.up * (4 * loop.arc * (1 - 2 * t)));
                if (loop.prop) loop.prop.transform.SetPositionAndRotation(at, facing);
                if (t >= 1) End(i);
                continue;
            }
            if (loop.aircraft)
            {
                foreach (var emitter in loop.emitters) emitter.Place(loop.aircraft.VfxPoint, Facing(loop.aircraft.Heading));
                continue;
            }
            if (!loop.unit || !loop.unit.Actor.IsAlive) { End(i); continue; }
            if (loop.skill && !Holds(loop.unit.Actor, loop.skill, loop.data))
            {
                End(i);
                Play(loop.data, SkillVFXStage.Expiration, loop.unit, Forward(loop.unit));
                continue;
            }
            foreach (var emitter in loop.emitters)
                emitter.Place(Point(loop.unit, emitter.Layer.anchor), Facing(loop.facing));
            if (loop.prop) loop.prop.transform.position = Point(loop.unit, SkillVFXAnchor.Body);
        }
        for (int i = playing.Count - 1; i >= 0; i--)
        {
            if (!playing[i].Finished) continue;
            Store(playing[i]);
            playing.RemoveAt(i);
        }
    }
}
