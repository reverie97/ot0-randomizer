using System.Diagnostics;
using System.Text;
using Ot0Rando;

const string Usage = """
    ot0-rando make [options]       makes a randomized pak and its spoiler log
    ot0-rando remove               takes the randomizer out of the game folder
    ot0-rando settings [options]   prints a settings file with every setting explained
    ot0-rando presets              lists the presets
    ot0-rando list                 prints every setting and preset for the in-game menu
    ot0-rando install              installs a seed that was already made (--from)

    Options:
      --seed <text>          any text, same seed and settings give the same result (default: random)
      --preset <name>        start from a preset
      --settings <file>      then read a settings file
      --set <name=value>     then change one setting, can be used more than once
      --out <folder>         where to put the result (default: seeds\<seed>)
      --from <folder>        the seed to install
      --wait <pid>           wait for that program to close before installing
      --launch               start the game through Steam after installing
      --install              also copy the pak into the game folder
      --game <folder>        game folder, if it isn't found on its own
      --key <hex>            AES key of the game's pak, if there's no aes.txt here
      --oodle <dll>          oo2core DLL, if none is found on its own
    """;

try
{
    var opt = Options.Parse(args);
    switch (opt.Command)
    {
        case "make": Make(opt); break;
        case "remove":
            Console.WriteLine(Install.Remove(Pak(opt)) ? "Removed." : "It wasn't installed.");
            Mark("");
            break;
        case "install": InstallSeed(opt); break;
        case "list": List(); break;
        case "settings": Console.Write(opt.Settings.ToIni()); break;
        case "presets":
            foreach (var (name, p) in Settings.Presets)
                Console.WriteLine($"{name,-10} {p.Help}");
            break;
        default: Console.WriteLine(Usage); return opt.Command == "" ? 0 : 1;
    }
    return 0;
}
catch (Exception e) when (e is SettingsException or UsageException or InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine("error: " + e.Message);
    return 1;
}

static void Make(Options opt)
{
    var pak = Pak(opt);
    using var game = new Game(pak, Key(opt), opt.Oodle);
    var res = Randomizer.Run(game, opt.Settings, opt.Seed);
    if (res.Files.Count == 0)
        throw new InvalidOperationException("Every setting is off, there's nothing to make.");
    var data = Randomizer.BuildPak(res);

    var folder = opt.Out ?? Path.Combine("seeds", string.Concat(opt.Seed.Split(Path.GetInvalidFileNameChars())));
    Directory.CreateDirectory(folder);
    Install.WriteFile(Path.Combine(folder, Randomizer.PakName), data);
    Install.WriteFile(Path.Combine(folder, "spoiler.txt"), Encoding.UTF8.GetBytes(new Spoiler(game, res).Write()));
    Install.WriteFile(Path.Combine(folder, "settings.ini"), Encoding.UTF8.GetBytes(opt.Settings.ToIni()));

    Console.WriteLine($"Seed {opt.Seed}: {res.Files.Count} files, {data.Length / 1024.0 / 1024:0.0} MB");
    Console.WriteLine(Path.GetFullPath(folder));
    if (opt.Install)
    {
        Console.WriteLine($"Installed to {Install.Add(pak, data)}");
        Mark(new DirectoryInfo(folder).Name);
    }
}

// the menu shows this one as in use
static void Mark(string seed)
{
    var seeds = Path.Combine(AppContext.BaseDirectory, "seeds");
    if (Directory.Exists(seeds))
        File.WriteAllText(Path.Combine(seeds, "installed.txt"), seed);
}

static void InstallSeed(Options opt)
{
    var file = Path.Combine(opt.From ?? throw new UsageException("install needs --from <folder>"), Randomizer.PakName);
    if (!File.Exists(file))
        throw new UsageException($"There's no {Randomizer.PakName} in {opt.From}.");
    var pak = Pak(opt);
    WaitFor(opt.Wait);
    Console.WriteLine($"Installed to {Install.Add(pak, File.ReadAllBytes(file))}");
    Mark(new DirectoryInfo(opt.From).Name);
    if (opt.Launch)
        Process.Start(new ProcessStartInfo("steam://rungameid/3014320") { UseShellExecute = true });
}

static void WaitFor(int pid)
{
    if (pid == 0) return;
    try { Process.GetProcessById(pid).WaitForExit(); }
    catch (ArgumentException) { } // already closed
}

// tab separated, read by the menu dll
static void List()
{
    foreach (var o in Settings.All)
        Console.WriteLine(string.Join('\t', "option", o.Section, o.Name, o.Label, o.Default, o.Values, o.Help));
    foreach (var (name, p) in Settings.Presets)
        Console.WriteLine(string.Join('\t', "preset", name, p.Help, string.Join(',', p.Set)));
}

static string Pak(Options opt) => SteamLibrary.FindPak(opt.Game)
    ?? throw new UsageException("Couldn't find the game. Point to its folder with --game.");

static byte[] Key(Options opt)
{
    var file = new[] { Environment.CurrentDirectory, AppContext.BaseDirectory }.Select(d => Path.Combine(d, "aes.txt")).FirstOrDefault(File.Exists);
    var hex = opt.Key ?? (file is null ? null : File.ReadAllText(file))
        ?? throw new UsageException("The game's pak is encrypted. Put its AES key in aes.txt or use --key.");
    hex = hex.Trim();
    if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        hex = hex[2..];
    return hex.Length == 64 && hex.All(char.IsAsciiHexDigit) ? Convert.FromHexString(hex)
        : throw new UsageException("The AES key has to be 64 hex digits.");
}

sealed class UsageException(string message) : Exception(message);

sealed class Options
{
    public string Command = "", Seed = Random.Shared.Next(100_000_000).ToString("00000000");
    public string? Out, Game, Key, Oodle, From;
    public int Wait;
    public bool Install, Launch;
    public Settings Settings = new();

    public static Options Parse(string[] args)
    {
        var o = new Options { Command = args.FirstOrDefault("") };
        string? preset = null, file = null;
        var sets = new List<string>();
        for (int i = 1; i < args.Length; i++)
        {
            string Next() => ++i < args.Length ? args[i] : throw new UsageException($"{args[i - 1]} needs a value");
            switch (args[i])
            {
                case "--seed": o.Seed = Next().Trim(); break;
                case "--preset": preset = Next(); break;
                case "--settings": file = Next(); break;
                case "--set": sets.Add(Next()); break;
                case "--out": o.Out = Next(); break;
                case "--game": o.Game = Next(); break;
                case "--key": o.Key = Next(); break;
                case "--oodle": o.Oodle = Next(); break;
                case "--from": o.From = Next(); break;
                case "--wait": o.Wait = int.TryParse(Next(), out int pid) ? pid : throw new UsageException("--wait needs a process id"); break;
                case "--launch": o.Launch = true; break;
                case "--install": o.Install = true; break;
                default: throw new UsageException($"unknown option '{args[i]}'");
            }
        }
        if (o.Seed == "" || string.Concat(o.Seed.Split(Path.GetInvalidFileNameChars())).Trim('.', ' ') == "")
            throw new UsageException("that seed can't be used as a folder name");

        if (preset is not null)
            o.Settings.Use(preset);
        if (file is not null)
            o.Settings.Load(File.ReadAllLines(file));
        foreach (var s in sets)
            o.Settings.Set(s.Split('=')[0], s.Contains('=') ? s[(s.IndexOf('=') + 1)..] : throw new UsageException($"--set needs name=value, not '{s}'"));
        return o;
    }
}
