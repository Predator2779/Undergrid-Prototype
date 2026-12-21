namespace Undergrid.Expedition
{
    /// <summary>Оценивает, нужен ли гексовому телу непрерывный поиск контакта на следующем шаге.</summary>
    public static class AsteroidCollisionMotion
    {
        private const float MaxTravelPerBodyInPitches = 0.125f;
        private const float MaxTravelPerBody = 0.025f;
        private const float DiscreteEntryRatio = 0.75f;

        /// <summary>Сравнивает верхнюю оценку движения поверхности с долей шага самой мелкой сетки в окрестности.</summary>
        /// <param name="smallestPitch">Минимальный шаг сетки активных тел в метрах.</param>
        /// <param name="stepSeconds">Длительность одного шага физики.</param>
        /// <param name="outerRadius">Верхняя оценка расстояния контура от центра массы.</param>
        /// <param name="linearSpeed">Модуль линейной скорости.</param>
        /// <param name="linearAcceleration">Модуль накопленного ускорения.</param>
        /// <param name="angularSpeed">Модуль угловой скорости в радианах в секунду.</param>
        /// <param name="angularAcceleration">Модуль углового ускорения в радианах в секунду в квадрате.</param>
        /// <param name="wasContinuous">Тело уже использует непрерывный поиск.</param>
        /// <returns>Требуется ли непрерывное обнаружение столкновений.</returns>
        public static bool RequiresContinuous(float smallestPitch, float stepSeconds, float outerRadius,
            float linearSpeed, float linearAcceleration, float angularSpeed, float angularAcceleration, bool wasContinuous)
        {
            float rimSpeed = (angularSpeed + angularAcceleration * stepSeconds) * outerRadius;
            float travel = (linearSpeed + linearAcceleration * stepSeconds + rimSpeed) * stepSeconds;
            // Два медленных тела вместе проходят меньше половины ребра самого мелкого правильного гекса.
            // Для возврата в дискретный режим граница ниже, чтобы не перестраивать пары на каждом шаге.
            float limit = System.Math.Min(smallestPitch * MaxTravelPerBodyInPitches, MaxTravelPerBody);
            if (wasContinuous) limit *= DiscreteEntryRatio;
            return !(travel < limit);
        }
    }
}
