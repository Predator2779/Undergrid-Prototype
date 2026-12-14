using NUnit.Framework;
using Undergrid.Expedition;

namespace Undergrid.Tests
{
    /// <summary>Проверяет границы между добычей, перегрузкой и продажей.</summary>
    public class SortieTests
    {
        [Test]
        public void SaleRequiresDockingAndPaysOnce()
        {
            var sortie = new Sortie(2, 4);
            Assert.IsFalse(sortie.TryMine(6, 3));
            Assert.IsTrue(sortie.TryLeave());
            Assert.IsTrue(sortie.TryMine(6, 3));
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
            sortie.TryMine(6, 3);
            sortie.Board();
            Assert.AreEqual(0, sortie.Sell(false, 18));
            Assert.AreEqual(24, sortie.Sell(true, 18));
            Assert.AreEqual(0, sortie.HoldCount);
            Assert.AreEqual(24, sortie.Credits);
            Assert.AreEqual(0, sortie.Sell(true));
        }

        [Test]
        public void RejectsExcessOreWithoutChargingAndReservesHoldSpace()
        {
            var sortie = new Sortie(2, 3);
            sortie.TryLeave();
            sortie.TryMine(6, 3);
            sortie.TryMine(8, 4);
            Assert.IsFalse(sortie.TryMine(8, 4));
            Assert.AreEqual(93, sortie.Charge);
            sortie.Board();
            sortie.TryLeave();
            Assert.IsTrue(sortie.TryMine(6, 3));
            Assert.IsFalse(sortie.TryMine(6, 3));
            sortie.Board();
            Assert.IsFalse(sortie.TryLeave());
            Assert.AreEqual(20, sortie.Sell(true));
            Assert.IsTrue(sortie.TryLeave());
        }

        [Test]
        public void WasteCostsEnergyButNoSlotAndBoardingRestoresCharge()
        {
            var sortie = new Sortie(1, 1);
            sortie.TryLeave();
            sortie.UseThruster(96);
            Assert.IsTrue(sortie.TryMine(0, 1));
            Assert.IsFalse(sortie.TryMine(8, 4));
            Assert.AreEqual(0, sortie.PackCount);
            Assert.IsTrue(sortie.TryMine(6, 3));
            Assert.AreEqual(0, sortie.Charge);
            sortie.Board();
            Assert.AreEqual(100, sortie.Charge);
            Assert.AreEqual(6, sortie.CargoValue);
        }
    }
}
