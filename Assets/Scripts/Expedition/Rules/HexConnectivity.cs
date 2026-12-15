using System;
using System.Collections.Generic;

namespace Undergrid.Expedition
{
    /// <summary>Находит связанные по рёбрам части гексагональной сетки в осевых координатах.</summary>
    public static class HexConnectivity
    {
        private static readonly (int q, int r)[] Directions =
        {
            (1, 0), (0, 1), (-1, 1), (-1, 0), (0, -1), (1, -1)
        };

        /// <summary>Проверяет, перекрывают ли края одного фрагмента выкопанный просвет.</summary>
        /// <param name="key">Координата выкопанной клетки.</param>
        /// <param name="isSolid">Проверка оставшейся породы этого фрагмента.</param>
        /// <param name="wasExcavated">Проверка выкопанной области, отличающей её от внешнего космоса.</param>
        /// <param name="maxGap">Предельное число подряд идущих пустых клеток.</param>
        /// <returns>Истина, если по одной из трёх осей есть два края с допустимым просветом.</returns>
        public static bool SupportsBacking((int q, int r) key, Predicate<(int q, int r)> isSolid,
            Predicate<(int q, int r)> wasExcavated, int maxGap)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                int left = DistanceToRim(key, Directions[axis], isSolid, wasExcavated, maxGap);
                int right = DistanceToRim(key, Directions[axis + 3], isSolid, wasExcavated, maxGap);
                if (left + right - 1 <= maxGap) return true;
            }
            return false;
        }

        private static int DistanceToRim((int q, int r) key, (int q, int r) step,
            Predicate<(int q, int r)> isSolid, Predicate<(int q, int r)> wasExcavated, int maxGap)
        {
            for (int distance = 1; distance <= maxGap; distance++)
            {
                var next = (key.q + step.q * distance, key.r + step.r * distance);
                if (isSolid(next)) return distance;
                if (!wasExcavated(next)) break;
            }
            return maxGap + 1;
        }

        /// <summary>Разбивает оставшиеся клетки одного тела на компоненты, от большей к меньшим.</summary>
        /// <param name="cells">Координаты после удаления породы.</param>
        /// <returns>Каждая координата встречается ровно в одной группе.</returns>
        public static List<List<(int q, int r)>> Partition(ICollection<(int q, int r)> cells)
        {
            var remaining = new HashSet<(int, int)>(cells);
            var groups = new List<List<(int q, int r)>>();
            foreach (var seed in cells)
            {
                if (!remaining.Remove(seed)) continue;
                var group = new List<(int q, int r)> { seed };
                for (int i = 0; i < group.Count; i++)
                {
                    var current = group[i];
                    foreach (var direction in Directions)
                    {
                        var next = (current.q + direction.q, current.r + direction.r);
                        if (remaining.Remove(next)) group.Add(next);
                    }
                }
                groups.Add(group);
            }
            groups.Sort((first, second) => second.Count.CompareTo(first.Count));
            return groups;
        }
    }
}
