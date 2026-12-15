using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Выбирает ближайшее отображение точки на зацикленной по двум осям карте.</summary>
    internal static class SectorWrap
    {
        internal static Vector2 Nearest(Vector2 point, Vector2 reference, float halfWidth)
        {
            float period = 2 * halfWidth;
            Vector2 offset = point - reference;
            return reference + new Vector2(
                offset.x - Mathf.Floor((offset.x + halfWidth) / period) * period,
                offset.y - Mathf.Floor((offset.y + halfWidth) / period) * period);
        }

        internal static void Move(Rigidbody2D body, Vector2 position)
        {
            // Обновляем и Rigidbody, и видимый Transform, чтобы интерполяция не прошла через весь сектор.
            body.position = position;
            body.transform.position = position;
        }
    }
}
