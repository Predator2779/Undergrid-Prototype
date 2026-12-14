using System;

namespace Undergrid.Expedition
{
    /// <summary>Отвечает за покупку троса и однократное закрытие контракта на тяжёлый образец.</summary>
    public sealed class RecoveryContract
    {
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
