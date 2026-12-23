using Ot0Rando.Data;

namespace Ot0Rando.Shuffles;

public sealed class ShopSlot
{
    public required long Map { get; init; }
    public required long Shop { get; init; }
    public required List<Row> Rows { get; init; }   // same item twice under different conditions counts once
    public long Old { get; init; }
    public long New { get; set; }
    public string? Kept { get; set; }

    public string ShopName => Shop switch { 2 => "equipment", 6 => "items", 7 => "general store", 12 => "food", _ => $"type {Shop}" };
}

public static class Shops
{
    public static List<ShopSlot> Run(Game game, Settings set, Rng rng)
    {
        var slots = game.Table("Shop/ShopList").Rows.Where(r => r["m_ItemID"].Int != 0)
            .GroupBy(r => (Map: r["m_MapID"].Int, Shop: r["m_ShopType"].Int, Item: r["m_ItemID"].Int))
            .Select(g => new ShopSlot { Map = g.Key.Map, Shop = g.Key.Shop, Rows = [.. g], Old = g.Key.Item, New = g.Key.Item })
            .ToList();

        foreach (var s in slots)
        {
            var kind = Kinds.Of(game.ItemType(s.Old));
            s.Kept = !set.On("shops") ? "shops are off"
                : s.Shop is not (2 or 6 or 7) ? "food"
                : kind is "" or "material" ? "special item"
                : kind == "consumable" && !set.Yes("shop-consumables") ? "consumables are off"
                : game.Map((int)s.Map)?["m_IsWishVeil"].Bool == true && !set.Yes("shop-wishvale") ? "Wishvale"
                : null;
        }

        var stock = slots.ToLookup(s => (s.Map, s.Shop));
        bool Sells(ShopSlot s, long item) => stock[(s.Map, s.Shop)].Any(o => o.New == item);
        var mode = set["shops"];

        foreach (var group in slots.Where(s => s.Kept is null).GroupBy(s => set["shop-group"] switch
        {
            "type" => game.ItemType(s.Old).ToString(),
            "kind" => Kinds.Of(game.ItemType(s.Old)),
            _ => ""
        }))
        {
            var list = group.ToList();
            if (mode == "random")
            {
                var pool = list.Select(s => s.Old).Distinct().ToList();
                foreach (var s in list)
                {
                    var free = pool.Where(i => i == s.New || !Sells(s, i)).ToList();
                    s.New = free[rng.Below(free.Count)];
                }
                rng.PlaceMissing(list, pool, s => s.New, (s, i) => s.New = i, (s, i) => !Sells(s, i));
            }
            else
                rng.Swap(list.Count, (i, j) =>
                {
                    var (a, b) = (list[i], list[j]);
                    bool same = a.Map == b.Map && a.Shop == b.Shop;
                    if (!same && (Sells(a, b.New) || Sells(b, a.New)))
                        return;
                    if (mode == "tiers" && !(Kinds.Close(game.ItemWorth(a.Old), game.ItemWorth(b.New)) && Kinds.Close(game.ItemWorth(b.Old), game.ItemWorth(a.New))))
                        return;
                    (a.New, b.New) = (b.New, a.New);
                });
        }

        foreach (var s in slots.Where(s => s.New != s.Old))
            foreach (var r in s.Rows)
                r["m_ItemID"].Int = s.New;
        return slots;
    }

    public static void Prices(Game game, Settings set, Rng rng)
    {
        int scale = set.Number("price-scale"), spread = set.Number("price-spread");
        if (scale == 100 && spread == 0)
            return;
        foreach (var r in game.Table("Item/ItemList").Rows.Where(r => r["m_BuyValue"].Int > 0))
        {
            long price = r["m_BuyValue"].Int * scale * (100 - spread + rng.Below(spread * 2 + 1)) / 10000;
            if (price >= 100)
                price -= price % 10;
            // never below the selling price, or shops turn into a money printer
            r["m_BuyValue"].Int = Math.Max(Math.Max(price, 1), r["m_SellValue"].Int);
        }
    }
}
