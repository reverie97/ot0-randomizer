namespace Ot0Rando.Shuffles;

// ways into a town that miss its arrival scene, for someone walking there from the start
sealed class SideDoors
{
    const int Start = 900011;    // Wishvale Trail

    readonly Dictionary<int, int> index = [];
    readonly List<(int From, int To, string Spawn)> fixedLinks;
    readonly List<(Towns.Gate Gate, HashSet<int> Maps)> towns;
    readonly HashSet<(int, string)> original;

    public SideDoors(Towns towns, IEnumerable<(int From, int To, string Spawn)> fixedLinks, List<(DoorEnd A, DoorEnd B)> pairs)
    {
        this.fixedLinks = fixedLinks.ToList();
        foreach (var (from, to, _) in Links(pairs).Prepend((Start, Start, "")))
        {
            index.TryAdd(from, index.Count);
            index.TryAdd(to, index.Count);
        }
        this.towns = index.Keys.Where(m => towns.GateFor(m) != null).GroupBy(m => towns.GateFor(m)!)
            .Select(t => (t.Key, t.ToHashSet())).ToList();
        original = Find(pairs).ToHashSet();
    }

    public bool AnyNew(IEnumerable<(DoorEnd A, DoorEnd B)> pairs) => Find(pairs).Any(d => !original.Contains(d));

    IEnumerable<(int From, int To, string Spawn)> Links(IEnumerable<(DoorEnd A, DoorEnd B)> pairs) =>
        fixedLinks.Concat(pairs.SelectMany(p => new[] { (p.A.MapId, p.B.MapId, p.B.Spawn), (p.B.MapId, p.A.MapId, p.A.Spawn) }));

    IEnumerable<(int Map, string Spawn)> Find(IEnumerable<(DoorEnd A, DoorEnd B)> pairs)
    {
        var links = Links(pairs).ToList();
        var next = new List<int>[index.Count];
        for (int i = 0; i < next.Length; i++)
            next[i] = [];
        foreach (var (from, to, _) in links)
        {
            next[index[from]].Add(index[to]);
            next[index[to]].Add(index[from]);
        }

        foreach (var (gate, maps) in towns)
        {
            var seen = new bool[index.Count];
            foreach (var m in maps)
                seen[index[m]] = true;    // no walking through the town itself
            var todo = new Stack<int>([index[Start]]);
            seen[index[Start]] = true;
            while (todo.TryPop(out int at))
                foreach (var n in next[at])
                    if (!seen[n])
                    {
                        seen[n] = true;
                        todo.Push(n);
                    }

            foreach (var (from, to, spawn) in links)
                if (maps.Contains(to) && !maps.Contains(from) && seen[index[from]]
                    && !(to == gate.Map && spawn.Equals(gate.Spawn, StringComparison.OrdinalIgnoreCase)))
                    yield return (to, spawn);
        }
    }
}
