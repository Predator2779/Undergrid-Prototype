using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Ограничивает расстояние до точки захвата и показывает провисание троса.</summary>
    internal sealed class TowCable
    {
        private readonly Rigidbody2D _ship;
        private readonly DistanceJoint2D _joint;
        private readonly LineRenderer _line;
        private readonly OreField _field;
        private readonly float _range;
        private readonly float _baseCapacity;
        private readonly float _reinforcedCapacity;
        private readonly RecoveryContract _contract;
        private const float WorkingLength = 2.8f;
        private const int Segments = 12;

        internal Asteroid Load { get; private set; }
        internal Vector2 Anchor => _joint.connectedAnchor;
        internal float Length => _joint.distance;

        internal void Attach(Asteroid target, Vector2 anchor, float distance)
        {
            Load = target;
            _joint.connectedBody = target.Body;
            _joint.connectedAnchor = anchor;
            _joint.distance = Mathf.Max(WorkingLength, distance);
            _joint.enabled = true;
            _line.enabled = true;
        }

        private float Capacity => _contract.Reinforced ? _reinforcedCapacity + 4f * (_contract.Level(RecoveryContract.Gear.Tow) - 1) : _baseCapacity;
        internal float LoadRatio => Load ? Load.Body.mass / Capacity : 0;

        internal TowCable(Rigidbody2D ship, OreField field, float range, float baseCapacity,
            float reinforcedCapacity, RecoveryContract contract, Material material)
        {
            _ship = ship;
            _field = field;
            _range = range;
            _baseCapacity = baseCapacity;
            _reinforcedCapacity = reinforcedCapacity;
            _contract = contract;
            _joint = ship.gameObject.AddComponent<DistanceJoint2D>();
            _joint.enabled = false;
            _joint.autoConfigureConnectedAnchor = false;
            _joint.autoConfigureDistance = false;
            _joint.maxDistanceOnly = true;
            _joint.enableCollision = true;

            var cable = new GameObject("Tow cable");
            cable.transform.SetParent(ship.transform, false);
            _line = cable.AddComponent<LineRenderer>();
            _line.enabled = false;
            _line.useWorldSpace = true;
            _line.sharedMaterial = material;
            _line.startColor = _line.endColor = new Color(0.39f, 0.92f, 0.88f);
            _line.widthMultiplier = 0.052f;
            _line.sortingOrder = 2;
            _line.positionCount = Segments + 1;
        }

        internal string Toggle(Vector2 aim)
        {
            if (Load)
            {
                Release();
                return "Трос отцеплен";
            }

            var hit = Physics2D.Raycast(_ship.position, aim - _ship.position, _range, _field.RockMask);
            if (!hit.rigidbody || !hit.rigidbody.TryGetComponent(out Asteroid target))
                return $"Наведите на обломок в пределах {_range:0.#} м";
            if (target.IsContractSample && !_contract.Reinforced)
                return $"К-17 · {target.Body.mass:0.#} т. Купите усиленный трос на станции";
            if (target.Body.mass > Capacity)
                return $"Масса {target.Body.mass:0.#} / {Capacity:0.#} т. Отделите меньший кусок";

            Attach(target, target.transform.InverseTransformPoint(hit.point), hit.distance);
            return $"Захват  {target.Body.mass:0.#} т";
        }

        internal void Winch()
        {
            if (!Load) return;
            _joint.distance = Mathf.MoveTowards(_joint.distance, WorkingLength, Time.fixedDeltaTime * 1.4f);
        }

        internal void AssistPull(Vector2 acceleration)
        {
            if (!Load || _ship.bodyType != RigidbodyType2D.Dynamic) return;
            Vector2 anchor = Load.transform.TransformPoint(_joint.connectedAnchor);
            Vector2 away = _ship.position - anchor;
            if (away.sqrMagnitude < Mathf.Pow(_joint.distance - 0.25f, 2)) return;

            // Тяга вдоль натянутого троса учитывает инерцию груза. На провисе корабль тянет только себя.
            Vector2 direction = away.normalized;
            float pull = Mathf.Max(0, Vector2.Dot(acceleration, direction));
            _ship.AddForce(direction * (pull * Load.Body.mass * 0.82f));
        }

        internal void Draw()
        {
            if (!Load) return;
            Vector2 start = _ship.position;
            Vector2 end = Load.transform.TransformPoint(_joint.connectedAnchor);
            Vector2 offset = end - start;
            float slack = Mathf.Max(0, _joint.distance - offset.magnitude);
            Vector2 sag = Vector2.Perpendicular(offset.normalized) * Mathf.Min(0.65f, slack * 0.5f);
            for (int i = 0; i <= Segments; i++)
            {
                float t = (float)i / Segments;
                _line.SetPosition(i, start + t * offset + 4 * t * (1 - t) * sag);
            }
        }

        internal void Release()
        {
            // При выгрузке сцены перевозчик может исчезнуть раньше контроллера рейса.
            if (_joint)
            {
                _joint.enabled = false;
                _joint.connectedBody = null;
            }
            if (_line) _line.enabled = false;
            Load = null;
        }
    }
}
