using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Hex Dig/Asteroid Preset")]
public class AsteroidPreset : ScriptableObject
{
    [Range(1, 100)] public int Radius = 5;
    public List<ElementLayerRange> Elements;
}