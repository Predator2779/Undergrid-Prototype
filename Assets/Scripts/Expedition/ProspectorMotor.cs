using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Ориентирует старателя относительно ближайшей поверхности и переносит его вместе с ней.</summary>
    internal sealed class ProspectorMotor
    {
        private const float GripGap = 0.12f;
        private const float BootClearance = 0.034f;
        private const float WalkSpeed = 1.85f;
        private const float AlignmentSpeed = 68f;
        private const float NormalDamping = 6f;
        private Vector2 _surfaceUp;
        private Rigidbody2D _lastGround;
        private float _groundAngle;
        internal Vector2 Thrust { get; private set; }
        private readonly Collider2D[] _neighbors = new Collider2D[48];
        private readonly Rigidbody2D _body;
        private readonly OreField _field;
        private readonly float _radius;
        private readonly ContactFilter2D _filter;
        private float _releaseTime;
        private Vector2 _normal;
        private float _gap;
        private Rigidbody2D _ground;

        internal bool Walking => _ground && _ground.gameObject.activeInHierarchy;

        internal ProspectorMotor(Rigidbody2D body, OreField field)
        {
            _body = body;
            _field = field;
            _radius = body.GetComponent<CircleCollider2D>().radius;
            _filter = new ContactFilter2D();
            _filter.SetLayerMask(field.RockMask);
        }

        internal void Reset()
        {
            _ground = null;
            _normal = _surfaceUp = Vector2.up;
            _lastGround = null;
            _releaseTime = 0;
            _body.rotation = 0;
        }

        internal void Move(Vector2 input, bool land, bool boost, bool aim, Vector2 cursor,
            float speed, float turnSpeed, float surfaceTolerance)
        {
            if (Walking && boost)
            {
                _body.linearVelocity = _ground.GetPointVelocity(_body.position) + _surfaceUp * speed;
                _ground = null;
                _releaseTime = Time.fixedTime + 0.3f;
            }

            Rigidbody2D previous = _ground;
            if (!boost && Time.fixedTime >= _releaseTime && (land || Walking)) FindSupport();
            if (Walking)
            {
                if (_lastGround == _ground)
                    _surfaceUp = Quaternion.Euler(0, 0, Mathf.DeltaAngle(_groundAngle, _ground.rotation)) * _surfaceUp;
                else if (previous != _ground)
                    _surfaceUp = _normal;

                _groundAngle = _ground.rotation;
                _lastGround = _ground;
                Vector2 target = _ground.bodyType == RigidbodyType2D.Static ? _normal :
                    Vector2.Lerp(_normal, (_body.position - _ground.worldCenterOfMass).normalized, 0.78f).normalized;
                _surfaceUp = Vector2.Lerp(_surfaceUp, target, 1 - Mathf.Exp(-NormalDamping * Time.fixedDeltaTime)).normalized;
                float angle = Vector2.SignedAngle(Vector2.up, _surfaceUp);
                float error = Mathf.DeltaAngle(_body.rotation, angle);
                if (Mathf.Abs(error) > surfaceTolerance)
                    _body.rotation += Mathf.Sign(error) * Mathf.Min(AlignmentSpeed * Time.fixedDeltaTime,
                        Mathf.Abs(error) - surfaceTolerance);
                Vector2 tangent = -Vector2.Perpendicular(_normal);
                float correction = Mathf.Clamp((BootClearance - _gap) * 22f, -1.5f, 1f);
                _body.linearVelocity = _ground.GetPointVelocity(_body.position) +
                    tangent * (WalkSpeed * input.x) + _normal * correction;
                Thrust = Vector2.zero;
                return;
            }

            if (aim) TurnTo(_body, cursor, turnSpeed, Vector2.up);
            Vector2 desired = input;
            if (boost && desired.sqrMagnitude < 0.01f)
                desired = _body.linearVelocity.sqrMagnitude > 0.09f
                    ? _body.linearVelocity.normalized : (Vector2)_body.transform.up;
            Thrust = Steer(_body, desired * speed * (boost ? 1.65f : 1f),
                _field.GravityAt(_body.position), boost ? 18f : 8f, _field.SectorRadius);
        }

        internal static float TurnTo(Rigidbody2D body, Vector2 cursor, float speed, Vector2 forward)
        {
            Vector2 direction = cursor - body.position;
            if (direction.sqrMagnitude < 0.01f) return 0;
            float target = Vector2.SignedAngle(forward, direction);
            float next = Mathf.MoveTowardsAngle(body.rotation, target, speed * Time.fixedDeltaTime);
            float delta = Mathf.DeltaAngle(body.rotation, next);
            body.rotation = next;
            return delta;
        }

        private void FindSupport()
        {
            int count = Physics2D.OverlapCircle(_body.position, _radius + GripGap, _filter, _neighbors);
            Vector2 nearest = Vector2.zero;
            float best = float.NegativeInfinity;
            Rigidbody2D support = null;
            for (int i = 0; i < count; i++)
            {
                Collider2D surface = _neighbors[i];
                Vector2 outwards = _body.position - surface.ClosestPoint(_body.position);
                float distance = outwards.magnitude;
                if (distance < 0.001f || !surface.attachedRigidbody) continue;
                Vector2 normal = outwards / distance;
                // В узком проходе стенка над головой не должна перехватывать опору.
                if (Walking && Vector2.Dot(_normal, normal) < -0.15f) continue;
                float weight = Mathf.Max(0.001f, _radius + GripGap - distance);
                if (weight <= best) continue;
                best = weight;
                support = surface.attachedRigidbody;
                nearest = normal;
            }
            bool landing = support && _ground != support;
            _ground = support;
            if (!support) return;
            _gap = GripGap - best;

            // Смешиваем нормали соседних граней на швах, чтобы камера не дёргалась на каждом гексе.
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < count; i++)
            {
                Collider2D surface = _neighbors[i];
                if (surface.attachedRigidbody != support) continue;
                Vector2 delta = _body.position - surface.ClosestPoint(_body.position);
                if (Vector2.Dot(delta, nearest) <= 0) continue;
                sum += delta.normalized * Mathf.Max(0.001f, _radius + GripGap - delta.magnitude);
            }
            _normal = sum.normalized;
            if (landing && support.bodyType == RigidbodyType2D.Dynamic)
            {
                Vector2 approach = _body.linearVelocity - support.GetPointVelocity(_body.position);
                float closingSpeed = Mathf.Min(0, Vector2.Dot(approach, _normal));
                float reducedMass = _body.mass * support.mass / (_body.mass + support.mass);
                support.AddForceAtPosition(_normal * (closingSpeed * reducedMass), _body.position, ForceMode2D.Impulse);
            }
        }

        internal static Vector2 Steer(Rigidbody2D body, Vector2 desired, Vector2 gravity, float limit, float sectorRadius)
        {
            if (body.position.magnitude > sectorRadius &&
                Vector2.Dot(body.position, desired) > 0)
                desired = Vector2.zero;

            // Тяга ограничена, чтобы удары и масса буксируемого тела влияли на разгон.
            Vector2 acceleration = Vector2.ClampMagnitude((desired - body.linearVelocity) * 3f, limit);
            body.AddForce((acceleration + gravity) * body.mass);
            return acceleration;
        }
    }
}
