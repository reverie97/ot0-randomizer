namespace Ot0Rando;

public sealed record Option(string Name, string Label, string Default, string Values, string Help)
{
    public string Section { get; init; } = "";

    public string Check(string value)
    {
        value = value.Trim().ToLowerInvariant();
        if (Values.Contains(".."))
        {
            var ends = Values.Split("..");
            if (!int.TryParse(value, out int n) || n < int.Parse(ends[0]) || n > int.Parse(ends[1]))
                throw new SettingsException($"{Name} has to be a number from {ends[0]} to {ends[1]}, not '{value}'");
            return n.ToString();
        }
        return Values.Split('|').Contains(value) ? value
            : throw new SettingsException($"{Name} can be {Values.Replace("|", ", ")}, not '{value}'");
    }
}

public sealed class SettingsException(string message) : Exception(message);

public sealed class Settings
{
    const string YesNo = "yes|no", Mix = "off|tiers|shuffle|random";

    public static readonly Option[] All =
    [
        .. In("chests",
            new("chests", "Randomize chests?", "tiers", Mix, "off: Chests stay as they are. tiers: Chests swap with others of similar worth. shuffle: Chests swap with any other chest. random: Any item can be in any chest, repeats possible, but every item is still somewhere."),
            new("chest-keep-kind", "Keep item kinds?", "no", YesNo, "Weapons stay weapons, armour stays armour, etc."),
            new("chest-ground", "Include ground items?", "yes", YesNo, "Sparkles on the ground are randomized too."),
            new("chest-black", "Include black chests?", "yes", YesNo, "Black chests are randomized too."),
            new("chest-locked", "Include locked chests?", "yes", YesNo, "Blue chests that need something to open are randomized too."),
            new("chest-money", "Include leaves?", "yes", YesNo, "Chests with leaves in them are randomized too."),
            new("chest-materials", "Include materials?", "no", YesNo, "Chests with crafting materials are randomized too."),
            new("chest-quest", "Include quest chests?", "no", YesNo, "Chests that only exist at some point of a quest or the story are randomized too.")),
        .. In("shops",
            new("shops", "Randomize shops?", "tiers", Mix, "off: Shops stay as they are. tiers: Shops swap items of similar worth. shuffle: Shops swap any items. random: Shops can sell anything, repeats possible."),
            new("shop-group", "Swap items within", "kind", "type|kind|any", "type: Swords swap with swords. kind: Weapons swap with weapons. any: Everything swaps with everything."),
            new("shop-consumables", "Include consumables?", "no", YesNo, "Healing items, soulstones, and nuts are randomized too. Can leave early shops without healing."),
            new("shop-wishvale", "Include Wishvale's shops?", "no", YesNo, "The shops in Wishvale are randomized too."),
            new("price-scale", "Prices", "100", "10..1000", "Buying prices in percent. Nothing costs less than it sells for, so most items stop getting cheaper at around 25."),
            new("price-spread", "Price variation", "0", "0..90", "Moves each price up or down by up to this many percent.")),
        .. In("drops",
            new("drops", "Randomize drops?", "tiers", Mix, "off: Drops stay as they are. tiers: Enemies swap drops of similar worth. shuffle: Enemies swap any drops. random: Enemies can drop anything, repeats possible."),
            new("steals", "Randomize steals?", "tiers", Mix, "off: Steals stay as they are. tiers: Enemies swap steals of similar worth. shuffle: Enemies swap any steals. random: Anything can be stolen, repeats possible."),
            new("drop-steal-mix", "Mix drops and steals?", "no", YesNo, "Drops can turn into steals and the other way around."),
            new("drop-bosses", "Include bosses?", "yes", YesNo, "Bosses are randomized too. They only swap with other bosses."),
            new("drop-rate", "Drop chance", "100", "10..1000", "Drop chance in percent of the normal chance. Many enemies always drop something already."),
            new("steal-rate", "Steal chance", "100", "10..100", "Steal chance in percent of the normal chance.")),
        .. In("enemies",
            new("weaknesses", "Randomize weaknesses?", "shuffle", "off|shuffle|random", "off: Weaknesses stay as they are. shuffle: Enemies keep their number of weaknesses. random: Enemies get 2 to 7 weaknesses."),
            new("weakness-bosses", "Include bosses?", "no", YesNo, "Bosses are randomized too."),
            new("weakness-min-level", "Starting from level", "5", "0..99", "Enemies below this level keep their weaknesses."),
            new("encounters", "Randomize encounters?", "off", "off|level|any", "off: Random battles stay as they are. level: Random battles use enemy groups of a similar level. any: Random battles use any enemy group."),
            new("encounter-band", "Level range", "5", "0..99", "How many levels apart the groups can be when encounters are set to level."),
            new("encounter-rate", "Encounter rate", "100", "10..1000", "How often random battles start, in percent."),
            new("enemy-hp", "Enemy HP", "100", "10..1000", "Percent of the normal HP, bosses included."),
            new("enemy-attack", "Enemy attack", "100", "10..1000", "Percent of the normal attack, physical and elemental, bosses included."),
            new("exp", "EXP", "100", "0..1000", "Percent of the normal EXP."),
            new("jp", "JP", "100", "0..1000", "Percent of the normal JP."),
            new("battle-money", "Leaves from battles", "100", "0..1000", "Percent of the normal leaves.")),
        .. In("world",
            new("doors", "Randomize loading zones?", "off", "off|dungeons|region|kind|any", "off: Loading zones stay as they are. dungeons: Only doors inside dungeons move. region: Doors swap within the same region and kind of place. kind: Towns swap with towns, dungeons with dungeons. any: Every door can lead anywhere."),
            new("door-towns", "Town entrances", "gates", "gates|all", "gates: Only the main way into a town moves, so the town still gets added to your map. all: Doors inside towns move too."),
            new("open-world", "Open world?", "off", "off|story|all", "off: Fast travel only works to places you have been to. story: Fast travel to any place the story does not lock. all: Fast travel everywhere on the map."),
            new("music", "Shuffle area music?", "no", YesNo, "Shuffle area music."),
            new("battle-music", "Shuffle battle music?", "no", YesNo, "Shuffle battle music.")),
    ];

    static readonly string[] AllOff = ["chests=off", "shops=off", "drops=off", "steals=off", "weaknesses=off"];

    // later entries win
    public static readonly Dictionary<string, (string Help, string[] Set)> Presets = new()
    {
        ["default"] = ("Chests, shops, drops, steals, and weaknesses, balanced.", []),
        ["chests"] = ("Only chests.", [.. AllOff, "chests=shuffle"]),
        ["items"] = ("Chests, shops, drops, and steals.", ["weaknesses=off"]),
        ["doors"] = ("Only loading zones.", [.. AllOff, "doors=kind"]),
        ["enemies"] = ("Only weaknesses and random battles.", [.. AllOff, "weaknesses=shuffle", "encounters=level"]),
        ["open"] = ("Same as default, with the entire map open for fast travel.", ["open-world=all"]),
        ["chaos"] = ("Everything, with no balancing.",
        [
            "chests=shuffle", "chest-materials=yes", "shops=shuffle", "shop-group=any", "shop-wishvale=yes", "price-spread=50",
            "drops=shuffle", "steals=shuffle", "drop-steal-mix=yes", "weaknesses=random", "weakness-bosses=yes",
            "encounters=level", "encounter-band=15", "doors=any", "music=yes", "battle-music=yes"
        ]),
        ["off"] = ("Nothing. A base for your own mix.", AllOff),
    };

    readonly Dictionary<string, string> values = All.ToDictionary(o => o.Name, o => o.Default);

    public string this[string name] => values[name];
    public bool Yes(string name) => values[name] == "yes";
    public bool On(string name) => values[name] is not ("off" or "no");
    public int Number(string name) => int.Parse(values[name]);

    public void Set(string name, string value)
    {
        name = name.Trim().ToLowerInvariant();
        var o = All.FirstOrDefault(o => o.Name == name) ?? throw new SettingsException($"no setting called '{name}'");
        values[name] = o.Check(value);
    }

    public void Use(string preset)
    {
        if (!Presets.TryGetValue(preset.ToLowerInvariant(), out var p))
            throw new SettingsException($"no preset called '{preset}', there's {string.Join(", ", Presets.Keys)}");
        foreach (var o in All)
            values[o.Name] = o.Default;
        foreach (var s in p.Set)
            Set(s.Split('=')[0], s.Split('=')[1]);
    }

    public void Load(IEnumerable<string> lines)
    {
        int n = 0;
        foreach (var raw in lines)
        {
            n++;
            var line = raw.Trim();
            if (line == "" || line[0] is ';' or '#' or '[')
                continue;
            int eq = line.IndexOf('=');
            if (eq < 0)
                throw new SettingsException($"line {n} isn't 'name = value'");
            Set(line[..eq], line[(eq + 1)..]);
        }
    }

    public string ToIni()
    {
        var w = new StringWriter();
        foreach (var s in All.GroupBy(o => o.Section))
        {
            w.WriteLine($"[{s.Key}]");
            foreach (var o in s)
            {
                w.WriteLine($"; {o.Help}");
                w.WriteLine($"; {o.Values.Replace("|", ", ").Replace("..", " to ")}");
                w.WriteLine($"{o.Name} = {values[o.Name]}");
                w.WriteLine();
            }
        }
        return w.ToString();
    }

    static IEnumerable<Option> In(string section, params Option[] options) => options.Select(o => o with { Section = section });
}
