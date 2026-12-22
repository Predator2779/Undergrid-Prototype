using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class FirstFlight
    {
        private float _nextImageRefresh;

        private bool WrapSector()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.WrapSector.Auto();
#endif
            float edge = _field.SectorRadius;
            Vector2 observer = Pilot.position;
            Vector2 canonical = SectorWrap.Nearest(observer, Vector2.zero, edge);
            Vector2 shift = canonical - observer;
            if (shift.sqrMagnitude < 1f) shift = Vector2.zero;

            bool moved = shift != Vector2.zero;
            if (!moved && (Time.fixedTime < _nextImageRefresh ||
                Mathf.Max(Mathf.Abs(observer.x), Mathf.Abs(observer.y), Mathf.Abs(_ship.position.x), Mathf.Abs(_ship.position.y)) < edge - 155f))
                return false;
            _nextImageRefresh = Time.fixedTime + 0.15f;

            Rigidbody2D station = _port.Support;
            Rigidbody2D parked = _parking.HoldsShip ? _parking.Support : null;
            Rigidbody2D ground = _motor.Ground;
            bool minerOnStation = InsideStation || _climbing || ground == station;
            Vector2 minerShift = shift;
            Vector2 shipShift = shift;
            if (!IsPiloting && !InsideCarrier && !(minerOnStation && parked == station) && (!ground || ground != parked))
                shipShift = ImageShift(_ship, canonical, shift, edge);

            Vector2 stationShift = minerOnStation ? minerShift :
                parked == station ? shipShift : ImageShift(station, canonical, shift, edge);
            foreach (Asteroid body in _field.Bodies)
            {
                if (_field.UsesStreamedField && !body.gameObject.activeSelf) continue;
                Rigidbody2D rock = body.Body;
                Vector2 translation = rock == ground ? minerShift : rock == parked || body == Tow ?
                    shipShift : ImageShift(rock, canonical, shift, edge);
                if (translation != Vector2.zero)
                {
                    bool image = body.ImageOnly;
                    if (image) body.SetImageOnly(false);
                    SectorWrap.Move(rock, rock.position + translation);
                    if (image) body.SetImageOnly(true);
                }
            }
            if (stationShift != Vector2.zero) SectorWrap.Move(station, station.position + stationShift);
            if (shipShift != Vector2.zero) SectorWrap.Move(_ship, _ship.position + shipShift);
            if (InsideCarrier) minerShift = shipShift;
            if (minerShift != Vector2.zero) SectorWrap.Move(_miner, _miner.position + minerShift);
            _effects.WrapDrops(canonical, shift, edge);

            if (shift != Vector2.zero)
            {
                _camera.transform.position += (Vector3)shift;
                _toolContact += shift;
                _sky.Rebase(shift);
                _nextSimulation = 0;
            }
            Physics2D.SyncTransforms();
            return moved;
        }

        private static Vector2 ImageShift(Rigidbody2D body, Vector2 observer, Vector2 shift, float edge)
        {
            Vector2 delta = SectorWrap.Nearest(body.position + shift, observer, edge) - body.position;
            return delta.sqrMagnitude >= 1f ? delta : Vector2.zero;
        }
    }
}
