using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class FirstFlight
    {
        [SerializeField, Min(0), Tooltip("Скорость без повреждений корпуса при ударе, м/с")]
        private float _safeImpactSpeed = 2.8f;
        [SerializeField, Min(0.1f), Tooltip("Множитель урона за квадрат скорости выше безопасной")]
        private float _impactDamage = 2.8f;
        private bool _shipLost;
        internal float Hull { get; private set; } = 100;

        private void OnShipImpact(float speed)
        {
            if (!_running || _parking.HoldsShip || _shipLost || speed <= _safeImpactSpeed) return;
            float excess = speed - _safeImpactSpeed;
            float armor = Contract.HasGear(RecoveryContract.Gear.Armor) ? 0.7f : 1f;
            float damage = excess * excess * _impactDamage * armor;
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
            Cargo.EnterShip();
            Fuel = Hull = _oxygen = 100;
            SitAtHelm();
            _cameraVelocity = Vector2.zero;
            _camera.transform.position = new Vector3(_ship.position.x, _ship.position.y, -10);
            _cameraAngle = _ship.rotation;
            Notify("Аварийный возврат. Груз ранца и трюма потерян");
            SaveRun();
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
