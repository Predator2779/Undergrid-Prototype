using Grid;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
        // Коды старых пород остаются прежними: они записаны в клетках сохранённого мира.
        private int MaterialCode(ElementDefinition material) =>
            material == _ore ? 1 : material == _silver ? 2 : material == _amethyst ? 3 :
            material == _iron ? 4 : material == _coal ? 5 : material == _gold ? 6 :
            material == _platinum ? 7 : material == _crystal ? 8 : 0;

        private ElementDefinition MaterialAt(int code) => code switch
        {
            1 => _ore, 2 => _silver, 3 => _amethyst, 4 => _iron, 5 => _coal,
            6 => _gold, 7 => _platinum, 8 => _crystal, _ => _rock
        };

        private static int[] CaptureCaves(Asteroid body)
        {
            if (body.Caves.Count == 0) return null;
            var coordinates = new int[body.Caves.Count * 2];
            int i = 0;
            foreach (var key in body.Caves)
            {
                coordinates[i++] = key.q;
                coordinates[i++] = key.r;
            }
            return coordinates;
        }

        private void RestoreCaves(Asteroid body, int[] coordinates, int version)
        {
            if (coordinates != null)
            {
                for (int i = 0; i + 1 < coordinates.Length; i += 2)
                    body.Caves.Add((coordinates[i], coordinates[i + 1]));
                return;
            }
            if (version >= 7 || !body.HasTunnels || body.Slots.Count == 0) return;

            // В версии 6 пещеры не сохранялись. Восстанавливаем фон в пустых
            // промежутках между стенками, отсекая наружную часть контура.
            int minQ = int.MaxValue, minR = int.MaxValue, maxQ = int.MinValue, maxR = int.MinValue;
            foreach (var key in body.Slots.Keys)
            {
                minQ = Mathf.Min(minQ, key.q);
                minR = Mathf.Min(minR, key.r);
                maxQ = Mathf.Max(maxQ, key.q);
                maxR = Mathf.Max(maxR, key.r);
            }
            for (int q = minQ; q <= maxQ; q++)
            for (int r = minR; r <= maxR; r++)
            {
                var key = (q, r);
                if (!body.Slots.ContainsKey(key) &&
                    HexConnectivity.SupportsBacking(key, body.Slots.ContainsKey, _ => true, BackingGap))
                    body.Caves.Add(key);
            }
        }
    }
}
