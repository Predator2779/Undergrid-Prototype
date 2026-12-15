using System;
using System.Collections.Generic;
using Grid;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
        private readonly struct PackingTier
        {
            internal readonly float Size;
            internal readonly float Chance;
            internal readonly (int q, int r)[] Footprint;

            internal PackingTier(float size, float chance)
            {
                Size = size;
                Chance = chance;
                int reach = Mathf.CeilToInt((size + 1) * 0.67f);
                var tiles = new List<(int q, int r)>();
                for (int q = -reach; q <= reach; q++)
                for (int r = -reach; r <= reach; r++)
                    if (HexSeparation(q, r) < size + 1)
                        tiles.Add((q, r));
                Footprint = tiles.ToArray();
            }
        }

        private static readonly PackingTier[] PackingTiers =
        {
            new(5.65f, 0.010f),
            new(3.42f, 0.035f),
            new(2.25f, 0.085f)
        };

        private void PackHexes(Asteroid body, Dictionary<(int q, int r), (ElementDefinition material, bool fracture)> terrain,
            int radius, System.Random random)
        {
            var candidates = new List<(int q, int r)>(terrain.Keys);
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }

            float pitch = body.CellScale;
            foreach (PackingTier tier in PackingTiers)
            {
                if (tier.Size > radius) continue;
                foreach (var key in candidates)
                {
                    if (body.Slots.ContainsKey(key) || random.NextDouble() >= tier.Chance * body.Layout.Variation ||
                        !CanPlace(body, terrain, key, tier)) continue;

                    // Размер гуляет внутри того же слоя решётки, для которого рассчитана опора.
                    float minimum = Mathf.Floor(tier.Size) + 0.05f;
                    float diameter = pitch * Mathf.Lerp(minimum, tier.Size, (float)random.NextDouble());
                    RockCell block = AddCell(body, key.q, key.r, terrain[key].material, diameter: diameter);
                    foreach (var offset in tier.Footprint)
                    {
                        if (offset == (0, 0)) continue;
                        body.AssignSlot(block, (key.q + offset.q, key.r + offset.r));
                    }
                }
            }

            foreach (var pair in terrain)
            {
                var key = pair.Key;
                var material = pair.Value.material;
                if (!body.Slots.TryGetValue(key, out RockCell large))
                {
                    AddCell(body, key.q, key.r, material, pair.Value.fracture, pitch);
                    continue;
                }
                if (large.Key == key) continue;

                // Угловой просвет внутри занятого слота принимает меньший самостоятельный гекс.
                // Его диаметр ограничен той же геометрической проверкой, что и у крупных блоков.
                float clearance = HexSeparation(key.q - large.Key.q, key.r - large.Key.r) - large.Diameter / pitch;
                if (clearance < 0.28f) continue;
                body.Slots.Remove(key);
                large.ExtraSlots.Remove(key);
                AddCell(body, key.q, key.r, material, diameter: pitch * (clearance - 0.025f));
            }
        }

        private static bool CanPlace(Asteroid body,
            Dictionary<(int q, int r), (ElementDefinition material, bool fracture)> terrain, (int q, int r) center,
            PackingTier tier)
        {
            foreach (var offset in tier.Footprint)
            {
                var key = (center.q + offset.q, center.r + offset.r);
                if (body.Slots.ContainsKey(key) || !terrain.TryGetValue(key, out var tile) || tile.fracture)
                    return false;
            }
            return true;
        }

        // Сумма диаметров двух соосных гексов должна быть не больше зазора по одной из трёх осей.
        private static int HexSeparation(int q, int r) =>
            Math.Max(Math.Abs(2 * q + r), Math.Max(Math.Abs(q + 2 * r), Math.Abs(q - r)));
    }
}
