using NUnit.Framework;
using Undergrid.Expedition;

namespace Undergrid.Tests
{
    public sealed class SectorSilenceTests
    {
        [Test]
        public void CampaignRequiresEveryChapterAndRestoresLostSource()
        {
            var campaign = new SectorSilence();
            Assert.False(campaign.Advance(SectorSilence.Milestone.SampleDelivered));
            Assert.True(campaign.Advance(SectorSilence.Milestone.PowerRestored));
            Assert.True(campaign.Advance(SectorSilence.Milestone.DrillPurchased));
            Assert.False(campaign.Advance(SectorSilence.Milestone.SampleDelivered));
            campaign.RestoreReceiver();
            Assert.True(campaign.Advance(SectorSilence.Milestone.SampleDelivered));
            Assert.False(campaign.Advance(SectorSilence.Milestone.RadarRestored));
            campaign.Survey();
            Assert.True(campaign.Advance(SectorSilence.Milestone.RadarRestored));
            campaign.RecoverSource();
            campaign.DropSource();
            Assert.False(campaign.Advance(SectorSilence.Milestone.SourceInstalled));
            campaign.Restore((int)SectorSilence.Chapter.Signal, true, true, true);
            Assert.True(campaign.Advance(SectorSilence.Milestone.SourceInstalled));
            Assert.False(campaign.Advance(SectorSilence.Milestone.SourceInstalled));
        }

        [Test]
        public void CraftCanCombineCompartmentsAndFullWarehouseCanFreeASlot()
        {
            var cargo = new Sortie(10, 50, 1);
            var copper = new CargoKind("copper", "Медь", 7);
            var iron = new CargoKind("iron", "Железо", 9);
            cargo.RestoreStack(Sortie.Place.Warehouse, copper, 1);
            cargo.RestoreStack(Sortie.Place.Pack, copper, 1);
            cargo.RestoreStack(Sortie.Place.Hold, iron, 1);
            Assert.False(cargo.TryCraft(SectorSilence.Components[0].ingredients, false, SectorSilence.PowerUnit));
            Assert.AreEqual(2, cargo.AvailableForRecipe("copper", true));
            Assert.True(cargo.TryCraft(SectorSilence.Components[0].ingredients, true, SectorSilence.PowerUnit));
            Assert.AreEqual(1, cargo.AvailableForRecipe(SectorSilence.PowerUnit.Id, true));
            Assert.AreEqual(0, cargo.AvailableForRecipe("copper", true));
            Assert.AreEqual(0, cargo.AvailableForRecipe("iron", true));
        }
    }
}
