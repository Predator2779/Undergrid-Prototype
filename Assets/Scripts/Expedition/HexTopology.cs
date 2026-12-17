using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace Undergrid.Expedition
{
    /// <summary>Находит основную связную породу в плотной сетке с пустой каймой. Один байт хранит шесть рёбер и признак заполнения.</summary>
    internal sealed class HexTopology : IDisposable
    {
        private NativeArray<byte> _solid, _edges;
        private NativeArray<int> _labels, _queue;
        private JobHandle _pending;
        private readonly int _stride, _offset;

        internal HexTopology(int radius)
        {
            _offset = radius + 2;
            _stride = 2 * _offset + 1;
            int count = _stride * _stride;
            _solid = new(count, Allocator.Persistent);
            _edges = new(count, Allocator.Persistent);
            _labels = new(count, Allocator.Persistent);
            _queue = new(count, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        }

        private int Index((int q, int r) key) => (key.q + _offset) * _stride + key.r + _offset;

        internal IEnumerable<int> Filter<T>(Dictionary<(int q, int r), T> terrain)
        {
            int n = 0;
            foreach (var key in terrain.Keys)
            {
                _solid[Index(key)] = 1;
                if ((++n & 511) == 0) yield return 0;
            }
            var edges = new Adjacent { Solid = _solid, Masks = _edges, Stride = _stride };
            var flood = new Flood { Masks = _edges, Labels = _labels, Queue = _queue, Stride = _stride };
#if UNITY_WEBGL && !UNITY_EDITOR
            for (int i = 0; i < _solid.Length; i++)
            {
                edges.Execute(i);
                if ((i & 1023) == 1023) yield return 0;
            }
            while (!flood.Advance(512)) yield return 0;
#else
            _pending = edges.Schedule(_solid.Length, 128);
            _pending = flood.Schedule(_pending);
            JobHandle.ScheduleBatchedJobs();
            while (!_pending.IsCompleted) yield return 1;
            _pending.Complete();
#endif
            var discard = new List<(int, int)>();
            int largest = _labels[0];
            foreach (var key in terrain.Keys)
            {
                if (_labels[Index(key)] != largest) discard.Add(key);
                if ((++n & 511) == 0) yield return 0;
            }
            foreach (var key in discard) terrain.Remove(key);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            _pending.Complete();
            _solid.Dispose();
            _edges.Dispose();
            _labels.Dispose();
            _queue.Dispose();
        }

        /// <summary>Независимо вычисляет шесть связей каждой позиции.</summary>
        [BurstCompile]
        private struct Adjacent : IJobParallelFor
        {
            [ReadOnly] public NativeArray<byte> Solid;
            [WriteOnly] public NativeArray<byte> Masks;
            public int Stride;

            /// <inheritdoc/>
            public void Execute(int i)
            {
                if (Solid[i] == 0) return;
                Masks[i] = (byte)(64 | Solid[i+1] | Solid[i+Stride] << 1 | Solid[i+Stride-1] << 2 |
                    Solid[i-1] << 3 | Solid[i-Stride] << 4 | Solid[i-Stride+1] << 5);
            }
        }

        /// <summary>Обходит компоненты в порядке q, r. При равных размерах оставляет первую.</summary>
        [BurstCompile]
        private struct Flood : IJob
        {
            [ReadOnly] public NativeArray<byte> Masks;
            public NativeArray<int> Labels, Queue;
            public int Stride;
            private int _scan, _head, _tail, _largest, _seed;

            /// <inheritdoc/>
            public void Execute() => Advance(int.MaxValue);

            internal bool Advance(int budget)
            {
                while (budget-- > 0)
                {
                    if (_head == _tail)
                    {
                        if (_tail > _largest)
                        {
                            _largest = _tail;
                            Labels[0] = _seed;
                        }
                        if (++_scan >= Masks.Length) return true;
                        if (Masks[_scan] == 0 || Labels[_scan] != 0) continue;
                        _head = _tail = 0;
                        _seed = _scan;
                        Visit(_seed);
                        continue;
                    }
                    int i = Queue[_head++];
                    byte mask = Masks[i];
                    if ((mask & 1) != 0) Visit(i+1);
                    if ((mask & 2) != 0) Visit(i+Stride);
                    if ((mask & 4) != 0) Visit(i+Stride-1);
                    if ((mask & 8) != 0) Visit(i-1);
                    if ((mask & 16) != 0) Visit(i-Stride);
                    if ((mask & 32) != 0) Visit(i-Stride+1);
                }
                return false;
            }

            private void Visit(int index)
            {
                if (Labels[index] != 0) return;
                Labels[index] = _seed;
                Queue[_tail++] = index;
            }
        }
    }
}
