using System.Security.Cryptography;
using System.Text;

namespace Ot0Rando.Pak;

// v11 paks from ue 5.4. only uses the directory index, not the path hashes
public sealed class PakReader : IDisposable
{
    const uint Magic = 0x5A6F12E1;
    const int FooterSize = 221;

    record Entry(long Offset, long Size, long RawSize, int Method, bool Encrypted, int BlockSize, uint[] Blocks);

    readonly FileStream file;
    readonly Aes? aes;
    readonly string[] methods = new string[6];
    readonly Dictionary<string, Entry> entries = new(StringComparer.OrdinalIgnoreCase);
    Oodle? oodle;
    readonly string? oodlePath;

    public IEnumerable<string> Files => entries.Keys;

    public PakReader(string path, byte[]? key = null, string? oodlePath = null)
    {
        this.oodlePath = oodlePath;
        file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (key != null)
        {
            aes = Aes.Create();
            aes.Key = key;
        }

        var r = new BinaryReader(new MemoryStream(file.Length < FooterSize ? new byte[FooterSize] : ReadAt(file.Length - FooterSize, FooterSize)));
        r.ReadBytes(16);
        bool encrypted = r.ReadByte() != 0;
        if (r.ReadUInt32() != Magic)
            throw new InvalidDataException($"{Path.GetFileName(path)} isn't a pak this can read.");
        int version = r.ReadInt32();
        if (version != 11)
            throw new InvalidDataException($"Pak version {version} isn't supported, expected 11.");
        long indexOffset = r.ReadInt64(), indexSize = r.ReadInt64();
        var sha = r.ReadBytes(20);
        methods[0] = "";
        for (int i = 1; i <= 5; i++)
            methods[i] = Encoding.ASCII.GetString(r.ReadBytes(32)).TrimEnd('\0');

        if (encrypted && aes is null)
            throw new InvalidDataException("The pak is encrypted and no AES key was given.");

        var index = Index(indexOffset, indexSize, sha, encrypted);
        string mount = ReadString(index);
        index.ReadInt32();   // file count
        index.ReadUInt64();  // hash seed
        if (index.ReadInt32() != 0)
            index.ReadBytes(36);
        if (index.ReadInt32() == 0)
            throw new InvalidDataException("The pak has no directory index.");
        long dirOffset = index.ReadInt64(), dirSize = index.ReadInt64();
        var dirSha = index.ReadBytes(20);
        var encoded = index.ReadBytes(index.ReadInt32());

        var dirs = Index(dirOffset, dirSize, dirSha, encrypted);
        for (int d = dirs.ReadInt32(); d > 0; d--)
        {
            string dir = ReadString(dirs).TrimStart('/');
            for (int f = dirs.ReadInt32(); f > 0; f--)
            {
                string name = ReadString(dirs);
                int at = dirs.ReadInt32();
                if (at >= 0)
                    entries[mount + dir + name] = Decode(encoded, at);
            }
        }
    }

    public bool Contains(string path) => entries.ContainsKey(path);

    public byte[] Read(string path)
    {
        if (!entries.TryGetValue(path, out var e))
            throw new FileNotFoundException($"{path} isn't in the pak.");

        // every entry repeats its header in front of the data
        long data = e.Offset + 53 + (e.Method != 0 ? 4 + 16 * e.Blocks.Length : 0);
        if (e.Method == 0)
            return Crypt(ReadAt(data, Pad(e.Size, e.Encrypted)), e.Encrypted)[..(int)e.Size];

        var res = new byte[e.RawSize];
        int done = 0;
        foreach (uint size in e.Blocks)
        {
            var block = Crypt(ReadAt(data, Pad(size, e.Encrypted)), e.Encrypted).AsSpan(0, (int)size);
            int want = (int)Math.Min(e.BlockSize, e.RawSize - done);
            Unpack(methods[e.Method], block, want).CopyTo(res, done);
            done += want;
            data += Pad(size, e.Encrypted);
        }
        if (done != e.RawSize)
            throw new InvalidDataException($"{path} only unpacked to {done} of {e.RawSize} bytes.");
        return res;
    }

    byte[] Unpack(string method, ReadOnlySpan<byte> src, int rawSize)
    {
        if (method != "Oodle")
            throw new InvalidDataException($"Unknown compression '{method}'.");
        oodle ??= Oodle.Load(oodlePath);
        return oodle.Decompress(src, rawSize);
    }

    static Entry Decode(byte[] encoded, int at)
    {
        var r = new BinaryReader(new MemoryStream(encoded, at, encoded.Length - at));
        uint flags = r.ReadUInt32();
        int method = (int)(flags >> 23 & 0x3F);
        bool encrypted = (flags >> 22 & 1) != 0;
        int count = (int)(flags >> 6 & 0xFFFF);
        int blockSize = (flags & 0x3F) == 0x3F ? r.ReadInt32() : (int)(flags & 0x3F) << 11;

        long Num(int bit) => (flags >> bit & 1) != 0 ? r.ReadUInt32() : r.ReadInt64();
        long offset = Num(31), raw = Num(30);
        long size = method != 0 ? Num(29) : raw;

        // left at 0 when the whole file fits in one block
        if (count == 1)
            blockSize = (int)raw;

        uint[] blocks = [];
        if (count == 1 && !encrypted)
            blocks = [(uint)size];
        else if (count > 0)
            blocks = Enumerable.Range(0, count).Select(_ => r.ReadUInt32()).ToArray();
        return new Entry(offset, size, raw, method, encrypted, blockSize, blocks);
    }

    BinaryReader Index(long offset, long size, byte[] sha, bool encrypted)
    {
        var data = Crypt(ReadAt(offset, size), encrypted);
        if (!SHA1.HashData(data).AsSpan().SequenceEqual(sha))
            throw new InvalidDataException(encrypted ? "The AES key doesn't match this pak." : "The pak index is damaged.");
        return new BinaryReader(new MemoryStream(data));
    }

    static long Pad(long size, bool encrypted) => encrypted ? size + 15 & ~15L : size;

    byte[] Crypt(byte[] data, bool encrypted) =>
        encrypted ? aes!.DecryptEcb(data, PaddingMode.None) : data;

    byte[] ReadAt(long offset, long size)
    {
        var buf = new byte[size];
        file.Position = offset;
        file.ReadExactly(buf);
        return buf;
    }

    // negative length means utf-16
    static string ReadString(BinaryReader r)
    {
        int n = r.ReadInt32();
        var s = n < 0 ? Encoding.Unicode.GetString(r.ReadBytes(-n * 2)) : Encoding.UTF8.GetString(r.ReadBytes(n));
        return s.TrimEnd('\0');
    }

    public void Dispose()
    {
        file.Dispose();
        aes?.Dispose();
        oodle?.Dispose();
    }
}
