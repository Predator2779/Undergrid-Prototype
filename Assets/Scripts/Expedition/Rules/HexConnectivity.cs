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
