using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Загружает видимые участки, поддерживает локальные контуры и обновляет только изменённые блоки.</summary>
    internal sealed partial class AsteroidGeometry
    {
        private readonly Dictionary<Vector2Int, PolygonCollider2D> _physics = new();
        private readonly HashSet<Vector2Int> _loaded = new();
        private readonly HashSet<Vector2Int> _wanted = new();
        private readonly List<Vector2Int> _order = new();
        private readonly List<HexMeshJob.Face> _faces = new();
        private readonly HexMeshBatch _batch = new();
        private readonly HashSet<Vector2Int> _collisionDirty = new();
        private readonly HashSet<Vector2Int> _coarse = new();
        private Asteroid _body;
        private bool _inFlight;
        private Vector2 _view, _ship;
        private float _range;
        private int _gap;

        private void BeginStreaming(Asteroid body, Vector2? focus, int gap)
        {
#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
            using var timing = ExpeditionPhaseTimings.Measure(ExpeditionPhaseTimings.Phase.ImmediateSections);
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.ImmediateSections.Auto();
#endif
            ClearChunks();
            _body = body;
            _gap = gap;
            Vector2 near = focus ?? _view;
            UpdateWindow(near, focus ?? _ship, _range > 0 ? _range : 24);
        }

        internal void UpdateWindow(Vector2 view, Vector2 ship, float range)
        {
            if (!_streaming) return;
            _range = range;
            _view = view;
            _ship = ship;
            _wanted.Clear();
            float margin = Mathf.Max(_body.CellScale * 3, 6);
            Include(view, range + margin);
            Include(ship, 13 + margin);
            _order.Clear();
            foreach (var key in _loaded)
                if (!_wanted.Contains(key) && Distance(key) > Square(range + margin + 2 * _sectionSize))
                    _order.Add(key);
            _retiring.Clear();
            foreach (var key in _order) _retiring.Enqueue(key);
            if (_step != SectionStep.Select && !_wanted.Contains(_preparedKey)) CancelPending();
            _order.Clear();
            foreach (var key in _wanted)
                if (!_loaded.Contains(key)) _order.Add(key);
            foreach (var key in _coarse)
                if (_wanted.Contains(key) && NeedsDetail(key)) _order.Add(key);
            _order.Sort((a, b) => Distance(a).CompareTo(Distance(b)));
            // При восстановлении, расколе и быстром сближении опора нужна до следующего шага физики.
            float urgent = Square(_sectionSize * 0.71f + 2.5f);
            if (_order.Count != 0 && Distance(_order[0]) <= urgent) CancelPending();
            _pendingSections.Clear();
            foreach (var key in _order)
            {
                if (_step != SectionStep.Select && key == _preparedKey) continue;
                if (Distance(key) <= urgent) BuildSection(key, _gap, true, true);
                else _pendingSections.Enqueue(key);
            }
        }

        private static float Square(float x) => x * x;
        private float Distance(Vector2Int key)
        {
            Vector2 center = ((Vector2)key + Vector2.one * 0.5f) * _sectionSize;
            return Mathf.Min((center - _view).sqrMagnitude, (center - _ship).sqrMagnitude);
        }

        private void Include(Vector2 point, float radius)
        {
            var low = SectionAt(Vector2.Max(_body.Low, point - Vector2.one * radius));
            var high = SectionAt(Vector2.Min(_body.High, point + Vector2.one * radius));
            for (int y = low.y; y <= high.y; y++)
            for (int x = low.x; x <= high.x; x++)
            {
                var key = new Vector2Int(x, y);
                if (Distance(key) <= Square(radius + _sectionSize * 0.71f)) _wanted.Add(key);
            }
        }

        // Дальняя оболочка покрывает только занятую часть каждой строки. При сканировании и добыче
        // полное разрешение подготовлено заранее, включая соседние секции.
        private bool NeedsDetail(Vector2Int key) => _body.IsFragment || _body.Excavated.Count != 0 ||
            _body.CellScale > 0.85f || Distance(key) < Square(34 + _sectionSize);

        private void Retire(Vector2Int key)
        {
            _loaded.Remove(key);
            _coarse.Remove(key);
            if (_sections.Remove(key, out var mesh)) mesh.Release();
            if (_physics.Remove(key, out var collider) && collider)
            {
                collider.enabled = false;
                Object.Destroy(collider);
            }
        }

        private void ClearChunks()
        {
            _generation++;
            _step = SectionStep.Select;
            _retiring.Clear();
            _pendingSections.Clear();
            _batch.Dispose();
            _inFlight = false;
            _wanted.Clear();
            _collisionDirty.Clear();
            foreach (var collider in _physics.Values)
                if (collider)
                {
                    collider.enabled = false;
                    Object.Destroy(collider);
                }
            _physics.Clear();
            _loaded.Clear();
            _coarse.Clear();
            foreach (var section in _sections.Values) section.Release();
            _sections.Clear();
        }

        private readonly Queue<Vector2Int> _retiring = new();
        private int _generation, _preparedGeneration;
        private Vector2Int _preparedKey;
        private enum SectionStep { Select, Collider, Mesh, Upload }
        private SectionStep _step;

        internal bool HasPending => _streaming && (_step != SectionStep.Select ||
            _pendingSections.Count != 0 || _retiring.Count != 0);

        internal void CancelPending()
        {
            _generation++;
            if (_step == SectionStep.Select) return;
            if (_inFlight)
            {
                _batch.Dispose();
                _inFlight = false;
            }
            _step = SectionStep.Select;
            // При отмене обновления оболочки оставляем прежний меш до следующего окна.
            if (!_wanted.Contains(_preparedKey)) Retire(_preparedKey);
            else if (!_coarse.Contains(_preparedKey) && !_loaded.Contains(_preparedKey) && _physics.Remove(_preparedKey, out var partial))
            {
                partial.enabled = false;
                Object.Destroy(partial);
            }
            if (_wanted.Contains(_preparedKey)) _pendingSections.Enqueue(_preparedKey);
        }

        internal bool ReleaseSection()
        {
            CancelPending();
            using var keys = _loaded.GetEnumerator();
            if (!keys.MoveNext()) return false;
            Retire(keys.Current);
            return true;
        }

        internal void StepSection(int gap)
        {
#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
            using var timing = ExpeditionPhaseTimings.Measure(ExpeditionPhaseTimings.Phase.PendingSections);
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.PendingSections.Auto();
#endif
            if (!_streaming) return;
            if (_step != SectionStep.Select && (_preparedGeneration != _generation || !_wanted.Contains(_preparedKey)))
                CancelPending();
            switch (_step)
            {
                case SectionStep.Collider:
                    ApplyCollider(_preparedKey);
                    _step = SectionStep.Mesh;
                    return;
                case SectionStep.Mesh:
                    PublishSection(_preparedKey, false);
                    _step = _inFlight ? SectionStep.Upload : SectionStep.Select;
                    return;
                case SectionStep.Upload:
                    if (!_batch.Advance()) return;
                    FinishMesh();
                    _step = SectionStep.Select;
                    return;
            }
            if (_retiring.Count != 0)
            {
                var key = _retiring.Dequeue();
                if (!_wanted.Contains(key)) Retire(key);
                return;
            }
            if (_pendingSections.Count == 0) return;
            Vector2Int section = _pendingSections.Dequeue();
            if (!_wanted.Contains(section) || _loaded.Contains(section) && !_coarse.Contains(section)) return;
            if (!NeedsDetail(section))
            {
                BuildDistantShell(section);
                return;
            }
            _preparedKey = section;
            _preparedGeneration = _generation;
            CollectSection(section, gap, true);
            _step = SectionStep.Collider;
        }

        private void BuildDistantShell(Vector2Int section)
        {
            if (!_loaded.Add(section)) return;
            _coarse.Add(section);
            var layout = _body.Layout;
            var low = (Vector2)section * _sectionSize;
            var high = low + Vector2.one * _sectionSize;
            int end = Mathf.CeilToInt(layout.Axial(high).y);
            SingleBuffers.Clear();
            for (int r = Mathf.FloorToInt(layout.Axial(low).y); r <= end; r++)
            {
                int first = Mathf.FloorToInt(low.x / (layout.Scale * 2 * HexLayout.HalfWidth) - r * 0.5f);
                int last = Mathf.CeilToInt(high.x / (layout.Scale * 2 * HexLayout.HalfWidth) - r * 0.5f);
                int start = int.MinValue;
                for (int q = first; q <= last + 1; q++)
                {
                    if (q <= last && SectionAt(layout.Center((q, r))) == section &&
                        (_body.Slots.ContainsKey((q, r)) || _body.Caves.Contains((q, r))))
                    {
                        if (start == int.MinValue) start = q;
                        continue;
                    }
                    if (start == int.MinValue) continue;
                    AddStrip(layout.Center((start, r)), layout.Center((q - 1, r)), layout.Scale);
                    start = int.MinValue;
                }
            }
            if (SingleBuffers.Vertices.Count == 0) return;
            var mesh = new MeshSection(_root, _resources, _material, true);
            _sections.Add(section, mesh);
            mesh.Upload(SingleBuffers);
            mesh.SetVisible(_visible);
        }

        private static void AddStrip(Vector2 a, Vector2 b, float pitch)
        {
            var data = SingleBuffers;
            int offset = data.Vertices.Count;
            for (int i = 0; i < 4; i++)
            {
                bool left = i == 0 || i == 3;
                Vector2 p = (left ? a : b) + pitch * new Vector2(left ? -HexLayout.HalfWidth : HexLayout.HalfWidth,
                    i < 2 ? -0.375f : 0.375f);
                data.Vertices.Add(p);
                data.Colors.Add(Color.white);
                data.Shell.Add(new Vector4(0, 0, 0, 0.5f));
                data.Centers.Add(p);
                data.Faces.Add(Vector2.zero);
            }
            data.Triangles.Add(offset);
            data.Triangles.Add(offset + 1);
            data.Triangles.Add(offset + 2);
            data.Triangles.Add(offset);
            data.Triangles.Add(offset + 2);
            data.Triangles.Add(offset + 3);
        }

        private void FinishMesh()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.FinishMesh.Auto();
#endif
            _inFlight = false;
            var key = _batch.Key;
            _loaded.Add(key);
            _coarse.Remove(key);
            if (!_sections.TryGetValue(key, out var mesh))
                _sections.Add(key, mesh = new MeshSection(_root, _resources, _material, true));
            mesh.Upload(_batch);
            mesh.SetVisible(_visible);
        }

        private void BuildSection(Vector2Int section, int gap, bool physics, bool immediate)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.BuildSection.Auto();
#endif
            CollectSection(section, gap, physics);
            if (physics) ApplyCollider(section);
            PublishSection(section, immediate);
        }

        private void CollectSection(Vector2Int section, int gap, bool physics)
        {
            _faces.Clear();
            _edges.Clear();
            HexLayout layout = _body.Layout;
            Vector2 minimum = (Vector2)section * _sectionSize;
            Vector2 maximum = minimum + Vector2.one * _sectionSize;
            int lastR = Mathf.CeilToInt(layout.Axial(maximum).y);
            int firstR = Mathf.FloorToInt(layout.Axial(minimum).y);
            System.Predicate<(int q, int r)> solid = _body.Slots.ContainsKey;
            bool Void((int q, int r) key) => _body.Excavated.Contains(key) || _body.Caves.Contains(key);
            for (int r = firstR; r <= lastR; r++)
            {
                int first = Mathf.FloorToInt(minimum.x / (layout.Scale * 2 * HexLayout.HalfWidth) - r * 0.5f);
                int last = Mathf.CeilToInt(maximum.x / (layout.Scale * 2 * HexLayout.HalfWidth) - r * 0.5f);
                for (int q = first; q <= last; q++)
                {
                    var key = (q, r);
                    Vector2 point = layout.Center(key);
                    if (SectionAt(point) != section) continue;
                    if (_body.Slots.TryGetValue(key, out RockCell cell))
                    {
                        if (physics) CollectEdges(section, key);
                        if (layout.Porous && (cell.ExtraSlots != null || cell.Diameter < layout.Scale * 0.99f) &&
                            !CoversBacking(cell, point, layout.Scale)) AddBacking(layout, key, point);
                        if (cell.Key == key) AddSolidFace(_body, cell, Exposed(cell));
                    }
                    else if (_body.Excavated.Contains(key))
                    {
                        if (HexConnectivity.SupportsBacking(key, solid, Void, gap)) AddBacking(layout, key, point);
                    }
                    else if (_body.Caves.Contains(key) && (!_body.IsFragment && _body.Excavated.Count == 0 ||
                        HexConnectivity.SupportsBacking(key, solid, Void, gap * 2))) AddBacking(layout, key, point);
                }
            }
        }

        private void PublishSection(Vector2Int section, bool immediate)
        {
            if (_faces.Count == 0)
            {
                _loaded.Add(section);
                _coarse.Remove(section);
                if (_sections.Remove(section, out var old)) old.Release();
                return;
            }
            _batch.Begin(section, _faces, immediate);
            if (immediate) FinishMesh();
            else _inFlight = true;
        }

        private bool Exposed(RockCell cell)
        {
            if (OnBoundary(_body, cell.Key)) return true;
            if (cell.ExtraSlots != null)
                foreach (var key in cell.ExtraSlots)
                    if (OnBoundary(_body, key)) return true;
            return false;
        }

        private void CollectEdges(Vector2Int section, (int q, int r) key)
        {
            var center = HexLayout.KeyCenter(key);
            for (int i = 0; i < 6; i++)
            {
                var d = Neighbors[i];
                var other = (key.q + d.q, key.r + d.r);
                if (_body.Slots.ContainsKey(other) && SectionAt(_body.Layout.Center(other)) == section) continue;
                _edges.Add(center + Corners[i], center + Corners[(i + 1) % 6]);
            }
        }

        private void ApplyCollider(Vector2Int key)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.ApplyCollider.Auto();
#endif
            if (_edges.Count == 0)
            {
                if (_physics.Remove(key, out var empty))
                {
                    empty.enabled = false;
                    Object.Destroy(empty);
                }
                return;
            }
            if (!_physics.TryGetValue(key, out var collider))
                _physics.Add(key, collider = _root.AddComponent<PolygonCollider2D>());
            collider.enabled = false;
            UpdateOutlines(_edges, _body.Layout, collider);
            collider.enabled = true;
        }

        // Внутренние швы коллайдеров не участвуют в выборе горизонта.
        private Vector2 LocalHorizon(Vector2 point, Vector2 up, float span)
        {
            var origin = _body.Layout.NearestKey(point);
            float radius = Mathf.Max(span * 0.5f, _body.CellScale * 1.5f);
            int reach = Mathf.CeilToInt(radius * 1.6f / _body.CellScale) + 1;
            Vector2 sum = Vector2.zero;
            for (int r = -reach; r <= reach; r++)
            for (int q = -reach; q <= reach; q++)
            {
                var key = (origin.q + q, origin.r + r);
                if (!_body.Slots.ContainsKey(key)) continue;
                Vector2 center = _body.Layout.Center(key);
                if ((center - point).sqrMagnitude > radius * radius) continue;
                foreach (var d in Neighbors)
                {
                    var other = (key.Item1 + d.q, key.Item2 + d.r);
                    if (_body.Slots.ContainsKey(other)) continue;
                    Vector2 normal = (_body.Layout.Center(other) - center).normalized;
                    if (Vector2.Dot(normal, up) > 0) sum += normal;
                }
            }
            return sum.sqrMagnitude > 0.001f ? sum.normalized : up;
        }

        internal void MarkCut(Asteroid body, RockCell cell, int gap)
        {
            if (!_streaming) return;
            CancelPending();
            Mark(cell.Key);
            if (cell.ExtraSlots != null)
                foreach (var key in cell.ExtraSlots) Mark(key);


            void Mark((int q, int r) key)
            {
                var section = SectionAt(body.Layout.Center(key));
                _dirtySections.Add(section);
                _collisionDirty.Add(section);
                foreach (var d in Neighbors)
                {
                    for (int i = 1; i <= gap * 2; i++)
                    {
                        var next = (key.q + d.q * i, key.r + d.r * i);
                        if (body.Slots.TryGetValue(next, out var neighbor))
                        {
                            if (i == 1) _dirtySections.Add(SectionAt(neighbor.Center));
                            break;
                        }
                        if (!body.Excavated.Contains(next) && !body.Caves.Contains(next)) break;
                        _dirtySections.Add(SectionAt(body.Layout.Center(next)));
                    }
                }
            }
        }

        internal void RebuildCuts(Asteroid body, int gap)
        {
            if (!_streaming)
            {
                Rebuild(body, gap);
                return;
            }
            CancelPending();
            foreach (var key in _dirtySections)
                if (_loaded.Contains(key)) BuildSection(key, gap, _collisionDirty.Contains(key), true);
            _dirtySections.Clear();
            _collisionDirty.Clear();
        }
    }
}
