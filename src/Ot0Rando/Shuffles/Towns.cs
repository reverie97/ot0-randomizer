namespace Ot0Rando.Shuffles;

// a town only counts as visited after its arrival scene, and that only plays near one door
public sealed class Towns
{
    const int ArrivalEvent = 28;
    static readonly HashSet<string> Trigger = ["eTown_Arrival"];

    public sealed record Gate(int Map, string Spawn, int Direction);

    readonly Dictionary<int, Gate> gates = [];    // for every map of the town

    public Towns(Game game)
    {
        var arrivals = new Dictionary<int, Gate>();
        foreach (var e in game.Table("Event/EventList").Rows.Where(r => r["m_Kind"].Int == ArrivalEvent))
        {
            int map = (int)e["m_MapID"].Int;
            if (game.Spots(map, Trigger) is not { Count: > 0 } spots || game.PathData(game.Map(map)!) is not { } path)
                continue;
            var (x, y, _) = spots.Values.First();
            var door = path.Nodes.Where(n => n.Spawn.StartsWith("Spawn"))
                .MinBy(n => (n.X - x) * (n.X - x) + (n.Y - y) * (n.Y - y));
            if (door != null)
                arrivals[map] = new(map, door.Spawn, (int)e["m_ReturnDir"].Int);
        }

        foreach (var r in game.Table("Map/WorldMapList").Rows)
        {
            var maps = r["m_BelongingMap"].Items!.Select(m => (int)m.Int).Where(m => m != 0).ToList();
            if (maps.Where(arrivals.ContainsKey).Select(m => arrivals[m]).FirstOrDefault() is { } gate)
                foreach (var m in maps)
                    gates.TryAdd(m, gate);
        }
    }

    // null when the map isn't part of a town with an arrival scene
    public Gate? GateFor(int map) => gates.GetValueOrDefault(map);

    public bool SkipsArrival(DoorEnd e) =>
        GateFor(e.MapId) is { } g && (g.Map != e.MapId || !g.Spawn.Equals(e.Spawn, StringComparison.OrdinalIgnoreCase));
}
