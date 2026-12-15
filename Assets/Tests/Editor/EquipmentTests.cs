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
            int price = RecoveryContract.GearPrice(RecoveryContract.Gear.Warehouse);
            var ore = new CargoKind("silver", "Серебро", price + 16);
            cargo.RestoreStack(Sortie.Place.Warehouse, ore, 1);
            cargo.Sell(Sortie.Place.Warehouse, ore, 1);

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
        public void ShipLossClearsOnlyFlightCargoAndPreservesSalesProgress()
        {
            var cargo = new Sortie(10, 50, 160);
            var ore = new CargoKind("gold", "Золото", 20);
            cargo.RestoreStack(Sortie.Place.Pack, ore, 10);
            cargo.RestoreStack(Sortie.Place.Hold, ore, 50);
            cargo.RestoreStack(Sortie.Place.Warehouse, ore, 8);
            Assert.AreEqual(0, cargo.Sell(Sortie.Place.Warehouse, ore, 9));
            Assert.AreEqual(40, cargo.Sell(Sortie.Place.Warehouse, ore, 2));

            cargo.LoseFlightCargo();

            Assert.AreEqual(0, cargo.PackCount);
            Assert.AreEqual(0, cargo.HoldCount);
            Assert.AreEqual(6, cargo.WarehouseCount);
            Assert.AreEqual(40, cargo.Credits);
            Assert.AreEqual(2, cargo.UnitsSold);
        }

        [Test]
        public void EquipmentLevelsSurviveSaveAndStopAtTen()
        {
            var cargo = new Sortie(10, 50);
            cargo.AddCredits(10000);
            var contract = new RecoveryContract(95, 210);
            for (int i = 0; i < RecoveryContract.MaxGearLevel; i++)
                Assert.IsTrue(contract.TryBuyGear(cargo, RecoveryContract.Gear.Pack));

            Assert.AreEqual(20, cargo.PackSize);
            Assert.IsFalse(contract.TryBuyGear(cargo, RecoveryContract.Gear.Pack));
            Assert.AreEqual(0, contract.NextGearPrice(RecoveryContract.Gear.Pack));

            var restored = new RecoveryContract(95, 210);
            restored.Restore(false, false, contract.GearMask, contract.CaptureLevels());
            Assert.AreEqual(10, restored.Level(RecoveryContract.Gear.Pack));
            restored.Restore(true, true, 1 << (int)RecoveryContract.Gear.Drill);
            Assert.AreEqual(1, restored.Level(RecoveryContract.Gear.Drill));
            Assert.AreEqual(1, restored.Level(RecoveryContract.Gear.Tow));
        }

        [Test]
        public void CrystalOrderCountsOnlySoldCrystalsAcrossSaveAndReload()
        {
            var cargo = new Sortie(10, 50);
            var amethyst = new CargoKind("amethyst", "Аметист", 17);
            var copper = new CargoKind("copper", "Медь", 6);
            cargo.RestoreState(21, 100, true, unitsSold: 3, crystalsSold: 2);
            cargo.RestoreStack(Sortie.Place.Hold, amethyst, 4);
            cargo.RestoreStack(Sortie.Place.Hold, copper, 2);

            Assert.IsTrue(cargo.Move(Sortie.Place.Hold, Sortie.Place.Warehouse, amethyst, 4));
            Assert.AreEqual(2, cargo.CrystalUnitsSold);
            Assert.AreEqual(0, cargo.Sell(Sortie.Place.Warehouse, amethyst, 5));
            cargo.Sell(Sortie.Place.Hold, copper, 2);
            cargo.Sell(Sortie.Place.Warehouse, amethyst, 4);

            Assert.AreEqual(6, cargo.CrystalUnitsSold);
            Assert.AreEqual(9, cargo.UnitsSold);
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
