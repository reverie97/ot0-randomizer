using System.Buffers.Binary;
using System.Text;

namespace Ot0Rando.Data;

// header half of a cooked uasset/umap (ue 5.4, unversioned). only knows enough to rename
// things and move everything after them
public sealed class Asset
{
    const int ExportSize = 96, SerialOffset = 36;

    readonly byte[] head;
    readonly List<int> offsets = [];    // int32 file offsets in the summary
    readonly int bulkAt, tocAt, nameOffset, namesEnd, exportCount, exportOffset;
    readonly List<string> names = [];
    readonly HashSet<int> renamed = [];

    public string Path { get; }
    public IReadOnlyList<string> Names => names;
    public bool Changed => renamed.Count > 0;

    public Asset(string path, byte[] head)
    {
        Path = path;
        this.head = head;

        int p = 24;
        if (Int(0) != unchecked((int)0x9E2A83C1) || Int(p) != 0)
            throw new InvalidDataException($"{path} isn't a cooked asset.");
        p += 4;
        offsets.Add(p);                 // header size
        p += 4;
        p += 4 + Int(p);                // package name
        p += 4;                         // flags
        int nameCount = Int(p);
        nameOffset = Int(p + 4);
        p += 8;
        Offset(p + 4); p += 8;          // soft object paths
        Offset(p + 4); p += 8;          // gatherable text
        exportCount = Int(p);
        exportOffset = Int(p + 4);
        Offset(p + 4); p += 8;
        Offset(p + 4); p += 8;          // imports
        int depends = Int(p);
        Offset(p); p += 4;
        Offset(p + 4); p += 8;          // soft package refs
        Offset(p); p += 4;              // searchable names
        Offset(p); p += 4;              // thumbnails
        p += 16;                        // guid
        p += 4 + Int(p) * 8;            // generations
        p += 10; p += 4 + Int(p);       // engine versions
        p += 10; p += 4 + Int(p);
        p += 4;                         // compression
        p += 4 + Int(p) * 16;
        p += 4;                         // package source
        if (Int(p) != 0)
            throw new InvalidDataException($"{path} has an unexpected header.");
        p += 4;
        Offset(p); p += 4;              // asset registry
        bulkAt = p; p += 8;
        Offset(p); p += 4;              // world tile info
        p += 4 + Int(p) * 4;            // chunk ids
        Offset(p + 4); p += 8;          // preload dependencies
        p += 4;
        tocAt = p; p += 8;
        Offset(p); p += 4;              // data resources
        if (p != nameOffset || depends - exportOffset != exportCount * ExportSize || Int(offsets[0]) != head.Length)
            throw new InvalidDataException($"{path} has an unexpected header.");

        p = nameOffset;
        for (int i = 0; i < nameCount; i++)
            names.Add(ReadName(ref p));
        namesEnd = p;
        if (exportCount > 0 && Long(exportOffset + SerialOffset) != head.Length)
            throw new InvalidDataException($"{path} has an unexpected export table.");
    }

    int Int(int at) => BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(at));
    long Long(int at) => BinaryPrimitives.ReadInt64LittleEndian(head.AsSpan(at));
    void Offset(int at) => offsets.Add(at);

    string ReadName(ref int p)
    {
        int n = Int(p);
        p += 4;
        var s = n >= 0 ? Encoding.Latin1.GetString(head, p, n - 1) : Encoding.Unicode.GetString(head, p, -n * 2 - 2);
        p += (n >= 0 ? n : -n * 2) + 4;
        return s;
    }

    // object name, and where its data sits in the .uexp
    public IEnumerable<(string Name, int Start, int Size)> Exports()
    {
        for (int i = 0; i < exportCount; i++)
        {
            int at = exportOffset + i * ExportSize, number = Int(at + 20);
            var name = names[Int(at + 16)];
            yield return (number == 0 ? name : $"{name}_{number - 1}", (int)(Long(at + SerialOffset) - head.Length), (int)Long(at + SerialOffset - 8));
        }
    }

    public void Rename(IReadOnlyDictionary<string, string> map)
    {
        for (int i = 0; i < names.Count; i++)
            if (map.TryGetValue(names[i], out var now))
            {
                names[i] = now;
                renamed.Add(i);
            }
    }

    public byte[] Build()
    {
        var table = new MemoryStream();
        int p = nameOffset;
        for (int i = 0; i < names.Count; i++)
        {
            int from = p;
            ReadName(ref p);
            if (renamed.Contains(i))
                WriteName(table, names[i]);
            else
                table.Write(head, from, p - from);
        }

        int move = (int)table.Length - (namesEnd - nameOffset);
        var res = new byte[head.Length + move];
        head.AsSpan(0, nameOffset).CopyTo(res);
        table.ToArray().CopyTo(res, nameOffset);
        head.AsSpan(namesEnd).CopyTo(res.AsSpan(namesEnd + move));

        foreach (int at in offsets)
            if (Int(at) >= namesEnd)
                BinaryPrimitives.WriteInt32LittleEndian(res.AsSpan(at), Int(at) + move);
        foreach (int at in new[] { bulkAt, tocAt })
            if (Long(at) >= namesEnd)
                BinaryPrimitives.WriteInt64LittleEndian(res.AsSpan(at), Long(at) + move);
        for (int i = 0; i < exportCount; i++)
        {
            int at = exportOffset + i * ExportSize + SerialOffset;
            BinaryPrimitives.WriteInt64LittleEndian(res.AsSpan(at + move), Long(at) + move);
        }
        return res;
    }

    static void WriteName(Stream s, string name)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(b, name.Length + 1);
        s.Write(b);
        s.Write(Encoding.Latin1.GetBytes(name));
        s.WriteByte(0);
        BinaryPrimitives.WriteUInt32LittleEndian(b, NameHash(name));
        s.Write(b);
    }

    // two 16-bit halves: case-insensitive hash, then case-sensitive
    static uint NameHash(string name)
    {
        uint lo = 0, hi = ~0u;
        foreach (char c in name)
        {
            lo = lo >> 8 ^ Msb[(byte)(lo ^ char.ToUpperInvariant(c))];
            uint ch = c;
            for (int i = 0; i < 4; i++, ch >>= 8)
                hi = hi >> 8 ^ Lsb[(byte)(hi ^ ch)];
        }
        return lo & 0xFFFF | ~hi << 16;
    }

    static readonly uint[] Msb = Crc(i => i << 24, v => (int)v < 0 ? v << 1 ^ 0x04C11DB7 : v << 1);
    static readonly uint[] Lsb = Crc(i => i, v => (v & 1) != 0 ? v >> 1 ^ 0xEDB88320 : v >> 1);

    static uint[] Crc(Func<uint, uint> start, Func<uint, uint> step)
    {
        var t = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            t[i] = start(i);
            for (int k = 0; k < 8; k++)
                t[i] = step(t[i]);
        }
        return t;
    }
}
