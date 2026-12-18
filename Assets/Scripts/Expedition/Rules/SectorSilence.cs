namespace Undergrid.Expedition
{
    /// <summary>Задаёт последовательность глав и рецепты восстановления станции.</summary>
    public sealed class SectorSilence
    {
        public enum Chapter { Generator, Capital, Recovery, Radar, Signal, Finished }
        public enum Milestone { PowerRestored, DrillPurchased, SampleDelivered, RadarRestored, SourceInstalled }

        public Chapter Current { get; private set; }
        public bool Surveyed { get; private set; }
        public bool CarryingSource { get; private set; }

        public static readonly CargoKind PowerUnit = new("sector_power", "Блок питания", 24);
        public static readonly CargoKind Mount = new("sector_mount", "Крепление приёмки", 28);
        public static readonly CargoKind Optics = new("sector_optics", "Кристаллическая оптика", 45);

        /// <summary>Компоненты можно складывать и использовать в последующих рецептах.</summary>
        public static readonly (CargoKind product, (string id, string name, int count)[] ingredients)[] Components =
        {
            (PowerUnit, new[] { ("copper", "Медь", 2), ("iron", "Железо", 1) }),
            (Mount, new[] { ("stone", "Порода", 2), ("iron", "Железо", 2) }),
            (Optics, new[] { ("silver", "Серебро", 2), ("amethyst", "Аметист", 2) })
        };

        public static readonly (string id, string name, int count)[] Generator =
            { (PowerUnit.Id, PowerUnit.Name, 1), ("stone", "Порода", 3) };
        public static readonly (string id, string name, int count)[] Receiver =
            { (Mount.Id, Mount.Name, 1), ("copper", "Медь", 2) };
        public static readonly (string id, string name, int count)[] Radar =
            { (Optics.Id, Optics.Name, 1), (PowerUnit.Id, PowerUnit.Name, 1) };

        /// <summary>Ремонт приёмки хранится отдельно от доставки образца.</summary>
        public bool ReceiverReady { get; private set; }

        /// <summary>Продвигает кампанию ровно на одну главу при выполнении её условия.</summary>
        public bool Advance(Milestone milestone)
        {
            if (Current == Chapter.Finished || (int)milestone != (int)Current) return false;
            if (Current == Chapter.Recovery && !ReceiverReady ||
                Current == Chapter.Radar && !Surveyed ||
                Current == Chapter.Signal && !CarryingSource) return false;
            if (Current == Chapter.Signal) CarryingSource = false;
            Current++;
            return true;
        }

        public void RestoreReceiver() { if (Current == Chapter.Recovery) ReceiverReady = true; }
        public void Survey() { if (Current == Chapter.Radar) Surveyed = true; }
        public void RecoverSource() { if (Current == Chapter.Signal) CarryingSource = true; }
        public void DropSource() => CarryingSource = false;

        /// <summary>Восстанавливает только допустимые сочетания стадии и сюжетных флагов.</summary>
        public void Restore(int chapter, bool receiver, bool surveyed, bool source)
        {
            Current = (Chapter)System.Math.Clamp(chapter, 0, (int)Chapter.Finished);
            ReceiverReady = Current > Chapter.Recovery || Current == Chapter.Recovery && receiver;
            Surveyed = Current > Chapter.Radar || Current == Chapter.Radar && surveyed;
            CarryingSource = Current == Chapter.Signal && source;
        }
    }
}
