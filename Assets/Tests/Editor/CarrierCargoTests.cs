using NUnit.Framework;
using Undergrid.Expedition;

namespace Undergrid.Tests
{
    /// <summary>Проверяет границу ручной разгрузки после входа через люк.</summary>
    public sealed class CarrierCargoTests
    {
        private static readonly CargoKind Copper = new("copper", "Медь", 6);
        private static readonly CargoKind Silver = new("silver", "Серебро", 10);

        [Test]
        public void EnteringKeepsCargoAndRechargesSuitUntilManualTransfer()
        {
            var cargo = new Sortie(4, 8);
            cargo.LeaveShip();
            cargo.UseThruster(15);
            cargo.TryCollect(Copper);
            cargo.TryCollect(Copper);
            cargo.TryCollect(Silver);

            Assert.AreEqual(0, cargo.UnloadPack());
            cargo.EnterShip();
            Assert.AreEqual(100, cargo.Charge);
            Assert.AreEqual(3, cargo.PackCount);
            Assert.AreEqual(0, cargo.HoldCount);

            Assert.IsTrue(cargo.Move(Sortie.Place.Pack, Sortie.Place.Hold, Copper, 1));
            Assert.AreEqual(2, cargo.UnloadPack());
            Assert.AreEqual(0, cargo.PackCount);
            Assert.AreEqual(3, cargo.HoldCount);
            Assert.AreEqual(22, cargo.CargoValue);
        }

        [Test]
        public void BulkUnloadLeavesOverflowInPack()
        {
            var cargo = new Sortie(4, 3);
            cargo.StoreRecovered(new System.Collections.Generic.Dictionary<CargoKind, int> { { Copper, 4 } });
            cargo.Move(Sortie.Place.Warehouse, Sortie.Place.Pack, Copper, 4);

            Assert.AreEqual(3, cargo.UnloadPack());
            Assert.AreEqual(1, cargo.PackCount);
            Assert.AreEqual(3, cargo.HoldCount);
            Assert.AreEqual(0, cargo.UnloadPack());
        }
    }
}
