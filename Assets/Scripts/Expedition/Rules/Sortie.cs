using System;

namespace Undergrid.Expedition
{
    /// <summary>Хранит добычу старателя и корабля, заряд ранца и выручку за рейсы.</summary>
    public sealed class Sortie
    {
        private int _packValue;
        private int _holdValue;

        public int PackSize { get; }
        public int HoldSize { get; }
        public int PackCount { get; private set; }
        public int HoldCount { get; private set; }
        public int Credits { get; private set; }
        public int CargoValue => _holdValue + _packValue;
        public float Charge { get; private set; } = 100;
        public bool OnBoard { get; private set; } = true;

        /// <summary>Задаёт вместимость в единицах добытой руды.</summary>
        public Sortie(int packSize, int holdSize)
        {
            if (packSize <= 0) throw new ArgumentOutOfRangeException(nameof(packSize));
            if (holdSize <= 0) throw new ArgumentOutOfRangeException(nameof(holdSize));
            PackSize = packSize;
            HoldSize = holdSize;
        }

        /// <summary>Разрешает выход с полным зарядом при наличии места в трюме.</summary>
        public bool TryLeave()
        {
            if (!OnBoard || HoldCount >= HoldSize) return false;
            OnBoard = false;
            return true;
        }

        /// <summary>Учитывает место в трюме заранее, чтобы весь ранец можно было разгрузить.</summary>
        public bool CanMine(int value, int energy)
        {
            if (OnBoard || value < 0 || energy < 0 || Charge < energy) return false;
            return value == 0 || (PackCount < PackSize && HoldCount + PackCount < HoldSize);
        }

        /// <summary>Списывает энергию и принимает добычу одной клетки. Пустая порода места не занимает.</summary>
        /// <returns>При отказе клетка должна остаться в породе.</returns>
        public bool TryMine(int value, int energy)
        {
            if (!CanMine(value, energy)) return false;
            Charge -= energy;
            if (value > 0)
            {
                PackCount++;
                _packValue += value;
            }
            return true;
        }

        /// <summary>Расходует заряд на тягу вне корабля.</summary>
        public void UseThruster(float cost)
        {
            if (!OnBoard && cost > 0) Charge = Math.Max(0, Charge - cost);
        }

        /// <summary>Возвращает старателя, переносит весь груз и заряжает ранец.</summary>
        public void Board()
        {
            OnBoard = true;
            HoldCount += PackCount;
            _holdValue += _packValue;
            PackCount = 0;
            _packValue = 0;
            Charge = 100;
        }

        /// <summary>Разгружает трюм и учитывает сданный на переработку фрагмент.</summary>
        /// <param name="atStation">Корабль находится в зоне приёмки.</param>
        /// <param name="deliveredValue">Стоимость уже изъятого из мира груза на тросе.</param>
        /// <returns>Сумма, начисленная при разгрузке.</returns>
        public int Sell(bool atStation, int deliveredValue = 0)
        {
            if (!OnBoard || !atStation || deliveredValue < 0) return 0;
            int payment = _holdValue + deliveredValue;
            Credits += payment;
            HoldCount = 0;
            _holdValue = 0;
            return payment;
        }
    }
}
