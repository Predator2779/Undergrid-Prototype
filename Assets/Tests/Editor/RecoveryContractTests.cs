using NUnit.Framework;
using Undergrid.Expedition;

namespace Undergrid.Tests
{
    public sealed class RecoveryContractTests
    {
        private static readonly CargoKind Copper = new("copper", "Медь", 6);

        [Test]
        public void SalePaysForOneUpgradeAndSamplePaysOneReward()
        {
            var cargo = new Sortie(4, 12);
            var contract = new RecoveryContract(18, 80);
            Assert.IsFalse(contract.TryComplete(cargo));
            Assert.IsFalse(contract.TryBuyReinforcement(cargo));
            Assert.IsTrue(cargo.TryLeave());
            for (int i = 0; i < 4; i++) Assert.IsTrue(cargo.TryMine(Copper, 0));
            cargo.Board();
            Assert.AreEqual(24, cargo.Sell(Sortie.Place.Hold, Copper, 4));

            Assert.IsTrue(contract.TryBuyReinforcement(cargo));
            Assert.IsFalse(contract.TryBuyReinforcement(cargo));
            Assert.AreEqual(6, cargo.Credits);
            Assert.IsTrue(contract.TryComplete(cargo));
            Assert.IsFalse(contract.TryComplete(cargo));
            Assert.AreEqual(86, cargo.Credits);
            Assert.IsTrue(contract.Completed);
        }
    }
}
