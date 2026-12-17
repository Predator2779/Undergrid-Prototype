using System.Collections.Generic;
using Grid;
using UnityEngine;
using UnityEngine.Rendering;

namespace Undergrid.Expedition
{
    /// <summary>Строит общую сетку и физический контур по данным одного астероида.</summary>
    internal sealed class AsteroidGeometry
    {
        internal static readonly Vector2Int[] Corners =
        {
            new(0, 2), new(1, 1), new(1, -1), new(0, -2), new(-1, -1), new(-1, 1)
        };
        private static readonly (int q, int r)[] Neighbors =
        {
            (0, 1), (1, 0), (1, -1), (0, -1), (-1, 0), (-1, 1)
        };
        private const float MinimumSectionSize = 12f;
        private const float CellsPerSection = 14f;
        private readonly float _sectionSize;
        private const int SectionsPerFrame = 4;
        private readonly GameObject _root;
        private readonly Material _material;
        private readonly MeshSection _singleSection;
        private readonly Dictionary<Vector2Int, MeshSection> _sections = new();
        private static readonly Dictionary<Vector2Int, MeshBuffers> SectionBuffers = new();
        private static readonly Stack<MeshBuffers> BufferPool = new();
        private static readonly MeshBuffers SingleBuffers = new();
        private readonly Dictionary<Vector2Int, Vector2Int> _cutEdges = new();
        private readonly HashSet<Vector2Int> _dirtySections = new();
        private readonly Queue<Vector2Int> _pendingSections = new();
        private readonly HashSet<Vector2Int> _sectionBatch = new();
        private bool _incrementalCuts;
        private bool _visible = true;
        internal bool IsSectioned => _singleSection == null;

        private sealed class MeshBuffers
        {
            internal readonly List<Vector3> Vertices = new();
            internal readonly List<int> Triangles = new();
            internal readonly List<Color32> Colors = new();
            internal readonly List<Vector4> Shell = new();
            internal readonly List<Vector2> Centers = new();
            internal readonly List<Vector2> Faces = new();

            internal void Clear()
            {
                Vertices.Clear();
                Triangles.Clear();
                Colors.Clear();
                Shell.Clear();
                Centers.Clear();
                Faces.Clear();
            }
        }

        private sealed class MeshSection
        {
            private readonly GameObject _object;
            private readonly Mesh _mesh;
            private readonly MeshFilter _filter;
            private readonly MeshRenderer _renderer;
            private readonly bool _ownsObject;
            internal bool Populated { get; set; }

            internal MeshSection(GameObject root, Material material, bool separate)
            {
                _ownsObject = separate;
                _object = separate ? new GameObject("Участок астероида") : root;
                if (separate) _object.transform.SetParent(root.transform, false);
                _mesh = new Mesh { name = "Asteroid cells" };
                _filter = _object.AddComponent<MeshFilter>();
                _filter.sharedMesh = _mesh;
                _renderer = _object.AddComponent<MeshRenderer>();
                _renderer.sharedMaterial = material;
                _renderer.sortingOrder = 0;
                _renderer.shadowCastingMode = ShadowCastingMode.Off;
                _renderer.receiveShadows = false;
            }

            internal void Upload(MeshBuffers data)
            {
                _mesh.Clear();
                _mesh.indexFormat = data.Vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
                _mesh.SetVertices(data.Vertices);
                _mesh.SetColors(data.Colors);
                _mesh.SetUVs(0, data.Shell);
                _mesh.SetUVs(1, data.Centers);
                _mesh.SetUVs(2, data.Faces);
                _mesh.SetTriangles(data.Triangles, 0, true);
                Populated = true;
            }

            internal void SetVisible(bool visible) => _renderer.enabled = visible && Populated;

            internal void Release()
            {
                if (_renderer) _renderer.enabled = false;
                if (_filter) _filter.sharedMesh = null;
                if (_ownsObject) Object.Destroy(_object);
                else
                {
                    Object.Destroy(_renderer);
                    Object.Destroy(_filter);
                }
                Object.Destroy(_mesh);
            }
        }
        private static readonly Dictionary<Vector2Int, Vector2Int> _edges = new();
        private static readonly HashSet<RockCell> _exposed = new();
        private readonly PolygonCollider2D _collider;
        private readonly List<SurfaceContour> _contours = new();

        private sealed class SurfaceContour
        {
            internal readonly Vector2[] Points;
            internal readonly float[] Distances;

            internal SurfaceContour(List<Vector2> points)
            {
                Points = points.ToArray();
                Distances = new float[Points.Length + 1];
                for (int i = 0; i < Points.Length; i++)
                    Distances[i + 1] = Distances[i] + Vector2.Distance(Points[i], Points[(i + 1) % Points.Length]);
            }

            internal Vector2 AtDistance(float distance)
            {
                float wrapped = Mathf.Repeat(distance, Distances[^1]);
                int index = System.Array.BinarySearch(Distances, wrapped);
                if (index >= 0) return Points[index % Points.Length];
                int start = ~index - 1;
                float t = (wrapped - Distances[start]) / (Distances[start + 1] - Distances[start]);
                return Vector2.Lerp(Points[start], Points[(start + 1) % Points.Length], t);
            }
        }

        internal AsteroidGeometry(GameObject root, Material material, bool sectioned, float cellScale)
        {
            _root = root;
            _material = material;
            _sectionSize = Mathf.Max(MinimumSectionSize, cellScale * CellsPerSection);
            _collider = root.AddComponent<PolygonCollider2D>();
            if (!sectioned) _singleSection = new MeshSection(root, material, false);
        }

        internal static RockCell Pick(Asteroid body, Vector2 local)
        {
            (int q, int r) = body.Layout.NearestKey(local);
            for (int y = r - 1; y <= r + 1; y++)
            for (int x = q - 1; x <= q + 1; x++)
            {
                if (body.Slots.TryGetValue((x, y), out RockCell cell) && cell.Contains(local))
                    return cell;
            }
            return null;
        }

        internal static RockCell Trace(Asteroid body, Vector2 start, Vector2 end, out Vector2 contact)
        {
            HexLayout layout = body.Layout;
            Vector2 a = layout.Axial(start);
            Vector2 b = layout.Axial(end);
            // В старом контуре луч в координатах решётки изгибается. Окно шире на пару ячеек.
            int margin = layout.Extent > 0 ? 3 : 1;
            int left = Mathf.FloorToInt(Mathf.Min(a.x, b.x)) - margin;
            int right = Mathf.CeilToInt(Mathf.Max(a.x, b.x)) + margin;
            int bottom = Mathf.FloorToInt(Mathf.Min(a.y, b.y)) - margin;
            int top = Mathf.CeilToInt(Mathf.Max(a.y, b.y)) + margin;
            Vector2 segment = end - start;
            RockCell result = null;
            float nearest = float.PositiveInfinity;
            for (int r = bottom; r <= top; r++)
            for (int q = left; q <= right; q++)
            {
                if (!body.Slots.TryGetValue((q, r), out RockCell cell) ||
                    !cell.Intersect(start, segment, out float fraction) || fraction >= nearest) continue;
                nearest = fraction;
                result = cell;
            }

            contact = result == null ? start : start + segment * nearest;
            return result;
        }

        /// <summary>Готовит общий коллайдер сразу, а видимые участки планетоида загружает порциями.</summary>
        internal void Rebuild(Asteroid body, int backingGap, Vector2? localFocus = null)
        {
            var cells = body.Cells;
            var slots = body.Slots;
            var excavated = body.Excavated;
            HexLayout layout = body.Layout;
            var edges = _edges;
            var exposed = _exposed;
            SingleBuffers.Clear();
            edges.Clear();
            exposed.Clear();
            _dirtySections.Clear();
            _pendingSections.Clear();
            _cutEdges.Clear();
            _incrementalCuts = IsSectioned && body.Kind == CelestialKind.Planetoid &&
                !layout.Porous && layout.Extent == 0 && body.Caves.Count == 0;

            bool prepareSections = localFocus.HasValue && _incrementalCuts;
            var sectionKeys = prepareSections ? new HashSet<Vector2Int>() : null;
            if (sectionKeys != null)
            {
                foreach (RockCell cell in cells.Values) sectionKeys.Add(SectionAt(cell.Center));
                foreach (var key in excavated) sectionKeys.Add(SectionAt(layout.Center(key)));
            }

            foreach (var slot in slots)
            {
                var key = slot.Key;
                Vector2Int center = HexLayout.KeyCenter(key);
                for (int i = 0; i < Corners.Length; i++)
                {
                    var neighbor = Neighbors[i];
                    if (slots.ContainsKey((key.q + neighbor.q, key.r + neighbor.r))) continue;
                    edges.Add(center + Corners[i], center + Corners[(i + 1) % Corners.Length]);
                    if (!prepareSections) exposed.Add(slot.Value);
                }
            }

            if (prepareSections)
            {
                foreach (var edge in edges) _cutEdges.Add(edge.Key, edge.Value);
                UpdateOutlines(edges, layout);

                var ordered = new List<Vector2Int>(sectionKeys);
                Vector2 focus = localFocus.Value / _sectionSize - Vector2.one * 0.5f;
                ordered.Sort((first, second) =>
                    ((Vector2)first - focus).sqrMagnitude.CompareTo(((Vector2)second - focus).sqrMagnitude));
                foreach (Vector2Int section in ordered) _pendingSections.Enqueue(section);
                return;
            }

            if (layout.Variation > 0)
                foreach (var slot in slots)
                {
                    if (slot.Value.ExtraSlots == null && slot.Value.Diameter >= layout.Scale * 0.99f) continue;
                    Vector2 center = layout.Center(slot.Key);
                    if (layout.Extent == 0 && CoversBacking(slot.Value, center, layout.Scale)) continue;
                    AddBacking(layout, slot.Key, center);
                }

            foreach (RockCell cell in cells.Values)
                AddSolidFace(body, cell, exposed.Contains(cell));

            System.Predicate<(int q, int r)> isSolid = slots.ContainsKey;
            System.Predicate<(int q, int r)> isVoid = key => excavated.Contains(key) || body.Caves.Contains(key);
            // Задняя стенка существует только там, где сохранились оба края этого фрагмента.
            foreach (var key in excavated)
            {
                if (!HexConnectivity.SupportsBacking(key, isSolid, isVoid, backingGap)) continue;
                AddBacking(layout, key, layout.Center(key));
            }

            foreach (var key in body.Caves)
            {
                if (slots.ContainsKey(key) || excavated.Contains(key) ||
                    !HexConnectivity.SupportsBacking(key, isSolid, isVoid, backingGap * 2) &&
                    (body.IsFragment || excavated.Count > 0)) continue;
                AddBacking(layout, key, layout.Center(key));
            }

            UploadSections();
            if (_incrementalCuts)
                foreach (var edge in edges) _cutEdges.Add(edge.Key, edge.Value);
            UpdateOutlines(edges, layout);
            exposed.Clear();
        }

        /// <summary>Обновляет границы выработки после удаления одной клетки и отмечает затронутые участки.</summary>
        internal void MarkCut(Asteroid body, RockCell cell, int backingGap)
        {
            if (!_incrementalCuts) return;

            var key = cell.Key;
            Vector2Int center = HexLayout.KeyCenter(key);
            _dirtySections.Add(SectionAt(cell.Center));
            for (int i = 0; i < Corners.Length; i++)
            {
                var direction = Neighbors[i];
                var adjacent = (key.q + direction.q, key.r + direction.r);
                if (body.Slots.ContainsKey(adjacent))
                    _dirtySections.Add(SectionAt(body.Layout.Center(adjacent)));
                else
                    _cutEdges.Remove(center + Corners[i]);
            }

            // У общей вершины новая граница может занять место удалённого ребра.
            for (int i = 0; i < Corners.Length; i++)
            {
                var direction = Neighbors[i];
                if (!body.Slots.ContainsKey((key.q + direction.q, key.r + direction.r))) continue;
                _cutEdges.Add(center + Corners[(i + 1) % Corners.Length], center + Corners[i]);
            }

            // Опора задней стенки проверяется вдоль трёх осей гекс-сетки.
            foreach (var direction in Neighbors)
                for (int distance = 1; distance <= backingGap; distance++)
                {
                    var adjacent = (key.q + direction.q * distance, key.r + direction.r * distance);
                    if (!body.Excavated.Contains(adjacent)) break;
                    _dirtySections.Add(SectionAt(body.Layout.Center(adjacent)));
                }
        }

        /// <summary>Обновляет видимые изменения от накопившихся ударов и физический контур.</summary>
        internal void RebuildCuts(Asteroid body, int backingGap)
        {
            if (!_incrementalCuts || _dirtySections.Count == 0)
            {
                Rebuild(body, backingGap);
                return;
            }

            RenderSections(body, backingGap, _dirtySections);
            _dirtySections.Clear();
            foreach (var edge in _cutEdges) _edges.Add(edge.Key, edge.Value);
            UpdateOutlines(_edges, body.Layout);
        }

        /// <summary>Подгружает ближайшие участки планетоида в пределах лимита на один кадр.</summary>
        internal void LoadPendingSections(Asteroid body, int backingGap)
        {
            if (_pendingSections.Count == 0) return;
            _sectionBatch.Clear();
            while (_sectionBatch.Count < SectionsPerFrame && _pendingSections.TryDequeue(out Vector2Int section))
                _sectionBatch.Add(section);
            RenderSections(body, backingGap, _sectionBatch);
        }

        private void RenderSections(Asteroid body, int backingGap, HashSet<Vector2Int> sections)
        {
            HexLayout layout = body.Layout;
            System.Predicate<(int q, int r)> isSolid = body.Slots.ContainsKey;
            System.Predicate<(int q, int r)> isExcavated = body.Excavated.Contains;
            foreach (Vector2Int section in sections)
            {
                Vector2 minimum = (Vector2)section * _sectionSize;
                Vector2 maximum = minimum + Vector2.one * _sectionSize;
                // q растёт вправо и убывает вверх, r зависит только от высоты.
                Vector2 left = layout.Axial(new Vector2(minimum.x, maximum.y));
                Vector2 right = layout.Axial(new Vector2(maximum.x, minimum.y));
                int lastR = Mathf.CeilToInt(left.y);
                int lastQ = Mathf.CeilToInt(right.x);
                int firstQ = Mathf.FloorToInt(left.x);
                for (int r = Mathf.FloorToInt(right.y); r <= lastR; r++)
                for (int q = firstQ; q <= lastQ; q++)
                {
                    var key = (q, r);
                    Vector2 center = layout.Center(key);
                    if (SectionAt(center) != section) continue;
                    if (body.Slots.TryGetValue(key, out RockCell cell))
                        AddSolidFace(body, cell, OnBoundary(body, key));
                    else if (isExcavated(key) && HexConnectivity.SupportsBacking(key, isSolid, isExcavated, backingGap))
                        AddBacking(layout, key, center);
                }
            }

            UploadSections(sections);
        }

        private static bool OnBoundary(Asteroid body, (int q, int r) key)
        {
            foreach (var neighbor in Neighbors)
                if (!body.Slots.ContainsKey((key.q + neighbor.q, key.r + neighbor.r))) return true;
            return false;
        }

        private void AddSolidFace(Asteroid body, RockCell cell, bool boundary)
        {
            var key = cell.Key;
            bool plating = body.Kind == CelestialKind.AlienBase && cell.Material.Id == "iron" && boundary;
            float clue = cell.Fracture || plating ? 1f :
                boundary && cell.Material.Value > 0 && (key.q - 3 * key.r) % 9 == 0 ? 0.38f : 0f;
            float grain = Mathf.PerlinNoise(key.q * 0.72f + 50, key.r * 0.56f + 20);
            Color32 tint = cell.Tint;
            tint.a = (byte)(RecoveryContract.MineralSkill(cell.Material.Id) switch
            {
                RecoveryContract.Gear.Metallurgy => 128,
                RecoveryContract.Gear.Crystals => 255,
                _ => 0
            });
            AddFace(body.Layout, key, cell.Center, cell.Diameter, tint, new Vector4(clue, boundary ? 1 : 0, 0, grain));
        }

        private void AddBacking(HexLayout layout, (int q, int r) key, Vector2 center) =>
            AddFace(layout, key, center, layout.Scale, new Color32(0, 0, 0, 255), new Vector4(0, 0, 1, 0.5f));

        private void AddFace(HexLayout layout, (int q, int r) key, Vector2 center, float diameter, Color32 tint,
            Vector4 data)
        {
            bool aligned = data.z > 0.5f || (layout.Extent == 0 && diameter == layout.Scale);
            Vector2Int latticeCenter = HexLayout.KeyCenter(key);
            var buffers = BuffersAt(center);
            int start = buffers.Vertices.Count;
            for (int i = 0; i < Corners.Length; i++)
            {
                Vector2Int corner = Corners[i];
                Vector2 face = new(corner.x * HexLayout.HalfWidth, corner.y * HexLayout.QuarterHeight);
                buffers.Vertices.Add(aligned ? layout.Point(latticeCenter + corner) : center + face * diameter);
                buffers.Colors.Add(tint);
                buffers.Shell.Add(data);
                buffers.Centers.Add(center);
                buffers.Faces.Add(face);
            }

            // Атрибуты грани линейны, поэтому центральная вершина не нужна.
            for (int i = 1; i < Corners.Length - 1; i++)
            {
                buffers.Triangles.Add(start);
                buffers.Triangles.Add(start + i);
                buffers.Triangles.Add(start + i + 1);
            }
        }

        private Vector2Int SectionAt(Vector2 position) => Vector2Int.FloorToInt(position / _sectionSize);

        private MeshBuffers BuffersAt(Vector2 position)
        {
            if (_singleSection != null) return SingleBuffers;
            Vector2Int key = SectionAt(position);
            if (SectionBuffers.TryGetValue(key, out var buffers)) return buffers;
            buffers = BufferPool.Count > 0 ? BufferPool.Pop() : new MeshBuffers();
            SectionBuffers.Add(key, buffers);
            return buffers;
        }

        private void UploadSections(HashSet<Vector2Int> dirty = null)
        {
            if (_singleSection != null)
            {
                _singleSection.Upload(SingleBuffers);
                _singleSection.SetVisible(_visible);
                return;
            }

            // Unity отсекает рендереры отдельных участков по их границам. Физический контур остаётся общим.
            if (dirty == null)
            {
                foreach (var section in _sections.Values) section.Populated = false;
            }
            else
            {
                foreach (Vector2Int key in dirty)
                    if (_sections.TryGetValue(key, out var section)) section.Populated = false;
            }
            try
            {
                foreach (var item in SectionBuffers)
                {
                    if (!_sections.TryGetValue(item.Key, out var section))
                    {
                        section = new MeshSection(_root, _material, true);
                        _sections.Add(item.Key, section);
                    }
                    section.Upload(item.Value);
                }
            }
            finally
            {
                foreach (var buffers in SectionBuffers.Values)
                {
                    buffers.Clear();
                    BufferPool.Push(buffers);
                }
                SectionBuffers.Clear();
            }
            if (dirty == null) SetVisible(_visible);
            else
                foreach (Vector2Int key in dirty)
                    if (_sections.TryGetValue(key, out var section)) section.SetVisible(_visible);
        }

        private static bool CoversBacking(RockCell cell, Vector2 center, float pitch)
        {
            Vector2 offset = center - cell.Center;
            float margin = (cell.Diameter - pitch) * HexLayout.HalfWidth - 0.0001f;
            return Mathf.Abs(offset.x) <= margin &&
                Mathf.Abs(offset.x * 0.5f + offset.y * 0.8660254f) <= margin &&
                Mathf.Abs(offset.x * 0.5f - offset.y * 0.8660254f) <= margin;
        }

        private void UpdateOutlines(Dictionary<Vector2Int, Vector2Int> edges, HexLayout layout)
        {
            _contours.Clear();
            while (edges.Count > 0)
            {
                using var enumerator = edges.Keys.GetEnumerator();
                if (!enumerator.MoveNext()) break;
                Vector2Int start = enumerator.Current;
                Vector2Int point = start;
                var path = new List<Vector2> { layout.Point(start) };
                while (edges.Remove(point, out Vector2Int next))
                {
                    path.Add(layout.Point(next));
                    point = next;
                    if (point == start) break;
                }

                if (path.Count < 4 || point != start) continue;
                path.RemoveAt(path.Count - 1);
                _contours.Add(new SurfaceContour(path));
            }

            _collider.pathCount = _contours.Count;
            for (int i = 0; i < _contours.Count; i++) _collider.SetPath(i, _contours[i].Points);
        }

        internal Vector2 Horizon(Vector2 contact, Vector2 outward, float span)
        {
            SurfaceContour nearest = null;
            float along = 0;
            float best = float.PositiveInfinity;
            foreach (SurfaceContour path in _contours)
            for (int i = 0; i < path.Points.Length; i++)
            {
                Vector2 start = path.Points[i];
                Vector2 edge = path.Points[(i + 1) % path.Points.Length] - start;
                float t = Mathf.Clamp01(Vector2.Dot(contact - start, edge) / Mathf.Max(0.000001f, edge.sqrMagnitude));
                float squared = (contact - start - edge * t).sqrMagnitude;
                if (squared >= best) continue;
                best = squared;
                nearest = path;
                along = Mathf.Lerp(path.Distances[i], path.Distances[i + 1], t);
            }

            if (nearest == null) return outward;
            float half = Mathf.Min(span * 0.5f, nearest.Distances[^1] * 0.22f);
            Vector2 chord = nearest.AtDistance(along + half) - nearest.AtDistance(along - half);
            if (chord.sqrMagnitude < 0.0001f) return outward;
            Vector2 up = Vector2.Perpendicular(chord.normalized);
            return Vector2.Dot(up, outward) >= 0 ? up : -up;
        }

        internal void SetVisible(bool visible)
        {
            _visible = visible;
            _singleSection?.SetVisible(visible);
            foreach (var section in _sections.Values) section.SetVisible(visible);
        }

        internal void Release()
        {
            _singleSection?.Release();
            foreach (var section in _sections.Values) section.Release();
            if (_collider) _collider.enabled = false;
            Object.Destroy(_collider);
        }
    }

    /// <summary>Хранит отдельный геологический блок, его размер и положение внутри физического тела.</summary>
    internal sealed class RockCell
    {
        private const float UnitHexArea = 0.64951905f;
        internal readonly (int q, int r) Key;
        internal readonly ElementDefinition Material;
        internal readonly Color32 Tint;
        internal readonly bool Fracture;
        internal readonly Vector2 Center;
        internal readonly float Area;
        internal readonly float Diameter;
        internal readonly float Radius;
        internal readonly float MiningSeconds;
        internal int Yield { get; }
        internal List<(int q, int r)> ExtraSlots;
        internal Asteroid Owner;
        internal bool Active = true;

        private static readonly Vector2[] Axes = { Vector2.right, new(0.5f, 0.8660254f), new(0.5f, -0.8660254f) };

        internal bool Contains(Vector2 point)
        {
            Vector2 relative = point - Center;
            float limit = Diameter * HexLayout.HalfWidth + 0.000001f;
            foreach (Vector2 axis in Axes)
                if (Mathf.Abs(Vector2.Dot(relative, axis)) > limit) return false;
            return true;
        }

        internal bool Intersect(Vector2 start, Vector2 segment, out float entry)
        {
            Vector2 relative = start - Center;
            float limit = Diameter * HexLayout.HalfWidth;
            entry = 0;
            float exit = 1;
            foreach (Vector2 axis in Axes)
            {
                float origin = Vector2.Dot(relative, axis);
                float direction = Vector2.Dot(segment, axis);
                if (Mathf.Abs(direction) < 0.000001f)
                {
                    if (Mathf.Abs(origin) > limit) return false;
                    continue;
                }
                float first = (-limit - origin) / direction;
                float last = (limit - origin) / direction;
                entry = Mathf.Max(entry, Mathf.Min(first, last));
                exit = Mathf.Min(exit, Mathf.Max(first, last));
                if (exit < entry) return false;
            }
            return true;
        }

        internal RockCell((int q, int r) key, ElementDefinition material, Color tint, Asteroid owner, bool fracture, float diameter = 0)
        {
            Key = key;
            Material = material;
            Tint = tint;
            Owner = owner;
            Fracture = fracture;
            Center = owner.Layout.Center(key);
            Diameter = diameter > 0 ? diameter : owner.Layout.Diameter(key);
            Radius = Diameter * 0.5f;
            Area = UnitHexArea * Diameter * Diameter;
            // Расходуемые объёмы округляются до единиц груза и ограничены размерами прототипа.
            const float yieldDiameter = 0.23f;
            Yield = Mathf.Clamp(Mathf.CeilToInt(Area / (UnitHexArea * yieldDiameter * yieldDiameter) - 0.0001f), 1, 16);
            MiningSeconds = material.DigTime * Mathf.Clamp(0.42f + Diameter / 0.23f, 0.65f, 6f);
        }

    }
}
