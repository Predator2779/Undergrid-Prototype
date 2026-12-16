using System.Collections.Generic;
using Grid;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
        // Коды старых пород остаются прежними: они записаны в клетках сохранённого мира.
        private int MaterialCode(ElementDefinition material) =>
            material == _ore ? 1 : material == _silver ? 2 : material == _amethyst ? 3 :
            material == _iron ? 4 : material == _coal ? 5 : material == _gold ? 6 :
            material == _platinum ? 7 : material == _crystal ? 8 : 0;

        private ElementDefinition MaterialAt(int code) => code switch
        {
            1 => _ore, 2 => _silver, 3 => _amethyst, 4 => _iron, 5 => _coal,
            6 => _gold, 7 => _platinum, 8 => _crystal, _ => _rock
        };

        private RunArchive.Body CaptureGeology(Asteroid rock)
        {
            var cells = new int[rock.Cells.Count * 4];
            var diameters = new float[rock.Cells.Count];
            List<int> support = null;
            var excavated = new int[rock.Excavated.Count * 2];
            int index = 0;
            foreach (RockCell cell in rock.Cells.Values)
            {
                int cellIndex = index / 4;
                diameters[cellIndex] = cell.Diameter;
                if (cell.ExtraSlots != null)
                {
                    support ??= new List<int>();
                    foreach (var key in cell.ExtraSlots)
                    {
                        support.Add(cellIndex);
                        support.Add(key.q);
                        support.Add(key.r);
                    }
                }
                cells[index++] = cell.Key.q;
                cells[index++] = cell.Key.r;
                cells[index++] = MaterialCode(cell.Material);
                cells[index++] = cell.Fracture ? 1 : 0;
            }

            index = 0;
            foreach (var key in rock.Excavated)
            {
                excavated[index++] = key.q;
                excavated[index++] = key.r;
            }
            return new RunArchive.Body
            {
                cells = cells, diameters = diameters, support = support?.ToArray(),
                excavated = excavated, caves = CaptureCaves(rock)
            };
        }

        private void RestoreGeology(Asteroid rock, RunArchive.Body data, int stride, int archiveVersion)
        {
            for (int i = 0; i + 3 < data.cells.Length; i += stride)
            {
                var key = (data.cells[i], data.cells[i + 1]);
                ElementDefinition material = MaterialAt(data.cells[i + 2]);
                int cellIndex = i / stride;
                float diameter = data.diameters != null && cellIndex < data.diameters.Length ? data.diameters[cellIndex] : 0;
                AddCell(rock, key.Item1, key.Item2, material, data.cells[i + 3] == 1, diameter);
            }
            if (data.support != null)
                for (int i = 0; i + 2 < data.support.Length; i += 3)
                {
                    int root = data.support[i] * stride;
                    var cell = rock.Cells[(data.cells[root], data.cells[root + 1])];
                    rock.AssignSlot(cell, (data.support[i + 1], data.support[i + 2]));
                }
            for (int i = 0; i + 1 < data.excavated.Length; i += 2)
                rock.Excavated.Add((data.excavated[i], data.excavated[i + 1]));

            RestoreCaves(rock, data.caves, archiveVersion);
        }

        private void PackGeology(Asteroid body)
        {
            body.PackedGeology = CaptureGeology(body);
            body.ForgetLiveCells();
        }

        private void UnpackGeology(Asteroid body)
        {
            if (body.PackedGeology == null) return;
            int remaining = RemainingOre;
            RestoreGeology(body, body.PackedGeology, 4, 7);
            RemainingOre = remaining;
            body.PackedGeology = null;
            body.Recalculate(this);
        }

        private static int[] CaptureCaves(Asteroid body)
        {
            if (body.Caves.Count == 0) return null;
            var coordinates = new int[body.Caves.Count * 2];
            int i = 0;
            foreach (var key in body.Caves)
            {
                coordinates[i++] = key.q;
                coordinates[i++] = key.r;
            }
            return coordinates;
        }

        private void RestoreCaves(Asteroid body, int[] coordinates, int version)
        {
            if (coordinates != null)
            {
                for (int i = 0; i + 1 < coordinates.Length; i += 2)
                    body.Caves.Add((coordinates[i], coordinates[i + 1]));
                return;
            }
            if (version >= 7 || !body.HasTunnels || body.Slots.Count == 0) return;

            // В версии 6 пещеры не сохранялись. Восстанавливаем фон в пустых
            // промежутках между стенками, отсекая наружную часть контура.
            int minQ = int.MaxValue, minR = int.MaxValue, maxQ = int.MinValue, maxR = int.MinValue;
            foreach (var key in body.Slots.Keys)
            {
                minQ = Mathf.Min(minQ, key.q);
                minR = Mathf.Min(minR, key.r);
                maxQ = Mathf.Max(maxQ, key.q);
                maxR = Mathf.Max(maxR, key.r);
            }
            for (int q = minQ; q <= maxQ; q++)
            for (int r = minR; r <= maxR; r++)
            {
                var key = (q, r);
                if (!body.Slots.ContainsKey(key) &&
                    HexConnectivity.SupportsBacking(key, body.Slots.ContainsKey, _ => true, BackingGap))
                    body.Caves.Add(key);
            }
        }
    }
}
