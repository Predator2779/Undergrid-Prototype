using DG.Tweening;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Плавно сближает корабль с опорой и удерживает его в её локальных координатах.</summary>
    internal sealed class ShipParking
    {
        private const float Clearance = 0.09f;
        private const float LandingSeconds = 0.45f;
        private const float MaxTouchImpulse = 0.2f;
        private readonly Rigidbody2D _ship;
        private readonly Rigidbody2D _station;
        private readonly CapsuleCollider2D _hull;
        private readonly Vector2 _hullSize;
        private readonly int _surfaceMask;
        private readonly float _hullRadius;
        private readonly float _extraReach;
        private Rigidbody2D _support;
        private Collider2D _ignoredSurface;
        private Vector2 _localCenter;
        private Vector2 _startLocal;
        private float _localAngle;
        private float _startAngle;
        private float _elapsed;
        private float _touchImpulse;
        private Vector2 _velocity;

        internal bool IsParked { get; private set; }
        internal bool IsLanding { get; private set; }
        internal bool HoldsShip => IsParked || IsLanding;
        internal Rigidbody2D Support => _support;
        internal void RestoreParked(Rigidbody2D support, Vector2 center, float rotation)
        {
            Collider2D surface = support.GetComponent<Collider2D>();
            if (!surface) surface = support.GetComponentInChildren<Collider2D>();
            Attach(support, center, rotation, surface);
            IsParked = true;
            IsLanding = false;
        }

        internal bool AtStation => IsParked && _support == _station;
        internal Vector2 Up => Rotate(Vector2.up, _ship.rotation);

        internal ShipParking(Rigidbody2D ship, Rigidbody2D station, int surfaceMask, float extraReach)
        {
            _ship = ship;
            _station = station;
            _surfaceMask = surfaceMask;
            _hull = ship.GetComponent<CapsuleCollider2D>();
            _hullSize = Vector2.Scale(_hull.size, new Vector2(Mathf.Abs(ship.transform.lossyScale.x),
                Mathf.Abs(ship.transform.lossyScale.y)));
            _hullRadius = _hullSize.y * 0.5f;
            _extraReach = extraReach;
        }

        internal bool TryFindSurface(out RaycastHit2D hit)
        {
            Vector2 down = -Up;
            hit = Physics2D.Raycast(_ship.position, down, _hullRadius + _extraReach, _surfaceMask);
            if (!hit.rigidbody || hit.distance < _hullRadius * 0.65f || Vector2.Dot(hit.normal, -down) < 0.6f)
                return false;

            Vector2 relative = _ship.linearVelocity - hit.rigidbody.GetPointVelocity(hit.point);
            if (relative.sqrMagnitude > 6.25f) return false;

            Vector2 center = LandingCenter(hit);
            float landedAngle = Vector2.SignedAngle(Vector2.up, hit.normal);
            if (Physics2D.OverlapCapsule(center, _hullSize, _hull.direction, landedAngle, _surfaceMask))
                return false;
            Vector2 travel = center - _ship.position;
            if (travel.sqrMagnitude < 0.0025f) return true;
            return !Physics2D.CapsuleCast(_ship.position, _hullSize * 0.86f,
                _hull.direction, _ship.rotation, travel.normalized, travel.magnitude, _surfaceMask);
        }

        internal void Park(RaycastHit2D surface)
        {
            var support = surface.rigidbody;
            Vector2 center = LandingCenter(surface);
            Vector2 relative = _ship.linearVelocity - support.GetPointVelocity(surface.point);
            float closing = Mathf.Max(0, -Vector2.Dot(relative, surface.normal));
            _touchImpulse = Mathf.Min(MaxTouchImpulse, closing * _ship.mass * 0.05f);
            Attach(support, center, Vector2.SignedAngle(Vector2.up, surface.normal), surface.collider);
            _elapsed = 0;
            IsLanding = true;
        }

        internal void ParkAtStation(Vector2 center)
        {
            Attach(_station, center, 0, _station.GetComponent<Collider2D>());
            IsParked = true;
            _ship.position = center;
            _ship.rotation = 0;
            _ship.transform.SetPositionAndRotation(center, Quaternion.identity);
        }

        private Vector2 LandingCenter(RaycastHit2D surface) =>
            surface.point + surface.normal * (_hullRadius + Clearance);

        private void Attach(Rigidbody2D support, Vector2 center, float rotation, Collider2D surface)
        {
            RestoreContact();
            _support = support;
            _localCenter = Rotate(center - support.position, -support.rotation);
            _startLocal = Rotate(_ship.position - support.position, -support.rotation);
            _localAngle = Mathf.DeltaAngle(support.rotation, rotation);
            _startAngle = Mathf.DeltaAngle(support.rotation, _ship.rotation);
            _velocity = support.GetPointVelocity(center);
            _ship.linearVelocity = Vector2.zero;
            _ship.angularVelocity = 0;
            _ship.bodyType = RigidbodyType2D.Kinematic;
            IsParked = IsLanding = false;

            // Управляемый контакт не даёт решателю физики вытолкнуть корабль с опоры в момент фиксации.
            _ignoredSurface = surface;
            if (_ignoredSurface) Physics2D.IgnoreCollision(_hull, _ignoredSurface);
        }

        internal void Follow()
        {
            if (!HoldsShip) return;
            if (!_support || !_support.gameObject.activeInHierarchy)
            {
                Lift(false);
                return;
            }

            float phase = 1;
            if (IsLanding)
            {
                _elapsed += Time.fixedDeltaTime;
                phase = DOVirtual.EasedValue(0f, 1f, Mathf.Clamp01(_elapsed / LandingSeconds), Ease.InOutSine);
            }
            Vector2 offset = Vector2.Lerp(_startLocal, _localCenter, phase);
            float angle = _support.rotation + Mathf.LerpAngle(_startAngle, _localAngle, phase);
            Vector2 next = _support.position + Rotate(offset, _support.rotation);
            _velocity = _support.GetPointVelocity(next);
            _ship.MovePositionAndRotation(next, angle);

            if (!IsLanding || _elapsed < LandingSeconds) return;
            IsLanding = false;
            IsParked = true;
            if (_support.bodyType == RigidbodyType2D.Dynamic)
                _support.AddForce(-Rotate(Vector2.up, angle) * _touchImpulse, ForceMode2D.Impulse);
        }

        internal void Lift(bool launch = true)
        {
            RestoreContact();
            _ship.bodyType = RigidbodyType2D.Dynamic;
            _ship.linearVelocity = _velocity + (launch ? Up * 1.6f : Vector2.zero);
            IsParked = IsLanding = false;
            _support = null;
        }

        internal void RestoreContact()
        {
            if (_hull && _ignoredSurface) Physics2D.IgnoreCollision(_hull, _ignoredSurface, false);
            _ignoredSurface = null;
        }

        private static Vector2 Rotate(Vector2 direction, float degrees) =>
            Quaternion.Euler(0, 0, degrees) * direction;
    }
}
