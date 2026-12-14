using System.Collections.Generic;
using Grid;
using UnityEngine;

public static class HexLayerSelector
{
    public static ElementDefinition Choose(List<ElementLayerRange> entries, float normalizedDepth)
    {
        if (entries == null || entries.Count == 0)
            return null;

        List<ElementLayerRange> candidates = new();
        foreach (var entry in entries)
        {
            if (normalizedDepth >= entry.MinPercent && normalizedDepth <= entry.MaxPercent)
            {
                candidates.Add(entry);
            }
        }

        if (candidates.Count == 0)
            return null;

        float totalWeight = 0f;
        foreach (var entry in candidates)
            totalWeight += entry.Weight;

        float random = Random.Range(0, totalWeight);
        foreach (var entry in candidates)
        {
            if (random < entry.Weight)
                return entry.Element;
            random -= entry.Weight;
        }

        return candidates[0].Element;
    }
}