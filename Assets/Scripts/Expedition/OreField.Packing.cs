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
            internal readonly float Minimum;
            internal readonly float Maximum;
            internal readonly float Chance;
            internal readonly (int q, int r)[] Footprint;

            internal PackingTier(float minimum, float maximum, float chance)
            {
                Minimum = minimum;
                Maximum = maximum;
                Chance = chance;
                int reach = Mathf.CeilToInt((maximum + 1) * 0.67f);
                var tiles = new List<(int q, int r)>();
                for (int q = -reach; q <= reach; q++)
                for (int r = -reach; r <= reach; r++)
                    if (HexSeparation(q, r) < maximum + 1)
                        tiles.Add((q, r));
                Footprint = tiles.ToArray();
            }
        }

        private static readonly PackingTier[] PackingTiers =
        {
            new(4.55f, 5.65f, 0.006f),
            new(3.50f, 4.50f, 0.014f),
            new(2.70f, 3.45f, 0.027f),
            new(2.02f, 2.65f, 0.052f),
            new(1.45f, 1.98f, 0.070f)
        };

        private static readonly PackingTier[] StandardTiers =
        {
            new(3.65f, 4.82f, 0.0015f),
            new(2.80f, 3.60f, 0.006f),
            new(2.22f, 2.75f, 0.016f),
            new(1.70f, 2.18f, 0.031f),
            new(1.20f, 1.65f, 0.040f)
        };

        private IEnumerable<int> PackHexes(Asteroid body, Dictionary<(int q, int r), (ElementDefinition material, bool fracture)> terrain,
            int radius, System.Random random, bool crystalline)
        {
            int n = 0;
            var candidates = new List<(int q, int r)>(terrain.Keys);
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }

            float pitch = body.CellScale;
            int big = 0;
            int bigLimit = Mathf.Clamp(Mathf.RoundToInt(6f * radius * radius / (68f * 68f)), 1, 25);
            foreach (PackingTier tier in crystalline ? PackingTiers : StandardTiers)
            {
                if (tier.Maximum > radius) continue;
                foreach (var key in candidates)
                {
                    if ((++n & 255) == 0) yield return 0;
                    if (!crystalline && tier.Maximum > 4f && big >= bigLimit) break;
                    if (body.Slots.ContainsKey(key) || random.NextDouble() >= tier.Chance * body.Layout.Variation ||
                        !CanPlace(body, terrain, key, tier)) continue;

                    float size = Mathf.Lerp(tier.Minimum, tier.Maximum, (float)random.NextDouble());
                    size = Mathf.Clamp(Mathf.Round(size * 20f) / 20f, tier.Minimum, tier.Maximum);
                    float diameter = pitch * size;
                    if (tier.Maximum > 4f) big++;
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
                if ((++n & 127) == 0) yield return 0;
                var key = pair.Key;
                var material = pair.Value.material;
                if (!body.Slots.TryGetValue(key, out RockCell large))
                {
                    // Мелкий блок остаётся основным размером, промежуточные дают неровный рельеф.
                    float size = pair.Value.fracture || random.NextDouble() < 0.62
                        ? 1f : random.Next(13, 20) / 20f;
                    AddCell(body, key.q, key.r, material, pair.Value.fracture, pitch * size);
                    continue;
                }
                if (large.Key == key) continue;

                // Угловой просвет внутри занятого слота принимает меньший самостоятельный гекс.
                // Его диаметр ограничен той же геометрической проверкой, что и у крупных блоков.
                float clearance = HexSeparation(key.q - large.Key.q, key.r - large.Key.r) - large.Diameter / pitch;
                if (clearance < 0.28f) continue;
                body.Slots.Remove(key);
                large.ExtraSlots.Remove(key);
                AddCell(body, key.q, key.r, material, diameter: pitch * (clearance - (crystalline ? 0.025f : 0.001f)));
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
