using System;

namespace Undergrid.Expedition
{
    /// <summary>Отвечает за покупку троса и однократное закрытие контракта на тяжёлый образец.</summary>
    public sealed class RecoveryContract
    {
        public enum Gear { Magnet, Drill, Drive, Warehouse, Cutter, Air, Battery, Armor }
        public int GearMask { get; private set; }
        public bool HasGear(Gear gear) => (GearMask & (1 << (int)gear)) != 0;
        public static int GearPrice(Gear gear) => gear switch
        {
            Gear.Magnet => 80, Gear.Drill => 115, Gear.Drive => 180, Gear.Warehouse => 150,
            Gear.Cutter => 230, Gear.Air => 110, Gear.Battery => 100, Gear.Armor => 160, _ => 0
        };

        /// <summary>Покупает улучшение один раз и расширяет склад при установке модулей.</summary>
        public bool TryBuyGear(Sortie cargo, Gear gear)
        {
            if (HasGear(gear) || !cargo.TrySpend(GearPrice(gear))) return false;
            GearMask |= 1 << (int)gear;
            if (gear == Gear.Warehouse) cargo.ExpandWarehouse();
            return true;
        }

        public void Restore(bool reinforced, bool completed, int gearMask)
        {
            Reinforced = reinforced;
            Completed = completed;
            GearMask = gearMask;
        }

        public int UpgradePrice { get; }
        public int Reward { get; }
        public bool Reinforced { get; private set; }
        public bool Completed { get; private set; }
        public bool CanDeliver => Reinforced && !Completed;

        /// <summary>Задаёт цену усиления и выплату станции за доставку.</summary>
        public RecoveryContract(int upgradePrice, int reward)
        {
            if (upgradePrice <= 0) throw new ArgumentOutOfRangeException(nameof(upgradePrice));
            if (reward <= 0) throw new ArgumentOutOfRangeException(nameof(reward));
            UpgradePrice = upgradePrice;
            Reward = reward;
        }

        /// <summary>Устанавливает усиленный трос после однократной оплаты.</summary>
        public bool TryBuyReinforcement(Sortie cargo)
        {
            if (Reinforced || !cargo.TrySpend(UpgradePrice)) return false;
            Reinforced = true;
            return true;
        }

        /// <summary>Завершает приёмку после подтверждённой передачи целевого образца.</summary>
        public bool TryComplete(Sortie cargo)
        {
            if (!CanDeliver) return false;
            Completed = true;
            cargo.AddCredits(Reward);
            return true;
        }
    }
}
