using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Переиспользует девять спрайтов звёзд вокруг камеры по всему сектору.</summary>
    internal sealed class ParallaxSky
    {
        private readonly Transform _root;
        private readonly float _width;
        private readonly float _height;
        private readonly Transform[] _tiles = new Transform[9];

        internal ParallaxSky(Transform host, SpriteRenderer source)
        {
            if (!source || !source.sprite) return;
            source.enabled = false;
            _root = new GameObject("Звёздный параллакс").transform;
            _root.SetParent(host, false);
            Vector2 size = source.sprite.bounds.size;
            _width = 124f;
            _height = Mathf.Max(93f, _width * size.y / size.x);
            for (int i = 0; i < _tiles.Length; i++)
            {
                var tile = new GameObject("Звёзды").AddComponent<SpriteRenderer>();
                tile.transform.SetParent(_root, false);
                tile.transform.localScale = new Vector3(_width / size.x, _height / size.y, 1);
                tile.sprite = source.sprite;
                tile.color = source.color;
                tile.sharedMaterial = source.sharedMaterial;
                tile.sortingOrder = source.sortingOrder;
                _tiles[i] = tile.transform;
            }
        }

        internal void Follow(Camera camera)
        {
            if (!_root) return;
            Vector2 center = camera.transform.position;
            float x = center.x - Mathf.Repeat(center.x * 0.18f + _width / 2, _width) + _width / 2;
            float y = center.y - Mathf.Repeat(center.y * 0.18f + _height / 2, _height) + _height / 2;
            for (int i = 0; i < _tiles.Length; i++)
                _tiles[i].position = new Vector3(x + (i % 3 - 1) * _width, y + (i / 3 - 1) * _height, 2);
        }

        internal void Release()
        {
            if (_root) Object.Destroy(_root.gameObject);
        }
    }
}
