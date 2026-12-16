using DG.Tweening;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Хранит положение старателя на палубе и переключает обшивку на боковой разрез.</summary>
    internal sealed class CarrierInterior
    {
        internal enum Hatch { Front, Rear }
        internal enum Spot { None, Helm, Hold, FrontHatch, RearHatch }

        private const float DeckLimit = 1.35f;
        private const float StepSpeed = 2.5f;
        private const float Seat = 0.67f;
        private const float CargoPanel = -0.65f;
        private const float DeckY = -0.36f;
        private const float UseDistance = 0.27f;
        private const float EntryRange = 1.1f;
        private static readonly Vector2 DoorOffset = new(2.03f, -0.23f);

        private readonly SpriteRenderer _shell;
        private readonly SpriteRenderer _cutaway;
        private readonly Rigidbody2D _miner;
        private readonly Transform _carrier;
        private readonly Collider2D _hull;
        private readonly int _rockMask;
        private readonly float _minerRadius;
        private readonly Color _shellTint;
        private Tween _blend;
        private float _position;

        internal float DeckPosition => _position;
        internal void RestoreDeck(float position) => Open(Mathf.Clamp(position, -DeckLimit, DeckLimit));
        internal bool IsOpen { get; private set; }

        internal CarrierInterior(Rigidbody2D ship, Rigidbody2D miner, SpriteRenderer shell, Sprite cutaway, int rockMask)
        {
            _carrier = ship.transform;
            _hull = ship.GetComponent<Collider2D>();
            _miner = miner;
            _shell = shell;
            _rockMask = rockMask;
            _minerRadius = miner.GetComponent<CircleCollider2D>().radius * Mathf.Abs(miner.transform.lossyScale.x);
            _shellTint = shell.color;

            var interior = new GameObject("Разрез перевозчика");
            interior.transform.SetParent(_carrier, false);
            _cutaway = interior.AddComponent<SpriteRenderer>();
            _cutaway.sprite = cutaway;
            _cutaway.sortingLayerID = shell.sortingLayerID;
            _cutaway.sortingOrder = shell.sortingOrder - 1;
            _cutaway.enabled = false;
        }

        internal Spot Nearby
        {
            get
            {
                if (_position >= DeckLimit - UseDistance) return Spot.FrontHatch;
                if (_position <= -DeckLimit + UseDistance) return Spot.RearHatch;
                if (Mathf.Abs(_position - Seat) <= UseDistance) return Spot.Helm;
                if (Mathf.Abs(_position - CargoPanel) <= UseDistance) return Spot.Hold;
                return Spot.None;
            }
        }

        internal bool TryFindEntry(Vector2 traveler, out Hatch hatch)
        {
            Vector2 front = Outside(Hatch.Front);
            Vector2 rear = Outside(Hatch.Rear);
            float frontDistance = (front - traveler).sqrMagnitude;
            float rearDistance = (rear - traveler).sqrMagnitude;
            Hatch closest = frontDistance <= rearDistance ? Hatch.Front : Hatch.Rear;
            if (CanEnter(traveler, closest))
            {
                hatch = closest;
                return true;
            }

            hatch = closest == Hatch.Front ? Hatch.Rear : Hatch.Front;
            return CanEnter(traveler, hatch);
        }

        internal bool IsNearHatch(Vector2 traveler) =>
            (Outside(Hatch.Front) - traveler).sqrMagnitude <= EntryRange * EntryRange ||
            (Outside(Hatch.Rear) - traveler).sqrMagnitude <= EntryRange * EntryRange;

        private bool CanEnter(Vector2 traveler, Hatch hatch)
        {
            if (!TryExit(hatch, out Vector2 outside)) return false;
            Vector2 path = outside - traveler;
            return path.sqrMagnitude <= EntryRange * EntryRange &&
                !Physics2D.Linecast(traveler, outside, _rockMask);
        }

        internal bool TryExit(Hatch hatch, out Vector2 landing)
        {
            landing = Outside(hatch);
            Vector2 frame = World(new Vector2(hatch == Hatch.Front ? DeckLimit : -DeckLimit, DoorOffset.y));
            return ExitIsClear(landing) && !Physics2D.CircleCast(frame, _minerRadius * 0.85f,
                (landing - frame).normalized, Vector2.Distance(frame, landing), _rockMask);
        }

        private bool ExitIsClear(Vector2 point) =>
            !Physics2D.OverlapCircle(point, _minerRadius, _rockMask) &&
            (point - _hull.ClosestPoint(point)).sqrMagnitude >= _minerRadius * _minerRadius;

        internal Vector2 Outside(Hatch hatch) =>
            World(new Vector2(hatch == Hatch.Front ? DoorOffset.x : -DoorOffset.x, DoorOffset.y));

        internal Vector2 Marker(Spot spot)
        {
            float x = spot switch
            {
                Spot.Helm => Seat,
                Spot.Hold => CargoPanel,
                Spot.FrontHatch => DeckLimit,
                _ => -DeckLimit
            };
            float height = spot is Spot.Hold or Spot.Helm ? 1.05f : 0.65f;
            return World(new Vector2(x, height));
        }

        internal void Enter(Hatch hatch) => Open(hatch == Hatch.Front ? DeckLimit : -DeckLimit);
        internal void LeaveSeat() => Open(Seat);

        private void Open(float position)
        {
            _position = position;
            _miner.simulated = false;
            _miner.gameObject.SetActive(true);
            IsOpen = true;
            Draw();
            SetShellAlpha(0f);
        }

        internal void Walk(float input, float seconds)
        {
            _position = Mathf.Clamp(_position + input * Facing * StepSpeed * seconds /
                Mathf.Abs(_carrier.lossyScale.x), -DeckLimit, DeckLimit);
            Draw();
        }

        internal void Draw()
        {
            if (!IsOpen) return;
            _cutaway.flipX = _shell.flipX;
            float feet = DeckY + _minerRadius / Mathf.Abs(_carrier.lossyScale.y);
            _miner.transform.SetPositionAndRotation(World(new Vector2(_position, feet)), _carrier.rotation);
        }

        internal void Close()
        {
            IsOpen = false;
            SetShellAlpha(1f);
        }

        internal void Release() => _blend?.Kill();

        private void SetShellAlpha(float target)
        {
            _blend?.Kill();
            _cutaway.enabled = true;
            _cutaway.flipX = _shell.flipX;
            _blend = DOVirtual.Float(_shell.color.a, target, 0.19f, alpha =>
            {
                var color = _shellTint;
                color.a = alpha;
                _shell.color = color;
            }).SetEase(Ease.OutSine).OnComplete(() => _cutaway.enabled = IsOpen).SetLink(_carrier.gameObject);
        }

        private int Facing => _shell.flipX ? -1 : 1;
        private Vector2 World(Vector2 point) => _carrier.TransformPoint(new Vector2(point.x * Facing, point.y));
    }
}
