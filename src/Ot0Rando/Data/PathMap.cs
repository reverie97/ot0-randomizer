using System.Buffers.Binary;

namespace Ot0Rando.Data;

// walk points of one map. labels on them mark where exits lead and where arrivals land
public sealed class PathMap
{
    public sealed record Node(string Name, float X, float Y, float Z, string Spawn, string Exit, string[] Links);

    public string Label { get; }
    public Asset Asset { get; }
    public byte[] Uexp { get; }
    public IReadOnlyList<Node> Nodes { get; }

    public PathMap(string label, Asset asset, byte[] uexp)
    {
        Label = label;
        Asset = asset;
        Uexp = uexp;

        int p = 14, count = Int(ref p);
        var nodes = new List<Node>(count);
        for (int i = 0; i < count; i++)
            nodes.Add(ReadNode(ref p));
        if (p != uexp.Length - 4)
            throw new InvalidDataException($"{label}: path data has an unexpected layout.");
        Nodes = nodes;
    }

    Node ReadNode(ref int p)
    {
        var name = Name(ref p);
        // unversioned property header: 16 properties, then a bit for each one that's zero
        if (BinaryPrimitives.ReadUInt16LittleEndian(Uexp.AsSpan(p)) != 0x2180)
            throw new InvalidDataException($"{Label}: path data has an unexpected layout.");
        int zero = BinaryPrimitives.ReadUInt16LittleEndian(Uexp.AsSpan(p + 2));
        p += 4;
        bool Has(int bit) => (zero >> bit & 1) == 0;

        if (Has(0)) p += 4 + BinaryPrimitives.ReadInt32LittleEndian(Uexp.AsSpan(p));
        float x = Has(1) ? Float(ref p) : 0, y = Has(2) ? Float(ref p) : 0, z = Has(3) ? Float(ref p) : 0;
        for (int i = 4; i < 9; i++)
            if (Has(i)) p++;
        var spawn = Has(9) ? Name(ref p) : "";
        var exit = Has(10) ? Name(ref p) : "";
        if (Has(11)) p += 8;
        if (Has(12)) p += 4;
        if (Has(13)) p += 4;
        var links = Has(14) ? List(ref p) : [];
        if (Has(15)) List(ref p);
        return new Node(name, x, y, z, spawn, exit, links);
    }

    int Int(ref int p) => BinaryPrimitives.ReadInt32LittleEndian(Uexp.AsSpan((p += 4) - 4));
    float Float(ref int p) => BinaryPrimitives.ReadSingleLittleEndian(Uexp.AsSpan((p += 4) - 4));

    string Name(ref int p)
    {
        int i = Int(ref p), number = Int(ref p);
        var s = Asset.Names[i];
        return number == 0 ? s : $"{s}_{number - 1}";
    }

    string[] List(ref int p)
    {
        var res = new string[Int(ref p)];
        for (int i = 0; i < res.Length; i++)
            res[i] = Name(ref p);
        return res;
    }
}
