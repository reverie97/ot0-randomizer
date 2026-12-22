using Ot0Rando.Data;
using Ot0Rando.Pak;

namespace Ot0Rando;

public sealed class Game : IDisposable
{
    public const string DataRoot = "../../../Octopath_Traveler0/Content/Local/DataBase/";
    const string English = "GameText/Localize/EN-US/SystemText/";

    readonly PakReader pak;
    readonly Dictionary<string, Table> tables = [];
    readonly Dictionary<string, Asset?> assets = [];
    readonly Dictionary<int, Row> items, maps;
    readonly Dictionary<string, Dictionary<long, string>> texts = [];

    public string PakFile { get; }

    public Game(string pakFile, byte[] key, string? oodle = null)
    {
        PakFile = pakFile;
        pak = new PakReader(pakFile, key, oodle);
        items = Table("Item/ItemList").Rows.ToDictionary(r => r.Id);
        maps = Table("Map/MapListTable").Rows.ToDictionary(r => r.Id);
    }

    public Table Table(string name)
    {
        if (!tables.TryGetValue(name, out var t))
            tables[name] = t = new Table(name, pak.Read(DataRoot + name + ".uasset"), pak.Read(DataRoot + name + ".uexp"));
        return t;
    }

    public Row? Map(int id) => maps.GetValueOrDefault(id);

    static string FilePath(string gamePath) => "../../../Octopath_Traveler0/Content" + gamePath["/Game".Length..];

    Asset? Asset(string path)
    {
        if (!assets.TryGetValue(path, out var a))
            assets[path] = a = pak.Contains(path) ? new Asset(path, pak.Read(path)) : null;
        return a;
    }

    public PathMap? PathData(Row map)
    {
        var path = map["m_PathDataPath"].Text;
        if (!path.StartsWith("/Game/") || Asset(FilePath(path) + ".uasset") is not { } a)
            return null;
        return new PathMap(path[(path.LastIndexOf('/') + 1)..], a, pak.Read(FilePath(path) + ".uexp"));
    }

    // the _GD level is the one holding the walk points
    Asset? Level(int mapId) => Asset(FilePath(maps[mapId]["m_MapPath"].Text) + "_GD.umap");

    public IReadOnlyList<string>? LevelNames(int mapId) => Level(mapId)?.Names;

    // positions of the map objects with these labels, taken from their actors in the level
    public Dictionary<string, (double X, double Y, double Z)> Spots(int mapId, IReadOnlySet<string> labels)
    {
        var spots = new Dictionary<string, (double, double, double)>();
        var ids = Level(mapId)?.Names.Index().Where(n => labels.Contains(n.Item)).ToDictionary(n => (long)n.Index, n => n.Item);
        if (ids is null or { Count: 0 })
            return spots;

        var body = pak.Read(Path.ChangeExtension(Level(mapId)!.Path, ".uexp"));
        var exports = Level(mapId)!.Exports().ToList();
        foreach (var (_, start, size) in exports.Where(e => e.Size is > 100 and < 300))
        {
            // both sit near the start of the actor, right after the property header
            string? label = null;
            int root = -1;
            for (int p = start + 20; p < start + 60; p++)
            {
                if (label is null && ids.TryGetValue(BitConverter.ToInt64(body, p), out var l))
                    label = l;
                int e = BitConverter.ToInt32(body, p) - 1;
                if (root < 0 && e >= 0 && e < exports.Count && exports[e].Name == "RootComponent")
                    root = e;
            }
            if (label is null || root < 0)
                continue;

            // property 5 is the location, and anything before it would shift the data
            int at = exports[root].Start + 4;
            if ((BitConverter.ToUInt16(body, at) & 0xFF) != 5)
                continue;
            while ((BitConverter.ToUInt16(body, at) & 0x100) == 0)
                at += 2;
            at += 2;
            spots.TryAdd(label, (BitConverter.ToDouble(body, at), BitConverter.ToDouble(body, at + 8), BitConverter.ToDouble(body, at + 16)));
        }
        return spots;
    }

    public void RenameExits(int mapId, IReadOnlyDictionary<string, string> names)
    {
        Asset(FilePath(maps[mapId]["m_PathDataPath"].Text) + ".uasset")!.Rename(names);
        Level(mapId)!.Rename(names);
    }

    // everything that differs from the game, ready to go in a pak
    public List<(string Path, byte[] Data)> ChangedFiles()
    {
        var files = new List<(string, byte[])>();
        foreach (var t in tables.Values.Where(t => t.Changed))
        {
            var (uasset, uexp) = t.Build();
            files.Add((DataRoot + t.Path + ".uasset", uasset));
            files.Add((DataRoot + t.Path + ".uexp", uexp));
        }
        foreach (var a in assets.Values.OfType<Asset>().Where(a => a.Changed))
        {
            files.Add((a.Path, a.Build()));
            // the header alone would do, but keep the two halves together
            var body = Path.ChangeExtension(a.Path, ".uexp");
            files.Add((body, pak.Read(body)));
        }
        return files.OrderBy(f => f.Item1, StringComparer.Ordinal).ToList();
    }

    // one per map: everything placed in it, chests included
    public IEnumerable<Table> MapObjects() =>
        pak.Files.Where(f => f.StartsWith(DataRoot + "Npc/NpcSetList_") && f.EndsWith(".uexp"))
            .Select(f => f[DataRoot.Length..^5]).Order(StringComparer.Ordinal).Select(Table);

    public string Text(string table, long id)
    {
        if (!texts.TryGetValue(table, out var t))
            texts[table] = t = Table(English + table).Rows.ToDictionary(r => (long)r.Id, r => r["m_gametext"].Items![0].Text);
        return t.GetValueOrDefault(id, "");
    }

    public int ItemType(long id) => items.TryGetValue((int)id, out var r) ? (int)r["m_TypeID"].Int : -1;

    // what a shop would ask for it
    public long ItemWorth(long id) =>
        !items.TryGetValue((int)id, out var r) ? 0 : r["m_BuyValue"].Int is > 0 and var buy ? buy : r["m_SellValue"].Int * 4;

    public string ItemName(long id)
    {
        var name = items.TryGetValue((int)id, out var r) ? Text("GameTextItem", r["m_NameID"].Int) : "";
        return name is "" or "#N/A" ? $"unknown item {id}" : name;
    }

    // null for maps the game never gives a name
    public string? AreaName(long mapId)
    {
        if (!maps.TryGetValue((int)mapId, out var m))
            return null;
        var region = Text("GameTextMap", m["m_RegionText"].Int);
        var place = Text("GameTextMap", m["m_MapText"].Int);
        return region is "" or "#N/A" || place is "" or "#N/A" ? null : $"{region} > {place}";
    }

    public string MapLabel(long mapId) =>
        maps.TryGetValue((int)mapId, out var m) ? m["m_MapLabel"].Text : $"map {mapId}";

    public void Dispose() => pak.Dispose();
}
