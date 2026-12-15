using System;
using System.Collections.Generic;

namespace Undergrid.Expedition
{
    /// <summary>Описывает одну разновидность груза в ранце, трюме или складском остатке.</summary>
    public readonly struct CargoKind : IEquatable<CargoKind>
    {
        public string Id { get; }
        public string Name { get; }
        public int Value { get; }

        public CargoKind(string id, string name, int value)
        {
            Id = id;
            Name = name;
            Value = value;
        }

        public bool Equals(CargoKind other) => Id == other.Id && Value == other.Value;
        public override bool Equals(object obj) => obj is CargoKind other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Id, Value);
    }

    /// <summary>Хранит добычу по видам и применяет операции склада и торговли целиком.</summary>
    public sealed class Sortie
    {
        private readonly Dictionary<CargoKind, int> _pack = new();
        private readonly Dictionary<CargoKind, int> _hold = new();
        private readonly Dictionary<CargoKind, int> _warehouse = new();

        public enum Place { Pack, Hold, Warehouse }
        public int PackSize { get; }
        public int HoldSize { get; }
        public int WarehouseSize { get; private set; }
        public int PackCount => Total(_pack);
        public int HoldCount => Total(_hold);
        public int WarehouseCount => Total(_warehouse);
        public int Credits { get; private set; }
        public int CargoValue => Value(_pack) + Value(_hold);
        public float Charge { get; private set; } = 100;
        public bool OnBoard { get; private set; } = true;

        /// <summary>Задаёт вместимость трёх отсеков в единицах ресурса.</summary>
        public Sortie(int packSize, int holdSize, int warehouseSize = 80)
        {
            if (packSize <= 0) throw new ArgumentOutOfRangeException(nameof(packSize));
            if (holdSize <= 0) throw new ArgumentOutOfRangeException(nameof(holdSize));
            if (warehouseSize <= 0) throw new ArgumentOutOfRangeException(nameof(warehouseSize));
            PackSize = packSize;
            HoldSize = holdSize;
            WarehouseSize = warehouseSize;
        }

        /// <summary>Разрешает выход с корабля. Переполненный трюм не мешает посещению станции.</summary>
        public bool TryLeave(bool docked = false)
        {
            if (!OnBoard || !docked && HoldCount >= HoldSize) return false;
            LeaveShip();
            return true;
        }

        /// <summary>Отмечает выход через люк. Свободное место проверяется при добыче.</summary>
        public void LeaveShip() => OnBoard = false;

        /// <summary>Проверяет наличие заряда и свободной ёмкости для добычи.</summary>
        public bool CanMine(int value, int energy)
        {
            if (OnBoard || value < 0 || energy < 0 || Charge < energy) return false;
            return value == 0 || (PackCount < PackSize && HoldCount + PackCount < HoldSize);
        }

        /// <summary>Списывает энергию и принимает добычу одной клетки.</summary>
        public bool TryMine(CargoKind kind, int energy)
        {
            if (!CanMine(kind.Value, energy)) return false;
            Charge -= energy;
            if (kind.Value > 0) Add(_pack, kind, 1);
            return true;
        }

        /// <summary>Списывает энергию при операции с породой, заданной стоимостью.</summary>
        public bool TryMine(int value, int energy) => TryMine(new CargoKind($"ore-{value}", "Руда", value), energy);

        /// <summary>Расходует заряд на тягу вне корабля.</summary>
        public void UseThruster(float cost)
        {
            if (!OnBoard && cost > 0) Charge = Math.Max(0, Charge - cost);
        }

        /// <summary>Возвращает старателя и переносит в трюм столько руды, сколько вмещает трюм.</summary>
        public void Board()
        {
            EnterShip();
            UnloadPack();
        }

        /// <summary>Возвращает старателя внутрь и заряжает ранец, сохраняя его содержимое.</summary>
        public void EnterShip()
        {
            OnBoard = true;
            Charge = 100;
        }

        /// <summary>Перегружает из ранца столько единиц, сколько вмещает трюм.</summary>
        /// <returns>Количество перемещённых единиц.</returns>
        public int UnloadPack()
        {
            if (!OnBoard) return 0;
            int moved = 0;
            foreach (var stack in new List<KeyValuePair<CargoKind, int>>(_pack))
            {
                int count = Math.Min(stack.Value, HoldSize - HoldCount);
                if (count == 0) break;
                if (Move(Place.Pack, Place.Hold, stack.Key, count)) moved += count;
            }
            return moved;
        }

        /// <summary>Даёт остатки выбранного отсека для меню терминала.</summary>
        public IReadOnlyDictionary<CargoKind, int> Items(Place place) => Storage(place);

        /// <summary>Переносит указанное количество, если хватает источника и места назначения.</summary>
        public bool Move(Place from, Place to, CargoKind kind, int count)
        {
            if (from == to || count <= 0) return false;
            var source = Storage(from);
            var target = Storage(to);
            int capacity = to == Place.Pack ? PackSize : to == Place.Hold ? HoldSize : WarehouseSize;
            if (capacity - Total(target) < count || !Take(source, kind, count)) return false;
            Add(target, kind, count);
            return true;
        }

        /// <summary>Продаёт указанное количество ресурса из выбранного отсека.</summary>
        public int Sell(Place from, CargoKind kind, int count)
        {
            if (count <= 0 || !Take(Storage(from), kind, count)) return 0;
            int payment = kind.Value * count;
            Credits += payment;
            return payment;
        }

        /// <summary>Принимает добычу с фрагмента на склад, если вся партия помещается.</summary>
        public bool StoreRecovered(IReadOnlyDictionary<CargoKind, int> shipment)
        {
            int count = 0;
            foreach (var stack in shipment) count += stack.Value;
            if (count > WarehouseSize - WarehouseCount) return false;
            foreach (var stack in shipment) Add(_warehouse, stack.Key, stack.Value);
            return true;
        }

        /// <summary>Применяет состояние ранца и баланс из сохранённого рейса.</summary>
        public void RestoreState(int credits, float charge, bool onBoard)
        {
            Credits = Math.Max(0, credits);
            Charge = Math.Clamp(charge, 0, 100);
            OnBoard = onBoard;
        }

        /// <summary>Возвращает сохранённый остаток в хранилище.</summary>
        public void RestoreStack(Place place, CargoKind kind, int count)
        {
            if (count > 0) Add(Storage(place), kind, count);
        }

        /// <summary>Освобождает ранец и возвращает груз для создания обломков в мире.</summary>
        public List<KeyValuePair<CargoKind, int>> SpillPack()
        {
            var cargo = new List<KeyValuePair<CargoKind, int>>(_pack);
            _pack.Clear();
            return cargo;
        }

        public void Recharge() => Charge = 100;
        internal void ExpandWarehouse() => WarehouseSize += 40;

        internal bool TrySpend(int amount)
        {
            if (amount <= 0 || amount > Credits) return false;
            Credits -= amount;
            return true;
        }

        internal void AddCredits(int amount) => Credits += amount;

        /// <summary>Разгружает трюм целиком в сценариях без терминала.</summary>
        public int Sell(bool atStation, int deliveredValue = 0)
        {
            if (!OnBoard || !atStation || deliveredValue < 0) return 0;
            int payment = Value(_hold) + deliveredValue;
            Credits += payment;
            _hold.Clear();
            return payment;
        }

        private Dictionary<CargoKind, int> Storage(Place place) => place switch
        {
            Place.Pack => _pack,
            Place.Hold => _hold,
            Place.Warehouse => _warehouse,
            _ => throw new ArgumentOutOfRangeException(nameof(place))
        };

        private static bool Take(Dictionary<CargoKind, int> items, CargoKind kind, int count)
        {
            if (!items.TryGetValue(kind, out int available) || count > available) return false;
            if (count == available) items.Remove(kind);
            else items[kind] = available - count;
            return true;
        }

        private static void Add(Dictionary<CargoKind, int> items, CargoKind kind, int count)
        {
            items.TryGetValue(kind, out int existing);
            items[kind] = existing + count;
        }

        private static int Total(Dictionary<CargoKind, int> items)
        {
            int total = 0;
            foreach (int count in items.Values) total += count;
            return total;
        }

        private static int Value(Dictionary<CargoKind, int> items)
        {
            int value = 0;
            foreach (var stack in items) value += stack.Key.Value * stack.Value;
            return value;
        }
    }
}
