using System.Collections.Generic;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
        private static readonly (int q, int r)[] CutNeighbors =
        {
            (1, 0), (0, 1), (-1, 1), (-1, 0), (0, -1), (1, -1)
        };
        private readonly HashSet<(int q, int r)> _cutBoundary = new();
        private readonly HashSet<(int q, int r)> _cutVisited = new();
        private readonly List<(int q, int r)> _cutQueue = new();

        private bool IsLocallyConnected(Asteroid body, RockCell removed)
        {
            _cutBoundary.Clear();
            FindNeighbors(removed.Key);
            if (removed.ExtraSlots != null)
                foreach (var key in removed.ExtraSlots) FindNeighbors(key);
            if (_cutBoundary.Count < 2) return true;

            var cursor = _cutBoundary.GetEnumerator();
            cursor.MoveNext();
            _cutQueue.Clear();
            _cutVisited.Clear();
            _cutQueue.Add(cursor.Current);
            _cutVisited.Add(cursor.Current);
            int reached = 0;
            const int searchBudget = 220;
            // После удаления связность теряется лишь тогда, когда не соединяются края выработки.
            for (int i = 0; i < _cutQueue.Count && i < searchBudget; i++)
            {
                var key = _cutQueue[i];
                if (_cutBoundary.Contains(key) && ++reached == _cutBoundary.Count) return true;
                foreach (var offset in CutNeighbors)
                {
                    var adjacent = (key.q + offset.q, key.r + offset.r);
                    if (body.Slots.ContainsKey(adjacent) && _cutVisited.Add(adjacent)) _cutQueue.Add(adjacent);
                }
            }
            if (body.Slots.Count < searchBudget) return false;
            body.Connectivity ??= new ChunkConnectivity(body.Slots.Keys);
            return body.Connectivity.Connected(_cutBoundary);

            void FindNeighbors((int q, int r) key)
            {
                foreach (var offset in CutNeighbors)
                {
                    var adjacent = (key.q + offset.q, key.r + offset.r);
                    if (body.Slots.ContainsKey(adjacent)) _cutBoundary.Add(adjacent);
                }
            }
        }
    }
}
