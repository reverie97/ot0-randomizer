using System.Diagnostics;

namespace Ot0Rando;

public static class Install
{
    const string GameProcess = "Octopath_Traveler0-Win64-Shipping";

    public static string Target(string gamePak) => Path.Combine(Path.GetDirectoryName(gamePak)!, Randomizer.PakName);

    public static string Add(string gamePak, byte[] pak)
    {
        CheckClosed();
        var target = Target(gamePak);
        WriteFile(target, pak);
        return target;
    }

    public static bool Remove(string gamePak)
    {
        CheckClosed();
        if (!File.Exists(Target(gamePak)))
            return false;
        File.Delete(Target(gamePak));
        return true;
    }

    public static void WriteFile(string path, byte[] data)
    {
        File.WriteAllBytes(path + ".tmp", data);
        File.Move(path + ".tmp", path, overwrite: true);
    }

    static void CheckClosed()
    {
        if (Process.GetProcessesByName(GameProcess).Length > 0)
            throw new InvalidOperationException("Octopath Traveler 0 is running. Close it first.");
    }
}
