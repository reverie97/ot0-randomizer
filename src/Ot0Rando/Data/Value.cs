using System.Buffers.Binary;
using System.Text;

namespace Ot0Rando.Data;

// one MessagePack value. keeps the original bytes until something changes it, so an
// untouched table writes back exactly as it was
public sealed class Value
{
    byte[] raw = [];

    public List<Value>? Items { get; private set; }
    public List<(Value Key, Value Value)>? Fields { get; private set; }

    public bool IsInt => Items is null && Fields is null && (raw[0] < 0x80 || raw[0] >= 0xE0 || raw[0] is >= 0xCC and <= 0xD3);

    public long Int
    {
        get
        {
            var b = raw.AsSpan(1);
            return raw[0] switch
            {
                < 0x80 => raw[0],
                >= 0xE0 => (sbyte)raw[0],
                0xCC => b[0],
                0xCD => BinaryPrimitives.ReadUInt16BigEndian(b),
                0xCE => BinaryPrimitives.ReadUInt32BigEndian(b),
                0xCF or 0xD3 => BinaryPrimitives.ReadInt64BigEndian(b),
                0xD0 => (sbyte)b[0],
                0xD1 => BinaryPrimitives.ReadInt16BigEndian(b),
                0xD2 => BinaryPrimitives.ReadInt32BigEndian(b),
                _ => throw new InvalidDataException($"0x{raw[0]:X2} isn't a number."),
            };
        }
        set
        {
            if (!IsInt)
                throw new InvalidDataException("Can't put a number in a field that doesn't hold one.");
            if (value != Int)
                raw = Encode(value);
        }
    }

    // same choices as the game's own writer: smallest form that fits, unsigned when positive
    static byte[] Encode(long v)
    {
        var b = new byte[5];
        switch (v)
        {
            case >= -32 and < 128:
                return [(byte)v];
            case >= 0 and <= 0xFF:
                return [0xCC, (byte)v];
            case >= 0 and <= 0xFFFF:
                b[0] = 0xCD;
                BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(1), (ushort)v);
                return b[..3];
            case >= -128 and < 0:
                return [0xD0, (byte)v];
            case >= short.MinValue and < 0:
                b[0] = 0xD1;
                BinaryPrimitives.WriteInt16BigEndian(b.AsSpan(1), (short)v);
                return b[..3];
            case >= int.MinValue and <= int.MaxValue:
                b[0] = 0xD2;
                BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(1), (int)v);
                return b;
            default:
                throw new ArgumentOutOfRangeException(nameof(v), v, "Too big for a table field.");
        }
    }

    public static Value Read(byte[] data, ref int pos)
    {
        int start = pos;
        byte tag = data[pos++];
        var v = new Value();
        int count;
        switch (tag)
        {
            case >= 0x80 and < 0x90: count = tag & 15; goto map;
            case 0xDE: count = Big(data, ref pos, 2); goto map;
            case 0xDF: count = Big(data, ref pos, 4); goto map;
            case >= 0x90 and < 0xA0: count = tag & 15; goto array;
            case 0xDC: count = Big(data, ref pos, 2); goto array;
            case 0xDD: count = Big(data, ref pos, 4); goto array;
            case >= 0xA0 and < 0xC0: pos += tag & 31; break;
            case 0xD9 or 0xC4: count = Big(data, ref pos, 1); pos += count; break;
            case 0xDA or 0xC5: count = Big(data, ref pos, 2); pos += count; break;
            case 0xDB or 0xC6: count = Big(data, ref pos, 4); pos += count; break;
            case < 0x80 or >= 0xE0 or 0xC0 or 0xC2 or 0xC3: break;
            case 0xCC or 0xD0: pos += 1; break;
            case 0xCD or 0xD1: pos += 2; break;
            case 0xCA or 0xCE or 0xD2: pos += 4; break;
            case 0xCB or 0xCF or 0xD3: pos += 8; break;
            default: throw new InvalidDataException($"Unknown MessagePack tag 0x{tag:X2} at 0x{start:X}.");
        }
        v.raw = data[start..pos];
        return v;

    map:
        v.raw = data[start..pos];
        v.Fields = new(count);
        for (int i = 0; i < count; i++)
        {
            var key = Read(data, ref pos);
            v.Fields.Add((key, Read(data, ref pos)));
        }
        return v;

    array:
        v.raw = data[start..pos];
        v.Items = new(count);
        for (int i = 0; i < count; i++)
            v.Items.Add(Read(data, ref pos));
        return v;
    }

    static int Big(byte[] d, ref int pos, int size)
    {
        int n = 0;
        while (size-- > 0)
            n = n << 8 | d[pos++];
        return n;
    }

    public bool Bool => raw[0] == 0xC3;

    public void SetBool(bool value)
    {
        if (raw[0] is not (0xC2 or 0xC3))
            throw new InvalidDataException($"0x{raw[0]:X2} isn't a yes or no.");
        raw = [(byte)(value ? 0xC3 : 0xC2)];
    }

    public void SetFloat(float value)
    {
        if (raw[0] != 0xCA)
            throw new InvalidDataException($"0x{raw[0]:X2} isn't a decimal number.");
        raw = new byte[5];
        raw[0] = 0xCA;
        BinaryPrimitives.WriteSingleBigEndian(raw.AsSpan(1), value);
    }

    public string Text
    {
        get
        {
            int skip = raw[0] switch { >= 0xA0 and < 0xC0 => 1, 0xD9 => 2, 0xDA => 3, 0xDB => 5, 0xC0 => -1, _ => -2 };
            if (skip == -1) return "";
            if (skip == -2) throw new InvalidDataException($"0x{raw[0]:X2} isn't text.");
            return Encoding.UTF8.GetString(raw, skip, raw.Length - skip);
        }
    }

    public void SetText(string text)
    {
        var b = Encoding.UTF8.GetBytes(text);
        if (b.Length >= 32)
            throw new ArgumentException("Only short text is supported.", nameof(text));
        raw = [(byte)(0xA0 | b.Length), .. b];
    }

    public void Write(Stream s)
    {
        s.Write(raw);
        foreach (var i in Items ?? [])
            i.Write(s);
        foreach (var (key, val) in Fields ?? [])
        {
            key.Write(s);
            val.Write(s);
        }
    }
}
