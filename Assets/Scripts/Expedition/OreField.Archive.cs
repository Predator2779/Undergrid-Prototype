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
            var data = new RunArchive.Body();
            // Снимок фиксирует все изменяемые клетки в одном кадре. Фоновая упаковка
            // использует тот же кодек, но публикует результат лишь после последней порции.
            foreach (int step in EncodeCells(rock, data)) { }
            return data;
        }

        private IEnumerable<int> PackSteps(Asteroid rock)
        {
            var data = new RunArchive.Body();
            foreach (int step in EncodeCells(rock, data)) yield return step;
            rock.PackedGeology = data;
            rock.ForgetLiveCells();
        }

        private IEnumerable<int> EncodeCells(Asteroid rock, RunArchive.Body data)
        {
            // В версии 8 каждая ось занимает 13 бит со знаком. Оставшиеся биты хранят породу и надлом.
            var cells = new int[rock.Cells.Count];
            var diameters = new float[rock.Cells.Count];
            List<int> support = null;
            var excavated = new int[rock.Excavated.Count * 2];
            int index = 0;
            foreach (RockCell cell in rock.Cells.Values)
            {
                if (index != 0 && (index & 127) == 0) yield return 0;
                int cellIndex = index;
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
                cells[index++] = PackedHex.Encode(cell.Key.q, cell.Key.r, MaterialCode(cell.Material), cell.Fracture);
            }

            index = 0;
            foreach (var key in rock.Excavated)
            {
                if (index != 0 && (index & 255) == 0) yield return 0;
                excavated[index++] = key.q;
                excavated[index++] = key.r;
            }
            data.compact = true;
            data.cells = cells;
            data.diameters = diameters;
            data.support = support?.ToArray();
            data.excavated = excavated;
            data.caves = new int[rock.Caves.Count * 2];
            index = 0;
            foreach (var key in rock.Caves)
            {
                if (index != 0 && (index & 255) == 0) yield return 0;
                data.caves[index++] = key.q;
                data.caves[index++] = key.r;
            }
        }

        private void RestoreGeology(Asteroid rock, RunArchive.Body data, int stride, int archiveVersion)
        {
            foreach (int step in ReadCells(rock, data, stride, archiveVersion)) { }
        }

        private IEnumerable<int> ReadCells(Asteroid rock, RunArchive.Body data, int stride, int archiveVersion)
        {
            if (data.compact) stride = 1;
            int count = data.cells.Length / stride;
            rock.Cells.EnsureCapacity(count);
            rock.Slots.EnsureCapacity(count + (data.support?.Length ?? 0) / 3);
            for (int cellIndex = 0; cellIndex < count; cellIndex++)
            {
                int i = cellIndex * stride;
                var key = data.compact ? PackedHex.Key(data.cells[i]) : (data.cells[i], data.cells[i + 1]);
                int code = data.compact ? PackedHex.Material(data.cells[i]) : data.cells[i + 2];
                bool fracture = data.compact ? PackedHex.Fracture(data.cells[i]) : data.cells[i + 3] == 1;
                float diameter = data.diameters != null && cellIndex < data.diameters.Length ? data.diameters[cellIndex] : 0;
                AddCell(rock, key.Item1, key.Item2, MaterialAt(code), fracture, diameter);
                if ((cellIndex & 127) == 127) yield return 0;
            }
            if (data.support != null)
                for (int i = 0; i + 2 < data.support.Length; i += 3)
                {
                    int root = data.support[i] * stride;
                    var cell = rock.Cells[data.compact ? PackedHex.Key(data.cells[root]) : (data.cells[root], data.cells[root + 1])];
                    if ((i & 255) == 255) yield return 0;
                    rock.AssignSlot(cell, (data.support[i + 1], data.support[i + 2]));
                }
            for (int i = 0; i + 1 < data.excavated.Length; i += 2)
            {
                rock.Excavated.Add((data.excavated[i], data.excavated[i + 1]));
                if ((i & 255) == 254) yield return 0;
            }
            if (data.caves != null)
            {
                for (int i = 0; i + 1 < data.caves.Length; i += 2)
                {
                    rock.Caves.Add((data.caves[i], data.caves[i + 1]));
                    if ((i & 255) == 254) yield return 0;
                }
                yield break;
            }
            if (archiveVersion >= 7 || !rock.HasTunnels || rock.Slots.Count == 0) yield break;

            // В версии 6 пещеры не сохранялись. Восстанавливаем фон в пустых
            // промежутках между стенками, отсекая наружную часть контура.
            int minQ = int.MaxValue, minR = int.MaxValue, maxQ = int.MinValue, maxR = int.MinValue;
            foreach (var key in rock.Slots.Keys)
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
                if (!rock.Slots.ContainsKey(key) &&
                    HexConnectivity.SupportsBacking(key, rock.Slots.ContainsKey, _ => true, BackingGap))
                    rock.Caves.Add(key);
            }
        }
    }
}
