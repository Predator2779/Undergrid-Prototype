using System;

namespace Undergrid.Expedition
{
    /// <summary>Хранит уровни навыков и оборудования и проводит приёмку тяжёлого образца.</summary>
    public sealed class RecoveryContract
    {
        public enum Gear
        {
            Magnet, Drill, Drive, Warehouse, Cutter, Air, Battery, Armor,
            Reach, Speed, Geology, Metallurgy, Crystals, Pack, Hold, Scanner, Fuel, Jetpack, Area, Tow
        }

        public const int MaxGearLevel = 10;
        private const int LegacyGearCount = 8;
        private readonly int[] _levels = new int[(int)Gear.Tow + 1];

        public int GearMask { get; private set; }
        public bool HasGear(Gear gear) => Level(gear) > 0;
        /// <summary>Возвращает текущий уровень навыка или оборудования от нуля до десяти.</summary>
        public int Level(Gear gear) => _levels[(int)gear];
        /// <summary>Возвращает отдельный снимок уровней для сохранения рейса.</summary>
        public int[] CaptureLevels() => (int[])_levels.Clone();
        /// <summary>Возвращает цену следующего уровня или ноль после максимального уровня.</summary>
        public int NextGearPrice(Gear gear)
        {
            int rank = Level(gear);
            int start = gear == Gear.Tow ? UpgradePrice : GearPrice(gear);
            return rank >= MaxGearLevel ? 0 : start + rank * (start / 4 + 8);
        }

        /// <summary>Возвращает суммарный бонус установленного оборудования.</summary>
        public float Bonus(Gear gear, float first, float step)
        {
            int level = Level(gear);
            return level == 0 ? 0 : first + (level - 1) * step;
        }

        /// <summary>Выбирает навык добычи по виду материала.</summary>
        public static Gear MineralSkill(string material) => material switch
        {
            "amethyst" or "crystal" => Gear.Crystals,
            "copper" or "iron" or "silver" or "gold" or "platinum" => Gear.Metallurgy,
            _ => Gear.Geology
        };
        public static int GearPrice(Gear gear) => gear switch
        {
            Gear.Magnet => 80, Gear.Drill => 115, Gear.Drive => 180, Gear.Warehouse => 150,
            Gear.Cutter => 230, Gear.Air => 110, Gear.Battery => 100, Gear.Armor => 160,
            Gear.Reach => 70, Gear.Speed => 85, Gear.Geology => 45, Gear.Metallurgy => 60,
            Gear.Crystals => 70, Gear.Pack => 75, Gear.Hold => 105, Gear.Scanner => 90,
            Gear.Fuel => 110, Gear.Jetpack => 105, Gear.Area => 125, _ => 0
        };

        /// <summary>Оплачивает следующий уровень и сразу применяет прирост вместимости грузового модуля.</summary>
        public bool TryBuyGear(Sortie cargo, Gear gear)
        {
            if (gear == Gear.Tow && !Reinforced) return TryBuyReinforcement(cargo);
            if (gear is Gear.Drill or Gear.Cutter || !cargo.TrySpend(NextGearPrice(gear))) return false;
            _levels[(int)gear]++;
            GearMask |= 1 << (int)gear;
            if (gear == Gear.Warehouse) cargo.ExpandWarehouse();
            if (gear == Gear.Pack) cargo.ExpandPack();
            if (gear == Gear.Hold) cargo.ExpandHold();
            return true;
        }

        /// <summary>Покупает первый бур за кредиты и открывает его в полёте.</summary>
        public bool TryBuyDrill(Sortie cargo)
        {
            if (HasGear(Gear.Drill)) return true;
            if (!cargo.TrySpend(GearPrice(Gear.Drill))) return false;
            _levels[(int)Gear.Drill] = 1;
            GearMask |= 1 << (int)Gear.Drill;
            return true;
        }

        /// <summary>Восстанавливает уровни и состояние контракта, включая сохранения со старым набором покупок.</summary>
        public void Restore(bool reinforced, bool completed, int gearMask, int[] levels = null)
        {
            Reinforced = reinforced;
            Completed = completed;
            GearMask = gearMask;
            for (int i = 0; i < _levels.Length; i++)
                _levels[i] = levels != null && i < levels.Length ? Math.Clamp(levels[i], 0, MaxGearLevel) :
                    i < LegacyGearCount && (gearMask & (1 << i)) != 0 ? 1 : 0;
            if (reinforced) _levels[(int)Gear.Tow] = Math.Max(1, _levels[(int)Gear.Tow]);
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
            _levels[(int)Gear.Tow] = 1;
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
