using System.Linq;
using NUnit.Framework;
using Undergrid.Expedition;

namespace Undergrid.Tests
{
    /// <summary>Проверяет разрыв перемычек и сохранение всех оставшихся клеток.</summary>
    public class HexConnectivityTests
    {
        [Test]
        public void GapWithAlternateRouteLeavesOnePiece()
        {
            var ring = new[] { (1, 0), (0, 1), (-1, 1), (-1, 0), (0, -1), (1, -1) };
            var pieces = HexConnectivity.Partition(ring);
            Assert.AreEqual(1, pieces.Count);
            CollectionAssert.AreEquivalent(ring, pieces[0]);
        }

        [Test]
        public void MissingJunctionLeavesThreeIndependentPieces()
        {
            var branches = new[] { (1, 0), (2, 0), (3, 0), (-1, 1), (0, -1), (0, -2) };
            var pieces = HexConnectivity.Partition(branches);
            CollectionAssert.AreEqual(new[] { 3, 2, 1 }, pieces.Select(piece => piece.Count));
            CollectionAssert.AreEquivalent(branches, pieces.SelectMany(piece => piece));
        }

        [Test]
        public void LastCellLeavesNoBody()
        {
            Assert.IsEmpty(HexConnectivity.Partition(new (int, int)[0]));
        }

        [Test]
        public void OppositeDiagonalDoesNotJoinIndependentChunks()
        {
            Assert.AreEqual(2, HexConnectivity.Partition(new[] { (0, 0), (1, 1) }).Count);
            Assert.AreEqual(1, HexConnectivity.Partition(new[] { (0, 0), (1, -1) }).Count);
        }
    }
}
