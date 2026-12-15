using NUnit.Framework;
using Undergrid.Expedition;

namespace Undergrid.Tests
{
    public sealed class EquipmentTests
    {
        [Test]
        public void WarehouseUpgradeExpandsCapacityAndChargesExactlyOnce()
        {
            var cargo = new Sortie(4, 12, 8);
            var contract = new RecoveryContract(18, 80);
            var ore = new CargoKind("silver", "Серебро", 16);
            cargo.RestoreStack(Sortie.Place.Warehouse, ore, 3);
            cargo.Sell(Sortie.Place.Warehouse, ore, 3);

            Assert.IsTrue(contract.TryBuyGear(cargo, RecoveryContract.Gear.Warehouse));
            Assert.IsTrue(contract.HasGear(RecoveryContract.Gear.Warehouse));
            Assert.AreEqual(48, cargo.WarehouseSize);
            Assert.AreEqual(16, cargo.Credits);
            Assert.IsFalse(contract.TryBuyGear(cargo, RecoveryContract.Gear.Warehouse));
            Assert.IsFalse(contract.TryBuyGear(cargo, RecoveryContract.Gear.Magnet));
            Assert.AreEqual(48, cargo.WarehouseSize);
            Assert.AreEqual(16, cargo.Credits);
        }

        [Test]
        public void DeathReturnsOnlyBackpackCargoToTheWorld()
        {
            var cargo = new Sortie(4, 12);
            var ore = new CargoKind("copper", "Медь", 6);
            cargo.RestoreStack(Sortie.Place.Hold, ore, 1);
            cargo.RestoreStack(Sortie.Place.Warehouse, ore, 5);
            cargo.LeaveShip();
            Assert.IsTrue(cargo.TryCollect(ore));
            Assert.IsTrue(cargo.TryCollect(ore));

            var spill = cargo.SpillPack();
            cargo.EnterShip();

            Assert.AreEqual(1, spill.Count);
            Assert.AreEqual(ore, spill[0].Key);
            Assert.AreEqual(2, spill[0].Value);
            Assert.AreEqual(0, cargo.PackCount);
            Assert.AreEqual(1, cargo.HoldCount);
            Assert.AreEqual(5, cargo.WarehouseCount);
            Assert.AreEqual(100, cargo.Charge);
            Assert.IsEmpty(cargo.SpillPack());
        }
    }
}
