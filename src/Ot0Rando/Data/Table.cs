using System.Buffers.Binary;

namespace Ot0Rando.Data;

public sealed class Row(Value value)
{
    public int Id => (int)this["m_id"].Int;

    public Value this[string field]
    {
        get
        {
            foreach (var (key, v) in value.Fields!)
                if (key.Text == field)
                    return v;
            throw new KeyNotFoundException($"No field '{field}' in this table.");
        }
    }
}

// normal uasset header, and one export holding a MessagePack blob
public sealed class Table
{
    const int BlobStart = 10;   // 4 zero bytes, 00 03, blob length
    static ReadOnlySpan<byte> Tag => [0xC1, 0x83, 0x2A, 0x9E];

    readonly byte[] uasset, uexp;
    readonly Value root;

    public string Path { get; }
    public IReadOnlyList<Row> Rows { get; }

    public Table(string path, byte[] uasset, byte[] uexp)
    {
        Path = path;
        this.uasset = uasset;
        this.uexp = uexp;

        int size = BinaryPrimitives.ReadInt32LittleEndian(uexp.AsSpan(6));
        if (uexp[5] != 3 || size + BlobStart + 8 != uexp.Length || !uexp.AsSpan(uexp.Length - 4).SequenceEqual(Tag))
            throw new InvalidDataException($"{path} isn't laid out like the other data tables.");

        int pos = BlobStart;
        root = Value.Read(uexp, ref pos);
        if (pos != BlobStart + size)
            throw new InvalidDataException($"{path} has data left over after the table.");
        if (root.Fields is not [({ Text: "m_DataList" }, { Items: { } rows })])
            throw new InvalidDataException($"{path} has no m_DataList.");
        Rows = rows.Select(r => new Row(r)).ToList();

        // proves the parser before anything gets changed
        var (_, same) = Build();
        if (!same.AsSpan().SequenceEqual(uexp))
            throw new InvalidDataException($"{path} doesn't rebuild to the same bytes.");
    }

    public (byte[] Uasset, byte[] Uexp) Build()
    {
        var ms = new MemoryStream();
        ms.Write(uexp, 0, BlobStart);
        root.Write(ms);
        ms.Write(uexp, uexp.Length - 8, 8);
        var data = ms.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(6), data.Length - BlobStart - 8);

        var head = (byte[])uasset.Clone();
        if (data.Length != uexp.Length)
        {
            // the header stores the export size and the end of the data, nothing else moves
            Replace(head, uexp.Length - 4, data.Length - 4);
            Replace(head, uasset.Length + uexp.Length - 4, uasset.Length + data.Length - 4);
        }
        return (head, data);
    }

    public bool Changed => !Build().Uexp.AsSpan().SequenceEqual(uexp);

    void Replace(byte[] head, long old, long now)
    {
        Span<byte> want = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(want, old);
        int at = uasset.AsSpan().IndexOf(want);
        if (at < 0 || uasset.AsSpan(at + 1).IndexOf(want) >= 0)
            throw new InvalidDataException($"{Path}: couldn't find the size field to update.");
        BinaryPrimitives.WriteInt64LittleEndian(head.AsSpan(at), now);
    }
}
