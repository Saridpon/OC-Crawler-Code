
using UnityEngine;
using TMPro;

[RequireComponent(typeof(SpriteRenderer))]
[RequireComponent(typeof(BoxCollider))]
public class CombatUnitView : MonoBehaviour
{
    [Header("Visual")]
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private TMP_Text hpText;

    [Header("Selection")]
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color selectedColor = Color.yellow;

    public CombatActor Actor { get; private set; }
    public CombatSide Side { get; private set; }

    private CombatManager manager;
    private BoxCollider boxCollider;
    // Follows the transform at once. Collider.bounds waits for the next physics step.
    public Bounds Body => new(transform.TransformPoint(boxCollider.center), Vector3.Scale(boxCollider.size, transform.lossyScale));
    bool HeroArt => Side == CombatSide.Heroes || CrawlerRoom.Versus;
    public float BattleScale => (HeroArt ? manager.heroScale : manager.enemyScale) * growth;
    float colliderScale, appliedOffset;
    public bool IsBoss { get; set; }
    public float ExtraHeadroom { get; set; }
    public float LabelHeight => HeroArt
        ? (spriteRenderer.sprite ? manager.HeroHeight(spriteRenderer.sprite) * growth : 2.56f) - 1.28f + manager.heroYOffset + manager.allyHealthPadding
        : (2.56f + ExtraHeadroom) * BattleScale - 1.28f
            + (IsBoss ? manager.bossHealthPadding : manager.enemyHealthPadding);

    float ArtOffset(float scale) => HeroArt
        ? manager.HeroOffset(spriteRenderer.sprite, scale)
        : CombatManager.GroundOffset(scale);

    public void Initialize(
        CombatActor actor,
        CombatSide side,
        CombatManager combatManager)
    {
        foreach (var label in GetComponentsInChildren<TMP_Text>(true))
            label.enabled = false;

        Actor = actor;
        Side = side;
        manager = combatManager;

        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();

        boxCollider = GetComponent<BoxCollider>();

        spriteRenderer.sprite = actor.data.characterSprite;

        spriteRenderer.flipX = side == CombatSide.Enemies;
        foreach (var art in GetComponentsInChildren<SpriteRenderer>())
            if (art != spriteRenderer) art.enabled = false;
        if (hpText) hpText.gameObject.SetActive(false);
        origin = spriteRenderer.transform.localPosition;
        size = spriteRenderer.transform.localScale;
        previous = actor.currentHP;
        UpdateCollider();
        UpdateView();
    }

    private void UpdateCollider()
    {
        if (spriteRenderer.sprite == null)
        {
            colliderScale = BattleScale;
            appliedOffset = manager.heroYOffset;
            boxCollider.center = Vector3.zero;
            boxCollider.size = new Vector3(1.8f,2.5f,.2f);
            return;
        }

        Bounds bounds = spriteRenderer.sprite.bounds;
        colliderScale = BattleScale;
        appliedOffset = manager.heroYOffset;
        Vector3 shift = Vector3.up * ArtOffset(colliderScale);
        if (HeroArt && Mathf.Abs(bounds.size.x/bounds.size.y - 2560f/2016f)<.002f)
        {
            float height = manager.HeroHeight(spriteRenderer.sprite) * growth;
            boxCollider.center = Vector3.up * (height*.5f - 1.28f + appliedOffset);
            boxCollider.size = new Vector3(Mathf.Min(2.55f,height*.71f),height,.2f);
            return;
        }

        if (!HeroArt && CharacterData.IsEnemyFrame(spriteRenderer.sprite))
        {
            // Use the normal body area, never the transparent action margins.
            float height = (872f / 350f) * colliderScale;
            boxCollider.center = Vector3.up * (height * .5f - 1.28f);
            boxCollider.size = new Vector3(Mathf.Min(2.55f, (1236f / 350f) * colliderScale), height, .2f);
            return;
        }
        if (CharacterData.IsOCFrame((int)spriteRenderer.sprite.rect.width,(int)spriteRenderer.sprite.rect.height))
        {
            boxCollider.center = shift;
            boxCollider.size = new Vector3(1.8f*colliderScale,2.56f*colliderScale,.2f);
            return;
        }
        boxCollider.center = bounds.center * colliderScale + shift;

        boxCollider.size = new Vector3(
            Mathf.Min(bounds.size.x * colliderScale, 2.6f),
            bounds.size.y * colliderScale,
            0.2f
        );
    }

    public void UpdateView()
    {
        if (Actor == null)
            return;

        if (hpText != null)
        {
            hpText.text =
                $"{Actor.currentHP}/{Actor.MaxHP}";
        }

        if (!Actor.IsAlive)
        {
            Destroy(gameObject);
            return;
        }

        spriteRenderer.color = normalColor;
        boxCollider.enabled = Actor.IsAlive;
    }

    public SpriteRenderer Artwork => spriteRenderer;

    public void Pose(Sprite frame)
    {
        spriteRenderer.flipX = false;
        spriteRenderer.sprite = frame;
        UpdateCollider();
    }

    // Darkens a unit that the chosen skill cannot reach.
    public bool Dimmed { get; set; }

    public void SetSelected(bool selected)
    {
        if (Actor == null || !Actor.IsAlive)
            return;

        active = selected;
    }

    Vector3 origin, size;
    bool active;
    float attack, impact;
    int previous, delta;
    public SkillData ActionSkill { get; set; }
    Sprite idleArt;
    bool acting;

    public void AttackMotion()
    {
        attack = .36f;
        ShowAction();
    }

    public void ShowAction() => ShowAction(ActionSkill && ActionSkill.actionSprite
        ? ActionSkill.actionSprite
        : Actor.data.actionSprite);

    // The action sprite stays until EndAction, which runs once the whole skill has played.
    public void ShowAction(Sprite frame)
    {
        if (!frame) return;
        if (!acting) idleArt = spriteRenderer.sprite;
        acting = true;
        spriteRenderer.sprite = frame;
        UpdateCollider();
    }

    public void EndAction()
    {
        if (!acting) return;
        acting = false;
        spriteRenderer.sprite = idleArt;
        UpdateCollider();
    }
    const float SidestepTime = .32f;
    float sidestep;
    public void Sidestep() => sidestep = SidestepTime;
    // Grow lasts until the unit is gone. Swell is one short breath.
    float growth = 1, grownTo = 1, growRate, swell, swellSize;
    const float SwellTime = .5f;
    public void Grow(float scale, float seconds)
    {
        grownTo = scale;
        growRate = Mathf.Abs(scale-growth) / Mathf.Max(.01f,seconds);
    }
    public void Swell(float scale)
    {
        swellSize = scale - 1;
        swell = SwellTime;
    }
    public int Change => delta;
    public bool React()
    {
        int change = Actor.currentHP - previous;
        previous = Actor.currentHP;
        // A miss must not recolour the flash of the hit before it.
        if (change == 0) return false;
        delta = change;
        impact = .4f;
        return true;
    }

    [SerializeField, Range(0f,1f)] float evasionOpacity = .55f;

    void LateUpdate()
    {
        if (Actor == null) return;
        attack = Mathf.Max(0, attack-Time.deltaTime);
        impact = Mathf.Max(0, impact-Time.deltaTime);
        sidestep = Mathf.Max(0, sidestep-Time.deltaTime);
        swell = Mathf.Max(0, swell-Time.deltaTime);
        growth = Mathf.MoveTowards(growth,grownTo,growRate*Time.deltaTime);
        float slip = Mathf.Sin(sidestep/SidestepTime*Mathf.PI);
        float recoil = Mathf.Sin(impact/.4f*Mathf.PI);
        var tint = active ? Color.Lerp(normalColor,selectedColor,.22f) : normalColor;
        var color = Color.Lerp(tint,delta<0 ? new Color(1,.22f,.27f) : Color.green,recoil*.85f);
        if (Dimmed) color = Color.Lerp(color,new Color(.1f,.07f,.16f,color.a),.6f);
        if (Actor.HasEvasion) color.a *= evasionOpacity;
        spriteRenderer.color = color;
        if (spriteRenderer.transform == transform) return;
        float wave = Mathf.Sin(Time.time*2.85f+(GetInstanceID()%97))*.023f;
        float thrust = Mathf.Sin(attack/.36f*Mathf.PI);
        float dir = Side == CombatSide.Heroes ? 1 : -1;
        float stretch = wave-.065f*thrust-.08f*recoil;
        var art = spriteRenderer.transform;
        float scale = BattleScale;
        if (!Mathf.Approximately(colliderScale,scale) || appliedOffset!=manager.heroYOffset) UpdateCollider();
        scale *= 1 + swellSize*Mathf.Sin(swell/SwellTime*Mathf.PI);
        art.localScale = Vector3.Scale(size*scale,new Vector3(1-stretch*.48f,1+stretch,1));
        art.localPosition = origin + new Vector3(dir*(.64f*thrust-.75f*slip-(delta<0 ? .28f*recoil : 0)),ArtOffset(scale*(1+stretch))+.12f*thrust,growth-1); // A grown sprite stands behind its neighbours.
        art.localRotation = Quaternion.Euler(0,0,dir*(7*recoil-8*thrust));
    }

    public void OnClicked()
    {
        if (manager != null && Actor != null && Actor.IsAlive)
            manager.OnUnitClicked(this);
    }
}

