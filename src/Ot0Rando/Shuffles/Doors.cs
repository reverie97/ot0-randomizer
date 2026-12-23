using Ot0Rando.Data;

namespace Ot0Rando.Shuffles;

// one side of a loading zone: the exit label in Map, and the spawn you land on when coming back
public sealed record DoorEnd(int MapId, string Map, string Exit, string Spawn)
{
    public string Arrival => $"{Map}_{Spawn}";
    public char Kind => Map[4];     // T town, D dungeon, F field
    public string Region => Map.Split('_')[2];
}

public sealed record DoorChange(DoorEnd From, DoorEnd Old, DoorEnd New);

public sealed class Doors
{
    const string QuestMap = "map has a quest version";

    readonly Game game;
    readonly Dictionary<string, PathMap> maps = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, int> ids = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, int> vertices = new(StringComparer.OrdinalIgnoreCase);
    readonly int[] walk;    // union-find over walk points inside each map
    readonly List<(int From, int To)> kept = [];    // loading zones that never change, which can be one-way

    // two-way loading zones that are safe to move
    public List<(DoorEnd A, DoorEnd B)> Pairs { get; } = [];
    public List<(string Map, string Exit, string Why)> Skipped { get; } = [];

    public Doors(Game game)
    {
        this.game = game;
        foreach (var r in game.Table("Map/MapListTable").Rows)
            if (game.PathData(r) is { } m && maps.TryAdd(m.Label, m))
                ids[m.Label] = r.Id;

        foreach (var m in maps.Values)
            foreach (var n in m.Nodes)
                vertices.TryAdd(Key(m, n), vertices.Count);
        walk = Enumerable.Range(0, vertices.Count).ToArray();
        foreach (var m in maps.Values)
        {
            foreach (var n in m.Nodes)
            {
                foreach (var l in n.Links)
                    if (vertices.TryGetValue(m.Label + "/" + l, out int to))
                        Union(walk, vertices[Key(m, n)], to);
                // rooms inside the same map
                if (n.Exit != "" && !n.Exit.StartsWith("Map_"))
                    foreach (var o in m.Nodes.Where(o => o.Spawn == n.Exit))
                        Union(walk, vertices[Key(m, n)], vertices[Key(m, o)]);
            }
        }
        FindPairs();
    }

    static string Key(PathMap m, PathMap.Node n) => m.Label + "/" + n.Name;

    void FindPairs()
    {
        // quest versions of a map get swapped in by the game, leave those alone
        var swapped = game.Table("Map/MapReplaceList").Rows
            .SelectMany(r => new[] { r["m_MapBefore"].Int, r["m_MapAfter"].Int }).ToHashSet();

        var exits = maps.Values.SelectMany(m => m.Nodes.Where(n => IsZone(n.Exit)).Select(n => n.Exit)
            .Distinct(StringComparer.OrdinalIgnoreCase).Select(e => (Map: m, Exit: e))).ToList();
        var between = exits.ToLookup(e => (e.Map.Label + ">" + MapOf(e.Exit)).ToLowerInvariant());

        var moving = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (map, exit) in exits)
        {
            var to = MapOf(exit);
            string? Problem()
            {
                if (!maps.TryGetValue(to, out var dest))
                    return "leads to an unused map";
                if (swapped.Contains(ids[map.Label]) || swapped.Contains(ids[to]))
                    return QuestMap;
                if (Row(ids[map.Label])["m_IsWishVeil"].Bool || Row(ids[to])["m_IsWishVeil"].Bool)
                    return "Wishvale";
                var back = between[(to + ">" + map.Label).ToLowerInvariant()].ToList();
                if (back.Count == 0)
                    return "one-way";
                if (back.Count > 1 || between[(map.Label + ">" + to).ToLowerInvariant()].Count() > 1)
                    return "several between the same two maps";
                var home = SpawnOf(back[0].Exit);
                if (Spawn(dest, SpawnOf(exit)) is null || Spawn(map, home) is not { } land)
                    return "no landing point";
                if (map.Nodes.Where(n => Same(n.Exit, exit)).All(n => Find(walk, vertices[Key(map, n)]) != Find(walk, vertices[Key(map, land)])))
                    return "can't be walked back to";
                return game.LevelNames(ids[map.Label])?.Contains(exit, StringComparer.OrdinalIgnoreCase) != true
                    ? "not in the level file" : null;
            }
            if (Problem() is { } why)
                Skipped.Add((map.Label, exit, why));
            else
                moving.Add(map.Label + ">" + to);
        }

        foreach (var (map, exit) in exits)
        {
            var to = MapOf(exit);
            if (!moving.Contains(map.Label + ">" + to))
                continue;
            if (!moving.Contains(to + ">" + map.Label))
                Skipped.Add((map.Label, exit, "other side can't move"));
            else if (string.CompareOrdinal(map.Label, maps[to].Label) < 0)
            {
                var back = between[(to + ">" + map.Label).ToLowerInvariant()].First().Exit;
                Pairs.Add((new(ids[map.Label], map.Label, exit, SpawnOf(back)), new(ids[to], maps[to].Label, back, SpawnOf(exit))));
            }
        }

        // anything that stays put is still a way through, but maybe not back. quest versions come and go, so those don't count
        foreach (var (label, exit, _) in Skipped.Where(s => s.Why != QuestMap))
            if (maps.TryGetValue(MapOf(exit), out var dest) && Spawn(dest, SpawnOf(exit)) is { } land)
                foreach (var n in maps[label].Nodes.Where(n => Same(n.Exit, exit)))
                    kept.Add((Find(walk, vertices[Key(maps[label], n)]), Find(walk, vertices[Key(dest, land)])));
    }

    public List<DoorChange> Shuffle(Rng rng, string mode, bool insideTowns)
    {
        var used = Pairs.ToList();
        void Keep(Func<(DoorEnd A, DoorEnd B), bool> which, string why)
        {
            foreach (var p in used.Where(which).ToList())
            {
                used.Remove(p);
                Skipped.Add((p.A.Map, p.A.Exit, why));
                Skipped.Add((p.B.Map, p.B.Exit, why));
            }
        }
        if (mode == "dungeons")
            Keep(p => p is not { A.Kind: 'D', B.Kind: 'D' }, "not inside a dungeon");
        SideDoors? side = null;
        if (!insideTowns)
        {
            var towns = new Towns(game);
            Keep(p => towns.SkipsArrival(p.A) || towns.SkipsArrival(p.B), "not the main way into a town");
            side = new SideDoors(towns, FixedLinks(), Pairs);
        }
        var fixedPairs = Pairs.Except(used).ToList();
        var now = used.ToList();

        for (int n = 0; n < now.Count * 40; n++)
        {
            int i = rng.Below(now.Count), j = rng.Below(now.Count);
            bool flip = rng.Below(2) == 1;
            if (i == j)
                continue;
            var (a, b) = now[i];
            var (c, d) = flip ? (now[j].B, now[j].A) : now[j];
            if (a.MapId == d.MapId || c.MapId == b.MapId || !Fits(mode, a, b, c, d) || !Joined(now.Concat(fixedPairs), a, c))
                continue;
            var old = (now[i], now[j]);
            (now[i], now[j]) = ((a, d), (c, b));
            // both doors were reachable from each other and still have to be, so nowhere gets cut off
            if (!Joined(now.Concat(fixedPairs), a, c) || side?.AnyNew(now.Concat(fixedPairs)) == true)
                (now[i], now[j]) = old;
        }

        var before = used.SelectMany(p => new[] { (p.A, p.B), (A: p.B, B: p.A) }).ToDictionary(p => p.A, p => p.B);
        return now.SelectMany(p => new[] { (From: p.A, New: p.B), (From: p.B, New: p.A) })
            .Select(p => new DoorChange(p.From, before[p.From], p.New))
            .OrderBy(c => c.From.MapId).ThenBy(c => c.From.Exit, StringComparer.Ordinal).ToList();
    }

    // every exit that isn't part of a movable pair
    IEnumerable<(int From, int To, string Spawn)> FixedLinks()
    {
        var movable = Pairs.SelectMany(p => new[] { (p.A.MapId, p.A.Exit), (p.B.MapId, p.B.Exit) }).ToHashSet();
        return maps.Values.SelectMany(m => m.Nodes.Where(n => IsZone(n.Exit) && ids.ContainsKey(MapOf(n.Exit)) && !movable.Contains((ids[m.Label], n.Exit)))
            .Select(n => (ids[m.Label], ids[MapOf(n.Exit)], SpawnOf(n.Exit))));
    }

    // region: stays in the region and leads to the same kind of place as before
    static bool Fits(string mode, DoorEnd a, DoorEnd b, DoorEnd c, DoorEnd d) => mode switch
    {
        "region" => a.Region == c.Region && b.Region == d.Region && a.Kind == c.Kind && b.Kind == d.Kind,
        "kind" => a.Kind == c.Kind && b.Kind == d.Kind,
        _ => true
    };

    public void Apply(List<DoorChange> changes)
    {
        var rows = game.Table("Map/MapListTable").Rows.ToDictionary(r => r.Id);
        foreach (var map in changes.Where(c => c.Old != c.New).GroupBy(c => c.From.MapId))
        {
            var names = map.ToDictionary(c => c.From.Exit, c => c.New.Arrival, StringComparer.OrdinalIgnoreCase);
            game.RenameExits(map.Key, names);
            // neighbour list, probably what gets loaded ahead of time
            foreach (var slot in rows[map.Key]["m_JoinMap"].Items!)
                if (map.FirstOrDefault(c => c.Old.MapId == slot.Int) is { } c)
                    slot.Int = c.New.MapId;
        }
    }

    // can you walk from a to b, and back again
    bool Joined(IEnumerable<(DoorEnd A, DoorEnd B)> pairs, DoorEnd a, DoorEnd b)
    {
        var next = pairs.SelectMany(p => new[] { (From: Area(p.A), To: Area(p.B)), (From: Area(p.B), To: Area(p.A)) })
            .Concat(kept).ToLookup(l => l.From, l => l.To);
        bool Leads(int from, int to)
        {
            var seen = new HashSet<int> { from };
            var todo = new Stack<int>(seen);
            while (todo.TryPop(out int at))
                foreach (int n in next[at])
                    if (seen.Add(n))
                        todo.Push(n);
            return seen.Contains(to);
        }
        return Leads(Area(a), Area(b)) && Leads(Area(b), Area(a));
    }

    int Area(DoorEnd e) => Find(walk, vertices[Key(maps[e.Map], Spawn(maps[e.Map], e.Spawn)!)]);
    Row Row(int id) => game.Map(id)!;

    static PathMap.Node? Spawn(PathMap m, string spawn) => m.Nodes.FirstOrDefault(n => Same(n.Spawn, spawn));
    static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
    static bool IsZone(string label) => label.StartsWith("Map_") && label.Contains("_Spawn");
    static string MapOf(string label) => label[..label.LastIndexOf('_')];
    static string SpawnOf(string label) => label[(label.LastIndexOf('_') + 1)..];

    static int Find(int[] set, int i)
    {
        while (set[i] != i)
            i = set[i] = set[set[i]];
        return i;
    }

    static void Union(int[] set, int a, int b) => set[Find(set, a)] = Find(set, b);
}
