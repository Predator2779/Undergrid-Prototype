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
            // В версии 8 каждая ось занимает 13 бит со знаком. Оставшиеся биты хранят породу и надлом.
            var cells = new int[rock.Cells.Count];
            var diameters = new float[rock.Cells.Count];
            List<int> support = null;
            var excavated = new int[rock.Excavated.Count * 2];
            int index = 0;
            foreach (RockCell cell in rock.Cells.Values)
            {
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
                excavated[index++] = key.q;
                excavated[index++] = key.r;
            }
            return new RunArchive.Body
            {
                compact = true, cells = cells, diameters = diameters, support = support?.ToArray(),
                excavated = excavated, caves = CaptureCaves(rock)
            };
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
                rock.Excavated.Add((data.excavated[i], data.excavated[i + 1]));

            RestoreCaves(rock, data.caves, archiveVersion);
        }

        private void PackGeology(Asteroid body)
        {
#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
            using var timing = ExpeditionPhaseTimings.Measure(ExpeditionPhaseTimings.Phase.Pack);
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.PackGeology.Auto();
#endif
            body.PackedGeology = CaptureGeology(body);
            body.ForgetLiveCells();
        }

        private void UnpackGeology(Asteroid body)
        {
#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
            using var timing = ExpeditionPhaseTimings.Measure(ExpeditionPhaseTimings.Phase.Unpack);
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.UnpackGeology.Auto();
#endif
            if (body.PackedGeology == null) return;
            BeginReading(body);
            while (body.Reading.MoveNext()) { }
            EndReading(body);
        }

        private static void EndReading(Asteroid body)
        {
            body.Reading.Dispose();
            body.Reading = null;
            body.PackedGeology = null;
        }

        private void BeginReading(Asteroid body)
        {
            body.Reading ??= ReadCells(body, body.PackedGeology, 4, 7).GetEnumerator();
        }

        private Asteroid _warming;

        private void Preload()
        {
#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
            using var timing = ExpeditionPhaseTimings.Measure(ExpeditionPhaseTimings.Phase.Preload);
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.PreloadGeology.Auto();
#endif
            if (!_warming || _warming.PackedGeology == null) return;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            BeginReading(_warming);
            do
            {
                if (_warming.Reading.MoveNext()) continue;
                EndReading(_warming);
                _warming = null;
                break;
            } while (Elapsed(start) < 1.25);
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
