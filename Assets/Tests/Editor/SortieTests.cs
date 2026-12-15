using NUnit.Framework;
using Undergrid.Expedition;

namespace Undergrid.Tests
{
    /// <summary>Проверяет границы между добычей, перегрузкой и продажей.</summary>
    public class SortieTests
    {
        private static readonly CargoKind Copper = new("copper", "Медь", 6);
        private static readonly CargoKind Stone = new("stone", "Каменная порода", 1);

        [Test]
        public void SaleRequiresDockingAndPaysOnce()
        {
            var sortie = new Sortie(2, 4);
            Assert.IsFalse(sortie.TryCollect(Copper));
            Assert.IsTrue(sortie.TryLeave());
            Assert.IsTrue(sortie.TryCollect(Copper));
            Assert.AreEqual(0, sortie.Sell(true));
            sortie.Board();
            sortie.Board();
            Assert.AreEqual(1, sortie.HoldCount);
            Assert.AreEqual(0, sortie.Sell(false));
            Assert.AreEqual(6, sortie.Sell(true));
            Assert.AreEqual(0, sortie.Sell(true));
            Assert.AreEqual(6, sortie.Credits);
        }

        [Test]
        public void FragmentAndHoldAreSoldTogetherAtStation()
        {
            var sortie = new Sortie(1, 1);
            sortie.TryLeave();
            sortie.TryCollect(Copper);
            sortie.Board();
            Assert.AreEqual(0, sortie.Sell(false, 18));
            Assert.AreEqual(24, sortie.Sell(true, 18));
            Assert.AreEqual(0, sortie.HoldCount);
            Assert.AreEqual(24, sortie.Credits);
            Assert.AreEqual(0, sortie.Sell(true));
        }

        [Test]
        public void CollectChecksBackpackSpaceIndependentlyOfHoldAndCharge()
        {
            var sortie = new Sortie(2, 1);
            sortie.RestoreStack(Sortie.Place.Hold, Copper, 1);
            Assert.IsTrue(sortie.TryLeave());
            sortie.UseThruster(100);
            Assert.IsTrue(sortie.TryCollect(Copper));
            Assert.IsTrue(sortie.TryCollect(Stone));
            Assert.IsFalse(sortie.TryCollect(Copper));
            Assert.AreEqual(0, sortie.Charge);
            Assert.AreEqual(2, sortie.PackCount);
            Assert.AreEqual(1, sortie.HoldCount);
        }

        [Test]
        public void CollectedStoneCanBeSoldWithoutUsingSuitCharge()
        {
            var sortie = new Sortie(1, 1);
            sortie.TryLeave();
            sortie.UseThruster(25);
            Assert.IsTrue(sortie.TryCollect(Stone));
            Assert.AreEqual(75, sortie.Charge);
            sortie.Board();
            Assert.AreEqual(100, sortie.Charge);
            Assert.AreEqual(1, sortie.Sell(true));
        }
    }
}
