using System.Collections.Generic;
using Common;
using UnityEngine;
using DefaultNamespace;
using Grid;

public class HexGridGeneratorRadial : MonoBehaviour
{
    [SerializeField] private AsteroidPreset _preset;
    [SerializeField] private PoolsKeeper _poolsKeeper;

    [SerializeField, Range(0f, 10f)] private float _hexWidth = 1f;
    [SerializeField, Range(0f, 10f)] private float _hexHeight = 0.866f;

    private ObjectPool<Hex> _hexPool;
    private List<Hex> _hexes = new();

    [ContextMenu("Generate Hex Asteroid")]
    private void Generate()
    {
        Clear();
        _hexPool = _poolsKeeper.GetPool<Hex>();

        int radius = _preset.Radius;

        foreach (var coord in HexUtils.GenerateHexagon(radius))
        {
            int distance = HexUtils.GetDistanceFromCenter(coord);
            float normalized = distance / (float)radius;

            var definition = HexLayerSelector.Choose(_preset.Elements, normalized);
            if (definition == null || definition.Type == HexType.Void) continue;

            Hex hex = _hexPool.Get();
            hex.transform.SetParent(transform);
            hex.transform.localPosition = HexUtils.AxialToWorldPointy(coord, _hexWidth, _hexHeight);
            hex.name = $"Hex[{coord.q},{coord.r}]";

            var data = new HexData(definition);
            hex.SetHex(data);

            _hexes.Add(hex);
        }
    }

    [ContextMenu("Clear")]
    private void Clear()
    {
        foreach (var hex in _hexes)
        {
            if (hex != null)
                _hexPool.Return(hex);
        }

        _hexes.Clear();

        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            DestroyImmediate(transform.GetChild(i).gameObject);
        }
    }
}