using System.Security.Cryptography;
using System.Text;

namespace Ot0Rando.Pak;

// small v11 patch pak, uncompressed and unencrypted
public static class PakWriter
{
    const uint Magic = 0x5A6F12E1;
    const uint EntryFlags = 0xE0000000;   // offset and sizes all fit in 32 bits, not compressed

    public static byte[] Build(string mount, IEnumerable<(string Path, byte[] Data)> files)
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        var encoded = new List<byte>();
        var at = new SortedDictionary<string, int>(StringComparer.Ordinal);

        foreach (var (path, data) in files.OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            at[path] = encoded.Count;
            encoded.AddRange(BitConverter.GetBytes(EntryFlags));
            encoded.AddRange(BitConverter.GetBytes((uint)ms.Position));
            encoded.AddRange(BitConverter.GetBytes((uint)data.Length));

            w.Write(0L);
            w.Write((long)data.Length);
            w.Write((long)data.Length);
            w.Write(0);
            w.Write(SHA1.HashData(data));
            w.Write((byte)0);
            w.Write(0);
            w.Write(data);
        }

        const ulong hashSeed = 0x07E0;   // anything works, the game reads it back from the index
        var hashes = Part(p =>
        {
            p.Write(at.Count);
            foreach (var (path, offset) in at)
            {
                p.Write(PathHash(path, hashSeed));
                p.Write(offset);
            }
            p.Write(0);
        });
        var dirs = Part(p => WriteDirectories(p, at));

        long indexAt = ms.Position;
        byte[] Index(long size) => Part(p =>
        {
            WriteString(p, mount);
            p.Write(at.Count);
            p.Write(hashSeed);
            long next = indexAt + size;
            foreach (var part in new[] { hashes, dirs })
            {
                p.Write(1);
                p.Write(next);
                p.Write((long)part.Length);
                p.Write(SHA1.HashData(part));
                next += part.Length;
            }
            p.Write(encoded.Count);
            p.Write(encoded.ToArray());
            p.Write(0);
        });
        var index = Index(Index(0).Length);

        w.Write(index);
        w.Write(hashes);
        w.Write(dirs);

        w.Write(new byte[17]);   // no encryption key id, not encrypted
        w.Write(Magic);
        w.Write(11);
        w.Write(indexAt);
        w.Write((long)index.Length);
        w.Write(SHA1.HashData(index));
        w.Write(new byte[160]);
        return ms.ToArray();
    }

    static void WriteDirectories(BinaryWriter w, SortedDictionary<string, int> at)
    {
        var dirs = new SortedDictionary<string, List<(string, int)>>(StringComparer.Ordinal) { ["/"] = [] };
        foreach (var (path, offset) in at)
        {
            for (int i = path.IndexOf('/'); i >= 0; i = path.IndexOf('/', i + 1))
                dirs.TryAdd(path[..(i + 1)], []);
            int cut = path.LastIndexOf('/') + 1;
            dirs[cut == 0 ? "/" : path[..cut]].Add((path[cut..], offset));
        }

        w.Write(dirs.Count);
        foreach (var (dir, files) in dirs)
        {
            WriteString(w, dir);
            w.Write(files.Count);
            foreach (var (name, offset) in files)
            {
                WriteString(w, name);
                w.Write(offset);
            }
        }
    }

    // fnv-1a over the lowercase utf-16 path
    static ulong PathHash(string path, ulong seed)
    {
        ulong h = 0xCBF29CE484222325 + seed;
        foreach (byte b in Encoding.Unicode.GetBytes(path.ToLowerInvariant()))
            h = (h ^ b) * 0x100000001B3;
        return h;
    }

    static byte[] Part(Action<BinaryWriter> write)
    {
        var ms = new MemoryStream();
        write(new BinaryWriter(ms));
        return ms.ToArray();
    }

    static void WriteString(BinaryWriter w, string s)
    {
        w.Write(s.Length + 1);
        w.Write(Encoding.ASCII.GetBytes(s + '\0'));
    }
}
