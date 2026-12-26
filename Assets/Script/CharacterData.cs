
using UnityEngine;

[System.Flags]
public enum SwapRanks
{
    None = 0,
    Rank1 = 1,
    Rank2 = 2,
    Rank3 = 4,
    Rank4 = 8
}

[CreateAssetMenu(fileName = "NewCharacter",
    menuName = "Combat/Character Data")]
public class CharacterData : ScriptableObject
{
    [Header("Character Info")]
    public string characterName;
    public string roleTitle;
    public bool gatherScrap => gatherScrapSkill != null;
    [System.NonSerialized] public int controllerSeat;
    // Progress of this hero's run clone. The project asset always stays at level 1.
    [System.NonSerialized] public int level = 1, xp, baseHP;
    // Skill power from blessings. Also only on the run clone.
    [System.NonSerialized] public float might = 1;
    [Tooltip("Artwork credit shown on the character selection screen.")]
    public string artistName;
    [TextArea(6, 24)] public string lore;
    [Tooltip("Full-body idle sprite for the selection screen and combat.")]
    public Sprite characterSprite;
    public Sprite actionSprite;
    [Tooltip("Character Hall card only. Positive moves the sprite up, negative moves it down (UI units).")]
    public float hallSpriteOffsetY;
    [Tooltip("Large sprite in the middle of the selection screen only. 1 = normal, higher for tiny art, lower for huge art.")]
    [Range(0.25f, 3f)] public float centreSpriteScale = 1f;
    [Tooltip("Moves the large middle sprite only (UI units). Positive X is right, positive Y is up.")]
    public Vector2 centreSpriteOffset;
    [Tooltip("Transparent space below the feet, as a fraction of sprite height in the party preview.")]
    [Range(0f, 0.4f)] public float partyFootPadding = 0.012f;
    [Tooltip("Optional portrait. Leave empty to use the character sprite.")]
    public Texture2D selectionPortrait;
    [Tooltip("Use X 0, Y 0, W 1, H 1 for a standalone portrait.")]
    public Rect portraitUV = new Rect(0, 0, 1, 1);
    [Tooltip("Vertical focus inside the cut-in portrait. 0 = top, 0.5 = middle, 1 = bottom.")]
    [Range(0f, 1f)] public float cutInFaceFromTop = .4f;

    public static bool IsOCFrame(int width,int height) =>
        (width==2560 && height==2016) || (width==2048 && height==1612);

    public static bool IsEnemyFrame(Sprite src) => src &&
        IsOCFrame((int)src.rect.width,(int)src.rect.height) &&
        Mathf.Abs(src.pixelsPerUnit - src.rect.width * (350f/2048f)) < .1f;

    // A separate UI window keeps the transparent action margins out of idle cards.
    Sprite uiFrame, frameSource;
    public Sprite DisplaySprite
    {
        get
        {
            var src = characterSprite;
            // Hero previews use the same full canvas regardless of import folder.
            if (!IsEnemyFrame(src)) return src;
            if (uiFrame && frameSource==src) return uiFrame;
            if (uiFrame) Destroy(uiFrame);
            frameSource=src;
            var r=src.rect;
            float k=r.width/2560f;
            var crop=new Rect(r.x+480*k,r.y+40*k,1600*k,1350*k);
            uiFrame=Sprite.Create(src.texture,crop,Vector2.one*.5f,src.pixelsPerUnit,0,SpriteMeshType.FullRect);
            uiFrame.hideFlags=HideFlags.HideAndDontSave;
            return uiFrame;
        }
    }
    void OnDisable()
    {
        if (!uiFrame) return;
        if (Application.isPlaying) Destroy(uiFrame);
        else DestroyImmediate(uiFrame);
    }

    [Header("Base Stats")]
    [Min(1)] public int maxHP = 100;

    [Range(0, 100)]
    public float accuracy = 90f;

    [Range(0, 100)]
    public float crit = 5f;

    [Min(0)] public int minSpeed = 1;
    [Min(0)] public int maxSpeed = 10;

    [Range(0, 100)]
    public float protection = 0f;

    [Header("Swap destinations by starting rank (1 = front)")]
    public SwapRanks fromRank1 = SwapRanks.Rank2 | SwapRanks.Rank3 | SwapRanks.Rank4;
    public SwapRanks fromRank2 = SwapRanks.Rank1 | SwapRanks.Rank3 | SwapRanks.Rank4;
    public SwapRanks fromRank3 = SwapRanks.Rank1 | SwapRanks.Rank2 | SwapRanks.Rank4;
    public SwapRanks fromRank4 = SwapRanks.Rank1 | SwapRanks.Rank2 | SwapRanks.Rank3;
    [Tooltip("Allow this character to shift one rank when an ally moves into or past their rank.")]
    public bool canBeSwappedByAlly = true;

    public bool AllowsSwap(int from, int to)
    {
        if (to < 1 || to > 4 || from == to) return false;
        SwapRanks allowed = from switch
        {
            1 => fromRank1,
            2 => fromRank2,
            3 => fromRank3,
            4 => fromRank4,
            _ => SwapRanks.None
        };
        return (allowed & (SwapRanks)(1 << (to - 1))) != 0;
    }

    [Header("Main Skills (6)")]
    public SkillData[] skills = new SkillData[6];

    [Header("Random Skills (4)")]
    public SkillData[] randomSkills = new SkillData[4];

    [Header("Special passive")]
    public SkillData grandmasterTactics;
    public SkillData gatherScrapSkill;
    public SkillData rageBaitSkill;
    [UnityEngine.Serialization.FormerlySerializedAs("activeSpecialSkill")]
    public SkillData foolsTrickSkill;
    public SkillData SpecialSkill => grandmasterTactics ? grandmasterTactics : gatherScrapSkill ? gatherScrapSkill : rageBaitSkill ? rageBaitSkill : foolsTrickSkill;

    [Header("Last Stand")]
    public SkillData lastStand;

    [Range(1, 100)]
    public float lastStandHPThreshold = 25f;

    private void OnValidate()
    {
        if (skills == null)
            skills = new SkillData[6];

        if (randomSkills == null)
            randomSkills = new SkillData[4];

        if (skills.Length != 6)
            System.Array.Resize(ref skills, 6);

        if (randomSkills.Length != 4)
            System.Array.Resize(ref randomSkills, 4);

        maxSpeed = Mathf.Max(minSpeed, maxSpeed);
    }
}
