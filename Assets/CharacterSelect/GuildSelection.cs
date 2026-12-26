using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public sealed class ExpeditionRoster
{
    private readonly CharacterData[] ranks = new CharacterData[4];
    public CharacterData At(int rank) => rank >= 1 && rank <= 4 ? ranks[rank-1] : null;
    public int RankOf(CharacterData member) => member == null ? 0 : Array.IndexOf(ranks, member)+1;
    public int FreeRank => Array.IndexOf(ranks, null)+1;
    public void Remove(int rank)
    {
        if (rank >= 1 && rank <= 4) ranks[rank-1] = null;
    }
    public void Place(CharacterData member, int rank)
    {
        if (member == null || rank < 1 || rank > 4) return;
        int previous = RankOf(member);
        if (previous > 0) ranks[previous-1] = At(rank);
        ranks[rank-1] = member;
    }
    public CharacterData[] Snapshot() => FreeRank == 0 ? (CharacterData[])ranks.Clone() : null;
}

public partial class GuildSelection : MonoBehaviour
{
    [Header("Character Hall")]
    public CharacterDatabase database;
    public Transform heroGrid;
    public GuildCard hallCardPrefab;

    public RawImage preview, ghost;
    public Text title, stats, hint;
    public Text artistCredit;
    public Button depart;
    [Header("Optional controls")]
    public Text roleTitle, actionLabel;
    public Button action;
    public string battleScene = "SampleScene";
    [Header("Ability preview")]
    public Image idlePreview;
    public Image whiteSilhouette, blackSilhouette;
    public Text skillTitle, skillEffect, skillRanks;
    public Button[] skillButtons;
    [Header("Lore tooltip")]
    [Min(0)] public float loreDelay = 0.6f;
    public Font loreFont;
    public Sprite loreFrame;
    private GuildLorePanel lorePanel;
    private Font generatedFont;
    private CharacterData displayed;
    private GuildCard[] cards;
    private GuildCard selected;
    private readonly ExpeditionRoster roster = new();
    private static CharacterData[] pending;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetParty() => pending = null;

    public static CharacterData[] TakeParty()
    {
        var result = pending;
        pending = null;
        return result;
    }

    void PopulateHall()
    {
        if (!database || !heroGrid || !hallCardPrefab) return;
        // Reuse the scene cards so the hall remains editable before entering Play Mode.
        var existing = heroGrid.GetComponentsInChildren<GuildCard>(true);
        int index = 0;
        foreach (var data in database.Members())
        {
            var card = index < existing.Length ? existing[index] : Instantiate(hallCardPrefab, heroGrid);
            card.character = data;
            card.name = "Card - " + data.characterName;
            card.gameObject.SetActive(true);
            index++;
        }
        for (; index < existing.Length; index++)
            existing[index].gameObject.SetActive(false);
    }

    void Start()
    {
        PopulateHall();
        cards = GetComponentsInChildren<GuildCard>();
        ghost.gameObject.SetActive(false);
        var canvas = GetComponentInParent<Canvas>();
        if (canvas)
        {
            if (!loreFont)
                generatedFont = Font.CreateDynamicFontFromOSFont(
                    new[] { "Tahoma", "Noto Sans Thai", "Thonburi", "Leelawadee UI", "Arial" }, 19);
            lorePanel = new GuildLorePanel(canvas.rootCanvas, loreFrame, loreFont ? loreFont : generatedFont ? generatedFont : title.font);
            foreach (var card in cards)
                card.gameObject.AddComponent<GuildLoreHover>().Bind(lorePanel,
                    () => card.rank == 0 ? card.character : roster.At(card.rank));
            foreach (var image in new Graphic[] { preview, idlePreview })
            {
                if (!image) continue;
                image.raycastTarget = true;
                var hover = image.gameObject.AddComponent<GuildLoreHover>();
                if (image == idlePreview) hover.HitBounds = idlePreview.rectTransform.parent as RectTransform;
                hover.Bind(lorePanel, () => displayed);
            }
        }
        foreach (var card in cards)
        {
            card.BindHallPortrait();
            if (card.rank == 0 && card.character && !selected) selected = card;
        }
        if (skillButtons.Length == 7)
        {
            var tactics = Instantiate(skillButtons[6],skillButtons[6].transform.parent);
            tactics.name = "Special Passive";
            System.Array.Resize(ref skillButtons,8);
            skillButtons[7] = tactics;
        }
        SetupFeedback();
        for (int i = 0; i < skillButtons.Length; i++)
        {
            int index = i;
            skillButtons[i].onClick.AddListener(() => { pinned = index; ShowAbility(index); });
        }
        if (action) action.onClick.AddListener(Toggle);
        depart.onClick.AddListener(Depart);
        Refresh();
    }

    void LateUpdate()
    {
        AnimateHall();
        if (!leaving) lorePanel?.Tick(loreDelay, ghost && ghost.gameObject.activeSelf);
    }
    void OnDisable() => lorePanel?.Hide();
    void OnDestroy()
    {
        if (generatedFont) Destroy(generatedFont);
    }

    GuildCard FindCard(CharacterData data) =>
        Array.Find(cards, c => c.rank == 0 && c.character == data);

    public bool Inspect(GuildCard card)
    {
        var choice = card.rank == 0 ? card : FindCard(roster.At(card.rank));
        if (leaving || !choice || !choice.character) return false;
        selected = choice;
        Refresh();
        return true;
    }

    public void Place(GuildCard card, int rank)
    {
        if (rank < 1 || rank > 4 || !Inspect(card)) return;
        roster.Place(selected.character, rank);
        Sfx.Play(Cue.Drop);
        Refresh();
    }

    public void Remove(int rank)
    {
        if (leaving) return;
        roster.Remove(rank);
        Sfx.Play(Cue.Drop);
        Refresh();
    }

    void Toggle()
    {
        if (!selected) return;
        int rank = roster.RankOf(selected.character);
        if (rank > 0) Remove(rank);
        else Place(selected, roster.FreeRank);
    }

    static void CopyArt(RawImage target, GuildCard card)
    {
        var data = card ? card.character : null;
        target.enabled = data && (data.selectionPortrait || data.DisplaySprite);
        if (!target.enabled) return;
        if (data.selectionPortrait)
        {
            target.texture = data.selectionPortrait;
            target.uvRect = data.portraitUV;
            return;
        }
        var sprite = data.DisplaySprite;
        var rect = sprite.rect;
        var texture = sprite.texture;
        target.texture = texture;
        target.uvRect = new Rect(rect.x / texture.width, rect.y / texture.height,
            rect.width / texture.width, rect.height / texture.height);
    }

    public void Ghost(bool show, Vector2 point)
    {
        if (show) lorePanel?.Hide();
        else UpdateHint();
        ghost.gameObject.SetActive(show);
        if (!show) return;
        CopyArt(ghost, selected);
        ghost.transform.SetAsLastSibling();
        ghost.transform.position = point;
        if (show) DragHint(point);
    }

    void SetIdleSprite(Sprite sprite)
    {
        SetLayer(idlePreview);
        SetLayer(whiteSilhouette);
        SetLayer(blackSilhouette);

        void SetLayer(Image layer)
        {
            if (!layer) return;
            layer.sprite = sprite;
            layer.enabled = sprite != null;
        }
    }

    void Refresh()
    {
        foreach (var card in cards)
        {
            if (card.rank == 0)
            {
                if (!card.character) continue;
                int rank = roster.RankOf(card.character);
                badges[card].text = rank > 0 ? rank.ToString() : "";
                badges[card].transform.parent.gameObject.SetActive(rank > 0);
                card.frame.color = card == selected ? Color.white :
                    rank > 0 ? new Color(.94f,.66f,1f) : new Color(.58f,.47f,.75f);
            }
            else
            {
                var member = roster.At(card.rank);
                if (member && occupants[card.rank-1] != member) landed[card.rank-1] = Time.unscaledTime;
                occupants[card.rank-1] = member;
                card.ShowPartyMember(member);
            }
        }
        depart.interactable = roster.FreeRank == 0;
        UpdateHint();
        if (action) action.interactable = selected && (roster.FreeRank > 0 || roster.RankOf(selected.character) > 0);
        if (!selected)
        {
            preview.enabled = false;
            SetIdleSprite(null);
            title.text = "No heroes";
            if (artistCredit) artistCredit.text = "";
            stats.text = "";
            if (roleTitle) roleTitle.transform.parent.gameObject.SetActive(false);
            hint.text = "Add characters to the Character Database";
            foreach (var button in skillButtons) button.gameObject.SetActive(false);
            ShowAbility(-1);
            return;
        }
        var data = selected.character;
        CopyArt(preview, selected);
        title.resizeTextMinSize = 16;
        title.text = data.characterName.ToUpperInvariant();
        if (roleTitle)
        {
            roleTitle.text = (data.roleTitle ?? "").Trim().ToUpperInvariant();
            roleTitle.transform.parent.gameObject.SetActive(roleTitle.text.Length > 0);
        }
        stats.text = $"HP   {data.maxHP}      SPD   {data.minSpeed}-{data.maxSpeed}\nACC   {data.accuracy:0}%      CRIT   {data.crit:0}%";
        if (displayed != data)
        {
            displayed = data;
            if (artistCredit)
            {
                string credit = string.IsNullOrWhiteSpace(data.artistName) ? "-" : data.artistName.Trim();
                artistCredit.font = DungeonType.ForText(credit, loreFont ? loreFont : generatedFont ? generatedFont : title.font);
                artistCredit.text = credit;
            }
            reveal = Time.unscaledTime;
            SetIdleSprite(data.DisplaySprite);
            int first = -1;
            LayoutAbilities(data.SpecialSkill);
            for (int i = 0; i < skillButtons.Length; i++)
            {
                var skill = Ability(i);
                var icon = skillButtons[i].transform.GetChild(0).GetComponent<Image>();
                icon.sprite = skill ? skill.skillIcon : null;
                icon.enabled = icon.sprite != null;
                var fallback = skillButtons[i].transform.Find("Skill name")?.GetComponent<Text>();
                if (!fallback && skill && !icon.sprite)
                {
                    fallback = new GameObject("Skill name",typeof(RectTransform)).AddComponent<Text>();
                    fallback.transform.SetParent(skillButtons[i].transform,false);
                    var rect = fallback.rectTransform;
                    rect.anchorMin = Vector2.zero;
                    rect.anchorMax = Vector2.one;
                    rect.sizeDelta = new Vector2(-4,-4);
                    fallback.font = Resources.Load<Font>("Fonts/OCCrawler");
                    fallback.alignment = TextAnchor.MiddleCenter;
                    fallback.resizeTextForBestFit = true;
                    fallback.resizeTextMinSize = 8;
                    fallback.resizeTextMaxSize = 15;
                    fallback.raycastTarget = false;
                }
                if (fallback) fallback.text = skill && !icon.sprite ? (i==6 ? "Last Stand" : skill.skillName) : "";
                skillButtons[i].interactable = skill != null;
                if (skill && first < 0) first = i;
            }
            pinned = data.SpecialSkill && skillButtons.Length == 8 ? 7 : first;
            ShowAbility(pinned);
        }
        if (actionLabel) actionLabel.text = roster.RankOf(data) > 0 ? "REMOVE" : "ADD TO PARTY";
    }

    void LayoutAbilities(bool tactics)
    {
        if (skillButtons.Length != 8) return;
        skillButtons[7].gameObject.SetActive(tactics);
        for (int i = 0; i < skillButtons.Length; i++)
        {
            var rect = (RectTransform)skillButtons[i].transform;
            var pos = rect.anchoredPosition;
            // Keep Last Stand on the right, with the passive immediately before it.
            int slot = tactics && i >= 6 ? 13 - i : i;
            pos.x = tactics ? (slot - 3.5f) * 48 : (slot - 3) * 55;
            rect.anchoredPosition = pos;
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,tactics ? 45 : 52);
        }
    }

    SkillData Ability(int index)
    {
        if (index < 0) return null;
        if (index == 6) return displayed.lastStand;
        if (index == 7) return displayed.SpecialSkill;
        return index < displayed.skills.Length ? displayed.skills[index] : null;
    }

    static string Ranks(bool[] mask)
    {
        string ranks = "";
        for (int i = 0; i < mask.Length; i++)
            if (mask[i]) ranks += " " + (i+1);
        return ranks;
    }

    void ShowAbility(int index)
    {
        var skill = Ability(index);
        for (int i = 0; i < skillButtons.Length; i++)
            skillButtons[i].targetGraphic.color = i == index ? Color.white
                : i == 6 ? new Color(.85f,.62f,1f) : new Color(.59f,.48f,.77f);
        if (!skill)
        {
            skillTitle.text = "No skills";
            skillEffect.text = skillRanks.text = "";
            return;
        }
        skillTitle.text = skill.skillName.ToUpperInvariant();
        if (index == 7)
        {
            skillEffect.text = displayed.grandmasterTactics ? GrandmasterTactics.Description(skill) : skill.EffectText();
            ParagraphView.Show(skillEffect);
            skillRanks.text = displayed.grandmasterTactics ? GrandmasterTactics.Guide : "SPECIAL PASSIVE   /   Always active";
            return;
        }
        if (displayed.grandmasterTactics && index < 6)
            skillTitle.text = (GrandmasterTactics.Style(skill) == CombatStyle.Melee ? "M   /   " : "R   /   ") + skillTitle.text;
        skillEffect.text = skill.EffectText();
        ParagraphView.Show(skillEffect);
        skillRanks.text = RankText(skill,index == 6 ? displayed.lastStandHPThreshold : 0);
    }

    // The multiplayer lobby shows the same line.
    public static string RankText(SkillData skill,float hpGate)
    {
        if (skill.IsPassive) return "PASSIVE   /   Random draw";
        string target = skill.SpecialTargets != null ? skill.SpecialTargets : skill.pattern == SkillPattern.Meltdown ? "All enemies" :
            skill.pattern == SkillPattern.Napalm ? "Target + behind" : skill.iron == IronSkill.CleanUp ? "AOE 1 / 1-2 / 1-3" :
            skill.iron == IronSkill.Sanctuary ? "Party" :
            skill.pattern == SkillPattern.AllEnemies ? "AOE" + Ranks(skill.targetPositions) : skill.targetSide == SkillTargetSide.Self ? "Self" :
            skill.targetSide + Ranks(skill.targetPositions);
        string interval = skill.BattleLimit > 0 ? skill.Interval : skill.cooldown == 0 ? "No cooldown" : $"Cooldown {skill.cooldown}";
        string gate = hpGate > 0 ? $"   /   HP <= {hpGate}%" : "";
        return $"From{Ranks(skill.usablePositions)}   /   {target}\n{interval}{gate}";
    }

    void Depart()
    {
        if (leaving || ghost.gameObject.activeSelf) return;
        var team = roster.Snapshot();
        if (team == null) return;
        if (!Application.CanStreamedLevelBeLoaded(battleScene))
        {
            hint.text = "Enable " + battleScene + " in Build Profiles";
            return;
        }
        Sfx.Play(Cue.Ready);
        StartCoroutine(LeaveHall(team));
    }
}
