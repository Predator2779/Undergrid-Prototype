using System.Linq;
using NUnit.Framework;
using Undergrid.Expedition;

namespace Undergrid.Tests
{
    /// <summary>Проверяет разрыв перемычек и сохранение всех оставшихся клеток.</summary>
    public class HexConnectivityTests
    {
        [TestCase(-4096, 4095, 31, true)]
        [TestCase(4095, -4096, 0, false)]
        [TestCase(-1, -1, 8, false)]
        [TestCase(0, 0, 3, true)]
        public void CompactCellPreservesGeometryAndOre(int q, int r, int material, bool fractured)
        {
            int code = PackedHex.Encode(q, r, material, fractured);
            Assert.AreEqual((q, r), PackedHex.Key(code));
            Assert.AreEqual(material, PackedHex.Material(code));
            Assert.AreEqual(fractured, PackedHex.Fracture(code));
        }

        [Test]
        public void ChunkFloodMatchesPartitionAfterCutsAcrossNegativeAndPositiveSeams()
        {
            var random = new System.Random(913);
            var cells = (from q in Enumerable.Range(-17, 35)
                         from r in Enumerable.Range(-17, 35)
                         where random.Next(100) < 63 select (q, r)).ToList();
            var graph = new ChunkConnectivity(cells);
            for (int i = 0; i < 180; i++)
            {
                int index = random.Next(cells.Count);
                graph.Remove(cells[index]);
                cells.RemoveAt(index);
                var groups = HexConnectivity.Partition(cells);
                Assert.IsTrue(graph.Connected(groups[0]));
                if (groups.Count > 1)
                    Assert.IsFalse(graph.Connected(new[] { groups[0][0], groups[1][0] }));
            }
        }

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
