using System.Text.RegularExpressions;

namespace Ot0Rando;

public static class SteamLibrary
{
    const string PakPath = @"Octopath_Traveler0\Content\Paks\pakchunk0-Windows.pak";

    public static IEnumerable<string> GameFolders()
    {
        var steam = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        var libraries = new List<string> { steam };
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"(.+?)\""))
                libraries.Add(m.Groups[1].Value.Replace(@"\\", @"\"));

        return libraries.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(l => Path.Combine(l, "steamapps", "common"))
            .Where(Directory.Exists)
            .SelectMany(Directory.GetDirectories);
    }

    public static string? FindPak(string? gameFolder = null)
    {
        var folders = gameFolder is null ? GameFolders() : [gameFolder];
        return folders.Select(d => Path.Combine(d, PakPath)).FirstOrDefault(File.Exists);
    }
}
