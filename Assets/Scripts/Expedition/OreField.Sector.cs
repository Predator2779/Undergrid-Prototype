using System;
using System.Collections.Generic;
using Grid;
using UnityEngine;

namespace Undergrid.Expedition
{
    internal enum CelestialKind { Asteroid, Crystalloid, Metalloid, Planetoid, AlienBase }

    public sealed partial class OreField
    {
        private const float OriginalPlanetoidPitch = 0.78f;

        private float LandmarkPitch(bool alien, int index)
        {
            uint hash = unchecked((uint)(_seed * 397 ^ index * 73856093));
            hash = unchecked((hash ^ (hash >> 13)) * 1274126177u);
            float variation = (hash >> 29) / 7f;
            return alien ? Mathf.Lerp(0.53f, 0.63f, variation) : Mathf.Lerp(0.61f, 0.66f, variation);
        }

        private void GenerateBelt(int count)
        {
            if (count <= 0) return;
            var placements = new List<(Vector2 point, float radius)>
            {
                (transform.position, _radius * _hexScale),
                (new Vector2(-9, 0), 9),
                ((Vector2)transform.position + _sampleOffset, 2)
            };
            var random = new System.Random(_seed);
            var options = RunArchive.Options ?? new RunArchive.WorldOptions();
            double planetRoll = random.NextDouble();
            int planets = planetRoll < 0.45 ? 1 : planetRoll < 0.90 ? 2 : 3;
            for (int i = 0; i < count; i++)
            {
                bool special = i <= planets;
                int introduction = i - planets;
                bool debris = introduction is >= 4 and <= 6 || introduction > 6 && random.Next(100) < options.debrisPercent;
                double draw = random.NextDouble();
                var kind = i < planets ? CelestialKind.Planetoid : i == planets ? CelestialKind.AlienBase :
                    introduction switch
                    {
                        1 or 5 => CelestialKind.Crystalloid,
                        2 or 6 => CelestialKind.Metalloid,
                        3 or 4 => CelestialKind.Asteroid,
                        _ => draw < 0.013 ? CelestialKind.Metalloid : draw < 0.24 ? CelestialKind.Crystalloid : CelestialKind.Asteroid
                    };
                int size = kind == CelestialKind.Planetoid ? random.Next(53, 69) :
                    kind == CelestialKind.AlienBase ? random.Next(27, 38) :
                    debris ? random.Next(1, 4) : introduction == 3 ? random.Next(14, 21) :
                    random.NextDouble() < 0.16 ? random.Next(27, 49) : random.Next(5, 23);
                bool alien = kind == CelestialKind.AlienBase;
                float pitch = debris && !special ? Mathf.Lerp(0.13f, 0.39f, (float)random.NextDouble()) : ScaleFor(i + 1);
                if (special)
                {
                    pitch = LandmarkPitch(alien, i);
                    size = Mathf.RoundToInt(size * (alien ? 0.59f : OriginalPlanetoidPitch) / pitch);
                }
                bool tunnels = kind == CelestialKind.AlienBase ||
                    !debris && kind == CelestialKind.Asteroid && size >= 10 && (introduction == 3 || random.Next(100) < options.tunnelPercent);
                float extent = size * pitch * (special ? 1f : 1.16f);
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                bool nearby = !special && introduction <= options.nearbyCount;
                float depth = (float)random.NextDouble();
                bool inBelt = random.Next(100) < options.beltPercent;
                float distance = special ? _sectorRadius * Mathf.Lerp(0.46f, 0.82f, depth) :
                    nearby ? Mathf.Lerp(24, 110, depth) :
                    inBelt ? _sectorRadius * Mathf.Lerp(0.32f, 0.79f, depth) :
                    _sectorRadius * Mathf.Sqrt(depth);
                for (int attempt = 0; attempt < 42; attempt++, angle += 0.27f)
                {
                    float ring = nearby ? distance + 2 * (attempt / 7) : distance;
                    Vector2 center = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * ring;
                    if (!nearby && !special && !inBelt)
                        center /= Mathf.Max(Mathf.Abs(Mathf.Cos(angle)), Mathf.Abs(Mathf.Sin(angle)));
                    if (Mathf.Max(Mathf.Abs(center.x), Mathf.Abs(center.y)) > _sectorRadius - extent) continue;
                    if (placements.Exists(body =>
                    {
                        float clearance = body.radius + extent + (debris ? 0.6f : 2.2f);
                        return (body.point - center).sqrMagnitude < clearance * clearance;
                    })) continue;
                    placements.Add((center, extent));
                    GenerateRock(center, size, i + 1, pitch, kind, debris, tunnels);
                    break;
                }
            }
        }

        private const float ChamberRadius = 0.132f;
        private static readonly Vector2 Junction = new(0.10f, 0.03f);
        private static readonly Vector2 Entry = new(1.09f, 0.05f);
        private static readonly Vector2[] Branches =
        {
            new(-0.49f, 0.11f), new(-0.23f, 0.43f), new(0.16f, -0.47f), new(0.43f, 0.37f)
        };

        // Каналы образуют дерево с общим входом. Крупные и мелкие блоки укладываются только вне проходов.
        private static bool IsStarterTunnel(Vector2 point, float width)
        {
            var mouth = new Vector2(-1.16f, 0.31f);
            var elbow = new Vector2(-0.67f, 0.24f);
            var junction = new Vector2(-0.43f, 0.34f);
            return NearSegment(point, mouth, elbow, width) ||
                NearSegment(point, elbow, junction, width) ||
                NearSegment(point, junction, new Vector2(-0.23f, 0.50f), width * 0.85f) ||
                NearSegment(point, junction, new Vector2(-0.31f, 0.12f), width * 0.85f);
        }

        private static bool IsTunnel(Vector2 point, float angle, float width, bool rooms, float roomMargin = 0)
        {
            float c = Mathf.Cos(angle);
            float s = Mathf.Sin(angle);
            Vector2 local = new(c * point.x + s * point.y, -s * point.x + c * point.y);
            if (NearSegment(local, Junction, Entry, width)) return true;
            foreach (Vector2 end in Branches)
            {
                Vector2 elbow = (Junction + end) * 0.5f + new Vector2(0, end.x * 0.29f);
                if (NearSegment(local, Junction, elbow, width) || NearSegment(local, elbow, end, width * 0.83f))
                    return true;
                if (!rooms) continue;
                Vector2 room = local - end;
                float side = Mathf.Max(Mathf.Abs(room.y),
                    Mathf.Max(Mathf.Abs(room.y * 0.5f + room.x * 0.8660254f),
                        Mathf.Abs(room.y * 0.5f - room.x * 0.8660254f)));
                if (side < ChamberRadius + roomMargin) return true;
            }
            return false;
        }

        private static bool NearSegment(Vector2 point, Vector2 start, Vector2 end, float width)
        {
            Vector2 delta = end - start;
            float t = Mathf.Clamp01(Vector2.Dot(point - start, delta) / delta.sqrMagnitude);
            return (point - start - delta * t).sqrMagnitude < width * width;
        }

        private string BodyName(Asteroid body)
        {
            if (body.IsContractSample) return "Образец К-17";
            if (body.IsDebris) return body.Kind switch
            {
                CelestialKind.Crystalloid => "Кристаллический обломок",
                CelestialKind.Metalloid => "Металлический обломок",
                _ => "Мелкий обломок"
            };
            return body.Kind switch
            {
                CelestialKind.Crystalloid => "Кристаллоид",
                CelestialKind.Metalloid => "Металлоид",
                CelestialKind.Planetoid => "Планетоид",
                CelestialKind.AlienBase => "Неразведанное тело",
                _ => RockNames[body.Profile]
            };
        }

        private ElementDefinition SectorMaterial(CelestialKind kind, int profile, float richness, float core, float trace)
        {
            if (kind == CelestialKind.Crystalloid)
                return richness < 0.35f ? _rock : richness < 0.46f ? _silver :
                    trace > 0.68f && richness > 0.62f ? _crystal : _amethyst;
            if (kind == CelestialKind.Metalloid)
                return richness < 0.20f ? _rock : richness < 0.43f ? _ore : richness < 0.72f ? _iron :
                    trace > 0.62f ? _platinum : _gold;
            if (kind == CelestialKind.Planetoid)
            {
                float value = richness + core * 0.42f;
                return value < 0.49f ? _rock : value < 0.66f ? _iron :
                    value < 0.80f ? _ore : value < 0.91f ? _silver : value < 1.03f ? _gold :
                    trace > 0.55f ? _crystal : _platinum;
            }
            return PickOre(richness, profile);
        }
    }
}
