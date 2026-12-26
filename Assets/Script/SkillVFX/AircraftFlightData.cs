using UnityEngine;

public enum FlightPath
{
    [Tooltip("Crosses the screen without stopping.")] Flyby,
    [Tooltip("Slows down above the target, waits, then speeds up.")] Hover,
    [Tooltip("Circles above the target before leaving.")] Circle
}

public enum FlightDirection { [Tooltip("Toward the other team.")] Auto, LeftToRight, RightToLeft }

// One flight of a PNG aircraft and what it drops or fires. Presentation only.
[CreateAssetMenu(fileName = "NewAircraftFlight", menuName = "Combat/Aircraft Flight")]
public class AircraftFlightData : ScriptableObject
{
    [Header("Aircraft")]
    [Tooltip("Transparent PNG shown during the skill. Separate from the hero's Character Sprite. While empty, only the effects show.")]
    public Sprite aircraftSprite;
    [Tooltip("Turn on when the nose of the PNG points left.")]
    public bool spriteFacesLeft;
    [Tooltip("Width of the whole PNG in world units, empty margin included. Lower it for a tightly cropped PNG. The proportions stay.")]
    [Min(.1f)] public float aircraftScale = 6.15f;
    [Tooltip("Extra angle in degrees. Positive lifts the nose.")]
    [Range(-180, 180)] public float rotation;
    public string sortingLayer = "Default";
    [Tooltip("Battle particles use 50. A lower number stays behind them.")]
    public int sortingOrder = 45;

    [Header("Flight")]
    public FlightPath path;
    public FlightDirection direction;
    [Tooltip("Seconds from entry to exit at Flight Speed 1.")]
    [Min(.1f)] public float animationDuration = 2;
    [Tooltip("Speed of the whole skill, including drops and shots. 2 is twice as fast.")]
    [Range(.25f, 4)] public float flightSpeed = 1;
    [Tooltip("Progress along the path over time. A steeper part is faster.")]
    public AnimationCurve animationCurve = AnimationCurve.Linear(0, 0, 1, 1);
    [Tooltip("Part of the flight at which it reaches the target.")]
    [Range(.05f, .95f)] public float arriveAt = .45f;
    [Tooltip("Hover and Circle: part of the flight at which it leaves the target.")]
    [Range(.05f, .95f)] public float leaveAt = .65f;
    [Tooltip("Part of the flight at which it drops, fires or scans.")]
    [Range(0, .95f)] public float releaseAt = .45f;
    [Tooltip("Largest tilt while climbing, diving and turning, in degrees.")]
    [Range(0, 45)] public float bankAngle = 12;
    [Min(.1f)] public float circleRadius = 1.6f;
    [Min(1)] public int circles = 1;

    [Header("Positions in world units (X is forward along the flight)")]
    [Tooltip("Height above the target.")]
    public float flightHeight = 3.4f;
    [Tooltip("Moved from the point above the target.")]
    public Vector2 targetPosition;
    [Tooltip("Moved from just outside the screen edge.")]
    public Vector2 entryPosition;
    [Tooltip("Moved from just outside the opposite screen edge.")]
    public Vector2 exitPosition;

    [Header("Spawn points (from the centre of the PNG, 0.5 is its edge)")]
    public Vector2 projectileSpawnPoint = new(0, -.21f);
    [Tooltip("Where the Aircraft stage of the Skill VFX follows, such as an engine trail.")]
    public Vector2 vfxSpawnPoint = new(-.26f, -.13f);

    [Header("Drop or projectile")]
    [Tooltip("Optional PNG with its nose to the right. Low-poly drops use the Projectile stage of the Skill VFX.")]
    public Sprite projectileSprite;
    [Tooltip("Width in world units.")]
    [Min(.01f)] public float projectileScale = .8f;
    [Tooltip("Seconds the trail stays visible. 0 for no trail.")]
    [Min(0)] public float trailTime;
    [Min(0)] public float trailWidth = .12f;
    public Gradient trailColor = new();
    [Tooltip("The drop stays upright, such as a crate under a parachute.")]
    public bool keepUpright;
    public SkillVFXAnchor landingAnchor;
    public Vector3 landingOffset;

    [Header("Sound")]
    public AudioClip sound;
    [Range(0, 1)] public float volume = .8f;

    public float Duration => animationDuration / flightSpeed;

    // Seconds until the aircraft has covered this part of the path.
    public float TimeOf(float part)
    {
        const int steps = 100;
        for (int i = 0; i <= steps; i++)
            if (animationCurve.Evaluate(i / (float)steps) >= part) return Duration * i / steps;
        return Duration;
    }

    void OnValidate() => leaveAt = Mathf.Max(leaveAt, arriveAt);
}
