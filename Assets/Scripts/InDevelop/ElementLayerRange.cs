using System;
using Grid;
using UnityEngine;

[Serializable]
public class ElementLayerRange
{
    public ElementDefinition Element;
    [Range(0f, 1f)] public float MinPercent = 0f;
    [Range(0f, 1f)] public float MaxPercent = 1f;
    public float Weight = 1f;
}