using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Задаёт центры блоков, диаметры гексов и опорный контур астероида.</summary>
    internal readonly struct HexLayout
    {
        internal const float HalfWidth = 0.4330127f;
        internal const float QuarterHeight = 0.25f;
        private readonly Vector2 _largeCenter;
        private readonly Vector2 _smallCenter;
        private readonly float _warpRadius;
        private readonly float _inverseRadiusSquared;
        internal float Scale { get; }
        internal float Extent { get; }
        internal float Angle { get; }
        internal float Variation { get; }
        internal int Seed { get; }
        internal bool Porous => Variation > 0;
        private bool LegacyContour => Extent > 0;

        internal HexLayout(float scale, int seed = 0, float variation = 0, float extent = 0, float angle = 0)
        {
            Scale = scale;
            Seed = seed;
            Extent = extent;
            Angle = angle;
            Variation = Mathf.Clamp01(variation);
            Vector2 axis = new(Mathf.Cos(angle), Mathf.Sin(angle));
            _largeCenter = axis * (extent * 0.58f);
            _smallCenter = -axis * (extent * 0.51f);
            _warpRadius = extent * 0.83f;
            _inverseRadiusSquared = _warpRadius > 0 ? 1f / (_warpRadius * _warpRadius) : 0;
        }

        internal static Vector2Int KeyCenter((int q, int r) key) => new(2 * key.q + key.r, 3 * key.r);
        internal Vector2 Center((int q, int r) key) => Point(KeyCenter(key));

        internal float Diameter((int q, int r) key)
        {
            if (!Porous) return Scale;
            uint hash = unchecked((uint)(key.q * 374761393 ^ key.r * 668265263 ^ Seed * 1442695041));
            hash = unchecked((hash ^ (hash >> 13)) * 1274126177u);
            float factor = (hash >> 29) switch
            {
                0 or 1 => 0.51f,
                2 or 3 => 0.67f,
                4 or 5 or 6 => 0.83f,
                _ => 1f
            };
            float diameter = Scale * Mathf.Lerp(1f, factor, Variation);
            if (!LegacyContour) return diameter;

            // Сохранённые посадки используют прежний контур. Новый правильный гекс
            // целиком помещается внутри своей старой ячейки даже при её сильном сжатии.
            Vector2Int center = KeyCenter(key);
            Vector2 origin = Point(center);
            Vector2 last = Point(center + AsteroidGeometry.Corners[^1]) - origin;
            foreach (Vector2Int corner in AsteroidGeometry.Corners)
            {
                Vector2 next = Point(center + corner) - origin;
                Vector2 edge = next - last;
                float radius = Mathf.Abs(last.x * next.y - last.y * next.x) / edge.magnitude;
                diameter = Mathf.Min(diameter, radius * 2);
                last = next;
            }
            return diameter;
        }

        internal Vector2 Point(Vector2Int key)
        {
            Vector2 point = new(key.x * HalfWidth * Scale, key.y * QuarterHeight * Scale);
            if (!LegacyContour || !Porous) return point;
            point = Warp(point, _largeCenter, 0.72f * Variation);
            return Warp(point, _smallCenter, -0.46f * Variation);
        }

        internal (int q, int r) NearestKey(Vector2 point)
        {
            Vector2 axial = Axial(point);
            return (Mathf.RoundToInt(axial.x), Mathf.RoundToInt(axial.y));
        }

        internal Vector2 Axial(Vector2 point)
        {
            if (LegacyContour && Porous)
            {
                point = Unwarp(point, _smallCenter, -0.46f * Variation);
                point = Unwarp(point, _largeCenter, 0.72f * Variation);
            }
            float r = point.y / (3 * QuarterHeight * Scale);
            float q = (point.x / (HalfWidth * Scale) - r) * 0.5f;
            return new Vector2(q, r);
        }

        private Vector2 Warp(Vector2 point, Vector2 center, float strength)
        {
            Vector2 offset = point - center;
            float weight = Mathf.Max(0, 1 - offset.sqrMagnitude * _inverseRadiusSquared);
            return point + offset * (strength * weight * weight);
        }

        private Vector2 Unwarp(Vector2 point, Vector2 center, float strength)
        {
            Vector2 offset = point - center;
            float distance = offset.magnitude;
            if (distance <= 0 || distance >= _warpRadius) return point;
            float low = 0;
            float high = _warpRadius;
            // Радиальное отображение монотонно даже на предельной настройке растяжения.
            for (int i = 0; i < 16; i++)
            {
                float radius = (low + high) * 0.5f;
                float weight = 1 - radius * radius * _inverseRadiusSquared;
                if (radius * (1 + strength * weight * weight) < distance) low = radius;
                else high = radius;
            }
            return center + offset * ((low + high) * 0.5f / distance);
        }
    }
}
