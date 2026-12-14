using System.Collections.Generic;
using UnityEngine;

public static class HexUtils
{
    public struct AxialCoord
    {
        public int q, r;

        public AxialCoord(int q, int r)
        {
            this.q = q;
            this.r = r;
        }
    }

    public static IEnumerable<AxialCoord> GenerateHexagon(int radius)
    {
        for (int q = -radius; q <= radius; q++)
        {
            int r1 = Mathf.Max(-radius, -q - radius);
            int r2 = Mathf.Min(radius, -q + radius);
            for (int r = r1; r <= r2; r++)
            {
                yield return new AxialCoord(q, r);
            }
        }
    }

    public static int GetDistanceFromCenter(AxialCoord coord)
    {
        int s = -coord.q - coord.r;
        return Mathf.Max(Mathf.Abs(coord.q), Mathf.Abs(coord.r), Mathf.Abs(s));
    }

    // Правильная ориентация: острый край вверх (pointy-top)
    public static Vector2 AxialToWorldPointy(AxialCoord coord, float hexWidth, float hexHeight)
    {
        float x = hexWidth * 0.75f * coord.q;
        float y = hexHeight * (coord.r + coord.q * 0.5f);
        return new Vector2(x, y);
    }
}