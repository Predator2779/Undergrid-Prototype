using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
        private struct CollisionMotion
        {
            internal Rigidbody2D Body;
            internal Vector2 Center, Velocity, Acceleration;
            internal float Radius, Pitch, RimTravel;
            internal int Parent;
            internal bool WasContinuous, Protected, FastGroup;
        }

        private Rigidbody2D _collisionTow;
        private Rigidbody2D _collisionSupport;
        private Collider2D[] _collisionActors;
        private readonly List<CollisionMotion> _collisionMotions = new();
        private readonly List<Collider2D> _collisionOverlaps = new();
        private static readonly ContactFilter2D SolidColliders = new() { useTriggers = false };

        /// <summary>Указывает коллайдеры корабля, старателя и станции, которые могут ускорить астероид при контакте.</summary>
        internal void SetCollisionActors(Collider2D ship, Collider2D miner, Collider2D station)
        {
            _collisionActors = new[] { ship, miner, station };
        }

        /// <summary>Оставляет непрерывные столкновения у буксируемого тела и текущей опоры корабля.</summary>
        /// <param name="tow">Физическое тело груза, если трос прикреплён.</param>
        /// <param name="support">Текущая физическая опора корабля.</param>
        internal void ProtectFlightContacts(Rigidbody2D tow, Rigidbody2D support)
        {
            if (_collisionTow != tow)
            {
                _collisionTow = tow;
                if (tow) ProtectBody(tow);
            }

            if (_collisionSupport == support) return;
            _collisionSupport = support;
            if (support && support.TryGetComponent<Asteroid>(out _)) ProtectBody(support);
        }

        private static void ProtectBody(Rigidbody2D body)
        {
            if (body.TryGetComponent<Asteroid>(out var rock)) rock.Geometry?.SetContourDetail(rock, true);
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        }

        /// <summary>Обновляет режимы столкновения по возможным контактам на следующем шаге Physics2D.</summary>
        internal void RefreshCollisionModes()
        {
            if (!_world.Streamed || _simulation.Count == 0) return;
            float step = Time.fixedDeltaTime;
            _collisionMotions.Clear();
            foreach (Asteroid rock in _simulation)
            {
                Rigidbody2D body = rock.Body;
                float radius = rock.RenderRadius + body.centerOfMass.magnitude + 2 * rock.CellScale;
                bool protect = body == _collisionTow || body == _collisionSupport ||
                    rock.IsContractSample || rock.IsFragment || rock.Excavated.Count != 0 || rock.Layout.Extent != 0 ||
                    rock.Kind is CelestialKind.Planetoid or CelestialKind.AlienBase;
                AddCollisionMotion(body, radius, rock.CellScale, step, protect);
            }

            if (_collisionActors != null)
                foreach (Collider2D actor in _collisionActors)
                {
                    if (!actor || !actor.isActiveAndEnabled) continue;
                    Rigidbody2D body = actor.attachedRigidbody;
                    if (!body || !body.simulated) continue;
                    Bounds bounds = actor.bounds;
                    float radius = Vector2.Distance(body.worldCenterOfMass, bounds.center) + ((Vector2)bounds.extents).magnitude;
                    AddCollisionMotion(body, radius, 0, step, true);
                }

            for (int i = 0; i < _simulation.Count; i++)
            for (int j = i + 1; j < _collisionMotions.Count; j++)
            {
                CollisionMotion first = _collisionMotions[i];
                CollisionMotion second = _collisionMotions[j];
                float relativeLinearTravel = ((second.Velocity - first.Velocity).magnitude +
                    (second.Acceleration - first.Acceleration).magnitude * step) * step;
                float reach = first.Radius + second.Radius + relativeLinearTravel;
                if ((second.Center - first.Center).sqrMagnitude > reach * reach ||
                    !CanContactDetailedBody(first, second, relativeLinearTravel)) continue;

                float relativeTravel = relativeLinearTravel + first.RimTravel + second.RimTravel;
                bool fast = AsteroidCollisionMotion.RequiresContinuous(
                    Mathf.Min(first.Pitch, second.Pitch), relativeTravel, first.WasContinuous || second.WasContinuous);
                LinkCollisionGroup(i, j, fast);
            }

            // Удар быстрого соседа может ускорить тело в том же шаге, поэтому непрерывный режим
            // сохраняется для всей группы тел, способных передать этот импульс.
            for (int i = 0; i < _simulation.Count; i++)
            {
                CollisionMotion motion = _collisionMotions[i];
                // Постоянная защита опоры не превращает всю медленную группу в CCD.
                CollisionDetectionMode2D next = motion.Protected || _collisionMotions[CollisionRoot(i)].FastGroup
                    ? CollisionDetectionMode2D.Continuous : CollisionDetectionMode2D.Discrete;
                if (motion.Body.collisionDetectionMode != next) motion.Body.collisionDetectionMode = next;
            }
        }

        private bool CanContactDetailedBody(CollisionMotion first, CollisionMotion second, float relativeLinearTravel)
        {
            CollisionMotion large = first.Radius >= second.Radius ? first : second;
            CollisionMotion small = first.Radius >= second.Radius ? second : first;
            if (large.Radius < 6f || small.Radius * 2.5f >= large.Radius) return true;

            // Проверка по окружностям может связать тела через пустой участок силуэта большой глыбы.
            // Любая её возможная точка контакта сейчас находится внутри круга с запасом на движение пары.
            float reach = small.Radius + relativeLinearTravel + large.RimTravel + 2f * Physics2D.defaultContactOffset;
            gameObject.scene.GetPhysicsScene2D().OverlapCircle(small.Center, reach, SolidColliders, _collisionOverlaps);
            foreach (Collider2D collider in _collisionOverlaps)
                if (collider.attachedRigidbody == large.Body) return true;
            return false;
        }

        private void AddCollisionMotion(Rigidbody2D body, float radius, float pitch, float step, bool protect)
        {
            float rimSpeed = Mathf.Abs(body.angularVelocity) * Mathf.Deg2Rad;
            if (body.inertia > 0) rimSpeed += Mathf.Abs(body.totalTorque) / body.inertia * step;
            _collisionMotions.Add(new CollisionMotion
            {
                Body = body, Center = body.worldCenterOfMass, Radius = radius, Pitch = pitch,
                Velocity = body.linearVelocity, Acceleration = body.totalForce / body.mass,
                RimTravel = rimSpeed * radius * step, Parent = _collisionMotions.Count,
                WasContinuous = body.collisionDetectionMode == CollisionDetectionMode2D.Continuous,
                Protected = protect
            });
        }

        private int CollisionRoot(int index)
        {
            while (_collisionMotions[index].Parent != index) index = _collisionMotions[index].Parent;
            return index;
        }

        private void LinkCollisionGroup(int first, int second, bool fast)
        {
            first = CollisionRoot(first);
            second = CollisionRoot(second);
            CollisionMotion root = _collisionMotions[first];
            CollisionMotion neighbor = _collisionMotions[second];
            root.FastGroup |= fast || neighbor.FastGroup;
            if (first != second)
            {
                neighbor.Parent = first;
                _collisionMotions[second] = neighbor;
            }
            _collisionMotions[first] = root;
        }
    }
}
