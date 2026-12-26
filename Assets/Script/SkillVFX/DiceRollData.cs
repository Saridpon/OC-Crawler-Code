using UnityEngine;

// Look, timing and sound of rolled four-sided dice. Presentation only, the numbers are decided before the dice appear.
[CreateAssetMenu(fileName = "NewDiceRoll", menuName = "Combat/Dice Roll")]
public class DiceRollData : ScriptableObject
{
    [Header("Meshes")]
    [Tooltip("A tetrahedron like D4: its four faces carry the numbers.")]
    public Mesh die;
    [Tooltip("Numbers 1, 2, 3 and 4.")]
    public Mesh[] digits = new Mesh[4];
    [Tooltip("What the dice combine into on Lucky Seven.")]
    public Mesh seven;
    public Material dieMaterial, digitMaterial;

    [Header("Colours")]
    public Color dieColor = new(.36f, .13f, .68f);
    public Color digitColor = new(1, .84f, .35f);
    [Tooltip("Dice that made the event.")]
    public Color luckColor = new(1, .72f, .2f), chaosColor = new(.72f, .3f, 1);
    [Tooltip("Dice that did not count, and all dice when nothing happens.")]
    public Color dullColor = new(.24f, .2f, .32f);
    [Range(0, 4)] public float glow = 1.1f;

    [Header("Place and size (world units)")]
    [Tooltip("From the middle of the battlefield. Negative Z is closer to the camera.")]
    public Vector3 offset = new(0, -2.4f, -6);
    [Min(.1f)] public float size = .85f;
    [Min(0)] public float spacing = 1.4f;
    [Tooltip("Size of the 7.")]
    [Min(.1f)] public float sevenSize = 1.6f;
    [Tooltip("Turns the resting dice a little so that they look solid.")]
    public Vector2 tilt = new(12, 20);
    public int sortingOrder = 60;

    [Header("Motion (seconds)")]
    [Min(0)] public float appearTime = .1f;
    [Min(.05f)] public float tumbleTime = .5f;
    [Tooltip("Each die lands this much later than the one before.")]
    [Min(0)] public float stagger = .08f;
    [Tooltip("Time to read the numbers before the event is marked.")]
    [Min(0)] public float revealTime = .14f;
    [Min(0)] public float highlightTime = .3f;
    [Min(.05f)] public float leaveTime = .35f;
    [Tooltip("Turns made while tumbling.")]
    [Min(0)] public float spins = 3;
    [Min(0)] public float throwHeight = 1.4f;
    [Tooltip("Sideways distance covered while tumbling.")]
    public float throwDistance = 3;

    [Header("Sounds (optional)")]
    public AudioClip rollSound;
    public AudioClip landSound, highlightSound;
    [Range(0, 1)] public float volume = .8f;

    public float RollTime => appearTime + tumbleTime + stagger * 2 + revealTime;
}
