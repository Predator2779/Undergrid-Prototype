using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Разворачивает компактные описания гексов в независимые вершины без обращения к объектам сцены.</summary>
    [BurstCompile]
    internal struct HexMeshJob : IJobParallelFor
    {
        /// <summary>Исходная грань вместе с данными для шейдера оболочки.</summary>
        internal struct Face
        {
            internal Vector2Int Lattice;
            internal Vector2 Center;
            internal float Diameter, Pitch;
            internal Color32 Tint;
            internal Vector4 Data;

            internal Face((int q, int r) key, Vector2 center, float diameter, Color32 tint, Vector4 data, float pitch)
            {
                Lattice = HexLayout.KeyCenter(key);
                Center = center;
                Diameter = diameter;
                Pitch = pitch;
                Tint = tint;
                Data = data;
            }
        }

        /// <summary>Порядок полей соответствует единому потоку вершин Unity.</summary>
        internal struct Vertex
        {
            internal Vector3 Position;
            internal Color32 Tint;
            internal Vector4 Data;
            internal Vector2 Center, Local;
        }

        [ReadOnly] internal NativeArray<Face> Input;
        [WriteOnly] internal NativeArray<Vertex> Output;

        /// <inheritdoc/>
        public void Execute(int index)
        {
            Face face = Input[index / 6];
            int corner = index % 6;
            int x = corner == 0 || corner == 3 ? 0 : corner < 3 ? 1 : -1;
            int y = corner == 0 ? 2 : corner == 3 ? -2 : corner == 1 || corner == 5 ? 1 : -1;
            Vector2 local = new(x * HexLayout.HalfWidth, y * HexLayout.QuarterHeight);
            Vector2 position = face.Diameter == face.Pitch
                ? new Vector2((face.Lattice.x + x) * HexLayout.HalfWidth * face.Pitch,
                    (face.Lattice.y + y) * HexLayout.QuarterHeight * face.Pitch)
                : face.Center + local * face.Diameter;
            Output[index] = new Vertex { Position = position, Tint = face.Tint, Data = face.Data,
                Center = face.Center, Local = local };
        }
    }

    /// <summary>Владеет буферами одной порции до передачи в Mesh. При выгрузке дожидается записи.</summary>
    internal sealed class HexMeshBatch : System.IDisposable
    {
        private HexMeshJob _job;
        private JobHandle _handle;
        internal Vector2Int Key { get; private set; }
        internal bool Ready => _handle.IsCompleted;
        private int _count;

        internal void Begin(Vector2Int key, List<HexMeshJob.Face> faces, bool immediate)
        {
            Key = key;
            _count = faces.Count;
            if (!_job.Input.IsCreated || _job.Input.Length < _count)
            {
                Dispose();
                int capacity = Mathf.NextPowerOfTwo(_count);
                _job.Input = new(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                _job.Output = new(capacity * 6, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            }
            for (int i = 0; i < _count; i++) _job.Input[i] = faces[i];
#if !UNITY_WEBGL || UNITY_EDITOR
            if (!immediate)
            {
                _handle = _job.Schedule(_count * 6, 128);
                JobHandle.ScheduleBatchedJobs();
                return;
            }
#endif
            for (int i = 0; i < _count * 6; i++) _job.Execute(i);
        }

        internal NativeArray<HexMeshJob.Vertex> Complete(out int count)
        {
            _handle.Complete();
            count = _count * 6;
            return _job.Output;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            _handle.Complete();
            if (_job.Input.IsCreated) _job.Input.Dispose();
            if (_job.Output.IsCreated) _job.Output.Dispose();
        }
    }
}
