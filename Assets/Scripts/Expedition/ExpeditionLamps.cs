using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Направляет свет перевозчика вперёд и свет шлема к точке прицеливания.</summary>
    internal sealed class ExpeditionLamps
    {
        private readonly Mesh _beam;
        private readonly Material _material;
        private readonly Transform _carrier, _helmet;
        private readonly int _surfaceMask;

        internal ExpeditionLamps(Transform parent, Shader shader, int surfaceMask)
        {
            _surfaceMask = surfaceMask;
            if (!shader) return;
            _material = new Material(shader);
            _beam = new Mesh { name = "Конус фонаря" };
            _beam.vertices = new[] { Vector3.zero, new Vector3(1, -0.5f), new Vector3(1, 0.5f) };
            _beam.uv = new[] { new Vector2(0, 0.5f), new Vector2(1, 0), new Vector2(1, 1) };
            _beam.triangles = new[] { 0, 1, 2 };
            _beam.RecalculateBounds();
            _carrier = Create(parent, "Фары перевозчика");
            _helmet = Create(parent, "Фонарь шлема");
        }

        private Transform Create(Transform parent, string label)
        {
            var obj = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<MeshFilter>().sharedMesh = _beam;
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.sortingOrder = 20;
            return obj.transform;
        }

        internal void Draw(bool on, Transform ship, bool flipped, Transform miner, bool exterior, Vector2 aim)
        {
            if (!_carrier) return;
            _carrier.gameObject.SetActive(on);
            _helmet.gameObject.SetActive(on && exterior);
            if (!on) return;
            Vector2 forward = (Vector2)ship.right * (flipped ? -1 : 1);
            DrawBeam(_carrier, (Vector2)ship.position + forward * 1.35f, forward, 11f, 3.9f);
            if (!exterior) return;
            Vector2 head = (Vector2)miner.position + (Vector2)miner.up * 0.22f;
            Vector2 direction = (aim - head).normalized;
            DrawBeam(_helmet, head + direction * 0.13f, direction, 4.8f, 2.0f);
        }

        private void DrawBeam(Transform beam, Vector2 origin, Vector2 direction, float length, float spread)
        {
            RaycastHit2D surface = Physics2D.Raycast(origin, direction, length, _surfaceMask);
            float reach = surface ? Mathf.Min(length, surface.distance + 0.6f) : length;
            beam.SetPositionAndRotation(origin, Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg));
            beam.localScale = new Vector3(reach, spread * Mathf.Max(0.18f, reach / length), 1);
        }

        internal void Release()
        {
            Object.Destroy(_beam);
            Object.Destroy(_material);
        }
    }
}
