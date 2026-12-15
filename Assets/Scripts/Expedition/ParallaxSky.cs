using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Показывает непрерывное звёздное поле в мировых координатах за пределами сектора.</summary>
    internal sealed class ParallaxSky
    {
        private readonly GameObject _view;
        private readonly Mesh _mesh;
        private readonly Material _material;
        private Vector2 _phase;

        internal ParallaxSky(Transform host, SpriteRenderer source, Shader shader)
        {
            if (!shader) return;
            if (source) source.enabled = false;
            _view = new GameObject("Космический фон");
            _view.transform.SetParent(host, false);
            _view.transform.position = new Vector3(0, 0, 5);
            // Половины ширины хватает для сектора радиусом 1280 м и максимального зума.
            const float edge = 2048f;
            _mesh = new Mesh { name = "Полотно космоса" };
            _mesh.vertices = new[]
            {
                new Vector3(-edge, -edge), new Vector3(-edge, edge),
                new Vector3(edge, edge), new Vector3(edge, -edge)
            };
            _mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            _mesh.RecalculateBounds();
            _view.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = _view.AddComponent<MeshRenderer>();
            _material = new Material(shader);
            renderer.sharedMaterial = _material;
            renderer.sortingOrder = -20;
        }

        internal void Rebase(Vector2 delta)
        {
            if (!_material) return;
            _phase -= delta * 0.21f;
            _material.SetVector("_SectorPhase", new Vector4(_phase.x, _phase.y, 0, 0));
        }

        internal void Follow(Camera camera)
        {
            if (!_view) return;
            _material.SetFloat("_SkyTime", Time.unscaledTime);
            Vector3 center = camera.transform.position;
            _view.transform.position = new Vector3(center.x, center.y, 5);
        }

        internal void Release()
        {
            Object.Destroy(_view);
            Object.Destroy(_mesh);
            Object.Destroy(_material);
        }
    }
}
