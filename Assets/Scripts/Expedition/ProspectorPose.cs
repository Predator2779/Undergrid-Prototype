using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Анимирует только спрайт старателя, сохраняя физику и ориентацию камеры.</summary>
    internal sealed class ProspectorPose
    {
        private readonly SpriteRenderer _view;
        private float _lean;

        internal bool Flip { get => _view.flipX; set => _view.flipX = value; }

        internal ProspectorPose(SpriteRenderer source)
        {
            var visual = new GameObject("Поза старателя");
            visual.transform.SetParent(source.transform, false);
            _view = visual.AddComponent<SpriteRenderer>();
            _view.sprite = source.sprite;
            _view.color = source.color;
            _view.sharedMaterial = source.sharedMaterial;
            _view.sortingLayerID = source.sortingLayerID;
            _view.sortingOrder = source.sortingOrder;
            source.enabled = false;
        }

        internal void Draw(Vector2 localThrust)
        {
            float desired = Mathf.Clamp(-localThrust.x * 2f, -11f, 11f);
            _lean = Mathf.Lerp(_lean, desired, 1 - Mathf.Exp(-11f * Time.deltaTime));
            _view.transform.localRotation = Quaternion.Euler(0, 0, _lean);
        }
    }
}
