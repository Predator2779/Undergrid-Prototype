using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Хранит карту вскрытой породы и последний импульс сканера в координатах тела.</summary>
    internal sealed class AsteroidSurvey
    {
        private const int Resolution = 256;
        private const float Extent = 32f;
        private const float DigRadius = 1.48f;
        private const float DigFeather = 0.44f;
        private const float GrowTime = 0.36f;
        private const float FadeTime = 1.1f;
        private static readonly int Excavation = Shader.PropertyToID("_Excavation");
        private static readonly int WorldToLocal = Shader.PropertyToID("_RockWorldToLocal");
        private static readonly int Scan = Shader.PropertyToID("_Scan");
        private readonly Texture2D _mask;
        private Vector2 _scanCenter;
        private float _scanRadius;
        private float _scanStart;
        private float _scanEnd;

        internal Material Material { get; }

        internal AsteroidSurvey(Shader shader, AsteroidSurvey source)
        {
            _mask = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false, true)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            _mask.SetPixels32(source == null ? new Color32[Resolution * Resolution] : source._mask.GetPixels32());
            _mask.Apply(false);
            Material = new Material(shader);
            Material.SetTexture(Excavation, _mask);
            if (source == null) return;
            _scanCenter = source._scanCenter;
            _scanRadius = source._scanRadius;
            _scanStart = source._scanStart;
            _scanEnd = source._scanEnd;
        }

        internal void RevealExcavation(Vector2 center)
        {
            const float pixelsPerUnit = Resolution / Extent;
            Vector2 pixel = (center / Extent + Vector2.one * 0.5f) * Resolution - Vector2.one * 0.5f;
            int xMin = Mathf.Max(0, Mathf.FloorToInt(pixel.x - DigRadius * pixelsPerUnit));
            int xMax = Mathf.Min(Resolution - 1, Mathf.CeilToInt(pixel.x + DigRadius * pixelsPerUnit));
            int yMin = Mathf.Max(0, Mathf.FloorToInt(pixel.y - DigRadius * pixelsPerUnit));
            int yMax = Mathf.Min(Resolution - 1, Mathf.CeilToInt(pixel.y + DigRadius * pixelsPerUnit));

            for (int y = yMin; y <= yMax; y++)
            for (int x = xMin; x <= xMax; x++)
            {
                float distance = Vector2.Distance(new Vector2(x, y), pixel) / pixelsPerUnit;
                float edge = Mathf.InverseLerp(DigRadius - DigFeather, DigRadius, distance);
                float reveal = 1 - Mathf.SmoothStep(0, 1, edge);
                if (reveal > _mask.GetPixel(x, y).r)
                    _mask.SetPixel(x, y, new Color(reveal, 0, 0));
            }

            _mask.Apply(false);
        }

        internal void Pulse(Vector2 center, float radius, float duration)
        {
            _scanCenter = center;
            _scanRadius = radius;
            _scanStart = Time.time;
            _scanEnd = _scanStart + duration;
        }

        internal void Draw(Matrix4x4 worldToLocal)
        {
            float growth = Mathf.SmoothStep(0, 1, Mathf.Clamp01((Time.time - _scanStart) / GrowTime));
            float fade = Mathf.SmoothStep(0, 1, Mathf.Clamp01((_scanEnd - Time.time) / FadeTime));
            Material.SetMatrix(WorldToLocal, worldToLocal);
            Material.SetVector(Scan, new Vector4(_scanCenter.x, _scanCenter.y, _scanRadius * growth, fade));
        }

        internal void Release()
        {
            Object.Destroy(Material);
            Object.Destroy(_mask);
        }
    }
}
