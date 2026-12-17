using System;

namespace Undergrid.Expedition
{
    /// <summary>Кодирует положение и состав блока в одном числе без округления диаметра, который хранится отдельно.</summary>
    public static class PackedHex
    {
        /// <summary>Упаковывает две осевые координаты, код породы и признак надлома.</summary>
        public static int Encode(int q, int r, int material, bool fracture)
        {
            if (q is < -4096 or > 4095 || r is < -4096 or > 4095 || material is < 0 or > 31)
                throw new ArgumentOutOfRangeException();
            return (q & 8191) | ((r & 8191) << 13) | (material << 26) | (fracture ? int.MinValue : 0);
        }

        /// <summary>Восстанавливает координаты со знаком.</summary>
        public static (int q, int r) Key(int code) => (code << 19 >> 19, code << 6 >> 19);
        /// <summary>Возвращает индекс породы.</summary>
        public static int Material(int code) => (code >> 26) & 31;
        /// <summary>Проверяет надлом.</summary>
        public static bool Fracture(int code) => code < 0;
    }
}
