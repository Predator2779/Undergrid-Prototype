using System.Collections.Generic;
using NUnit.Framework;
using Undergrid.Expedition;

namespace Undergrid.Tests
{
    public sealed class ExcavationBackingTests
    {
        [TestCase(25, true)]
        [TestCase(26, false)]
        public void BackingDependsOnWidthOfTheGap(int width, bool expected)
        {
            var removed = new HashSet<(int, int)>();
            for (int q = 1; q <= width; q++) removed.Add((q, 0));
            Assert.AreEqual(expected, HexConnectivity.SupportsBacking((2, 0),
                key => key == (0, 0) || key == (width + 1, 0), removed.Contains, 25));
        }

        [Test]
        public void BackingDisappearsWhenAnEdgeLeavesWithAnotherFragment()
        {
            var removed = new HashSet<(int, int)> { (1, 0), (2, 0) };
            Assert.IsFalse(HexConnectivity.SupportsBacking((1, 0),
                key => key == (0, 0), removed.Contains, 25));
        }
    }
}
