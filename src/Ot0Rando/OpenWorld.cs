using System.Text;
using Ot0Rando.Shuffles;

namespace Ot0Rando;

public static class OpenWorld
{
    const int FastTravelBan = 2;
    const int BanUntilUnlocked = 37;    // no fast travel at all until an early story scene
    const int CanLand = 2;    // 1 only shows the place

    // returns how many places it opened
    public static int Run(Game game, string mode)
    {
        int opened = 0;
        var towns = new Towns(game);
        foreach (var r in game.Table("Map/WorldMapList").Rows)
        {
            // Wishvale's versions follow the story
            int map = (int)r["m_FastTravelMap"].Int;
            if (map == 0 || r["m_isWishVeil"].Bool || r["m_UnexploredPermissionFastTravel"].Bool)
                continue;
            r["m_UnexploredPermissionFastTravel"].SetBool(true);
            r["m_DisplayType"].Int = 0;    // 1 stays hidden until you've been next door
            r["m_FastTravelAvailable"].Int = CanLand;

            // only towns were ever used, so some of the others have no landing spot or a full-width digit in it
            var spawn = r["m_FastTravelULabel"].Text.Normalize(NormalizationForm.FormKC);
            r["m_FastTravelULabel"].SetText(spawn == "" ? "Spawn0" : spawn);
            opened++;

            // Shepherds Rock drops you in the castle square, where the town never counts as visited
            if (towns.GateFor(map) is { } gate && gate.Map != map)
            {
                r["m_FastTravelMap"].Int = gate.Map;
                r["m_FastTravelULabel"].SetText(gate.Spawn);
                r["m_FastTravelDir"].Int = gate.Direction;
            }
        }

        foreach (var r in game.Table("Quest/LimitConditions").Rows)
            if (r.Id == BanUntilUnlocked || mode == "all" && r["m_worldMapID"].Items!.Any(m => m.Int != 0))
                foreach (var type in r["m_LimitType"].Items!.Where(t => t.Int == FastTravelBan))
                    type.Int = 0;

        // clouds over the parts you haven't been to
        foreach (var r in game.Table("Map/WorldMapMaskList").Rows)
            foreach (var scale in r["m_MaskScale"].Items!)
                scale.SetFloat(0);
        return opened;
    }
}
