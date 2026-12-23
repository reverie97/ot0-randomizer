using Ot0Rando.Data;
using Ot0Rando.Shuffles;

namespace Ot0Rando;

// reads names and places back from the changed tables, so it's what really ends up in the pak
public sealed class Spoiler(Game game, Result res)
{
    static readonly string[] Weapons = ["", "Sword", "Polearm", "Dagger", "Axe", "Bow", "Staff", "Tome", "Fan", ""];
    static readonly string[] Elements = ["", "Fire", "Ice", "Lightning", "Wind", "Light", "Dark", "Non-Elemental", "Poison"];

    readonly StringWriter w = new();
    readonly SortedDictionary<string, List<string>> found = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<long, (PathMap? Map, Dictionary<string, (double X, double Y, double Z)> Spots)> paths = [];
    readonly Dictionary<string, long> mapIds = [];

    public string Write()
    {
        foreach (var r in game.Table("Map/MapListTable").Rows)
            mapIds.TryAdd(r["m_MapLabel"].Text.ToLowerInvariant(), r.Id);

        w.WriteLine("Octopath Traveler 0 randomizer - spoiler log");
        w.WriteLine();
        w.WriteLine($"Seed: {res.Seed}");
        w.WriteLine($"Game data: {new FileInfo(game.PakFile).Length:N0} bytes");
        Title("Settings");
        foreach (var o in Settings.All)
            w.WriteLine($"{o.Name,-20} {res.Settings[o.Name]}{(res.Settings[o.Name] == o.Default ? "" : $"   (default {o.Default})")}");

        Title("Summary");
        w.WriteLine($"Chests changed: {res.Chests.Count(c => c.New != c.Old)} of {res.Chests.Count}");
        w.WriteLine($"Shop items changed: {res.Shops.Count(s => s.New != s.Old)} of {res.Shops.Count}");
        w.WriteLine($"Drops changed: {res.Drops.Count(d => !d.Steal && d.New != d.Old)}");
        w.WriteLine($"Steals changed: {res.Drops.Count(d => d.Steal && d.New != d.Old)}");
        w.WriteLine($"Enemies with new weaknesses: {res.Weaknesses.Count(c => c.Old != c.New)}");
        w.WriteLine($"Battle groups moved: {res.Encounters.Count(e => e.Old != e.New)}");
        w.WriteLine($"Loading zones changed: {res.Doors.Count(d => d.Old != d.New)} of {res.Doors.Count + res.DoorsKept.Count}");
        w.WriteLine($"Places opened for fast travel: {res.Opened}");

        ChestList();
        ShopList();
        EnemyList();
        if (res.Doors.Count > 0)
            DoorList();

        var body = w.ToString();
        w.GetStringBuilder().Clear();
        ItemList();
        return (body + w).ReplaceLineEndings();
    }

    void Title(string text)
    {
        w.WriteLine();
        w.WriteLine();
        w.WriteLine(text.ToUpperInvariant());
        w.WriteLine(new string('-', text.Length));
        w.WriteLine();
    }

    void ChestList()
    {
        Title("Chests");
        w.WriteLine("New contents first, then what it held before. Steps count walk points to the nearest exit, so they are only a rough distance.");
        foreach (var area in res.Chests.SelectMany(c => c.Places.Select(p => (Chest: c, p.Map, p.Label)))
            .GroupBy(p => Area(p.Map)).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            w.WriteLine();
            w.WriteLine(area.Key);
            int n = 0;
            foreach (var (c, map, label) in area.OrderBy(p => p.Map).ThenBy(p => p.Label, StringComparer.Ordinal))
            {
                n++;
                w.WriteLine($"  {n,3}. {Name(c.New)}{(c.Kept is not null ? $"   (unchanged: {c.Kept})" : c.New == c.Old ? "   (same as before)" : $"   (was {Name(c.Old)})")}");
                w.WriteLine($"       {c.BoxName}, {game.MapLabel(map)}, {label}{Near(map, label)}");
                if (c.New.Item != 0)
                    Found(c.New.Item, $"{c.BoxName} #{n} in {area.Key}{(c.New.Count > 1 ? $" (x{c.New.Count})" : "")}{Near(map, label)}");
            }
        }
    }

    void ShopList()
    {
        Title("Shops");
        var items = game.Table("Item/ItemList").Rows.ToDictionary(r => (long)r.Id);
        foreach (var shop in res.Shops.GroupBy(s => (s.Map, s.ShopName)).OrderBy(g => Area(g.Key.Map), StringComparer.Ordinal))
        {
            var place = $"{Area(shop.Key.Map)}, {shop.Key.ShopName}";
            w.WriteLine(place);
            foreach (var s in shop)
            {
                var price = items.TryGetValue(s.New, out var i) ? $"{i["m_BuyValue"].Int:N0}" : "?";
                // some goods only show up later in the story
                bool later = s.Rows.All(r => r["m_TrigCondID"].Items!.Any(v => v.Int != 0));
                w.WriteLine($"  {game.ItemName(s.New),-32} {price,9}{(later ? "   later" : "")}{(s.New == s.Old ? "" : $"   (was {game.ItemName(s.Old)})")}");
                Found(s.New, $"shop in {place} for {price}{(later ? ", later in the game" : "")}");
            }
            w.WriteLine();
        }
    }

    void EnemyList()
    {
        Title("Enemies");
        w.WriteLine("Weaknesses, drops, and steals of every enemy that shows up in a battle. The areas come from");
        w.WriteLine("random battles and enemies visible on the map, so story battles and enemies called in during a battle");
        w.WriteLine("have none listed.");
        w.WriteLine();
        var where = EnemyAreas();
        var drops = game.Table("Enemy/EnemyDropID").Rows.ToDictionary(r => (long)r.Id);
        var weak = game.Table("Enemy/EnemyWeakID").Rows.ToDictionary(r => (long)r.Id);
        var oldItem = res.Drops.Where(d => d.New != d.Old).ToDictionary(d => (d.Row.Id, d.Index), d => d.Old);
        var oldWeak = res.Weaknesses.Where(c => c.New != c.Old).ToDictionary(c => c.Enemy.Id, c => c.Old);

        foreach (var e in Enemies.InUse(game).OrderBy(Enemies.Level).ThenBy(EnemyName, StringComparer.Ordinal).ThenBy(e => e.Id))
        {
            var areas = where.GetValueOrDefault(e.Id, []);
            w.WriteLine($"{EnemyName(e)}, level {Enemies.Level(e)}{(e["m_IsBoss"].Bool ? ", boss" : "")} [{e.Id}]");
            if (areas.Count > 0)
                w.WriteLine($"  Found in: {string.Join("; ", areas)}");
            if (weak.TryGetValue(e["m_WeakID"].Int, out var now))
                w.WriteLine($"  Weak to: {Weak(now)}{(oldWeak.TryGetValue(e.Id, out var o) ? $"   (was {Weak(weak[o])})" : "")}");
            foreach (var (field, verb) in new[] { ("m_DropReward", "Drops"), ("m_StealReward", "Steal") })
            {
                if (!drops.TryGetValue(e[field].Int, out var d))
                    continue;
                var list = d["m_ItemId"].Items!;
                for (int i = 0; i < list.Count; i++)
                {
                    long rate = d["m_DropRates"].Items![i].Int;
                    if (list[i].Int == 0)
                        continue;
                    w.WriteLine($"  {verb}: {game.ItemName(list[i].Int)}, {rate}%{(oldItem.TryGetValue((d.Id, i), out var was) ? $"   (was {game.ItemName(was)})" : "")}");
                    Found(list[i].Int, $"{(verb == "Drops" ? "drop from" : "steal from")} {EnemyName(e)} (level {Enemies.Level(e)}, {rate}%){(areas.Count > 0 ? " in " + string.Join("; ", areas) : "")}");
                }
            }
            w.WriteLine();
        }
    }

    void DoorList()
    {
        Title("Loading zones");
        w.WriteLine("Every one works in both directions.");
        foreach (var from in res.Doors.GroupBy(d => d.From.MapId))
        {
            w.WriteLine();
            w.WriteLine($"{Place(from.Key)}");
            foreach (var d in from)
                w.WriteLine($"  to {Place(d.New.MapId)}{(d.New == d.Old ? "   (same as before)" : $"   (was {Place(d.Old.MapId)})")}");
        }
        w.WriteLine();
        w.WriteLine("Left alone:");
        foreach (var why in res.DoorsKept.GroupBy(d => d.Why).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            w.WriteLine($"  {why.Key}:");
            foreach (var (map, exit, _) in why)
                w.WriteLine($"    {Place(map)} -> {Place(exit[..exit.LastIndexOf('_')])}");
        }
    }

    void ItemList()
    {
        Title("Where to find each item");
        w.WriteLine("Covers chests, shops, drops, and steals. Quest rewards and items from townspeople aren't randomized or listed.");
        foreach (var (item, places) in found)
        {
            w.WriteLine();
            w.WriteLine(item);
            foreach (var p in places.Distinct())
                w.WriteLine($"  {p}");
        }
    }

    Dictionary<int, List<string>> EnemyAreas()
    {
        var volumes = game.Table("Enemy/EncountVolume").Rows.ToDictionary(r => (long)r.Id);
        var groups = game.Table("Enemy/EnemyGroups").Rows.ToDictionary(r => (long)r.Id);
        var symbols = game.Table("Enemy/SymbolEnemyList").Rows.ToDictionary(r => (long)r.Id);

        var fights = game.Table("Enemy/EncountList").Rows.Where(r => volumes.ContainsKey(r["m_EncountVolume"].Int))
            .SelectMany(r => volumes[r["m_EncountVolume"].Int]["m_EnemyGroup"].Items!.Select(g => (Map: r["m_MapId"].Int, Group: g.Int)))
            .Concat(game.MapObjects().SelectMany(t => t.Rows).Where(r => r["m_OwnerEnemy"].Int != 0 && symbols.ContainsKey(r["m_OwnerEnemy"].Int))
                .Select(r => (Map: r["m_MapID"].Int, Group: symbols[r["m_OwnerEnemy"].Int]["m_GroupId"].Int)));
        return fights.Where(f => f.Group != 0 && groups.ContainsKey(f.Group))
            .SelectMany(f => groups[f.Group]["m_EnemyID"].Items!.Where(v => v.Int != 0).Select(v => (Enemy: (int)v.Int, f.Map)))
            .GroupBy(f => f.Enemy).ToDictionary(g => g.Key, g => g.Select(f => Area(f.Map)).Distinct().Order(StringComparer.Ordinal).ToList());
    }

    // steps along the walk points to the closest way out
    string Near(long mapId, string label)
    {
        if (!paths.TryGetValue(mapId, out var p))
        {
            var labels = res.Chests.SelectMany(c => c.Places).Where(c => c.Map == mapId).Select(c => c.Label).ToHashSet();
            paths[mapId] = p = game.Map((int)mapId) is { } r ? (game.PathData(r), game.Spots((int)mapId, labels)) : (null, []);
        }
        if (p.Map is not { Nodes.Count: > 0 } map || !p.Spots.TryGetValue(label, out var s))
            return "";

        double Far(PathMap.Node n) => Math.Sqrt((n.X - s.X) * (n.X - s.X) + (n.Y - s.Y) * (n.Y - s.Y) + (n.Z - s.Z) * (n.Z - s.Z));
        var nodes = map.Nodes.DistinctBy(n => n.Name).ToDictionary(n => n.Name);
        var start = map.Nodes.MinBy(Far)!;
        if (Far(start) > 1000)
            return "";
        var seen = new HashSet<string> { start.Name };
        var queue = new Queue<(PathMap.Node Node, int Steps)>([(start, 0)]);
        while (queue.TryDequeue(out var q))
        {
            if (q.Node.Exit.StartsWith("Map_"))
                return $", {q.Steps} {(q.Steps == 1 ? "step" : "steps")} from the exit to {Place(q.Node.Exit[..q.Node.Exit.LastIndexOf('_')])}";
            var next = q.Node.Links.Where(nodes.ContainsKey).Select(l => nodes[l]);
            if (q.Node.Exit != "")
                next = next.Concat(map.Nodes.Where(n => n.Spawn == q.Node.Exit));
            foreach (var n in next)
                if (seen.Add(n.Name))
                    queue.Enqueue((n, q.Steps + 1));
        }
        return "";
    }

    string Weak(Row r) =>
        string.Join(", ", r["m_ResistWeapon"].Items!.Select((v, i) => v.Int != 0 ? Weapons[i] : "")
            .Concat(r["m_ResistMagic"].Items!.Select((v, i) => v.Int != 0 ? Elements[i] : "")).Where(s => s != "")) is { Length: > 0 } s ? s : "nothing";

    string EnemyName(Row e) => game.Text("GameTextEnemy", e["m_DisplayName"].Int) is { Length: > 0 } s && s != "#N/A" ? s : $"unnamed enemy {e.Id}";
    string Name(Loot l) => l.Item == 0 ? $"{l.Count:N0} leaves" : game.ItemName(l.Item) + (l.Count > 1 ? $" x{l.Count}" : "");
    string Area(long map) => game.AreaName(map) ?? $"Unnamed area ({game.MapLabel(map)})";
    string Place(long map) => game.AreaName(map) is { } a ? $"{a} ({game.MapLabel(map)["Map_".Length..]})" : game.MapLabel(map);
    string Place(string label) => mapIds.TryGetValue(label.ToLowerInvariant(), out var id) ? Place(id) : label;

    void Found(long item, string where)
    {
        var name = game.ItemName(item);
        if (!found.TryGetValue(name, out var list))
            found[name] = list = [];
        list.Add(where);
    }
}
