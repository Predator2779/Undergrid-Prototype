using System.Collections.Generic;
using Grid;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
        private void DistributeOre(Dictionary<(int q, int r), (ElementDefinition material, bool fracture)> terrain,
            CelestialKind kind, int profile, float seedOffset, int radius)
        {
            ElementDefinition[] palette = MineralPalette(kind, profile);
            int variants = 1 + Mathf.RoundToInt((palette.Length - 1) * (_world.oreVariety / 100f));
            var candidates = new List<((int q, int r) key, float priority)>(terrain.Count);
            foreach (var key in terrain.Keys)
            {
                float score = Mathf.PerlinNoise(key.q * 0.103f + seedOffset, key.r * 0.087f + 19.2f);
                int ring = Mathf.Max(Mathf.Abs(key.q), Mathf.Abs(key.r), Mathf.Abs(key.q + key.r));
                if (kind == CelestialKind.Planetoid) score += 0.48f * (1f - (float)ring / radius);
                if (kind == CelestialKind.AlienBase && terrain[key].material == _iron) score += 0.7f;
                candidates.Add((key, score));
            }
            candidates.Sort((a, b) =>
            {
                int comparison = b.priority.CompareTo(a.priority);
                if (comparison != 0) return comparison;
                comparison = a.key.q.CompareTo(b.key.q);
                return comparison != 0 ? comparison : a.key.r.CompareTo(b.key.r);
            });
            int mineralTiles = Mathf.RoundToInt(candidates.Count * (_world.oreFill / 100f));
            for (int i = 0; i < candidates.Count; i++)
            {
                var key = candidates[i].key;
                bool fracture = terrain[key].fracture;
                ElementDefinition material = _rock;
                if (i < mineralTiles)
                {
                    if (kind == CelestialKind.AlienBase && terrain[key].material == _iron && variants > 1)
                        material = _iron;
                    else
                    {
                        float vein = Mathf.Clamp01((Mathf.PerlinNoise(key.q * 0.149f + seedOffset + 117,
                            key.r * 0.174f - 43f) - 0.28f) / 0.43f);
                        int variant = Mathf.Min(variants - 1, Mathf.FloorToInt(vein * vein * variants));
                        material = palette[variant];
                    }
                }
                terrain[key] = (material, fracture);
            }
        }

        private ElementDefinition[] MineralPalette(CelestialKind kind, int profile) => kind switch
        {
            CelestialKind.Crystalloid => new[] { _amethyst, _crystal, _silver, _coal },
            CelestialKind.Metalloid => new[] { _iron, _ore, _silver, _gold, _platinum },
            CelestialKind.Planetoid or CelestialKind.AlienBase =>
                new[] { _iron, _ore, _silver, _amethyst, _gold, _platinum, _crystal, _coal },
            _ when profile == 1 => new[] { _silver, _iron, _ore, _coal, _gold, _platinum },
            _ when profile == 2 => new[] { _amethyst, _ore, _iron, _crystal, _silver, _coal },
            _ => new[] { _ore, _coal, _iron, _silver, _gold, _platinum }
        };
    }
}
