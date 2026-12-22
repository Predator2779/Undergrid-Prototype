using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Ресурсы оболочки принадлежат полю и не переживают выгрузку мира.</summary>
    internal sealed class SurfaceResources
    {
        private const int Capacity = 48;
        private readonly Stack<Mesh> _free = new();
        private readonly Dictionary<Color, Material> _shells = new();
        private bool _closed;
        internal int Hits { get; private set; }

        internal Mesh Rent()
        {
            if (_free.Count == 0) return new Mesh { name = "Asteroid cells" };
            Hits++;
            return _free.Pop();
        }

        internal void Return(Mesh mesh)
        {
            if (!mesh) return;
            if (_closed || _free.Count >= Capacity || mesh.vertexCount > 16384)
            {
                Object.Destroy(mesh);
                return;
            }
            mesh.Clear(false);
            mesh.bounds = new Bounds();
            _free.Push(mesh);
        }

        internal Material Shell(Shader shader, Color tint)
        {
            if (_shells.TryGetValue(tint, out var cached)) return cached;
            var shell = new Material(shader);
            shell.SetFloat("_HasExcavation", 0);
            shell.SetColor("_ShellTint", tint);
            _shells.Add(tint, shell);
            return shell;
        }

        internal void Close()
        {
            _closed = true;
            while (_free.Count > 0) Object.Destroy(_free.Pop());
            foreach (var shell in _shells.Values) Object.Destroy(shell);
            _shells.Clear();
        }
    }
}
