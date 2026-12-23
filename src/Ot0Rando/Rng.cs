using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Ot0Rando;

// splitmix64, since Random can change between .NET versions. every shuffle has its own
// stream, so turning one off doesn't change the others
public sealed class Rng(string seed, string stream)
{
    ulong state = BinaryPrimitives.ReadUInt64LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes(stream + "/" + seed)));

    ulong Next()
    {
        ulong z = state += 0x9E3779B97F4A7C15;
        z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9;
        z = (z ^ z >> 27) * 0x94D049BB133111EB;
        return z ^ z >> 31;
    }

    public int Below(int n) => (int)Math.BigMul(Next(), (ulong)n, out _);

    public void Shuffle<T>(IList<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Below(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    // picking at random leaves some values out, so those replace repeats
    public void PlaceMissing<T, V>(List<T> slots, List<V> values, Func<T, V> get, Action<T, V> set, Func<T, V, bool> fits) where V : notnull
    {
        foreach (var v in values.Except(slots.Select(get)).ToList())
        {
            var count = slots.CountBy(get).ToDictionary();
            var free = slots.Where(s => count[get(s)] > 1 && fits(s, v)).ToList();
            if (free.Count > 0)
                set(free[Below(free.Count)], v);
        }
    }

    // trySwap decides if a swap is allowed
    public void Swap(int count, Action<int, int> trySwap)
    {
        if (count < 2)
            return;
        for (int n = 0; n < count * 40; n++)
        {
            int i = Below(count), j = Below(count);
            if (i != j)
                trySwap(i, j);
        }
    }
}
