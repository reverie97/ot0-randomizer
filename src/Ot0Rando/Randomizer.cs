using Ot0Rando.Data;
using Ot0Rando.Pak;
using Ot0Rando.Shuffles;

namespace Ot0Rando;

public sealed class Result
{
    public required string Seed { get; init; }
    public required Settings Settings { get; init; }
    public List<Chest> Chests { get; set; } = [];
    public List<ShopSlot> Shops { get; set; } = [];
    public List<DropSlot> Drops { get; set; } = [];
    public List<WeakChange> Weaknesses { get; set; } = [];
    public List<(long Old, long New)> Encounters { get; set; } = [];
    public List<DoorChange> Doors { get; set; } = [];
    public List<(string Map, string Exit, string Why)> DoorsKept { get; set; } = [];
    public int Opened { get; set; }
    public List<(string Path, byte[] Data)> Files { get; set; } = [];
}

public static class Randomizer
{
    public const string PakName = "Ot0Rando_P.pak";
    const string Mount = "../../../";

    public static Result Run(Game game, Settings set, string seed)
    {
        Rng Stream(string name) => new(seed, name);
        var res = new Result { Seed = seed, Settings = set };

        // tiers go by the original prices, so those change last
        res.Chests = Chests.Run(game, set, Stream("chests"));
        res.Shops = Shops.Run(game, set, Stream("shops"));
        res.Drops = Enemies.Drops(game, set, Stream("drops"));
        res.Weaknesses = Enemies.Weaknesses(game, set, Stream("weaknesses"));
        res.Encounters = Enemies.Encounters(game, set, Stream("encounters"));
        Enemies.Rates(game, set);
        Enemies.Numbers(game, set);
        Shops.Prices(game, set, Stream("prices"));

        if (set.On("doors"))
        {
            var doors = new Doors(game);
            res.Doors = doors.Shuffle(Stream("doors"), set["doors"], set["door-towns"] == "all");
            res.DoorsKept = doors.Skipped;
            doors.Apply(res.Doors);
        }
        if (set.On("open-world"))
            res.Opened = OpenWorld.Run(game, set["open-world"]);
        if (set.Yes("music"))
            Music(game.Table("Map/MapListTable"), "m_BGM", Stream("music"));
        if (set.Yes("battle-music"))
            Music(game.Table("Enemy/EnemyGroups"), "m_Bgm", Stream("battle music"));

        res.Files = game.ChangedFiles();
        return res;
    }

    // every place with the same track gets the same new one
    static void Music(Table table, string field, Rng rng)
    {
        var old = table.Rows.Select(r => r[field].Int).Where(v => v != 0).Distinct().Order().ToList();
        var now = old.ToList();
        rng.Shuffle(now);
        var map = old.Zip(now).ToDictionary(p => p.First, p => p.Second);
        foreach (var r in table.Rows)
            if (map.TryGetValue(r[field].Int, out var v) && v != r[field].Int)
                r[field].Int = v;
    }

    public static byte[] BuildPak(Result res) =>
        PakWriter.Build(Mount, res.Files.Select(f => (f.Path[Mount.Length..], f.Data)));
}
