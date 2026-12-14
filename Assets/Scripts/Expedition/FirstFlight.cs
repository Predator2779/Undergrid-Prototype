using System.Collections.Generic;
using Grid;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Undergrid.Expedition
{
    /// <summary>Переключает управление кораблём и старателем и связывает рейс с объектами сцены.</summary>
    public sealed class FirstFlight : MonoBehaviour
    {
        [SerializeField] private Rigidbody2D _ship;
        [SerializeField] private Rigidbody2D _miner;
        [SerializeField] private Transform _station;
        [SerializeField] private Camera _camera;
        [SerializeField] private OreField _field;
        [SerializeField, Min(1), Tooltip("Объём ранца в единицах руды")] private int _packSize = 4;
        [SerializeField, Min(1), Tooltip("Объём трюма в единицах руды")] private int _holdSize = 12;
        [SerializeField, Min(1), Tooltip("Дальность добычи в мировых единицах")] private float _reach = 2.2f;
        [SerializeField, Min(1), Tooltip("Скорость перевозчика в единицах в секунду")] private float _shipSpeed = 5f;
        [SerializeField, Min(1), Tooltip("Скорость старателя в единицах в секунду")] private float _minerSpeed = 3.8f;

        private const float BoardRadius = 2f;
        private const float ChargePerSecond = 2f;
        private const float FuelPerSecond = 1.6f;
        [SerializeField, Min(1), Tooltip("Скорость разворота в градусах в секунду")]
        private float _turnSpeed = 115f;
        [SerializeField, Min(1), Tooltip("Максимальная масса груза на тросе, т")] private float _towCapacity = 12f;
        [SerializeField, Min(1), Tooltip("Дальность захвата тросом, м")] private float _towRange = 5f;
        [SerializeField, Tooltip("Материал линии троса")] private Material _cableMaterial;
        [SerializeField, Min(1), Tooltip("Дальность наведения сканера, м")] private float _scanReach = 7f;
        [SerializeField, Min(1), Tooltip("Радиус раскрытия сканера, м")] private float _scanRadius = 3.2f;
        [SerializeField, Min(2), Tooltip("Время раскрытия сканером, с")] private float _scanDuration = 5f;
        private TowCable _cable;
        private ProspectorMotor _motor;
        private bool _land;
        private bool _boost;
        private bool _aiming;
        private Vector2 _cameraVelocity;
        private float _zoomVelocity;
        private float _zoom;
        private float _cameraAngle;
        private float _cameraAngleVelocity;
        private FlightEffects _effects;
        [SerializeField, Range(0, 40), Tooltip("Мёртвая зона поворота на поверхности, градусы")]
        private float _surfaceTolerance = 16f;
        [SerializeField, Min(0.1f), Tooltip("Ускорение перевозчика, м/с²")]
        private float _shipAcceleration = 3.2f;
        [SerializeField, Min(0.5f), Tooltip("Ближний полудиапазон камеры в метрах")]
        private float _nearZoom = 2.6f;
        [SerializeField, Min(1), Tooltip("Дальний полудиапазон камеры в метрах")]
        private float _farZoom = 12f;
        [SerializeField, Min(0.03f), Tooltip("Время сглаживания камеры, с")]
        private float _cameraDamping = 0.22f;
        [SerializeField, Min(0.2f), Tooltip("Дальность подбора руды, м")]
        private float _pickupRadius = 1.25f;
        private RockCell _target;
        private RockCell _aimCell;
        private StationPort _port;
        private Vector2 _rotationTarget;
        private Vector3 _lastPointer;
        private bool _docked;
        private bool _canDock;
        private bool _canLandMiner;
        internal StationPort Port => _port;
        internal bool Docked => _docked;
        internal Vector2 StationOffset => _camera.transform.InverseTransformDirection(_port.Dock - Pilot.position);
        internal Vector2 DockOffset => _camera.transform.InverseTransformDirection(_port.Terminal - Pilot.position);
        internal Vector2 RockOffset => _camera.transform.InverseTransformDirection(_field.NearestRock(Pilot.position) - Pilot.position);
        private Vector2 _direction;
        private float _digTime;
        private float _noticeUntil;
        private string _notice;

        public Sortie Cargo { get; private set; }
        public float Fuel { get; private set; } = 100;
        public float Progress { get; private set; }
        public bool AtStation => _docked;
        public bool NearShip => Vector2.Distance(_ship.position, _miner.position) <= BoardRadius;
        public Asteroid Tow => _cable.Load;
        public bool Returning => Cargo.HoldCount > 0 || Depleted || Tow;
        public bool TowInPort => Tow && Vector2.Distance(Tow.Body.worldCenterOfMass, _port.Dock) <= 6.5f;
        public bool HasFragments
        {
            get
            {
                foreach (Asteroid body in _field.Bodies)
                    if (body.IsFragment) return true;
                return false;
            }
        }
        public Vector2 Destination
        {
            get
            {
                if (!Cargo.OnBoard) return _docked ? _port.Terminal : _ship.position;
                return Returning ? _port.Dock : _field.NearestRock(_ship.position);
            }
        }
        public Rigidbody2D Pilot => Cargo.OnBoard ? _ship : _miner;
        public string Notice => Time.time < _noticeUntil ? _notice : null;
        public bool Depleted => _field.RemainingOre == 0;
        public bool Walking => !Cargo.OnBoard && _motor.Walking;
        public Vector2 LocalDestination => _camera.transform.InverseTransformDirection(Destination - Pilot.position);

        private void Awake()
        {
            _port = new StationPort(_station, _field.gameObject.layer);
            Cargo = new Sortie(_packSize, _holdSize);
            _motor = new ProspectorMotor(_miner, _field);
            _cable = new TowCable(_ship, _field, _towRange, _towCapacity, _cableMaterial);
            _miner.gameObject.SetActive(false);
            _zoom = _camera.orthographicSize;
            _cameraAngle = _camera.transform.eulerAngles.z;
            _effects = new FlightEffects(transform, _miner, _cableMaterial);
            _ship.interpolation = _miner.interpolation = RigidbodyInterpolation2D.Interpolate;
            LandShip(false);
        }

        private void Update()
        {
            if (_port.IsOpen)
            {
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.F)) _port.IsOpen = false;
                return;
            }
            if (Input.GetKeyDown(KeyCode.R))
            {
                SceneManager.LoadScene(gameObject.scene.name);
                return;
            }

            Vector2 direction = new Vector2(
                Axis(KeyCode.D, KeyCode.A), Axis(KeyCode.W, KeyCode.S));
            Vector3 pointer = Input.mousePosition;
            Vector2 aim = _camera.ScreenToWorldPoint(pointer);
            bool aiming = Input.GetMouseButton(1);
            // Удерживаем последнюю мировую цель, пока курсор неподвижен. Поворот камеры сам не сдвигает цель.
            if (aiming && (!_aiming || (pointer - _lastPointer).sqrMagnitude >= 1))
            {
                _rotationTarget = aim;
                _lastPointer = pointer;
            }
            _aiming = aiming;
            _land = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            _boost = Input.GetKey(KeyCode.Space);
            _canDock = Cargo.OnBoard && !_docked && _port.CanLand(_ship);
            _canLandMiner = !Cargo.OnBoard && !Walking &&
                Physics2D.OverlapCircle(_miner.position, 0.36f, _field.RockMask);
            if (Cargo.OnBoard && _docked && Input.GetKeyDown(KeyCode.Space)) LiftShip();
            else if (_canDock && _land) LandShip(true);
            _port.UpdateLight(_canDock, _docked);
            _zoom = Mathf.Clamp(_zoom - Input.mouseScrollDelta.y * 0.85f, _nearZoom, Mathf.Max(_nearZoom, _farZoom));
            if (!Cargo.OnBoard)
                _miner.GetComponent<SpriteRenderer>().flipX = _miner.transform.InverseTransformPoint(aim).x < 0;
            if (Input.GetKeyDown(KeyCode.T)) ToggleTow(aim);
            if (Input.GetKeyDown(KeyCode.C))
            {
                bool scanned = _field.TryScan(Pilot.position, aim, _scanReach, _scanRadius, _scanDuration);
                if (scanned) _effects.Pulse(Pilot.position, FlightEffects.ScanColor, 0.85f);
                Notify(scanned ? $"Сканирование · {_scanDuration:0.#} с" : "Наведите сканер на астероид поблизости");
            }
            Step(direction, aim, Input.GetKeyDown(KeyCode.F), Input.GetMouseButton(0), Time.deltaTime);
            _effects.Collect(Cargo, _pickupRadius);
        }

        private static int Axis(KeyCode positive, KeyCode negative) =>
            (Input.GetKey(positive) ? 1 : 0) - (Input.GetKey(negative) ? 1 : 0);

        /// <summary>Применяет намерение игрока за кадр. Посадка и выход прерывают добычу.</summary>
        /// <param name="direction">Направление движения в плоскости сектора.</param>
        /// <param name="aim">Точка прицеливания в мировых координатах.</param>
        /// <param name="interact">Однократное нажатие действия.</param>
        /// <param name="dig">Удержание инструмента.</param>
        /// <param name="seconds">Длительность кадра в секундах.</param>
        public void Step(Vector2 direction, Vector2 aim, bool interact, bool dig, float seconds)
        {
            _direction = Vector2.ClampMagnitude(direction, 1);
            if (interact)
            {
                Interact();
                return;
            }

            if (Cargo.OnBoard)
            {
                UpdateFuel(seconds);
                return;
            }

            if (_boost || !Walking)
                Cargo.UseThruster((_boost ? 1.8f : _direction.magnitude) * seconds * ChargePerSecond);
            _aimCell = _field.Locate(_miner.position, aim, _reach);
            Mine(dig ? _aimCell : null, seconds);
            if (Cargo.Charge <= 0) Board("Ранец разряжен. Автовозврат на борт");
        }

        /// <summary>Захватывает первое доступное тело на луче или освобождает текущую глыбу.</summary>
        /// <param name="aim">Точка под курсором в мировых координатах.</param>
        public void ToggleTow(Vector2 aim)
        {
            if (!Cargo.OnBoard) return;
            Asteroid previous = Tow;
            Notify(_cable.Toggle(aim));
            if (Tow != previous)
                _effects.Pulse(Tow ? Tow.Body.worldCenterOfMass : _ship.position, FlightEffects.ScanColor, 0.8f);
        }

        private void UpdateFuel(float seconds)
        {
            if (AtStation)
            {
                Fuel = 100;
                return;
            }

            float cost = FuelPerSecond * (1 + _cable.LoadRatio);
            Fuel = Mathf.Max(0, Fuel - _direction.magnitude * seconds * cost);
            if (Fuel > 0) return;
            _cable.Release();
            LandShip(false);
            Fuel = 100;
            Notify("Аварийная буксировка на станцию");
        }

        private void FixedUpdate()
        {
            _cable.Winch();
            float speed = _shipSpeed / (1 + 0.6f * _cable.LoadRatio);
            Vector2 flightInput = Pilot.transform.TransformDirection(_direction);
            Vector2 shipVelocity = Cargo.OnBoard ? flightInput * speed : Vector2.zero;
            float steer = Cargo.OnBoard && !_docked && _aiming
                ? ProspectorMotor.TurnTo(_ship, _rotationTarget, _turnSpeed, Vector2.right) : 0;
            if (!_docked)
            {
                Vector2 drive = ProspectorMotor.Steer(_ship, shipVelocity, _field.GravityAt(_ship.position),
                    _shipAcceleration / (1 + _cable.LoadRatio), _field.SectorRadius);
                _effects.Exhaust(_ship, drive, steer, true);
            }
            if (Cargo.OnBoard) return;

            float previousAngle = _miner.rotation;
            bool walking = _motor.Walking;
            _motor.Move(walking ? _direction : flightInput, _land, _boost, _aiming, _rotationTarget,
                _minerSpeed, _turnSpeed, _surfaceTolerance);
            if (walking != _motor.Walking)
                _effects.Pulse(_miner.position, FlightEffects.ScanColor, 0.42f);
            float turn = !_motor.Walking && _aiming ? Mathf.DeltaAngle(previousAngle, _miner.rotation) : 0;
            _effects.Exhaust(_miner, _motor.Thrust, turn, false);
        }

        private void LateUpdate()
        {
            _cable.Draw();
            _cameraAngle = Mathf.SmoothDampAngle(_cameraAngle, Pilot.rotation,
                ref _cameraAngleVelocity, _cameraDamping * 1.5f);
            _camera.transform.rotation = Quaternion.Euler(0, 0, _cameraAngle);
            _camera.orthographicSize = Mathf.SmoothDamp(_camera.orthographicSize, _zoom,
                ref _zoomVelocity, _cameraDamping);
            Vector2 center = Vector2.SmoothDamp(_camera.transform.position, Pilot.transform.position,
                ref _cameraVelocity, _cameraDamping);
            _camera.transform.position = new Vector3(center.x, center.y, -10);
            Vector2 aim = _camera.ScreenToWorldPoint(Input.mousePosition);
            _effects.Aim(!Cargo.OnBoard && !_port.IsOpen, _miner.transform.position, aim, _reach, _field.RockMask, _target, Progress);
        }

        internal string NearbyAction
        {
            get
            {
                if (Cargo.OnBoard)
                {
                    if (_docked) return Tow ? "F · Разгрузить трос" : "F · Выйти     Пробел · Взлететь";
                    return _canDock ? "Ctrl · Посадить корабль" : null;
                }
                if (_docked && _port.NearTerminal(_miner.position)) return "F · Терминал";
                if (NearShip) return "F · На борт";
                if (_canLandMiner) return "Ctrl · Приземлиться";
                if (_aimCell != null && _aimCell.Active) return "ЛКМ · Копать";
                return null;
            }
        }

        private void LandShip(bool feedback)
        {
            _docked = true;
            _ship.linearVelocity = Vector2.zero;
            _ship.angularVelocity = 0;
            _ship.bodyType = RigidbodyType2D.Kinematic;
            _ship.position = _port.Dock;
            _ship.rotation = 0;
            _ship.transform.SetPositionAndRotation(_port.Dock, Quaternion.identity);
            Fuel = 100;
            if (feedback) _effects.Pulse(_port.Dock, FlightEffects.ScanColor, 1.5f);
        }

        private void LiftShip()
        {
            _docked = false;
            _ship.bodyType = RigidbodyType2D.Dynamic;
            _ship.linearVelocity = Vector2.up * 1.4f;
        }

        private void Interact()
        {
            if (!Cargo.OnBoard)
            {
                if (_docked && _port.NearTerminal(_miner.position))
                {
                    CancelDig();
                    _port.IsOpen = true;
                    _direction = Vector2.zero;
                    _boost = _aiming = _land = false;
                }
                else if (NearShip) Board("Старатель на борту. Ранец заряжен");
                return;
            }

            if (Tow)
            {
                if (!_docked || !TowInPort)
                {
                    Notify("Посадите корабль и подтяните фрагмент к платформе");
                    return;
                }
                StoreFragment();
                return;
            }

            if (!TryFindExit(out Vector2 exit))
            {
                Notify("Выход перекрыт. Сместите корабль");
                return;
            }

            if (!Cargo.TryLeave(_docked))
            {
                Notify("Трюм полон. Вернитесь на станцию");
                return;
            }

            _miner.gameObject.SetActive(true);
            _miner.transform.position = exit;
            _miner.position = exit;
            _motor.Reset();
            _miner.linearVelocity = _ship.GetPointVelocity(exit);
            Physics2D.SyncTransforms();
            if (_docked)
            {
                _miner.position = new Vector2(exit.x, _port.Dock.y - 0.90f);
                _miner.transform.position = _miner.position;
                Physics2D.SyncTransforms();
                _motor.Move(Vector2.zero, true, false, false, Vector2.zero, _minerSpeed, _turnSpeed, _surfaceTolerance);
            }
            _effects.Pulse(exit, FlightEffects.ScanColor, 0.55f);
            _noticeUntil = 0;
        }

        private bool TryFindExit(out Vector2 exit)
        {
            var hull = _ship.GetComponent<CircleCollider2D>();
            float clearance = hull.radius * Mathf.Abs(_ship.transform.lossyScale.x) + 0.32f;
            Vector2 center = _ship.transform.TransformPoint(hull.offset);
            for (int i = 0; i < 8; i++)
            {
                Vector2 side = _docked ? Vector2.left : Vector2.up;
                Vector2 normal = Quaternion.Euler(0, 0, _ship.rotation + i * 45f) * side;
                exit = center + normal * clearance;
                if (!Physics2D.OverlapCircle(exit, 0.27f, _field.RockMask)) return true;
            }

            exit = default;
            return false;
        }

        private void StoreFragment()
        {
            Asteroid delivered = Tow;
            var shipment = new Dictionary<CargoKind, int>();
            foreach (RockCell cell in delivered.Cells.Values)
            {
                if (cell.Material.Value <= 0) continue;
                CargoKind kind = CargoType(cell.Material);
                shipment.TryGetValue(kind, out int count);
                shipment[kind] = count + 1;
            }

            if (!Cargo.StoreRecovered(shipment))
            {
                Notify("На складе нет места для всей глыбы");
                return;
            }

            _cable.Release();
            _field.RemoveBody(delivered);
            _effects.Pulse(_port.Dock, FlightEffects.SaleColor, 1.5f);
            Notify("Руда с глыбы на складе. Продажа у терминала");
        }

        private static CargoKind CargoType(ElementDefinition material) => new(material.Id, material.Id.ToLowerInvariant() switch
        {
            "copper" => "Медь",
            "silver" => "Серебро",
            "amethyst" => "Аметист",
            _ => material.Id
        }, material.Value);

        private void Board(string message)
        {
            CancelDig();
            Cargo.Board();
            _effects.Pulse(_ship.position, FlightEffects.ScanColor, 0.8f);
            _miner.gameObject.SetActive(false);
            Notify(message);
        }

        private void Mine(RockCell cell, float seconds)
        {
            if (cell != _target) CancelDig();
            if (cell == null || !cell.Active) return;

            var material = cell.Material;
            if (!Cargo.CanMine(material.Value, material.EnergyCost))
            {
                CancelDig();
                Notify("Вернитесь за разгрузкой или зарядом");
                return;
            }

            _target = cell;
            _digTime += seconds;
            Progress = Mathf.Clamp01(_digTime / Mathf.Max(0.01f, material.DigTime));
            if (Progress < 1) return;
            int bodyCount = _field.Bodies.Count;
            Vector2 center = cell.Owner.WorldCenter(cell);
            var body = cell.Owner.Body;
            Vector2 drift = body.GetPointVelocity(center);
            var sprite = cell.Material.Sprite;
            Vector3 scale = Vector3.one * cell.Owner.CellScale;
            if (_field.TryExtract(cell, Cargo))
            {
                Color tint = _field.OreTint(material);
                if (material.Value > 0)
                    _effects.Drop(sprite, tint, scale, center, drift, _miner.position, CargoType(material));
                bool split = _field.Bodies.Count > bodyCount;
                float size = split ? 0.95f : 0.36f;
                _effects.Burst(center, tint, size);
                if (split) Notify("Раскол! Вернитесь на борт и зацепите обломок клавишей T");
            }
            CancelDig();
        }

        private void CancelDig()
        {
            _target = null;
            _digTime = 0;
            Progress = 0;
        }

        private void OnDisable()
        {
            _cable?.Release();
            CancelDig();
            _direction = Vector2.zero;
            if (Cargo != null && Pilot) Pilot.linearVelocity = Vector2.zero;
        }

        private void OnDestroy() => _port?.Release();

        private void Notify(string message)
        {
            _notice = message;
            _noticeUntil = Time.time + 2.5f;
        }
    }
}
