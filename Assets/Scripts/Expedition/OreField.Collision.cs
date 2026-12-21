using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
        private Rigidbody2D _collisionTow;
        private Rigidbody2D _collisionSupport;

        /// <summary>Оставляет непрерывные столкновения у буксируемого тела и текущей опоры корабля.</summary>
        /// <param name="tow">Физическое тело груза, если трос прикреплён.</param>
        /// <param name="support">Текущая физическая опора корабля.</param>
        internal void ProtectFlightContacts(Rigidbody2D tow, Rigidbody2D support)
        {
            if (_collisionTow != tow)
            {
                _collisionTow = tow;
                if (tow) tow.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            }

            if (_collisionSupport == support) return;
            _collisionSupport = support;
            if (support && support.TryGetComponent<Asteroid>(out _))
                support.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        }

        private void UpdateCollisionModes(float stepSeconds)
        {
            float smallestPitch = float.PositiveInfinity;
            foreach (Asteroid rock in _simulation)
                smallestPitch = Mathf.Min(smallestPitch, rock.CellScale);

            foreach (Asteroid rock in _simulation)
            {
                Rigidbody2D body = rock.Body;
                CollisionDetectionMode2D current = body.collisionDetectionMode;
                bool continuous = body == _collisionTow || body == _collisionSupport ||
                    rock.IsContractSample || rock.IsFragment || rock.Excavated.Count != 0 || rock.Layout.Extent != 0 ||
                    rock.Kind is CelestialKind.Planetoid or CelestialKind.AlienBase;
                if (!continuous)
                {
                    float outerRadius = rock.RenderRadius + body.centerOfMass.magnitude + 2 * rock.CellScale;
                    continuous = AsteroidCollisionMotion.RequiresContinuous(
                        smallestPitch, stepSeconds, outerRadius,
                        body.linearVelocity.magnitude, body.totalForce.magnitude / body.mass,
                        Mathf.Abs(body.angularVelocity) * Mathf.Deg2Rad, Mathf.Abs(body.totalTorque) / body.inertia,
                        current == CollisionDetectionMode2D.Continuous);
                }

                CollisionDetectionMode2D next = continuous ? CollisionDetectionMode2D.Continuous : CollisionDetectionMode2D.Discrete;
                if (current != next) body.collisionDetectionMode = next;
            }
        }
    }
}
