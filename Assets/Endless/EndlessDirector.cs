using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

public class EndlessDirector : MonoBehaviour
{
    Descent path;
    // Party clones survive encounter rebuilds and rank changes.
    readonly Dictionary<CharacterData,SkillData[]> loadouts = new();
    readonly Dictionary<CharacterData,int> hp = new();
    readonly Dictionary<CharacterData,int> lastStandCooldowns = new();
    readonly Dictionary<CharacterData,Monster> foes = new();
    readonly Dictionary<CombatActor,int> turns = new();
    readonly List<CharacterData> party = new();
    CombatManager combat;
    EndlessData rules;
    ExpeditionStage stage;
    float Threat => 1 + path.Wins * rules.enemyGrowth;

    public void Begin(CombatManager manager, EndlessData data, CharacterData[] selection)
    {
        path = new Descent(new System.Random(CrawlerRoom.Seed));
        combat = manager;
        rules = data;
        foreach (var hero in selection.Where(h => h)) Join(hero);
        stage = gameObject.AddComponent<ExpeditionStage>();
        stage.Build(data);
        StartCoroutine(Play());
    }

    void Join(CharacterData source)
    {
        var hero = Instantiate(source);
        if (CrawlerRoom.Playing) hero.controllerSeat = path.Wins == 0 ? CrawlerRoom.Current.Owner(party.Count+1) :
            CrawlerRoom.Current.RecruitSeat(party.Select(h => h.controllerSeat));
        hero.baseHP = hero.maxHP;
        party.Add(hero);
        loadouts[hero] = CombatActor.DrawSkills(hero);
        hp[hero] = hero.maxHP;
    }
    void Recover(int percent)
    {
        foreach (var h in party)
            hp[h] = Mathf.Min(h.maxHP, hp[h] + Mathf.CeilToInt(h.maxHP * percent / 100f));
    }

    void Toughen(CharacterData h)
    {
        int max = Mathf.CeilToInt(h.baseHP * (1 + rules.hpGrowth * (h.level-1)));
        hp[h] += max - h.maxHP;
        h.maxHP = max;
    }

    void GainXP(int amount)
    {
        bool levelled = false;
        foreach (var h in party)
        {
            h.xp += amount;
            while (h.level < rules.maxLevel && h.xp >= rules.XPToNext(h.level))
            {
                h.xp -= rules.XPToNext(h.level);
                h.level++;
                Toughen(h);
                levelled = true;
            }
        }
        if (levelled) Sfx.Play(Cue.LevelUp);
    }

    public string Progress(CharacterData hero) => $"Lv {hero.level}   " +
        (hero.level < rules.maxLevel ? $"XP {hero.xp}/{rules.XPToNext(hero.level)}" : "MAX");

    CharacterData Summon(Monster m)
    {
        var enemy = ScriptableObject.CreateInstance<CharacterData>();
        enemy.characterName = m.name;
        enemy.characterSprite = m.idle;
        enemy.maxHP = Mathf.CeilToInt(m.health * Threat);
        foes.Add(enemy,m);
        return enemy;
    }

    IEnumerator Play()
    {
        combat.Curtain(true);
        while (party.Count > 0)
        {
            bool boss = path.IsBoss;
            var pool = (boss ? rules.bosses : rules.encounters).Where(rules.Valid).ToArray();
            if (pool.Length == 0)
            {
                yield return stage.Choose("Missing formation", "Check the rank names in EndlessRun.", new[]{"Return"});
                break;
            }
            var group = path.Draw(pool);
            var lineup = new List<CharacterData>();
            foreach (string id in group.ranks) lineup.Add(Summon(rules.monsters.First(f => f.name == id)));
            grave.Clear();
            revivals = 0;
            lastRevival = -99;
            string title = (boss ? "Boss   /   " : "") + group.name;
            combat.StageEncounter(party.ToArray(),lineup.ToArray());
            if (path.Wins == 0)
                yield return stage.Walk(party, "Endless Descent", "The gate seals behind you. Only the lanterns know the way down.", 3.6f);
            else
                yield return stage.Walk(party,title,$"Depth {path.Wins+1}    /    " + string.Join("     ",party.Select(h => $"{h.characterName} Lv {h.level}")),2.1f);
            currentHeading = $"Depth {path.Wins+1}    /    {title}";
            stage.Hud(currentHeading);
            combat.BeginEncounter();
            while (!combat.Finished) yield return null;
            yield return new WaitForSeconds(.85f);
            var alive = combat.Survivors;
            if (alive.Count > 0) yield return combat.ExitMarch();
            combat.Curtain(true);
            foreach (var h in party)
                if (!alive.Any(a => a.data == h)) { hp.Remove(h); loadouts.Remove(h); Destroy(h); }
            party.Clear();
            lastStandCooldowns.Clear();
            foreach (var a in alive)
            {
                party.Add(a.data);
                hp[a.data] = a.RestingHP;
                if (a.data.lastStand && a.IsOnCooldown(a.data.lastStand))
                    lastStandCooldowns[a.data] = a.GetCooldown(a.data.lastStand);
            }
            foreach (var f in foes.Keys) Destroy(f);
            foes.Clear();
            turns.Clear();
            if (party.Count == 0)
            {
                if (CrawlerRoom.Playing) break;
                yield return stage.Choose("The lantern fades", $"Victories {path.Wins}     /     Cycle {path.Cycle}",new[]{"Return to Hall"});
                break;
            }
            GainXP(boss ? rules.bossXP : rules.winXP);
            if (path.Victory())
            {
                yield return Discover();
                stage.ClearDiscovery();
            }
            if (boss) Recover(rules.bossRecovery);
        }
        if (CrawlerRoom.Playing) CrawlerRoom.Current.Finish("DEPTH " + (path.Wins+1));
        else SceneManager.LoadScene("CharacterSelect");
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public CharacterData ReplaceMember(CharacterData old, CharacterData source)
    {
        int index = party.IndexOf(old);
        if (index < 0) return null;
        Join(source);
        var replacement = party[party.Count-1];
        party.RemoveAt(party.Count-1);
        party[index] = replacement;
        hp.Remove(old);
        lastStandCooldowns.Remove(old);
        loadouts.Remove(old);
        Destroy(old);
        return replacement;
    }

    public Discovery PreviewData(Reward kind) => rules.events.FirstOrDefault(e => e.reward==kind);
    public IEnumerator PreviewDiscovery(Discovery entry)
    {
        var guest = entry.reward == Reward.Recruit
            ? rules.roster.Members().FirstOrDefault(h => party.All(p => p.characterName!=h.characterName))
            : null;
        stage.ShowDiscovery(entry,guest);
        yield return stage.Walk(party,entry.name,entry.story,2.8f);
        if (entry.reward == Reward.Study)
            yield return Study(entry.name,true);
        else
            yield return stage.Choose(entry.name,"Preview only    /    No rewards applied",new[]{"Return"},new[]{guest});
        stage.ClearDiscovery();
        stage.Hud(currentHeading);
    }
#endif
    string currentHeading;

    IEnumerator Discover()
    {
        var library = rules.roster.Members().ToArray();
        var recruits = library.Where(h => party.All(p => p.characterName != h.characterName)).ToArray();

        var e = path.Roll(rules.events, party.Count < 4 && recruits.Length > 0, party.Any(CanStudy), rules.blessings.Length > 0);
        if (e == null) yield break;
        var guest = e.reward == Reward.Recruit ? recruits[MatchRandom.Range(0,recruits.Length)] : null;
        stage.ShowDiscovery(e,guest);
        yield return stage.Walk(party,e.name,e.story,2.8f);
        if (e.reward == Reward.Heal)
        {
            Recover(e.healPercent);
            yield return stage.Choose(e.name,$"Restored {e.healPercent}% of maximum HP\n" +
                string.Join("     ",party.Select(h => $"{h.characterName}  {hp[h]}/{h.maxHP}")),new[]{"Continue"});
        }
        else if (e.reward == Reward.Recruit)
        {
            yield return stage.Choose(e.name,guest.characterName+" offers to guard the rear.",new[]{"Welcome","Decline"},new[]{guest});
            if (stage.Choice == 0) Join(guest);
        }
        else if (e.reward == Reward.Bless) yield return Bless(e.name);
        else yield return Study(e.name,false);
    }

    static float Current(CharacterData h, Boon boon) => boon switch {
        Boon.Crit => h.crit, Boon.Accuracy => h.accuracy, Boon.Speed => h.maxSpeed, Boon.Protection => h.protection, _ => 0 };

    IEnumerator Bless(string title)
    {
        yield return stage.Choose(title,"Choose one hero to receive a random blessing for the rest of this run.",
            party.Select(h => h.characterName).ToArray(),party.ToArray());
        var hero = party[stage.Choice];
        var pool = rules.blessings.Where(b => b.limit == 0 || Current(hero,b.boon) < b.limit).ToArray();
        if (pool.Length == 0) yield break;
        var gift = pool[MatchRandom.Range(0,pool.Length)];
        int max = hero.maxHP;
        float Raise(float value) => Mathf.Min(value + gift.amount, gift.limit > 0 ? gift.limit : float.MaxValue);
        string result;
        switch (gift.boon)
        {
            case Boon.Health:
                hero.baseHP += Mathf.CeilToInt(hero.baseHP * gift.amount / 100f);
                Toughen(hero);
                result = $"Maximum HP {max} > {hero.maxHP}";
                break;
            case Boon.Power:
                hero.might += gift.amount / 100f;
                result = $"Skill power +{gift.amount}%";
                break;
            case Boon.Speed:
                hero.minSpeed += gift.amount;
                hero.maxSpeed += gift.amount;
                result = $"Speed {hero.minSpeed}-{hero.maxSpeed}";
                break;
            default:
                float before = Current(hero,gift.boon), after = Raise(before);
                if (gift.boon == Boon.Crit) hero.crit = after;
                else if (gift.boon == Boon.Accuracy) hero.accuracy = after;
                else hero.protection = after;
                result = $"{gift.boon} {before:0}% > {after:0}%";
                break;
        }
        Sfx.Play(Cue.Blessing);
        yield return stage.Choose(gift.name,$"{hero.characterName}   /   {result}   /   Lasts for the rest of this run",new[]{"Continue"},new[]{hero});
    }

    bool CanStudy(CharacterData hero)
    {
        var equipped = loadouts[hero];
        return equipped.Length > 0 && CombatActor.SkillPool(hero).Except(equipped).Any();
    }

    IEnumerator Study(string title, bool preview)
    {
        var students = party.Where(CanStudy).ToArray();
        if (students.Length == 0)
        {
            yield return stage.Choose(title,"No unused skills available.",new[]{"Return"});
            yield break;
        }
        if (preview) title += "   /   Preview";
        while (true)
        {
            yield return stage.Choose(title,"Choose one hero to exchange one skill.",
                students.Select(h=>h.characterName).Append("Skip").ToArray(),students);
            if (stage.Choice == students.Length) yield break;
            var hero = students[stage.Choice];
            var equipped = loadouts[hero];
            var pool = CombatActor.SkillPool(hero);
            var available = pool.Except(equipped).ToArray();
            while (true)
            {
                yield return stage.Choose(title,hero.characterName+"   /   Choose a skill to give up.",
                    equipped.Select(s=>s.skillName).Append("Back").ToArray(),skills:equipped);
                if (stage.Choice == equipped.Length) break;
                var old = equipped[stage.Choice];
                while (true)
                {
                    yield return stage.Choose(title,"Replace "+old.skillName+" with an unused skill.",
                        available.Select(s=>s.skillName).Append("Back").ToArray(),skills:available);
                    if (stage.Choice == available.Length) break;
                    var next = available[stage.Choice];
                    yield return stage.Choose(hero.characterName+"   /   "+old.skillName+"  >  "+next.skillName,
                        next.EffectText(),new[]{preview ? "Preview only" : "Confirm","Back","Skip"},skills:new[]{next});
                    if (stage.Choice == 1) continue;
                    if (!preview && stage.Choice == 0)
                        loadouts[hero] = pool.Where(s=>s == next || (s != old && equipped.Contains(s))).ToArray();
                    yield break;
                }
            }
        }
    }

    public void Prepare(CombatUnitView view)
    {
        stage.LightSprite(view.Artwork);
        var a = view.Actor;
        if (foes.TryGetValue(a.data,out var m))
        {
            view.IsBoss = m.isBoss;
            view.ExtraHeadroom = m.extraHeadroom;
            view.Pose(m.idle);
            if (!m.idle) stage.StandIn(view.Artwork.transform,m.instinct);
        }
        else
        {
            a.equipped.AddRange(loadouts[a.data]);
            a.currentHP = hp[a.data];
            if (lastStandCooldowns.TryGetValue(a.data, out int remaining))
                a.RestoreLastStandCooldown(remaining);
            a.skillMultiplier = 1 + (a.data.level-1) * rules.skillGrowth;
            a.skillMultiplier *= a.data.might;
            view.UpdateView();
        }
    }

    public Sprite EnemyIcon(CombatActor actor) => foes[actor.data].action;

    public string ReadEnemy(CombatActor actor)
    {
        if (!foes.TryGetValue(actor.data, out var monster)) return "";
        return monster.instinct + "   /   Power " + Mathf.CeilToInt(monster.power * Threat) + "\n" + monster.description +
            "\nFights from rank " + Ranks(monster.stand) + "   /   Reaches rank " + Ranks(monster.reach);
    }

    static bool In(SwapRanks mask, int rank) => mask == 0 || ((int)mask & 1 << (rank-1)) != 0;
    static string Ranks(SwapRanks mask) => string.Join(" ",Enumerable.Range(1,4).Where(r => In(mask,r)));

    // How many enemies would stand in a wrong rank if self moved to this one.
    int Misplaced(List<CombatActor> line, CombatActor self, int rank)
    {
        var order = line.Where(a => a != self).OrderBy(a => a.position).ToList();
        order.Insert(rank-1,self);
        return order.Where((a,i) => !In(foes[a.data].stand,i+1)).Count();
    }

    static bool Step(List<CombatActor> line, CombatActor self, int rank)
    {
        int from = self.position;
        CombatRanks.Shift(line,self,rank-from);
        return self.position != from;
    }

    // Enemies killed in this fight, for the Corrupted Cleric.
    readonly List<Monster> grave = new();
    int revivals, lastRevival;

    // Called once for every unit that dies, before the line closes up.
    public IEnumerator Fallen(CombatActor dead)
    {
        if (!foes.TryGetValue(dead.data,out var m)) yield break;
        if (!m.isBoss) grave.Add(m);
        var friends = combat.Foes;
        if (m.deathBuffs.Length == 0 || friends.Count == 0) yield break;
        combat.Say(m.name + "   /   Last gift");
        foreach (var friend in friends)
        {
            var gift = m.deathBuffs[MatchRandom.Range(0,m.deathBuffs.Length)];
            friend.ApplyStatus(gift.effect);
            combat.Show(friend,gift);
        }
        yield return new WaitForSeconds(.8f);
    }

    IEnumerator Resurrect(Monster cleric, CombatActor self)
    {
        combat.Say(cleric.name + "   /   Rise again");
        Sfx.Play(Cue.Revive);
        yield return new WaitForSeconds(.4f);
        foreach (var m in grave)
        {
            var body = Summon(m);
            var view = combat.Revive(body,Mathf.CeilToInt(body.maxHP * .5f));
            if (view) combat.Raised(view);
        }
        grave.Clear();
        // The risen stand in front of their cleric.
        CombatRanks.Shift(combat.Foes,self,3);
        yield return new WaitForSeconds(.5f);
    }

    public IEnumerator Strike(CombatUnitView view,List<CombatActor> heroes,List<CombatActor> allies,System.Action finish)
    {
        var self = view.Actor;
        var m = foes[self.data];
        turns.TryGetValue(self,out int n);
        turns[self] = ++n;
        int damage = Mathf.CeilToInt(m.power * Threat);
        // Madness and Lovely Tongue leave a single target, so every instinct below hits only that one.
        bool mad = self.Has(StatusKind.Madness);
        var line = mad ? allies : heroes;
        if (mad)
        {
            heroes = allies.Where(a => a != self).ToList();
            if (heroes.Count == 0)
            {
                yield return new WaitForSeconds(.75f);
                finish();
                yield break;
            }
            heroes = new List<CombatActor> { heroes[MatchRandom.Range(0,heroes.Count)] };
            damage = Mathf.RoundToInt(damage * self.FriendlyFire);
        }
        else if (self.Taunter != null) heroes = new List<CombatActor> { self.Taunter };
        else
        {
            if (!In(m.stand,self.position))
            {
                int now = Misplaced(allies,self,self.position);
                int goal = Enumerable.Range(1,allies.Count).Where(r => In(m.stand,r) && Misplaced(allies,self,r) < now)
                    .OrderBy(r => Misplaced(allies,self,r)).ThenBy(r => Mathf.Abs(r-self.position)).FirstOrDefault();
                if (goal > 0 && Step(allies,self,goal))
                {
                    combat.Say(m.name + "   /   Moves to rank " + self.position);
                    Sfx.Play(Cue.Move);
                    yield return new WaitForSeconds(.6f);
                    finish();
                    yield break;
                }
            }
            if (m.instinct == Instinct.Mend && grave.Count > 0 && revivals < m.maxRevives && n-lastRevival >= m.reviveEvery)
            {
                revivals++;
                lastRevival = n;
                yield return new WaitForSeconds(.5f);
                view.AttackMotion();
                view.ShowAction(m.action);
                yield return Resurrect(m,self);
                finish();
                yield break;
            }
            // Nobody in reach, or no way back into its own ranks: a weak swing at whoever is there.
            var near = heroes.Where(h => In(m.reach,h.position)).ToList();
            if (near.Count == 0 || !In(m.stand,self.position)) damage = Mathf.CeilToInt(damage * .5f);
            if (near.Count > 0) heroes = near;
        }
        heroes.Sort((a,b) => a.position.CompareTo(b.position));
        var front = heroes[0];
        var rear = heroes.Last();
        var weak = heroes.OrderBy(a => (float)a.currentHP/a.MaxHP).First();
        bool area = m.instinct == Instinct.Tribute || m.instinct is Instinct.Toll or Instinct.Curse && n%2 == 0;
        if (!area)
        {
            var aimed = combat.View(m.instinct == Instinct.Hunt ? weak : m.instinct is Instinct.Toll or Instinct.Plague or Instinct.Web or Instinct.Mend ? rear : front);
            var bait = combat.Provoke(view,aimed,m.instinct == Instinct.Plague ? AttackTypes.Splash : AttackTypes.Single,
                u => mad || heroes.Count == 1 || In(m.reach,u.Actor.position));
            if (bait != aimed)
            {
                front = rear = weak = bait.Actor;
                yield return combat.Baited(aimed,bait);
            }
        }
        yield return new WaitForSeconds(.75f);
        view.AttackMotion();
        view.ShowAction(m.action);
        if (m.sound) Sfx.Play(m.sound,.9f);
        else Sfx.Play(Cue.EnemyAttack);
        void Hex(CombatActor hero, StatusEffectData curse)
        {
            if (!hero.IsAlive) return;
            hero.ApplyStatus(curse.effect);
            combat.Show(hero,curse);
        }
        void Afflict(CombatActor hero)
        {
            if (m.curses.Length > 0 && hero.IsAlive && MatchRandom.Range(0,100) < m.curseChance)
                Hex(hero,m.curses[MatchRandom.Range(0,m.curses.Length)]);
        }
        bool Connect(CombatActor hero)
        {
            bool hit = hero.Block || !hero.Evade() &&
                (self.AccuracyLoss + hero.AccuracyPenalty == 0 ||
                 Luck.Range(self,RngCategory.Accuracy,0,100,true) >= self.AccuracyLoss + hero.AccuracyPenalty);
            if (!hit) hero.MissCue = true;
            return hit;
        }
        switch (m.instinct)
        {
            case Instinct.Hunt: if (Connect(weak)) weak.TakeDamage(weak.currentHP*2 < weak.MaxHP ? damage*2 : damage,self); break;
            case Instinct.Toll:
                if (n%2==0) heroes.ForEach(a=>{ if (Connect(a)) a.TakeDamage(damage,self); }); else if (Connect(rear)) rear.TakeDamage(damage,self);
                break;
            case Instinct.Ram: if (!Connect(front)) break; front.TakeDamage(damage,self); CombatRanks.Shift(line,front,2); break;
            case Instinct.Plague:
                if (!Connect(rear)) break;
                rear.TakeDamage(damage,self);
                if (heroes.Count>1 && heroes[^2] != rear && heroes[^2].currentHP < heroes[^2].MaxHP && Connect(heroes[^2])) heroes[^2].TakeDamage(damage,self);
                break;
            case Instinct.Kindle:
                if (!mad) allies.OrderBy(a => (float)a.currentHP/a.MaxHP).First().Heal(damage*2);
                if (Connect(front)) front.TakeDamage(damage,self); break;
            case Instinct.Tribute:
                foreach (var a in heroes) { if (!Connect(a)) continue; int before=a.currentHP; a.TakeDamage(damage,self); self.Heal((before-a.currentHP)/2); }
                break;
            case Instinct.Web:
                if (!Connect(rear)) break;
                rear.TakeDamage(damage,self);
                rear.BindFirstSkill();
                CombatRanks.Shift(line,rear,-3); break;
            case Instinct.Execute: if (Connect(front)) front.TakeDamage(n%2==0 ? damage*3 : damage,self); break;
            case Instinct.Curse:
                if (n%2 == 0 && m.curses.Length > 0)
                {
                    // One wail for the whole party, wherever it stands.
                    var curse = m.curses[MatchRandom.Range(0,m.curses.Length)];
                    foreach (var a in line.OrderBy(a => a.position)) if (a != self && Connect(a)) Hex(a,curse);
                    break;
                }
                if (Connect(front)) { front.TakeDamage(damage,self); Afflict(front); }
                break;
            case Instinct.Stagger:
                if (Connect(front)) { front.TakeDamage(damage,self); Afflict(front); }
                break;
            case Instinct.Mend:
                if (!mad)
                {
                    var hurt = allies.OrderBy(a => (float)a.currentHP/a.MaxHP).First();
                    hurt.Heal(damage*2);
                }
                if (Connect(rear)) rear.TakeDamage(damage,self);
                break;
        }
        if (!mad && !self.Pinned && allies.Count > 1 && MatchRandom.Range(0,100) < m.roam)
        {
            int now = Misplaced(allies,self,self.position);
            var spots = Enumerable.Range(1,allies.Count).Where(r => r != self.position && In(m.stand,r) && Misplaced(allies,self,r) <= now).ToArray();
            if (spots.Length > 0 && Step(allies,self,spots[MatchRandom.Range(0,spots.Length)])) Sfx.Play(Cue.Move);
        }
        yield return new WaitForSeconds(.15f);
        finish();
    }
    void OnDestroy()
    {
        foreach (var hero in party) if(hero) Destroy(hero);
        foreach (var enemy in foes.Keys) if(enemy) Destroy(enemy);
    }
}
