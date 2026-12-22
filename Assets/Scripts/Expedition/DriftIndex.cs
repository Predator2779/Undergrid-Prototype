using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Индекс линейного дрейфа на торе. До срока обновления корзины покрывают весь путь тела.</summary>
    internal sealed class DriftIndex<T>
    {
        private const float BucketWidth = 32f;
        private const float Horizon = 4f;
        private const int MaxBuckets = 16;

        private sealed class Entry
        {
            internal T Key;
            internal Vector2 Origin, Velocity;
            internal float Radius, Start, Due;
            internal int Id, Visit;
            internal readonly List<int> Keys = new();
        }

        private readonly Dictionary<T, Entry> _entries = new();
        private readonly Dictionary<int, HashSet<Entry>> _buckets = new();
        private readonly HashSet<Entry> _large = new();
        private readonly SortedSet<Entry> _moving = new(Comparer<Entry>.Create((a, b) =>
            a.Due != b.Due ? a.Due.CompareTo(b.Due) : a.Id.CompareTo(b.Id)));
        private readonly float _edge, _scale;
        private readonly int _side;
        private int _serial, _visit;

        internal DriftIndex(float edge)
        {
            _edge = edge;
            _side = Mathf.Max(1, Mathf.RoundToInt(2 * edge / BucketWidth));
            _scale = _side / (2 * edge);
        }

        private int Cell(float x) => Mathf.FloorToInt((x + _edge) * _scale);
        private int Wrap(int x) => (x % _side + _side) % _side;

        internal void Set(T key, Vector2 point, Vector2 velocity, float radius, float now)
        {
            Remove(key);
            var entry = new Entry { Key = key, Id = ++_serial, Origin = point, Start = now,
                Velocity = velocity, Radius = radius };
            _entries.Add(key, entry);
            Place(entry, now);
        }

        internal void Remove(T key)
        {
            if (_entries.Remove(key, out var entry)) Unlink(entry);
        }

        private void Unlink(Entry entry)
        {
            _moving.Remove(entry);
            _large.Remove(entry);
            foreach (int key in entry.Keys)
            {
                var bucket = _buckets[key];
                bucket.Remove(entry);
                if (bucket.Count == 0) _buckets.Remove(key);
            }
            entry.Keys.Clear();
        }

        private void Place(Entry entry, float now)
        {
            // Разнести одновременные засыпания по времени, сохраняя исходную точку интегрирования.
            entry.Due = now + Horizon + (entry.Id % 31) * 0.05f;
            if (entry.Velocity.sqrMagnitude > 0) _moving.Add(entry);
            Vector2 a = entry.Origin + entry.Velocity * (now - entry.Start);
            Vector2 b = entry.Origin + entry.Velocity * (entry.Due - entry.Start);
            Vector2 extent = Vector2.one * (entry.Radius + 0.01f);
            Vector2 lo = Vector2.Min(a, b) - extent, hi = Vector2.Max(a, b) + extent;
            int x = Cell(lo.x), y = Cell(lo.y);
            int w = Mathf.Min(_side, Cell(hi.x) - x + 1), h = Mathf.Min(_side, Cell(hi.y) - y + 1);
            if (w * h > MaxBuckets)
            {
                _large.Add(entry);
                return;
            }
            for (int i = 0; i < w; i++)
            for (int j = 0; j < h; j++)
            {
                int key = Wrap(x + i) + Wrap(y + j) * _side;
                if (!_buckets.TryGetValue(key, out var bucket)) _buckets.Add(key, bucket = new());
                bucket.Add(entry);
                entry.Keys.Add(key);
            }
        }

        internal void Query(Vector2 center, float range, float now, HashSet<T> result)
        {
            while (_moving.Count > 0 && _moving.Min.Due <= now)
            {
                var entry = _moving.Min;
                Unlink(entry);
                Place(entry, now);
            }
            _visit++;
            int x = Cell(center.x - range), y = Cell(center.y - range);
            int w = Mathf.Min(_side, Cell(center.x + range) - x + 1);
            int h = Mathf.Min(_side, Cell(center.y + range) - y + 1);
            for (int i = 0; i < w; i++)
            for (int j = 0; j < h; j++)
                if (_buckets.TryGetValue(Wrap(x + i) + Wrap(y + j) * _side, out var bucket))
                    Gather(bucket);
            Gather(_large);

            void Gather(HashSet<Entry> entries)
            {
                foreach (var entry in entries)
                {
                    if (entry.Visit == _visit) continue;
                    entry.Visit = _visit;
                    Vector2 point = entry.Origin + entry.Velocity * (now - entry.Start);
                    float reach = range + entry.Radius;
                    if ((SectorWrap.Nearest(point, center, _edge) - center).sqrMagnitude <= reach * reach)
                        result.Add(entry.Key);
                }
            }
        }
    }
}
