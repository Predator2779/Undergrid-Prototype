using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Анимирует только спрайт старателя, сохраняя физику и ориентацию камеры.</summary>
    internal sealed class ProspectorPose
    {
        private readonly SpriteRenderer _view;
        private float _landing;
        private float _stride;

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

        internal void Land() => _landing = 1;

        internal void Draw(bool walking, float move, bool boost, float mining)
        {
            float pace = walking ? Mathf.Abs(move) : 0;
            _stride += Time.deltaTime * (pace > 0.1f ? 15 : 3);
            _landing = Mathf.MoveTowards(_landing, 0, Time.deltaTime * 6);
            float bob = Mathf.Sin(_stride);
            float tool = mining > 0 ? Mathf.Sin(Time.time * 34) : 0;
            float stretch = (boost && !walking ? 0.13f : 0) - 0.18f * _landing;
            var pivot = _view.transform;
            pivot.localPosition = new Vector3(tool * 0.018f, Mathf.Abs(bob) * pace * 0.041f + 0.012f * bob, 0);
            pivot.localScale = new Vector3(1 - stretch * 0.55f, 1 + stretch + bob * 0.024f, 1);
            pivot.localRotation = Quaternion.Euler(0, 0, move * pace * -9 + tool * 8);
        }
    }
}
