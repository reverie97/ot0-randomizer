using Ot0Rando.Data;

namespace Ot0Rando.Shuffles;

// item 0 is leaves
public readonly record struct Loot(long Item, long Count);

public static class Kinds
{
    public static string Of(int type) => type switch
    {
        >= 1 and <= 8 => "weapon",
        9 or 10 or 15 => "armour",
        11 => "accessory",
        12 or 13 or 14 or 23 or 24 => "consumable",
        34 => "material",
        _ => ""     // masteries, key items, recipes, Wishvale items, journals, dishes: never moved
    };

    public static bool Close(long a, long b) => Math.Max(a, b) + 50 <= 3 * (Math.Min(a, b) + 50);
}

public sealed class Chest
{
    public required Row Reward { get; init; }
    public required List<(long Map, string Label)> Places { get; init; }
    public required int Box { get; init; }
    public Loot Old { get; init; }
    public Loot New { get; set; }
    public string? Kept { get; set; }

    public string BoxName => Box switch { 0 => "ground", 3 => "black chest", 7 => "blue chest", 4 or 5 or 6 => "animal", _ => "chest" };
}

public static class Chests
{
    public static List<Chest> Run(Game game, Settings set, Rng rng)
    {
        var boxes = game.Table("Object/TreasureBoxList").Rows.ToDictionary(r => r.Id);
        var rewards = game.Table("Object/TreasureBoxRewardList").Rows.ToDictionary(r => (long)r.Id);
        var chests = new Dictionary<long, Chest>();
        var quest = new HashSet<long>();

        foreach (var npc in game.MapObjects().SelectMany(t => t.Rows))
        {
            if (!boxes.TryGetValue((int)npc["m_TreasureBox"].Int, out var box) || !rewards.TryGetValue(box["m_Treasures"].Items![0].Int, out var reward))
                continue;
            if (!chests.TryGetValue(reward.Id, out var c))
            {
                var loot = new Loot(reward["m_ItemId"].Items![0].Int, reward["m_ItemNum"].Items![0].Int);
                chests[reward.Id] = c = new Chest { Reward = reward, Places = [], Box = (int)reward["m_BoxType"].Int, Old = loot, New = loot };
            }
            c.Places.Add((npc["m_MapID"].Int, npc["m_AppearLabel"].Text));
            if (npc["m_BootQuestID"].Int != 0 || npc["m_DisableQuestID"].Int != 0
                || npc["m_TrigConditionID"].Items!.Concat(npc["m_NoneConditionID"].Items!).Any(v => v.Int != 0))
                quest.Add(reward.Id);
        }

        var all = chests.Values.OrderBy(c => c.Places[0].Map).ThenBy(c => c.Reward.Id).ToList();
        foreach (var c in all)
            c.Kept = WhyKept(game, set, c, quest.Contains(c.Reward.Id));

        var mode = set["chests"];
        foreach (var group in all.Where(c => c.Kept is null).GroupBy(c => set.Yes("chest-keep-kind") ? Kind(game, c.Old) : ""))
        {
            var list = group.ToList();
            if (mode == "random")
            {
                var pool = list.Select(c => c.Old).DistinctBy(l => l.Item == 0 ? -l.Count : l.Item).ToList();
                foreach (var c in list)
                    c.New = pool[rng.Below(pool.Count)];
                rng.PlaceMissing(list, pool, c => c.New, (c, l) => c.New = l, (_, _) => true);
            }
            else
                rng.Swap(list.Count, (i, j) =>
                {
                    var (a, b) = (list[i], list[j]);
                    if (mode == "tiers" && !(Kinds.Close(Worth(game, a.Old), Worth(game, b.New)) && Kinds.Close(Worth(game, b.Old), Worth(game, a.New))))
                        return;
                    (a.New, b.New) = (b.New, a.New);
                });
        }

        foreach (var c in all.Where(c => c.New != c.Old))
        {
            c.Reward["m_RewardType"].Items![0].Int = c.New.Item == 0 ? 1000 : 1001;
            c.Reward["m_ItemId"].Items![0].Int = c.New.Item;
            c.Reward["m_ItemNum"].Items![0].Int = c.New.Count;
        }
        return all;
    }

    static string? WhyKept(Game game, Settings set, Chest c, bool quest)
    {
        var type = c.Reward["m_RewardType"].Items!;
        var kind = Kind(game, c.Old);
        return !set.On("chests") ? "chests are off"
            : c.Box is >= 4 and <= 6 ? "animal"
            : type[0].Int is not (1000 or 1001) || kind == "" ? "key item or special item"
            : type.Skip(1).Any(t => t.Int != 0) ? "holds several items"
            : c.Reward["m_RepopType"].Int != 0 ? "respawns"
            : c.Places.All(p => game.AreaName(p.Map) is null) ? "unnamed area"
            : c.Places.Any(p => game.Map((int)p.Map)?["m_IsWishVeil"].Bool == true) ? "Wishvale"
            : quest && !set.Yes("chest-quest") ? "quest or story"
            : c.Box == 0 && !set.Yes("chest-ground") ? "ground items are off"
            : c.Box == 3 && !set.Yes("chest-black") ? "black chests are off"
            : c.Box == 7 && !set.Yes("chest-locked") ? "blue chests are off"
            : kind == "leaves" && !set.Yes("chest-money") ? "leaves are off"
            : kind == "material" && !set.Yes("chest-materials") ? "materials are off"
            : null;
    }

    static string Kind(Game game, Loot l) => l.Item == 0 ? "leaves" : Kinds.Of(game.ItemType(l.Item));
    static long Worth(Game game, Loot l) => l.Item == 0 ? l.Count : game.ItemWorth(l.Item) * l.Count;
}
