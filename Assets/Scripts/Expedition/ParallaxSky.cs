using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Показывает непрерывное звёздное поле в мировых координатах за пределами сектора.</summary>
    internal sealed class ParallaxSky
    {
        private static readonly Vector2 MistDrift = new(0.62f, -0.26f);
        private static readonly int SkyTime = Shader.PropertyToID("_SkyTime");
        private readonly GameObject _view;
        private readonly FogMesh _fog;
        private readonly Material _material;
        private Vector2 _phase;

        internal ParallaxSky(Transform host, SpriteRenderer source, Shader shader)
        {
            if (!shader) return;
            if (source) source.enabled = false;
            _view = new GameObject("Космический фон");
            _view.transform.SetParent(host, false);
            _fog = new FogMesh();
            _view.AddComponent<MeshFilter>().sharedMesh = _fog.Mesh;
            var renderer = _view.AddComponent<MeshRenderer>();
            _material = new Material(shader);
            renderer.sharedMaterial = _material;
            renderer.sortingOrder = -20;
        }

        internal void Rebase(Vector2 delta) => _phase -= delta * 0.21f;

        internal void Follow(Camera camera)
        {
            if (!_view) return;
            float time = Time.unscaledTime;
            _material.SetFloat(SkyTime, time);
            Vector2 cameraPosition = camera.transform.position;
            Vector2 offset = cameraPosition * 0.79f - _phase - MistDrift * time;
            Vector2 center = cameraPosition - offset;
            Vector2 right = camera.transform.right;
            Vector2 up = camera.transform.up;
            float height = camera.orthographicSize;
            Vector2 half = height * (camera.aspect * new Vector2(Mathf.Abs(right.x), Mathf.Abs(right.y)) +
                new Vector2(Mathf.Abs(up.x), Mathf.Abs(up.y)));
            _fog.Cover(center - half, center + half);
            _view.transform.position = new Vector3(offset.x, offset.y, 5);
        }

        internal void Release()
        {
            Object.Destroy(_view);
            Object.Destroy(_fog?.Mesh);
            Object.Destroy(_material);
        }

        /// <summary>Передаёт в шейдер готовые узлы тумана. Границы плиток совпадают с границами всех трёх решёток шума.</summary>
        private sealed class FogMesh
        {
            private const float ViewMargin = 32f;
            private static readonly Vector3 Scales = new(0.011f, 0.029f, 0.018f);
            private readonly List<float> _columns = new();
            private readonly List<float> _rows = new();
            private readonly List<Vector3> _vertices = new();
            private readonly List<int> _indices = new();
            private readonly List<Vector4> _broadFog = new();
            private readonly List<Vector4> _fineFog = new();
            private readonly List<Vector4> _colorFog = new();
            private readonly List<Vector3> _horizontal = new();
            private readonly List<Vector3> _vertical = new();
            private Rect _bounds;

            internal Mesh Mesh { get; } = new() { name = "Полотно тумана" };

            internal void Cover(Vector2 minimum, Vector2 maximum)
            {
                if (_bounds.Contains(minimum) && _bounds.Contains(maximum)) return;
                Vector2 margin = Vector2.one * ViewMargin;
                _bounds = Rect.MinMaxRect(minimum.x - margin.x, minimum.y - margin.y,
                    maximum.x + margin.x, maximum.y + margin.y);
                BuildCuts(_columns, _bounds.xMin, _bounds.xMax);
                BuildCuts(_rows, _bounds.yMin, _bounds.yMax);

                _vertices.Clear();
                _indices.Clear();
                _broadFog.Clear();
                _fineFog.Clear();
                _colorFog.Clear();
                _horizontal.Clear();
                _vertical.Clear();
                for (int y = 1; y < _rows.Count; y++)
                for (int x = 1; x < _columns.Count; x++)
                    AddTile(_columns[x - 1], _columns[x], _rows[y - 1], _rows[y]);

                Mesh.Clear();
                Mesh.SetVertices(_vertices);
                Mesh.SetUVs(0, _broadFog);
                Mesh.SetUVs(1, _fineFog);
                Mesh.SetUVs(2, _colorFog);
                Mesh.SetUVs(3, _horizontal);
                Mesh.SetUVs(4, _vertical);
                Mesh.SetTriangles(_indices, 0);
            }

            private static void BuildCuts(List<float> cuts, float minimum, float maximum)
            {
                cuts.Clear();
                cuts.Add(minimum);
                cuts.Add(maximum);
                for (int band = 0; band < 3; band++)
                {
                    float scale = Scales[band];
                    for (int cell = Mathf.FloorToInt(minimum * scale) + 1; cell < maximum * scale; cell++)
                        cuts.Add(cell / scale);
                }
                cuts.Sort();
            }

            private void AddTile(float left, float right, float bottom, float top)
            {
                if (right <= left || top <= bottom) return;
                Vector3 column = Cells((left + right) * 0.5f);
                Vector3 row = Cells((bottom + top) * 0.5f);
                Vector4 broad = Nodes(column.x, row.x);
                Vector4 fine = Nodes(column.y, row.y);
                Vector4 color = Nodes(column.z, row.z);
                int start = _vertices.Count;
                AddCorner(left, bottom);
                AddCorner(left, top);
                AddCorner(right, top);
                AddCorner(right, bottom);
                _indices.Add(start);
                _indices.Add(start + 1);
                _indices.Add(start + 2);
                _indices.Add(start);
                _indices.Add(start + 2);
                _indices.Add(start + 3);

                void AddCorner(float x, float y)
                {
                    _vertices.Add(new Vector3(x, y, 0));
                    _broadFog.Add(broad);
                    _fineFog.Add(fine);
                    _colorFog.Add(color);
                    _horizontal.Add(x * Scales - column);
                    _vertical.Add(y * Scales - row);
                }
            }

            private static Vector3 Cells(float coord) => new(
                Mathf.Floor(coord * Scales.x), Mathf.Floor(coord * Scales.y), Mathf.Floor(coord * Scales.z));

            private static Vector4 Nodes(float x, float y) =>
                new(Hash(x, y), Hash(x + 1, y), Hash(x, y + 1), Hash(x + 1, y + 1));

            private static float Hash(float x, float y)
            {
                float a = Fraction(x * 0.1031f);
                float b = Fraction(y * 0.1031f);
                float shift = a * (b + 33.33f) + b * (a + 33.33f) + a * (a + 33.33f);
                a += shift;
                b += shift;
                return Fraction((a + b) * a);
            }

            private static float Fraction(float value) => value - Mathf.Floor(value);
        }
    }
}
