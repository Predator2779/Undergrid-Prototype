using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Привязывает корабль к выбранной поверхности до команды взлёта.</summary>
    internal sealed class ShipParking
    {
        private readonly Rigidbody2D _ship;
        private readonly Rigidbody2D _station;
        private readonly int _surfaceMask;
        private readonly float _hullRadius;
        private Rigidbody2D _support;
        private Vector2 _localCenter;
        private float _localAngle;
        private Vector2 _velocity;

        internal bool IsParked { get; private set; }
        internal bool AtStation => IsParked && _support == _station;
        internal Vector2 Up => Quaternion.Euler(0, 0, _ship.rotation) * Vector2.up;

        internal ShipParking(Rigidbody2D ship, Rigidbody2D station, int surfaceMask)
        {
            _ship = ship;
            _station = station;
            _surfaceMask = surfaceMask;
            _hullRadius = ship.GetComponent<CircleCollider2D>().radius * Mathf.Abs(ship.transform.lossyScale.x);
        }

        internal bool TryFindSurface(out RaycastHit2D hit)
        {
            Vector2 down = -Up;
            hit = Physics2D.Raycast(_ship.position, down, _hullRadius + 1.15f, _surfaceMask);
            if (!hit.rigidbody || hit.distance < _hullRadius * 0.6f || Vector2.Dot(hit.normal, -down) < 0.6f)
                return false;

            Vector2 relativeSpeed = _ship.linearVelocity - hit.rigidbody.GetPointVelocity(hit.point);
            return relativeSpeed.sqrMagnitude < 3.25f;
        }

        internal void Park(RaycastHit2D surface) =>
            Attach(surface.rigidbody, surface.point + surface.normal * (_hullRadius + 0.05f),
                Vector2.SignedAngle(Vector2.up, surface.normal));

        internal void ParkAtStation(Vector2 center) => Attach(_station, center, 0);

        private void Attach(Rigidbody2D support, Vector2 center, float rotation)
        {
            _support = support;
            _localCenter = Quaternion.Euler(0, 0, -support.rotation) * (center - support.position);
            _localAngle = Mathf.DeltaAngle(support.rotation, rotation);
            _velocity = support.GetPointVelocity(center);
            _ship.linearVelocity = Vector2.zero;
            _ship.angularVelocity = 0;
            _ship.bodyType = RigidbodyType2D.Kinematic;
            _ship.position = center;
            _ship.rotation = rotation;
            _ship.transform.SetPositionAndRotation(center, Quaternion.Euler(0, 0, rotation));
            IsParked = true;
        }

        internal void Follow()
        {
            if (!IsParked) return;
            if (!_support || !_support.gameObject.activeInHierarchy)
            {
                Lift(false);
                return;
            }
            Vector2 next = _support.position + (Vector2)(Quaternion.Euler(0, 0, _support.rotation) * _localCenter);
            _velocity = _support.GetPointVelocity(next);
            _ship.MovePositionAndRotation(next, _support.rotation + _localAngle);
        }

        internal void Lift(bool launch = true)
        {
            _ship.bodyType = RigidbodyType2D.Dynamic;
            _ship.linearVelocity = _velocity + (launch ? Up * 1.6f : Vector2.zero);
            IsParked = false;
            _support = null;
        }
    }
}
