using System;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Передаёт управляющему рейсом силу удара по корпусу перевозчика.</summary>
    internal sealed class ShipCollision : MonoBehaviour
    {
        private Action<float> _impact;

        internal void Initialize(Action<float> impact) => _impact = impact;

        private void OnCollisionEnter2D(Collision2D collision)
        {
            float closing = 0;
            for (int i = 0; i < collision.contactCount; i++)
                closing = Mathf.Max(closing, Mathf.Abs(Vector2.Dot(collision.relativeVelocity, collision.GetContact(i).normal)));
            if (closing > 0) _impact?.Invoke(closing);
        }
    }
}
