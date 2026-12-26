using UnityEngine;

// Tumbling dice that land on given numbers, then remove themselves. Presentation only and free of random draws.
public class DiceRoll : MonoBehaviour
{
    // Corners of the D4 mesh. The face with number n+1 lies opposite corner n.
    public static readonly Vector3[] Corners = {
        new Vector3(1, 1, 1).normalized, new Vector3(1, -1, -1).normalized,
        new Vector3(-1, 1, -1).normalized, new Vector3(-1, -1, 1).normalized };
    public static Quaternion Face(int n) => Quaternion.LookRotation(-Corners[n], Corners[(n + 1) % 4]);

    class Die
    {
        public Transform body;
        public Renderer shell;
        public readonly Renderer[] digits = new Renderer[4];
        public int number;
        public bool landed;
    }

    static readonly int Tint = Shader.PropertyToID("_BaseColor"), Glow = Shader.PropertyToID("_Glow");
    DiceRollData data;
    Die[] dice;
    Renderer seven;
    TrickEvent? marked;
    float elapsed, markedAt, leftAt = -1;
    MaterialPropertyBlock paint;

    public void Begin(DiceRollData look, int[] numbers)
    {
        data = look;
        paint = new MaterialPropertyBlock();
        dice = new Die[numbers.Length];
        for (int i = 0; i < dice.Length; i++)
        {
            var die = dice[i] = new Die { number = numbers[i] - 1 };
            die.shell = Part(data.die, data.dieMaterial, transform);
            die.body = die.shell.transform;
            for (int n = 0; n < 4; n++)
            {
                die.digits[n] = Part(data.digits[n], data.digitMaterial, die.body);
                die.digits[n].transform.localRotation = Face(n);
                die.digits[n].transform.localPosition = -Corners[n] / 3; // The face centre of a unit tetrahedron.
                die.digits[n].transform.localScale = Vector3.one * .78f;
            }
        }
        Play(data.rollSound);
        LateUpdate();
    }

    Renderer Part(Mesh mesh, Material material, Transform parent)
    {
        var part = new GameObject(mesh ? mesh.name : "Part", typeof(MeshFilter), typeof(MeshRenderer));
        part.transform.SetParent(parent, false);
        part.GetComponent<MeshFilter>().sharedMesh = mesh;
        var view = part.GetComponent<MeshRenderer>();
        view.sharedMaterial = material;
        view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        view.sortingOrder = data.sortingOrder;
        return view;
    }

    void Play(AudioClip clip) => Sfx.Play(clip, data.volume);

    public void Highlight(TrickEvent result)
    {
        marked = result;
        markedAt = elapsed;
        if (result == TrickEvent.LuckySeven && data.seven) seven = Part(data.seven, data.digitMaterial, transform);
        if (result != TrickEvent.Nothing) Play(data.highlightSound);
    }

    public void Leave() => leftAt = elapsed;

    // The pair for Double Trouble, every die for the other events, none for Nothing.
    bool Counts(Die die)
    {
        if (marked != TrickEvent.DoubleTrouble) return marked != TrickEvent.Nothing;
        int same = 0;
        foreach (var other in dice) if (other.number == die.number) same++;
        return same > 1;
    }

    void Paint(Renderer part, Color color, float glow)
    {
        paint.SetColor(Tint, color);
        paint.SetFloat(Glow, glow);
        part.SetPropertyBlock(paint);
    }

    void LateUpdate()
    {
        elapsed += Time.deltaTime;
        float gone = leftAt < 0 ? 0 : (elapsed - leftAt) / data.leaveTime;
        if (gone >= 1) { Destroy(gameObject); return; }
        float mark = marked == null ? 0 : Mathf.Clamp01((elapsed - markedAt) / Mathf.Max(.05f, data.highlightTime));
        float join = seven ? Mathf.SmoothStep(0, 1, mark) : 0;
        bool chaos = marked is TrickEvent.ChaosJackpot or TrickEvent.DoubleTrouble;
        float pulse = .75f + .25f * Mathf.Sin(elapsed * 14);

        for (int i = 0; i < dice.Length; i++)
        {
            var die = dice[i];
            float t = Mathf.Clamp01((elapsed - data.appearTime - data.stagger * i) / data.tumbleTime);
            float left = 1 - t;
            // Two bounces that get lower.
            float height = data.throwHeight * left * Mathf.Abs(Mathf.Cos(t * Mathf.PI * 2.5f));
            var rest = new Vector3((i - (dice.Length - 1) * .5f) * data.spacing, 0, 0);
            die.body.localPosition = Vector3.Lerp(rest + new Vector3(-data.throwDistance * left, height, 0), Vector3.zero, join);

            // The winning face looks at the camera, which looks along Z.
            var shown = Quaternion.Euler(data.tilt.x, data.tilt.y, 0) * Quaternion.LookRotation(Vector3.back) * Quaternion.Inverse(Face(die.number));
            var axis = new Vector3(1, .6f + .5f * i, -.8f + .7f * i).normalized;
            die.body.localRotation = Quaternion.AngleAxis(360 * data.spins * left * left, axis) * shown;

            bool counts = marked != null && Counts(die);
            if (t >= 1 && !die.landed)
            {
                die.landed = true;
                Play(data.landSound);
            }
            float since = elapsed - data.appearTime - data.stagger * i - data.tumbleTime;
            float pop = die.landed ? .22f * Mathf.Max(0, 1 - since / .2f) : 0;
            float scale = Mathf.Clamp01(elapsed / Mathf.Max(.01f, data.appearTime)) * (1 + pop + (counts ? .15f * mark : 0)) * (1 - join) * (1 - gone);
            die.body.localScale = Vector3.one * (data.size * scale);

            var color = marked == null ? data.dieColor : Color.Lerp(data.dieColor, counts ? chaos ? data.chaosColor : data.luckColor : data.dullColor, mark);
            Paint(die.shell, color, counts ? data.glow * mark * pulse : 0);
            for (int n = 0; n < 4; n++)
            {
                // Only the result stays readable once the die has landed.
                die.digits[n].enabled = !die.landed || n == die.number;
                bool dark = counts && !chaos;
                Paint(die.digits[n], dark ? Color.Lerp(data.digitColor, new Color(.2f, .05f, .3f), mark) :
                    marked != null && !counts ? Color.Lerp(data.digitColor, Color.gray, mark) : data.digitColor, dark ? 0 : .5f);
            }
        }
        if (!seven) return;
        float grow = Mathf.Clamp01((mark - .45f) / .55f);
        seven.transform.localRotation = Quaternion.Euler(0, 180 + 360 * (1 - grow), 0);
        seven.transform.localScale = Vector3.one * (data.sevenSize * grow * (1 + .25f * Mathf.Sin(grow * Mathf.PI)) * (1 - gone));
        Paint(seven, data.luckColor, data.glow * pulse);
    }
}
