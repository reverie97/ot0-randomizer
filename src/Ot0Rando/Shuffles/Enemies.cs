using Ot0Rando.Data;

namespace Ot0Rando.Shuffles;

public sealed class DropSlot
{
    public required Row Row { get; init; }
    public required int Index { get; init; }
    public required bool Steal { get; init; }
    public required bool Boss { get; init; }
    public long Old { get; init; }
    public long New { get; set; }
}

public sealed record WeakChange(Row Enemy, long Old, long New);

public static class Enemies
{
    public static int Level(Row enemy) =>
        enemy["m_DisplayLevel"] is { IsInt: true } v ? (int)v.Int : int.TryParse(enemy["m_DisplayLevel"].Text, out int n) ? n : 0;

    // enemies that are in at least one battle, from the start or called in later
    public static List<Row> InUse(Game game)
    {
        var ids = game.Table("Enemy/EnemyGroups").Rows.SelectMany(r => r["m_EnemyID"].Items!)
            .Concat(game.Table("Enemy/EnemyReinforcements").Rows.SelectMany(r => r["m_Reinforcements"].Items!)).Select(v => v.Int).ToHashSet();
        return game.Table("Enemy/EnemyID").Rows.Where(r => ids.Contains(r.Id)).ToList();
    }

    public static List<DropSlot> Drops(Game game, Settings set, Rng rng)
    {
        var slots = new List<DropSlot>();
        var rows = game.Table("Enemy/EnemyDropID").Rows.ToDictionary(r => (long)r.Id);
        var enemies = InUse(game);

        foreach (var (field, mode, steal) in new[] { ("m_DropReward", "drops", false), ("m_StealReward", "steals", true) })
        {
            foreach (var users in enemies.GroupBy(e => e[field].Int).OrderBy(g => g.Key))
            {
                if (!rows.TryGetValue(users.Key, out var row))
                    continue;
                bool boss = users.Any(e => e["m_IsBoss"].Bool);
                if (!set.On(mode) || boss && (!set.Yes("drop-bosses") || users.Any(e => !e["m_IsBoss"].Bool)))
                    continue;
                var items = row["m_ItemId"].Items!;
                for (int i = 0; i < items.Count; i++)
                    if (Kinds.Of(game.ItemType(items[i].Int)) is not ("" or "material"))
                        slots.Add(new DropSlot { Row = row, Index = i, Steal = steal, Boss = boss, Old = items[i].Int, New = items[i].Int });
            }
        }

        var byRow = slots.ToLookup(s => s.Row);
        bool Has(DropSlot s, long item) => byRow[s.Row].Any(o => o.New == item);

        foreach (var group in slots.GroupBy(s => (s.Boss, Steal: !set.Yes("drop-steal-mix") && s.Steal)))
        {
            var list = group.ToList();
            var pool = list.Select(s => s.Old).Distinct().ToList();
            var random = list.Where(s => Mode(set, s) == "random").ToList();
            foreach (var s in random)
            {
                var free = pool.Where(i => i == s.New || !Has(s, i)).ToList();
                s.New = free[rng.Below(free.Count)];
            }
            rng.PlaceMissing(random, random.Select(s => s.Old).Distinct().ToList(), s => s.New, (s, i) => s.New = i, (s, i) => !Has(s, i));
            var swap = list.Where(s => Mode(set, s) != "random").ToList();
            rng.Swap(swap.Count, (i, j) =>
            {
                var (a, b) = (swap[i], swap[j]);
                if (a.Row != b.Row && (Has(a, b.New) || Has(b, a.New)))
                    return;
                if ((Mode(set, a) == "tiers" || Mode(set, b) == "tiers")
                    && !(Kinds.Close(game.ItemWorth(a.Old), game.ItemWorth(b.New)) && Kinds.Close(game.ItemWorth(b.Old), game.ItemWorth(a.New))))
                    return;
                (a.New, b.New) = (b.New, a.New);
            });
        }

        foreach (var s in slots.Where(s => s.New != s.Old))
            s.Row["m_ItemId"].Items![s.Index].Int = s.New;
        return slots;
    }

    static string Mode(Settings set, DropSlot s) => set[s.Steal ? "steals" : "drops"];

    // the five rates add up to 100, with an empty slot standing for "nothing"
    public static void Rates(Game game, Settings set)
    {
        var enemies = game.Table("Enemy/EnemyID").Rows;
        var rows = game.Table("Enemy/EnemyDropID").Rows.ToDictionary(r => (long)r.Id);
        foreach (var (field, option) in new[] { ("m_DropReward", "drop-rate"), ("m_StealReward", "steal-rate") })
        {
            int scale = set.Number(option);
            if (scale == 100)
                continue;
            foreach (var id in enemies.Select(e => e[field].Int).Distinct().Where(rows.ContainsKey))
            {
                var items = rows[id]["m_ItemId"].Items!;
                var rates = rows[id]["m_DropRates"].Items!;
                int empty = items.FindIndex(i => i.Int == 0);
                if (empty < 0 || rates.Sum(r => r.Int) != 100)
                    continue;
                var real = Enumerable.Range(0, items.Count).Where(i => items[i].Int != 0 && rates[i].Int > 0).ToList();
                long total = real.Sum(i => rates[i].Int);
                if (total == 0 || scale > 100 && total == 100)
                    continue;
                long want = Math.Min(total * scale, 10000);
                foreach (int i in real)
                    rates[i].Int = Math.Max(1, rates[i].Int * want / (total * 100));
                for (int i = 0; i < items.Count; i++)
                    if (items[i].Int == 0)
                        rates[i].Int = 0;
                rates[empty].Int = 100 - real.Sum(i => rates[i].Int);
            }
        }
    }

    public static List<WeakChange> Weaknesses(Game game, Settings set, Rng rng)
    {
        var changes = new List<WeakChange>();
        if (!set.On("weaknesses"))
            return changes;

        // the table already has nearly every combination, so enemies just get pointed at another row
        var rows = game.Table("Enemy/EnemyWeakID").Rows.Where(Plain).ToList();
        var byId = rows.ToDictionary(r => (long)r.Id);
        var byCount = rows.ToLookup(Count);
        var any = rows.Where(r => Count(r) is var (w, m) && w >= 1 && w + m is >= 2 and <= 7).ToList();

        var enemies = InUse(game).Where(e => Level(e) >= set.Number("weakness-min-level") && byId.ContainsKey(e["m_WeakID"].Int)
            && (set.Yes("weakness-bosses") || !e["m_IsBoss"].Bool)).ToList();
        foreach (var same in enemies.GroupBy(e => (e["m_DisplayName"].Int, Weak: e["m_WeakID"].Int)))
        {
            var old = byId[same.Key.Weak];
            if (Count(old) == (0, 0))
                continue;
            var from = set["weaknesses"] == "random" ? any : byCount[Count(old)].ToList();
            long now = from[rng.Below(from.Count)].Id;
            foreach (var e in same)
            {
                changes.Add(new WeakChange(e, same.Key.Weak, now));
                e["m_WeakID"].Int = now;
            }
        }
        return changes;
    }

    // 0 and 9 are no weapon, 7 and 8 non-elemental and poison. not sure what values above 1 mean
    static bool Plain(Row r)
    {
        var w = r["m_ResistWeapon"].Items!;
        var m = r["m_ResistMagic"].Items!;
        return w.Concat(m).All(v => v.Int is 0 or 1) && w[0].Int == 0 && w[9].Int == 0 && m[0].Int == 0 && m[7].Int == 0 && m[8].Int == 0;
    }

    static (long, long) Count(Row r) => (r["m_ResistWeapon"].Items!.Sum(v => v.Int), r["m_ResistMagic"].Items!.Sum(v => v.Int));

    public static List<(long Old, long New)> Encounters(Game game, Settings set, Rng rng)
    {
        int rate = set.Number("encounter-rate");
        if (rate != 100)
            foreach (var r in game.Table("Enemy/EncountList").Rows)
                foreach (var f in new[] { "m_EncountStepMin", "m_RandomStepA", "m_RandomStepB" })
                    if (r[f].Int > 0)
                        r[f].Int = Math.Max(1, r[f].Int * 100 / rate);
        if (!set.On("encounters"))
            return [];

        var enemies = game.Table("Enemy/EnemyID").Rows.ToDictionary(r => (long)r.Id);
        var groups = game.Table("Enemy/EnemyGroups").Rows.ToDictionary(r => (long)r.Id);
        List<Row> Members(long id) => groups[id]["m_EnemyID"].Items!.Where(v => enemies.ContainsKey(v.Int)).Select(v => enemies[v.Int]).ToList();

        var slots = game.Table("Enemy/EncountVolume").Rows.SelectMany(r => r["m_EnemyGroup"].Items!.Append(r["m_FirstEncount"])).ToList();
        var old = slots.Select(s => s.Int).Distinct().Where(id => id != 0 && groups.TryGetValue(id, out var g) && !g["m_Inescapable"].Bool
            // Caits and Octopuffs are shared by lots of areas, moving them would put one normal enemy everywhere
            && !g["m_IsContainRareEnemy"].Bool
            && Members(id) is { Count: > 0 } m && m.All(e => !e["m_IsBoss"].Bool)).Order().ToList();
        var level = old.ToDictionary(id => id, id => Members(id).Max(Level));
        var now = old.ToList();
        int band = set["encounters"] == "any" ? int.MaxValue : set.Number("encounter-band");
        rng.Swap(old.Count, (i, j) =>
        {
            if (Math.Abs(level[old[i]] - level[now[j]]) > band || Math.Abs(level[old[j]] - level[now[i]]) > band)
                return;
            (now[i], now[j]) = (now[j], now[i]);
        });

        var map = old.Zip(now).ToDictionary(p => p.First, p => p.Second);
        foreach (var s in slots)
            if (map.TryGetValue(s.Int, out var id) && id != s.Int)
                s.Int = id;
        return old.Zip(now).ToList();
    }

    public static void Numbers(Game game, Settings set)
    {
        foreach (var (option, fields) in new[]
        {
            ("enemy-hp", new[] { "m_MaxHP" }), ("enemy-attack", ["m_AtkP", "m_AtkM"]),
            ("exp", ["m_Exp"]), ("jp", ["m_JP"]), ("battle-money", ["m_Money"])
        })
        {
            int scale = set.Number(option);
            if (scale == 100)
                continue;
            foreach (var e in game.Table("Enemy/EnemyID").Rows)
                foreach (var f in fields)
                    if (e[f].Int > 0)
                        e[f].Int = Math.Min(int.MaxValue, Math.Max(scale == 0 ? 0 : 1, e[f].Int * scale / 100));
        }
    }
}
