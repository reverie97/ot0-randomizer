using System.Runtime.InteropServices;

namespace Ot0Rando;

// the game has oodle baked into the exe, so borrow oo2core from somewhere else on the machine
// (can't be redistributed, so there's no copy here)
public sealed unsafe class Oodle : IDisposable
{
    const int Kraken = 8;
    const int LevelNormal = 4;

    readonly IntPtr lib;
    readonly delegate* unmanaged<byte*, long, byte*, long, int, int, int, void*, long, void*, void*, void*, long, int, long> decompress;
    readonly delegate* unmanaged<int, byte*, long, byte*, int, void*, void*, void*, void*, long, long> compress;
    readonly delegate* unmanaged<int, long, long> compressBound;

    Oodle(string path)
    {
        try
        {
            lib = NativeLibrary.Load(path);
            decompress = (delegate* unmanaged<byte*, long, byte*, long, int, int, int, void*, long, void*, void*, void*, long, int, long>)
                NativeLibrary.GetExport(lib, "OodleLZ_Decompress").ToPointer();
            compress = (delegate* unmanaged<int, byte*, long, byte*, int, void*, void*, void*, void*, long, long>)
                NativeLibrary.GetExport(lib, "OodleLZ_Compress").ToPointer();
            compressBound = (delegate* unmanaged<int, long, long>)
                NativeLibrary.GetExport(lib, "OodleLZ_GetCompressedBufferSizeNeeded").ToPointer();
        }
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            throw new InvalidDataException($"Couldn't use {path}. It has to be a 64-bit Oodle DLL (oo2core*.dll).");
        }
    }

    public static Oodle Load(string? path = null)
    {
        path ??= Environment.GetEnvironmentVariable("OT0_OODLE") ?? Find();
        if (path is null)
            throw new FileNotFoundException(
                "Couldn't find an Oodle DLL (oo2core*.dll). Pass --oodle <path> or set OT0_OODLE.");
        return new Oodle(Path.GetFullPath(path));
    }

    public byte[] Decompress(ReadOnlySpan<byte> src, int rawSize)
    {
        var dst = new byte[rawSize];
        long got;
        fixed (byte* s = src)
        fixed (byte* d = dst)
            got = decompress(s, src.Length, d, rawSize, 1, 0, 0, null, 0, null, null, null, 0, 3);
        if (got != rawSize)
            throw new InvalidDataException($"Oodle returned {got} bytes, expected {rawSize}.");
        return dst;
    }

    public byte[] Compress(ReadOnlySpan<byte> src)
    {
        var dst = new byte[compressBound(Kraken, src.Length)];
        long n;
        fixed (byte* s = src)
        fixed (byte* d = dst)
            n = compress(Kraken, s, src.Length, d, LevelNormal, null, null, null, null, 0);
        if (n <= 0)
            throw new InvalidOperationException("Oodle compression failed.");
        return dst[..(int)n];
    }

    public void Dispose() => NativeLibrary.Free(lib);

    static string? Find() => Candidates().FirstOrDefault(File.Exists);

    static IEnumerable<string> Candidates()
    {
        foreach (var f in Files(AppContext.BaseDirectory, "oo2core*.dll"))
            yield return f;

        // unreal ships one for its .NET tools
        var epic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Epic Games");
        foreach (var ue in Dirs(epic, "UE_*").OrderDescending())
        {
            var shared = Path.Combine(ue, "Engine", "Source", "Programs", "Shared", "EpicGames.Oodle");
            foreach (var f in Files(shared, "oo2core.dll", SearchOption.AllDirectories))
                if (f.Contains("win-x64", StringComparison.OrdinalIgnoreCase))
                    yield return f;
        }

        // plenty of steam games keep one next to the exe
        foreach (var game in SteamLibrary.GameFolders())
        {
            foreach (var f in Files(game, "oo2core_*_win64.dll"))
                yield return f;
            foreach (var sub in Dirs(game, "*"))
                foreach (var f in Files(sub, "oo2core_*_win64.dll"))
                    yield return f;
        }
    }

    static string[] Files(string dir, string pattern, SearchOption opt = SearchOption.TopDirectoryOnly)
    {
        try { return Directory.Exists(dir) ? Directory.GetFiles(dir, pattern, opt) : []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    static string[] Dirs(string dir, string pattern)
    {
        try { return Directory.Exists(dir) ? Directory.GetDirectories(dir, pattern) : []; }
        catch (UnauthorizedAccessException) { return []; }
    }
}
