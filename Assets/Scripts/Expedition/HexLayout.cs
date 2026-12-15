using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Задаёт общие вершины шестиугольников и меняет их размеры плавным растяжением сетки.</summary>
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

        internal HexLayout(float scale, float extent = 0, float angle = 0, float variation = 0)
        {
            Scale = scale;
            Extent = extent;
            Angle = angle;
            Variation = extent > 0 ? Mathf.Clamp01(variation) : 0;
            Vector2 axis = new(Mathf.Cos(angle), Mathf.Sin(angle));
            _largeCenter = axis * (extent * 0.58f);
            _smallCenter = -axis * (extent * 0.51f);
            _warpRadius = extent * 0.83f;
            _inverseRadiusSquared = _warpRadius > 0 ? 1f / (_warpRadius * _warpRadius) : 0;
        }

        internal static Vector2Int KeyCenter((int q, int r) key) => new(2 * key.q + key.r, 3 * key.r);
        internal Vector2 Center((int q, int r) key) => Point(KeyCenter(key));

        internal Vector2 Point(Vector2Int key)
        {
            Vector2 point = new(key.x * HalfWidth * Scale, key.y * QuarterHeight * Scale);
            if (Variation <= 0) return point;
            point = Warp(point, _largeCenter, 0.72f * Variation);
            return Warp(point, _smallCenter, -0.46f * Variation);
        }

        internal (int q, int r) NearestKey(Vector2 point)
        {
            if (Variation > 0)
            {
                point = Unwarp(point, _smallCenter, -0.46f * Variation);
                point = Unwarp(point, _largeCenter, 0.72f * Variation);
            }
            float r = point.y / (3 * QuarterHeight * Scale);
            float q = (point.x / (HalfWidth * Scale) - r) * 0.5f;
            return (Mathf.RoundToInt(q), Mathf.RoundToInt(r));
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
