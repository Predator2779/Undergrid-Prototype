using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Ориентирует старателя относительно ближайшей поверхности и переносит его вместе с ней.</summary>
    internal sealed class ProspectorMotor
    {
        private const float GripGap = 0.12f;
        private const float BootClearance = 0.034f;
        private const float WalkSpeed = 1.85f;
        private const float AlignmentSpeed = 300f;
        private readonly Collider2D[] _neighbors = new Collider2D[12];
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
            _normal = Vector2.up;
            _releaseTime = 0;
            _body.rotation = 0;
        }

        internal void Move(Vector2 input, float turn, float speed)
        {
            if (Walking && input.y > 0)
            {
                _body.linearVelocity = _ground.GetPointVelocity(_body.position) + _normal * speed;
                _ground = null;
                _releaseTime = Time.fixedTime + 0.24f;
            }

            if (Time.fixedTime >= _releaseTime && input.y <= 0) FindSupport();
            if (Walking)
            {
                float angle = Vector2.SignedAngle(Vector2.up, _normal);
                _body.rotation = Mathf.MoveTowardsAngle(_body.rotation, angle, AlignmentSpeed * Time.fixedDeltaTime);
                Vector2 tangent = -Vector2.Perpendicular(_normal);
                // Удерживаем зазор под ботинками. Постоянное давление в коллайдер разгоняло глыбу.
                float correction = Mathf.Clamp((BootClearance - _gap) * 22f, -1.5f, 1f);
                Vector2 relative = tangent * (WalkSpeed * input.x) + _normal * correction;
                _body.linearVelocity = _ground.GetPointVelocity(_body.position) + relative;
                return;
            }

            _body.rotation += turn * Time.fixedDeltaTime;
            Vector2 desired = Quaternion.Euler(0, 0, _body.rotation) * input;
            Steer(_body, desired * speed, _field.GravityAt(_body.position));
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
            if (landing)
            {
                Vector2 approach = _body.linearVelocity - support.GetPointVelocity(_body.position);
                float closingSpeed = Mathf.Min(0, Vector2.Dot(approach, _normal));
                float reducedMass = _body.mass * support.mass / (_body.mass + support.mass);
                support.AddForceAtPosition(_normal * (closingSpeed * reducedMass), _body.position, ForceMode2D.Impulse);
            }
        }

        internal static void Steer(Rigidbody2D body, Vector2 desired, Vector2 gravity)
        {
            if (body.position.magnitude > OreField.SectorRadius &&
                Vector2.Dot(body.position, desired) > 0)
                desired = Vector2.zero;

            // Тяга ограничена, чтобы удары и масса буксируемого тела влияли на разгон.
            Vector2 acceleration = Vector2.ClampMagnitude((desired - body.linearVelocity) * 7f, 19f);
            body.AddForce((acceleration + gravity) * body.mass);
        }
    }
}
