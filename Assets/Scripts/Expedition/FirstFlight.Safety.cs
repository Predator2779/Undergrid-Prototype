using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class FirstFlight
    {
        [SerializeField, Min(0), Tooltip("Скорость без повреждений корпуса при ударе, м/с")]
        private float _safeImpactSpeed = 4.5f;
        [SerializeField, Min(0.1f), Tooltip("Множитель урона за квадрат скорости выше безопасной")]
        private float _impactDamage = 0.65f;
        private const float MaxImpactDamage = 34f;
        private const float ImpactGraceSeconds = 0.75f;
        private float _nextHullImpact;
        private bool _shipLost;
        internal float Hull { get; private set; } = 100;

        private void OnShipImpact(float speed)
        {
            if (!_running || _parking.HoldsShip || _shipLost || speed <= _safeImpactSpeed || Time.fixedTime < _nextHullImpact) return;
            float excess = speed - _safeImpactSpeed;
            float armor = 1f - Contract.Bonus(RecoveryContract.Gear.Armor, 0.30f, 0.035f);
            float damage = Mathf.Min(MaxImpactDamage, excess * excess * _impactDamage) * armor;
            if (damage < 0.5f) return;
            _nextHullImpact = Time.fixedTime + ImpactGraceSeconds;
            Hull = Mathf.Max(0, Hull - damage);
            _shipLost = Hull <= 0;
            if (!_shipLost && damage >= 2f)
                Notify($"Удар по корпусу · −{damage:0}%");
        }

        private void RecoverShip()
        {
            _shipLost = false;
            _cable.Release();
            _port.IsOpen = false;
            if (InsideStation) _port.Exit();
            _climbing = false;
            _cabin.Close();
            _miner.simulated = false;
            _motor.Reset();
            _parking.ParkAtStation(_port.Dock);
            Cargo.LoseFlightCargo();
            ReturnLostSource();
            Cargo.EnterShip();
            Fuel = Hull = _oxygen = 100;
            SitAtHelm();
            _cameraVelocity = Vector2.zero;
            _camera.transform.position = new Vector3(_ship.position.x, _ship.position.y, -10);
            _cameraAngle = _ship.rotation;
            Notify("Аварийный возврат. Груз ранца и трюма потерян");
#if UNITY_WEBGL && !UNITY_EDITOR
            SaveSnapshot(true);
#else
            SaveRun();
#endif
        }

        private void ReceiveLooseCargo()
        {
            var bodies = _field.ActiveBodies;
            for (int i = bodies.Count - 1; i >= 0; i--)
            {
                Asteroid body = bodies[i];
                if (body != Tow && (!_parking.HoldsShip || _parking.Support != body.Body) &&
                    !body.IsContractSample && InRecoveryBay(body))
                    StoreFragment(body);
            }
        }
    }
}
