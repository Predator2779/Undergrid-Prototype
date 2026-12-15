using System.Collections.Generic;
using Grid;
using UnityEngine;
using UnityEngine.Rendering;

namespace Undergrid.Expedition
{
    /// <summary>Строит общую сетку и физический контур по данным одного астероида.</summary>
    internal sealed class AsteroidGeometry
    {
        private static readonly Vector2Int[] Corners =
        {
            new(0, 2), new(1, 1), new(1, -1), new(0, -2), new(-1, -1), new(-1, 1)
        };
        private static readonly (int q, int r)[] Neighbors =
        {
            (0, 1), (1, 0), (1, -1), (0, -1), (-1, 0), (-1, 1)
        };
        private const int BackingSpan = 4;
        private const float HalfWidth = 0.4330127f;
        private const float QuarterHeight = 0.25f;
        private readonly Mesh _mesh;
        private readonly PolygonCollider2D _collider;

        internal AsteroidGeometry(GameObject root, Material material)
        {
            _mesh = new Mesh { name = "Asteroid cells" };
            _collider = root.AddComponent<PolygonCollider2D>();
            root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = 0;
        }

        internal static Vector2 CellCenter((int q, int r) key, float scale) => ToLocal(KeyCenter(key), scale);

        private static Vector2Int KeyCenter((int q, int r) key) => new(2 * key.q + key.r, 3 * key.r);

        private static Vector2 ToLocal(Vector2Int point, float scale) =>
            new(point.x * HalfWidth * scale, point.y * QuarterHeight * scale);

        internal static bool TryPick(Dictionary<(int q, int r), RockCell> cells, Vector2 local, float scale,
            out RockCell cell)
        {
            float r = local.y / (3 * QuarterHeight * scale);
            float q = (local.x / (HalfWidth * scale) - r) * 0.5f;
            int iq = Mathf.RoundToInt(q);
            int ir = Mathf.RoundToInt(r);
            cell = null;
            float best = float.PositiveInfinity;
            for (int y = ir - 1; y <= ir + 1; y++)
            for (int x = iq - 1; x <= iq + 1; x++)
            {
                if (!cells.TryGetValue((x, y), out RockCell candidate)) continue;
                float squared = (CellCenter((x, y), scale) - local).sqrMagnitude;
                if (squared >= best) continue;
                best = squared;
                cell = candidate;
            }
            return cell != null;
        }

        internal void Rebuild(Dictionary<(int q, int r), RockCell> cells, HashSet<(int q, int r)> excavated, float scale)
        {
            var vertices = new List<Vector3>(cells.Count * 6);
            var triangles = new List<int>(cells.Count * 12);
            var colors = new List<Color32>(cells.Count * 6);
            var shell = new List<Vector4>(cells.Count * 6);
            var centers = new List<Vector2>(cells.Count * 6);
            var seams = new List<Vector2>(cells.Count * 6);
            var edges = new Dictionary<Vector2Int, Vector2Int>();
            foreach (var pair in cells)
            {
                var key = pair.Key;
                Vector2Int center = KeyCenter(key);
                int start = vertices.Count;
                bool boundary = false;
                int openSeams = 0;
                for (int i = 0; i < Corners.Length; i++)
                {
                    Vector2Int from = center + Corners[i];
                    vertices.Add(ToLocal(from, scale));
                    colors.Add(pair.Value.Tint);
                    var neighbor = Neighbors[i];
                    if (!cells.TryGetValue((key.q + neighbor.q, key.r + neighbor.r), out RockCell adjacent))
                    {
                        edges.Add(from, center + Corners[(i + 1) % Corners.Length]);
                        boundary = true;
                    }
                    else if (pair.Value.Block != null && pair.Value.Block == adjacent.Block)
                        openSeams |= 1 << i;
                }
                float clue = pair.Value.Fracture ? 1f :
                    boundary && pair.Value.Material.Value > 0 && (key.q - 3 * key.r) % 9 == 0 ? 0.38f : 0f;
                var grainKey = pair.Value.Block == null ? key : pair.Value.Block[0].Key;
                float grain = Mathf.PerlinNoise(grainKey.q * 0.72f + 50, grainKey.r * 0.56f + 20);
                Vector2 localCenter = ToLocal(center, scale);
                for (int i = 0; i < Corners.Length; i++)
                {
                    shell.Add(new Vector4(clue, boundary ? 1 : 0, 0, grain));
                    centers.Add(localCenter);
                    seams.Add(new Vector2(openSeams, 0));
                }
                for (int i = 1; i < 5; i++)
                {
                    triangles.Add(start);
                    triangles.Add(start + i);
                    triangles.Add(start + i + 1);
                }
            }

            System.Predicate<(int q, int r)> isSolid = cells.ContainsKey;
            System.Predicate<(int q, int r)> wasExcavated = excavated.Contains;
            // Задняя стенка существует только там, где сохранились оба края этого фрагмента.
            foreach (var key in excavated)
            {
                if (!HexConnectivity.SupportsBacking(key, isSolid, wasExcavated, BackingSpan)) continue;

                int start = vertices.Count;
                Vector2Int center = KeyCenter(key);
                for (int i = 0; i < Corners.Length; i++)
                {
                    vertices.Add(ToLocal(center + Corners[i], scale));
                    colors.Add(new Color32(0, 0, 0, 255));
                    shell.Add(new Vector4(0, 0, 1, 0.5f));
                    centers.Add(ToLocal(center, scale));
                    seams.Add(Vector2.zero);
                }
                for (int i = 1; i < 5; i++)
                {
                    triangles.Add(start);
                    triangles.Add(start + i);
                    triangles.Add(start + i + 1);
                }
            }

            _mesh.Clear();
            _mesh.indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
            _mesh.SetVertices(vertices);
            _mesh.SetColors(colors);
            _mesh.SetUVs(0, shell);
            _mesh.SetUVs(1, centers);
            _mesh.SetUVs(2, seams);
            _mesh.SetTriangles(triangles, 0, true);
            UpdateOutlines(edges, scale);
        }

        private void UpdateOutlines(Dictionary<Vector2Int, Vector2Int> edges, float scale)
        {
            var paths = new List<List<Vector2>>();
            while (edges.Count > 0)
            {
                using var enumerator = edges.Keys.GetEnumerator();
                if (!enumerator.MoveNext()) break;
                Vector2Int start = enumerator.Current;
                Vector2Int point = start;
                var path = new List<Vector2> { ToLocal(start, scale) };
                while (edges.Remove(point, out Vector2Int next))
                {
                    path.Add(ToLocal(next, scale));
                    point = next;
                    if (point == start) break;
                }

                if (path.Count < 4 || point != start) continue;
                path.RemoveAt(path.Count - 1);
                paths.Add(path);
            }

            _collider.pathCount = paths.Count;
            for (int i = 0; i < paths.Count; i++) _collider.SetPath(i, paths[i]);
        }

        internal void Release() => Object.Destroy(_mesh);
    }

    /// <summary>Хранит породу гекса и ссылку на его текущее физическое тело.</summary>
    internal sealed class RockCell
    {
        internal readonly (int q, int r) Key;
        internal readonly ElementDefinition Material;
        internal readonly Color32 Tint;
        internal readonly bool Fracture;
        internal Asteroid Owner;
        internal bool Active = true;
        internal float MiningSeconds;
        internal RockCell[] Block;

        internal bool SameBlock(RockCell other) =>
            this == other || Block != null && other != null && Owner == other.Owner && Block == other.Block;

        internal void GetBlock(List<RockCell> target)
        {
            target.Clear();
            if (Block == null)
            {
                if (Active) target.Add(this);
                return;
            }
            foreach (RockCell part in Block)
                if (part.Active && part.Owner == Owner) target.Add(part);
        }

        internal RockCell((int q, int r) key, ElementDefinition material, Color tint, Asteroid owner, bool fracture)
        {
            Key = key;
            Material = material;
            MiningSeconds = material.DigTime;
            Tint = tint;
            Owner = owner;
            Fracture = fracture;
        }
    }
}
