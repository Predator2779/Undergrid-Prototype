using NUnit.Framework;
using Undergrid.Expedition;

namespace Undergrid.Tests
{
    public sealed class StationCargoTests
    {
        private static readonly CargoKind Copper = new("copper", "Медь", 6);
        private static readonly CargoKind Silver = new("silver", "Серебро", 10);

        [Test]
        public void PartialSaleKeepsOtherMaterialsAndWarehouseStock()
        {
            var cargo = new Sortie(4, 8, 8);
            cargo.TryLeave();
            Assert.IsTrue(cargo.TryMine(Copper, 0));
            Assert.IsTrue(cargo.TryMine(Copper, 0));
            Assert.IsTrue(cargo.TryMine(Silver, 0));
            cargo.Board();

            Assert.IsTrue(cargo.Move(Sortie.Place.Hold, Sortie.Place.Warehouse, Copper, 1));
            Assert.AreEqual(10, cargo.Sell(Sortie.Place.Hold, Silver, 1));
            Assert.AreEqual(1, cargo.Items(Sortie.Place.Hold)[Copper]);
            Assert.AreEqual(1, cargo.Items(Sortie.Place.Warehouse)[Copper]);
            Assert.AreEqual(10, cargo.Credits);
        }

        [Test]
        public void WarehouseRejectsOversizeTransferWithoutLosingCargo()
        {
            var cargo = new Sortie(4, 8, 1);
            cargo.TryLeave();
            cargo.TryMine(Silver, 0);
            cargo.TryMine(Silver, 0);
            cargo.Board();

            Assert.IsFalse(cargo.Move(Sortie.Place.Hold, Sortie.Place.Warehouse, Silver, 2));
            Assert.AreEqual(2, cargo.Items(Sortie.Place.Hold)[Silver]);
            Assert.AreEqual(0, cargo.WarehouseCount);
        }
    }
}
