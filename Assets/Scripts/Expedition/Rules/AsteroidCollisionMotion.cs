namespace Undergrid.Expedition
{
    /// <summary>Определяет необходимость непрерывного столкновения по скорости сближения двух поверхностей.</summary>
    public static class AsteroidCollisionMotion
    {
        private const float MaxRelativeTravelInPitches = 0.25f;
        private const float MaxRelativeTravel = 0.05f;
        private const float DiscreteEntryRatio = 0.75f;

        /// <summary>Сравнивает относительное перемещение за шаг с частью ребра меньшего гекса.</summary>
        /// <param name="smallestPitch">Меньший шаг двух сеток в метрах.</param>
        /// <param name="relativeTravel">Верхняя оценка относительного перемещения поверхностей за шаг.</param>
        /// <param name="wasContinuous">Хотя бы одно тело использовало непрерывное столкновение.</param>
        /// <returns>Требуется ли непрерывное обнаружение столкновения пары.</returns>
        public static bool RequiresContinuous(float smallestPitch, float relativeTravel, bool wasContinuous)
        {
            float limit = System.Math.Min(smallestPitch * MaxRelativeTravelInPitches, MaxRelativeTravel);
            if (wasContinuous) limit *= DiscreteEntryRatio;
            return !(relativeTravel < limit);
        }
    }
}
