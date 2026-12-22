using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Переключает управление кораблём и старателем и связывает рейс с объектами сцены.</summary>
    public sealed partial class FirstFlight : MonoBehaviour
    {
        [SerializeField] private Rigidbody2D _ship;
        [SerializeField] private Rigidbody2D _miner;
        [SerializeField] private Transform _station;
        [SerializeField] private Camera _camera;
        [SerializeField] private OreField _field;
        [SerializeField, Min(1), Tooltip("Объём ранца в единицах руды")] private int _packSize = 10;
        [SerializeField, Min(1), Tooltip("Объём трюма в единицах руды")] private int _holdSize = 50;
        [SerializeField, Min(1), Tooltip("Дальность добычи в мировых единицах")] private float _reach = 2.2f;
        [SerializeField, Min(1), Tooltip("Скорость перевозчика в единицах в секунду")] private float _shipSpeed = 5f;
        [SerializeField, Min(1), Tooltip("Скорость старателя в единицах в секунду")] private float _minerSpeed = 3.8f;

        [SerializeField, Tooltip("Спрайт бокового разреза перевозчика")] private Sprite _carrierCutaway;
        [SerializeField, Min(0.5f), Tooltip("Масштаб камеры внутри корабля")] private float _cabinZoom = 4.2f;
        private CarrierInterior _cabin;
        private bool IsPiloting => Cargo.OnBoard && !_cabin.IsOpen;
        internal bool InsideStation => _port.Inside;
        internal bool Climbing => _climbing;
        internal bool MenuOpen => _runMenu.IsOpen;
        internal Vector2? RecoveryBeacon => Tow && !Tow.IsContractSample ? _port.RecoveryBay : null;
        internal bool InsideCarrier => _cabin.IsOpen;
        internal CarrierInterior.Spot ActiveCarrierSpot => _cabin.Nearby;
        internal Vector2 StationDoor => _port.Entrance;
        internal Vector2 StationLadder => _port.InteriorLadder;
        internal Vector2 StationConsole => _port.InteriorTerminal;
        internal bool CanUseStationConsole => _port.AtConsole;
        internal bool AtInteriorLadder => _port.AtLadder;
        internal bool NearStationDoor => _port.NearEntrance(_miner.position);
        internal Vector3 MarkerScreenPoint(Vector2 point) => _camera.WorldToScreenPoint(point);
        internal Vector2 CarrierMarker(CarrierInterior.Spot spot) => _cabin.Marker(spot);
        internal Vector2 CarrierHatch(CarrierInterior.Hatch hatch) => _cabin.Outside(hatch);
        internal bool ActiveHatch(CarrierInterior.Hatch hatch) =>
            _cabin.TryFindEntry(_miner.position, out var nearbyHatch) && nearbyHatch == hatch;
        private const float ChargePerSecond = 2f;
        private const float FuelPerSecond = 0.31f;
        [SerializeField, Min(1), Tooltip("Скорость разворота в градусах в секунду")]
        private float _turnSpeed = 115f;
        [SerializeField, Min(0.1f), Tooltip("Время разгона до скорости поворота корабля, с")]
        private float _shipTurnTime = 0.32f;
        [SerializeField, Min(1), Tooltip("Максимальная масса груза на тросе, т")] private float _towCapacity = 12f;
        [SerializeField, Min(1), Tooltip("Максимальная масса на усиленном тросе, т")]
        private float _reinforcedTowCapacity = 36f;
        [SerializeField, Min(1), Tooltip("Цена усиленного троса, кредиты")] private int _reinforcementPrice = 95;
        [SerializeField, Min(1), Tooltip("Выплата за целый образец К-17, кредиты")] private int _sampleReward = 210;
        [SerializeField, Min(1), Tooltip("Дальность захвата тросом, м")] private float _towRange = 5f;
        [SerializeField, Tooltip("Материал линии троса")] private Material _cableMaterial;
        [SerializeField, Min(1), Tooltip("Дальность наведения сканера, м")] private float _scanReach = 7f;
        [SerializeField, Min(1), Tooltip("Радиус раскрытия сканера, м")] private float _scanRadius = 3.2f;
        [SerializeField, Min(2), Tooltip("Время раскрытия сканером, с")] private float _scanDuration = 5f;
        private TowCable _cable;
        private ProspectorMotor _motor;
        private bool _land;
        private bool _boost;
        private bool _jumpPressed, _jumpHeld;
        private ShipParking _parking;
        private RaycastHit2D _landingSurface;
        private float _turnInput;
        private float _oxygen = 100;
        private float _shipTurnRate;
        private Vector2 _carrierThrust;
        private SpriteRenderer _shipSprite;
        private CarrierThrusters _carrierThrusters;
        private ProspectorPose _pose;
        private string _pickup;
        private float _pickupUntil;
        internal string HoverLabel { get; private set; }
        internal string PickupLabel => Time.time < _pickupUntil ? _pickup : null;
        internal float Oxygen => _oxygen;
        internal bool HasAir => Cargo.OnBoard || InsideStation || _climbing || _port.IsBreathable(_miner.position);
        private Vector2 _cameraVelocity;
        private Vector2 _lastMiningKick;
        [SerializeField, Range(0, 1.5f), Tooltip("Сила короткого смещения камеры при разрушении породы")]
        private float _miningKick = 0.8f;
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
        private float _farZoom = 36f;
        [SerializeField, Min(0.5f), Tooltip("Масштаб камеры при посадке за штурвал")]
        private float _shipDefaultZoom = 12f;
        [SerializeField, Min(0.5f), Tooltip("Масштаб камеры при выходе из корабля")]
        private float _minerDefaultZoom = 3.2f;
        [SerializeField, Min(1), Tooltip("Запас кислорода вне базы в секундах")]
        private float _oxygenSeconds = 120f;
        [SerializeField, Min(0.03f), Tooltip("Время сглаживания камеры, с")]
        private float _cameraDamping = 0.22f;
        [SerializeField, Min(0.2f), Tooltip("Дальность подбора руды, м")]
        private float _pickupRadius = 0.43f;
        [SerializeField, Min(0.1f), Tooltip("Дальность захвата опоры от края корпуса, м")]
        private float _parkingReach = 2.8f;
        private RockCell _target;
        private RockCell _aimCell;
        private Vector2 _toolContact;
        private StationPort _port;
        [SerializeField, Tooltip("Шейдер света фонарей")] private Shader _beamShader;
        private ExpeditionLamps _lamps;
        private bool _lampsOn = true;
        private bool _canDock;
        private bool _canLandMiner;
        internal StationPort Port => _port;
        internal bool Docked => _parking.AtStation;
        internal Vector2 StationBeacon => _port.Dock;
        internal Vector2? CarrierBeacon => !Cargo.OnBoard && !InsideStation && !_climbing ? _ship.position : null;
        internal Vector3 BeaconViewport(Vector2 target) => _camera.WorldToViewportPoint(target);
        private Vector2 _direction;
        private float _digTime;
        private float _nextToolHit;
        private float _noticeUntil;
        private string _notice;

        public Sortie Cargo { get; private set; }
        internal RecoveryContract Contract { get; private set; }
        internal Vector2? SampleBeacon => JobTracked(SampleJobBit) && !Contract.Completed && _field.ContractSample && _cable.Load != _field.ContractSample
            ? _field.PositionOf(_field.ContractSample)
            : null;
        internal string ContractObjective
        {
            get
            {
                if (Contract.Completed) return $"Контракт закрыт · +{Contract.Reward} кр.";
                if (Tow && Tow.IsContractSample) return "К-17 на тросе · доставьте и сдайте на платформе";
                if (Contract.Reinforced) return "К-17 · зацепите образец по метке у края экрана";
                if (Cargo.Credits >= Contract.UpgradePrice) return "К-17 · купите усиленный трос в терминале";
                return $"К-17 · продайте руду и заработайте {Contract.UpgradePrice} кр.";
            }
        }
        public float Fuel { get; private set; } = 100;
        public float Progress { get; private set; }
        public bool AtStation => _parking.AtStation;
        public bool NearShip => !Cargo.OnBoard && !InsideStation && _cabin.TryFindEntry(_miner.position, out _);
        public Asteroid Tow => _cable.Load;
        public bool Returning => Cargo.HoldCount > 0 || Depleted || Tow;
        public bool TowInPort => Tow && Vector2.Distance(Tow.Body.worldCenterOfMass, _ship.position) <= 6.5f;
        public bool HasFragments
        {
            get
            {
                foreach (Asteroid body in _field.Bodies)
                    if (body.IsFragment) return true;
                return _field.HasStoredFragment();
            }
        }
        public Vector2 Destination
        {
            get
            {
                if (!Cargo.OnBoard) return _parking.AtStation ? _port.Terminal : _ship.position;
                return Returning ? _port.Dock : _field.NearestRock(_ship.position);
            }
        }
        public Rigidbody2D Pilot => IsPiloting ? _ship : _miner;
        public string Notice => Time.time < _noticeUntil ? _notice : null;
        public bool Depleted => _field.RemainingOre == 0;
        public bool Walking => InsideStation || !Cargo.OnBoard && _motor.Walking;
        public Vector2 LocalDestination => _camera.transform.InverseTransformDirection(Destination - Pilot.position);

#if UNITY_WEBGL && !UNITY_EDITOR
        private float _previousMaximumDeltaTime;

        private void OnEnable()
        {
            _previousMaximumDeltaTime = Time.maximumDeltaTime;
            // Один медленный кадр не должен запускать длинную серию догоняющих шагов Physics2D.
            Time.maximumDeltaTime = Mathf.Min(_previousMaximumDeltaTime, Time.fixedDeltaTime * 3);
        }
#endif

        private void Awake()
        {
            _runMenu = new RunMenu(transform, SaveRun);
            _port = new StationPort(_station, _field.gameObject.layer, OnTerminalOperation);
            _field.SetCollisionActors(_ship.GetComponent<Collider2D>(), _miner.GetComponent<Collider2D>(), _port.Platform);
            Cargo = new Sortie(_packSize, _holdSize, Sortie.ExpeditionWarehouse);
            Contract = new RecoveryContract(_reinforcementPrice, _sampleReward);
            _motor = new ProspectorMotor(_miner, _field);
            _cable = new TowCable(_ship, _field, _towRange, _towCapacity,
                _reinforcedTowCapacity, Contract, _cableMaterial);
            _miner.gameObject.SetActive(false);
            _parking = new ShipParking(_ship, _port.Support, _field.RockMask, _parkingReach);
            _shipSprite = _ship.GetComponent<SpriteRenderer>();
            _carrierThrusters = _ship.GetComponent<CarrierThrusters>();
            _ship.gameObject.AddComponent<ShipCollision>().Initialize(OnShipImpact);
            _cabin = new CarrierInterior(_ship, _miner, _shipSprite, _carrierCutaway, _field.RockMask);
            _pose = new ProspectorPose(_miner.GetComponent<SpriteRenderer>());
            SetViewZoom(_shipDefaultZoom);
            _camera.orthographicSize = _zoom;
            _cameraAngle = _camera.transform.eulerAngles.z;
            _effects = new FlightEffects(transform, _miner, _cableMaterial);
            _ship.interpolation = _miner.interpolation = RigidbodyInterpolation2D.Interpolate;
            _parking.ParkAtStation(_port.Dock);
            _sky = new ParallaxSky(transform, _starTile, _skyShader);
            _lamps = new ExpeditionLamps(transform, _beamShader, _field.RockMask);
            if (_ambient)
            {
                _music = gameObject.AddComponent<AudioSource>();
                _music.clip = _ambient;
                _music.volume = RunMenu.Music;
                _music.loop = true;
                _music.Play();
            }
        }

        private void Update()
        {
            AdvanceRecoverySave(false);
            if (!_running) return;
            if (_field.WaitingForSurface)
            {
                _field.PumpRegions();
                return;
            }
            if (_music) _music.volume = RunMenu.Music;
            if (Time.time >= _nextSimulation)
            {
                _field.ObserveViewport(_camera, Pilot.linearVelocity, _ship.linearVelocity,
                    _shipAcceleration, _port.RecoveryBay, ReceiverOnline);
                _field.SetSimulationOrigin(Pilot.position, _ship.position);
                _effects.UpdateDropInterest(_camera, Pilot.position, _ship.position, _field.SectorRadius);
                _nextSimulation = Time.time + 0.15f;
                ReceiveLooseCargo();
                RefreshCampaignSite();
            }
            if (!MenuOpen && !_port.IsOpen) _field.PumpRegions();
            if (_field.WaitingForSurface) return;
            UpdateAssignments();
            UpdateCampaignDiscovery();
            if (_port.IsOpen)
            {
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.F)) _port.IsOpen = false;
                return;
            }
            if (Input.GetKeyDown(KeyCode.J))
            {
                OpenJournal();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                ResetIntent();
                _runMenu.Escape();
                return;
            }
            if (MenuOpen) return;
            if (Input.GetKeyDown(KeyCode.L)) _lampsOn = !_lampsOn;

            UpdateZoom(Input.mouseScrollDelta.y);
            Vector2 direction = new Vector2(
                Axis(KeyCode.D, KeyCode.A), Axis(KeyCode.W, KeyCode.S));
            if (InsideCarrier || InsideStation || _climbing)
            {
                _port.UpdateLight(false, _parking.AtStation);
                bool interact = Input.GetKeyDown(KeyCode.F) || _climbing && Input.GetKeyDown(KeyCode.Space);
                Step(direction, Vector2.zero, interact, false, Time.deltaTime);
                return;
            }

            Vector3 pointer = Input.mousePosition;
            Vector2 aim = _camera.ScreenToWorldPoint(pointer);
            _turnInput = Axis(KeyCode.Q, KeyCode.E);
            _land = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            _boost = Input.GetKey(KeyCode.LeftShift);
            _jumpHeld = !Cargo.OnBoard && Input.GetKey(KeyCode.Space);
            _jumpPressed |= !Cargo.OnBoard && Input.GetKeyDown(KeyCode.Space);
            if (!Cargo.OnBoard && Cargo.Charge <= 0 && !_emergencyUsed && _motor.Walking &&
                Input.GetKeyDown(KeyCode.Space))
                _emergencyPulse = true;
            _canDock = IsPiloting && !_parking.HoldsShip && _parking.TryFindSurface(out _landingSurface) &&
                (!Tow || _landingSurface.rigidbody != Tow.Body);
            _canLandMiner = !Cargo.OnBoard && !Walking &&
                Physics2D.OverlapCircle(_miner.position, 0.36f, _field.RockMask);
            if (IsPiloting && _parking.HoldsShip && Input.GetKeyDown(KeyCode.Space)) _parking.Lift();
            else if (_canDock && _land && !_boost)
            {
                _parking.Park(_landingSurface);
            }
            _port.UpdateLight((_canDock || _parking.IsLanding) && _landingSurface.rigidbody == _port.Support, _parking.AtStation);
            _pose.Flip = _miner.transform.InverseTransformPoint(aim).x < 0;
            if (!Cargo.OnBoard) SelectMiningTool();
            if (IsPiloting && direction.x != 0) _shipSprite.flipX = direction.x < 0;
            if (Input.GetKeyDown(KeyCode.T)) ToggleTow(aim);
            if (Input.GetKeyDown(KeyCode.G) && IsPiloting && Tow) UnloadTow();
            if (Input.GetKeyDown(KeyCode.C)) Scan(aim);
            Step(direction, aim, Input.GetKeyDown(KeyCode.F), Input.GetMouseButton(0), Time.deltaTime);
            string picked = _effects.Collect(Cargo,
                _pickupRadius * (1f + Contract.Bonus(RecoveryContract.Gear.Magnet, 0.65f, 0.12f)));
            if (picked != null)
            {
                _pickup = picked;
                _pickupUntil = Time.time + 2.4f;
            }
        }

        private void OpenJournal()
        {
            ResetIntent();
            _runMenu.ShowJournal(JournalEntries);
        }

        private void Scan(Vector2 aim)
        {
            float strength = 1f + Contract.Bonus(RecoveryContract.Gear.Scanner, 0.17f, 0.08f);
            float duration = _scanDuration * strength;
            Asteroid scanned = _field.TryScan(Pilot.position, aim, _scanReach * strength, _scanRadius * strength, duration);
            if (!scanned)
            {
                Notify("Наведите сканер на астероид поблизости");
                return;
            }
            _effects.Pulse(Pilot.position, FlightEffects.ScanColor, 0.85f);
            _effects.Play(FlightSounds.Cue.Scan);
            Notify($"Сканирование · {duration:0.#} с");
            RecordCrystalSurvey(scanned);
            if (scanned.CampaignSite == OreField.CrystalSite && !_campaign.Surveyed && _campaign.Current == SectorSilence.Chapter.Radar)
            {
                _campaign.Survey();
                Notify("Кристаллоид разведан. Добывайте серебро и аметист");
                SaveRun();
            }
        }

        private void OnTerminalOperation()
        {
            _effects.Play(FlightSounds.Cue.Pickup);
            UpdateAssignments();
        }

        private void UpdateZoom(float scroll)
        {
            if (scroll != 0) SetViewZoom(_zoom * Mathf.Exp(-scroll * 0.13f));
        }

        private void SetViewZoom(float distance) =>
            _zoom = Mathf.Clamp(distance, _nearZoom, Mathf.Max(_nearZoom, _farZoom));

        private void UpdateHover(Vector2 point)
        {
            HoverLabel = null;
            if (InsideCarrier || InsideStation || _climbing) return;
            float pointerReach = Mathf.Max(0.085f, 14f * _camera.orthographicSize / Screen.height);
            HoverLabel = _effects.NameAt(point, pointerReach);
            if (HoverLabel != null) return;
            if (_ship.GetComponent<Collider2D>().OverlapPoint(point))
            {
                HoverLabel = "Перевозчик";
                return;
            }

            RockCell target = _field.CellUnderPointer(point);
            if (target == null || !target.Active)
            {
                HoverLabel = _port.NameAt(point);
                return;
            }
            HoverLabel = target.Owner.IsContractSample ? target.Owner.DisplayName : target.Owner.Survey.IsVisible(target.Center)
                ? _field.CargoType(target.Material).Name : target.Owner.DisplayName;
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
            if (_climbing)
            {
                if (interact) LeaveLadder();
                else Climb(_direction.y, seconds);
                return;
            }
            if (interact)
            {
                Interact();
                return;
            }

            if (InsideStation)
            {
                if (_direction.x != 0) _pose.Flip = _direction.x < 0;
                _port.Walk(_direction, seconds);
                PlaceMiner(_port.DeckPosition, 0);
                return;
            }

            if (InsideCarrier)
            {
                if (Mathf.Abs(_direction.x) > 0.01f) _pose.Flip = _direction.x < 0;
                _cabin.Walk(_direction.x, seconds);
                return;
            }

            if (IsPiloting)
            {
                UpdateFuel(seconds);
                return;
            }

            _oxygen = HasAir ? 100f : Mathf.Max(0, _oxygen - 100f * seconds / (_oxygenSeconds * (1f + Contract.Bonus(RecoveryContract.Gear.Air, 0.65f, 0.09f))));
            if (_oxygen <= 0)
            {
                Die();
                return;
            }
            _aimCell = _field.Locate(_miner.position, aim, _reach * ToolReach, out _toolContact);
            Mine(dig ? _aimCell : null, seconds);

        }

        /// <summary>Захватывает первое доступное тело на луче или освобождает текущую глыбу.</summary>
        /// <param name="aim">Точка под курсором в мировых координатах.</param>
        public void ToggleTow(Vector2 aim)
        {
            if (!IsPiloting) return;
            if (Tow)
            {
                ReleaseTow();
                return;
            }
            Notify(_cable.Toggle(aim));
            if (!Tow) return;
            if (Tow.CampaignSite == OreField.SignalSite)
            {
                _cable.Release();
                Notify("Источник сигнала нужно обследовать с ранцем");
                return;
            }
            if (Tow.IsContractSample && (!ReceiverOnline || !JobAccepted(SampleJobBit)))
            {
                _cable.Release();
                Notify("Возьмите контракт К-17 в терминале станции");
                return;
            }
            _effects.Pulse(Tow.Body.worldCenterOfMass, FlightEffects.ScanColor, 0.8f);
            _effects.Play(FlightSounds.Cue.Lock);
        }

        private void UpdateFuel(float seconds)
        {
            if (AtStation)
            {
                Fuel = 100;
                return;
            }

            if (_parking.HoldsShip) return;
            float cost = FuelPerSecond * (1f - Contract.Bonus(RecoveryContract.Gear.Fuel, 0.12f, 0.055f));
            Fuel = Mathf.Max(0, Fuel - (_boost ? 1.8f : _direction.magnitude) * seconds * cost);
            if (Fuel > 0) return;
            _cable.Release();
            _parking.ParkAtStation(_port.Dock);
            Fuel = 100;
            Notify("Аварийная буксировка на станцию");
        }

        private void FixedUpdate()
        {
            if (!_running) return;
#if UNITY_WEBGL && !UNITY_EDITOR && UNDERGRID_PERFORMANCE
            _performanceFixedSteps++;
#endif
            if (_shipLost) RecoverShip();
            if (WrapSector())
            {
                _nextSimulation = 0;
                _field.RefreshCollisionModes();
            }
            _cable.Winch();
            bool landing = _parking.IsLanding;
            _parking.Follow();
            _field.ProtectFlightContacts(Tow ? Tow.Body : null, _parking.Support);
            if (landing && _parking.IsParked)
            {
                _effects.Pulse(_ship.position, FlightEffects.ScanColor, 1.5f);
                _effects.Play(FlightSounds.Cue.Lock);
            }
            float turn = _turnInput * _turnSpeed * Time.fixedDeltaTime;
            float speed = _shipSpeed / (1 + 0.6f * _cable.LoadRatio);
            Vector2 flightInput = Pilot.transform.TransformDirection(_direction);
            bool steering = !_parking.HoldsShip && IsPiloting && Fuel > 0;
            if (!steering)
            {
                _shipTurnRate = 0;
                _carrierThrust = Vector2.zero;
            }
            if (steering)
            {
                bool boost = _boost;
                _shipTurnRate = Mathf.MoveTowards(_shipTurnRate, _turnInput * _turnSpeed,
                    Time.fixedDeltaTime * _turnSpeed / _shipTurnTime);
                if (_shipTurnRate != 0) _ship.MoveRotation(_ship.rotation + _shipTurnRate * Time.fixedDeltaTime);
                Vector2 gravity = _field.GravityAt(_ship.position, 0.5f);
                float acceleration = _shipAcceleration * (1f + Contract.Bonus(RecoveryContract.Gear.Drive, 0.35f, 0.085f))
                    / (1 + _cable.LoadRatio);
                Vector2 forward = (Vector2)_ship.transform.right * (_shipSprite.flipX ? -1 : 1);
                Vector2 drive = boost
                    ? ProspectorMotor.Accelerate(_ship, flightInput, forward, gravity, acceleration * 1.9f)
                    : ProspectorMotor.Steer(_ship, flightInput * speed, gravity, acceleration);
                _cable.AssistPull(drive);
                _carrierThrust = _ship.transform.InverseTransformDirection(drive);
            }
            else if (!_parking.HoldsShip)
                _ship.AddForce(_field.GravityAt(_ship.position, 0.5f) * _ship.mass);
            else if (_parking.AtStation && Hull < 100)
                Hull = Mathf.Min(100, Hull + 12f * Time.fixedDeltaTime);
            if (InsideStation) PlaceMiner(_port.DeckPosition, 0);
            if (_climbing) PlaceMiner(_port.LadderPosition(_ladderHeight), 0);
            if (Cargo.OnBoard || InsideStation || _climbing) return;

            bool walking = _motor.Walking;
            bool emergency = _emergencyPulse && walking;
            _emergencyUsed |= emergency;
            _emergencyPulse = false;
            bool powered = Cargo.Charge > 0;
            _motor.Move(walking ? _direction : flightInput, _land, _boost, turn, _minerSpeed, _surfaceTolerance,
                powered, emergency, _jumpPressed, _jumpHeld,
                1f + Contract.Bonus(RecoveryContract.Gear.Jetpack, 0.16f, 0.075f));
            _jumpPressed = false;
            if (powered && (_boost || !_motor.Walking && !_motor.IsHopping))
                Cargo.UseThruster((_boost ? 1.8f : _direction.magnitude) * Time.fixedDeltaTime * ChargePerSecond *
                    (1f - Contract.Bonus(RecoveryContract.Gear.Battery, 0.40f, 0.04f)));
            if (_motor.Walking && !walking) _effects.Play(FlightSounds.Cue.Lock);
            if (walking != _motor.Walking)
                _effects.Pulse(_miner.position, FlightEffects.ScanColor, 0.42f);
            _effects.Exhaust(_miner, _motor.Thrust, _motor.Walking ? 0 : turn, _boost);
        }

        private void LateUpdate()
        {
            _cable.Draw();
            if (!_running) return;
            _cabin.Draw();
            _carrierThrusters?.UpdateThrust(_carrierThrust, _shipTurnRate / _turnSpeed, _boost);
            if (MenuOpen)
            {
                _sky.Follow(_camera);
                Cursor.visible = true;
                return;
            }
            _cameraAngle = Mathf.SmoothDampAngle(_cameraAngle, Pilot.transform.eulerAngles.z,
                ref _cameraAngleVelocity, _cameraDamping * 1.15f);
            _camera.transform.rotation = Quaternion.Euler(0, 0, _cameraAngle);
            _camera.orthographicSize = Mathf.SmoothDamp(_camera.orthographicSize, _zoom,
                ref _zoomVelocity, _cameraDamping);
            Vector2 previous = (Vector2)_camera.transform.position - _lastMiningKick;
            Vector2 center = Vector2.SmoothDamp(previous, Pilot.transform.position, ref _cameraVelocity, _cameraDamping);
            _lastMiningKick = _effects.MiningKick * _miningKick;
            center += _lastMiningKick;
            _camera.transform.position = new Vector3(center.x, center.y, -10);
            _sky.Follow(_camera);
            Cursor.visible = Cargo.OnBoard || InsideStation || _climbing || _port.IsOpen;
            if (!IsPiloting)
                _pose.Draw(InsideCarrier || Walking || _climbing ? Vector2.zero : _miner.transform.InverseTransformDirection(_motor.Thrust));
            Vector2 aim = _camera.ScreenToWorldPoint(Input.mousePosition);
            UpdateHover(aim);
            _lamps.Draw(_lampsOn, _ship.transform, _shipSprite.flipX, _miner.transform,
                !Cargo.OnBoard && !InsideStation && !_climbing, aim);
            _effects.Aim(!Cargo.OnBoard && !InsideStation && !_climbing && !_port.IsOpen, _miner.transform.position, _toolContact, _target, Progress, _tool);
#if UNITY_WEBGL && !UNITY_EDITOR && UNDERGRID_PERFORMANCE
            ReportPerformanceFrame();
#endif
        }

        internal string NearbyAction
        {
            get
            {
                if (_climbing) return "W/S · По лестнице     F · Отпустить поручни";
                if (InsideStation)
                    return _port.AtDoor ? "S · Спуститься по лестнице     F · Выйти" :
                        _port.OnInteriorLadder ? "W/S · Подняться или спуститься" :
                        _port.AtConsole ? "F · Терминал станции" : _port.AtLadder ? "W · Подняться к двери" : "A/D · Идти по станции";
                if (InsideCarrier)
                    return _cabin.Nearby switch
                    {
                        CarrierInterior.Spot.Helm => "F · Сесть за штурвал",
                        CarrierInterior.Spot.Hold => "F · Открыть трюм",
                        CarrierInterior.Spot.FrontHatch => "F · Выйти через передний люк",
                        CarrierInterior.Spot.RearHatch => "F · Выйти через задний люк",
                        _ => "A/D · Идти по палубе"
                    };
                if (IsPiloting)
                {
                    if (_parking.IsLanding) return "Посадка · Пробел для отмены";
                    if (ReceiverOnline && Tow && Tow.IsContractSample && (_parking.AtStation && TowInPort || InRecoveryBay(Tow))) return "G · Сдать груз     F · Встать";
                    if (Tow && !Tow.IsContractSample && InRecoveryBay(Tow)) return "T · Отцепить груз в приёмке";
                    if (_parking.IsParked) return "F · Встать из кресла     Пробел · Взлететь";
                    return _canDock ? "Ctrl · Посадить корабль" : "F · Встать из кресла";
                }
                if (NearSource) return "F · Забрать источник";
                if (_port.NearLadder(_miner.position)) return "F · Взяться за лестницу";
                if (_port.NearEntrance(_miner.position)) return "F · Войти в станцию";
                if (_cabin.TryFindEntry(_miner.position, out var hatch))
                    return hatch == CarrierInterior.Hatch.Front ? "F · Передний люк" : "F · Задний люк";
                if (_motor.Walking && Cargo.Charge <= 0 && !_emergencyUsed)
                    return "Пробел · Аварийное отталкивание";
                if (_canLandMiner) return "Ctrl · Приземлиться     Shift · Ускориться";
                if (_aimCell != null && _aimCell.Active)
                    return _aimCell.Owner.IsContractSample ? "К-17 · доставьте целиком" :
                        MissingMiningSkill(_aimCell) ?? $"ЛКМ · {ToolName}   1–3 · Инструмент";
                return _motor.Walking ? "Пробел · Прыжок     Shift · Ранец" : null;
            }
        }

        private void Interact()
        {
            if (InsideStation)
            {
                if (_port.AtDoor) ExitStation();
                else if (_port.AtConsole)
                {
                    _port.Open(Cargo, Contract, ContractEntries, CampaignEntries, CampaignMap,
                        () => (ChapterTitle, CampaignObjective, StationPowered));
                    ResetIntent();
                }
                return;
            }
            if (_parking.IsLanding) return;
            if (InsideCarrier)
            {
                switch (_cabin.Nearby)
                {
                    case CarrierInterior.Spot.Helm:
                        SitAtHelm();
                        break;
                    case CarrierInterior.Spot.Hold:
                        _port.OpenHold(Cargo);
                        ResetIntent();
                        break;
                    case CarrierInterior.Spot.FrontHatch:
                        ExitHatch(CarrierInterior.Hatch.Front);
                        break;
                    case CarrierInterior.Spot.RearHatch:
                        ExitHatch(CarrierInterior.Hatch.Rear);
                        break;
                }
                return;
            }

            if (IsPiloting)
            {
                _cabin.LeaveSeat();
                _pose.Flip = _shipSprite.flipX;
                EnterCabin();
                return;
            }

            if (TryTakeSource()) return;
            if (_port.NearLadder(_miner.position)) EnterLadder(_port.LadderHeight(_miner.position));
            else if (_port.NearEntrance(_miner.position)) EnterStation();
            else if (_cabin.TryFindEntry(_miner.position, out var hatch))
            {
                _cabin.Enter(hatch);
                EnterCabin();
            }
            else if (_cabin.IsNearHatch(_miner.position))
                Notify("Проход к люку перекрыт. Попробуйте второй");
        }

        private void EnterCabin()
        {
            CancelDig();
            Cargo.EnterShip();
            _emergencyUsed = _emergencyPulse = false;
            _oxygen = 100f;
            SetViewZoom(_cabinZoom);
            _aimCell = null;
            HoverLabel = null;
            _pose.Draw(Vector2.zero);
            ResetIntent();
            _noticeUntil = 0;
        }

        private void SitAtHelm()
        {
            _cabin.Close();
            _miner.gameObject.SetActive(false);
            SetViewZoom(_shipDefaultZoom);
            ResetIntent();
            _noticeUntil = 0;
        }

        private void ExitHatch(CarrierInterior.Hatch hatch)
        {
            if (!_cabin.TryExit(hatch, out Vector2 exit))
            {
                Notify("Люк перекрыт. Попробуйте второй");
                return;
            }
            Cargo.LeaveShip();
            _cabin.Close();
            PlaceMiner(exit, _ship.rotation);
            _miner.simulated = true;
            _motor.Reset();
            _miner.linearVelocity = _ship.GetPointVelocity(exit);
            Physics2D.SyncTransforms();
            SetViewZoom(_minerDefaultZoom);
            ResetIntent();
            _effects.Pulse(exit, FlightEffects.ScanColor, 0.55f);
            _noticeUntil = 0;
        }

        private void ResetIntent()
        {
            _direction = Vector2.zero;
            _boost = _land = _emergencyPulse = _jumpPressed = _jumpHeld = false;
            _turnInput = 0;
        }

        private void UnloadTow()
        {
            if (!IsPiloting || !Tow) return;
            if (!Tow.IsContractSample)
            {
                if (InRecoveryBay(Tow)) ReleaseTow();
                else Notify("Подведите глыбу к янтарной рамке приёмки");
                return;
            }
            if (ReceiverOnline && (_parking.AtStation && TowInPort || InRecoveryBay(Tow))) DeliverContractSample(Tow);
            else Notify("Посадите корабль и подтяните К-17 к платформе");
        }

        private bool InRecoveryBay(Asteroid body) => ReceiverOnline && body.CampaignSite != OreField.SignalSite && _port.Contains(body, Contract.HasGear(RecoveryContract.Gear.Warehouse));

        private void ReleaseTow()
        {
            Asteroid load = Tow;
            _cable.Release();
            if (load && !load.IsContractSample && InRecoveryBay(load))
            {
                StoreFragment(load, true);
                return;
            }
            _effects.Play(FlightSounds.Cue.Lock);
            Notify("Трос отцеплен");
        }

        private void StoreFragment(Asteroid delivered, bool feedback = false)
        {
            float capacity = 14f + Contract.Bonus(RecoveryContract.Gear.Warehouse, 14f, 3f);
            if (delivered.Area > capacity)
            {
                if (feedback) Notify("Глыба крупнее приёмной зоны. Разделите её перед сдачей");
                return;
            }
            var shipment = new Dictionary<CargoKind, int>();
            foreach (RockCell cell in delivered.Cells.Values)
            {
                CargoKind kind = _field.CargoType(cell.Material);
                shipment.TryGetValue(kind, out int count);
                shipment[kind] = count + cell.Yield;
            }
            if (!Cargo.StoreRecovered(shipment))
            {
                if (feedback) Notify("На складе нет места для всей глыбы");
                return;
            }

            _field.RemoveBody(delivered);
            _recovered++;
            _effects.Pulse(_port.RecoveryBay, FlightEffects.SaleColor, 2.4f);
            _effects.Play(FlightSounds.Cue.Pickup);
            Notify("Глыба переработана. Порода и руда на складе");
        }

        private void DeliverContractSample(Asteroid sample)
        {
            if (!ReceiverOnline || !JobAccepted(SampleJobBit) || !Contract.CanDeliver || !_field.RemoveBody(sample)) return;
            _cable.Release();
            Contract.TryComplete(Cargo);
            _effects.Pulse(_ship.position, FlightEffects.SaleColor, 3f);
            _effects.Play(FlightSounds.Cue.Pickup);
            AdvanceCampaign(SectorSilence.Milestone.SampleDelivered, "К-17 принят. Следующая цель — восстановить радар");
            SaveRun();
        }

        private void Board(string message)
        {
            _cabin.Enter(CarrierInterior.Hatch.Rear);
            EnterCabin();
            _effects.Pulse(_ship.position, FlightEffects.ScanColor, 0.8f);
            Notify(message);
        }

        private void Mine(RockCell cell, float seconds)
        {
            if (cell != _target) CancelDig();
            if (cell == null || !cell.Active) return;
            if (cell.Owner.IsContractSample)
            {
                Notify("К-17 нужен целиком. Используйте трос");
                return;
            }

            string blocked = MissingMiningSkill(cell);
            if (blocked != null)
            {
                Notify(blocked);
                return;
            }

            var material = cell.Material;
            _target = cell;
            _digTime += seconds;
            float work = _digTime * ToolSpeed(cell);
            Progress = Mathf.Clamp01(work / Mathf.Max(0.01f, cell.MiningSeconds));
            if (Progress < 1)
            {
                if (_digTime >= _nextToolHit)
                {
                    _nextToolHit = _digTime + (_tool == MiningTool.Pick ? 0.23f : 0.16f);
                    _effects.ToolHit(_aimCell == cell ? _toolContact : cell.Owner.WorldCenter(cell), _miner.position, _field.OreTint(material), material.Value > 0, _tool);
                }
                return;
            }
            _effects.Play(FlightSounds.Cue.Break);
            RockCell[] burst = _tool == MiningTool.Cutter ? CutterTargets(cell) : null;
            ExtractCell(cell);
            if (burst != null)
                foreach (RockCell extra in burst)
                    if (extra != null && extra.Active && MissingMiningSkill(extra) == null) ExtractCell(extra);
            CancelDig();
        }

        private void ExtractCell(RockCell cell)
        {
            var material = cell.Material;
            int bodyCount = _field.BodyCount;
            Vector2 center = cell.Owner.WorldCenter(cell);
            var body = cell.Owner.Body;
            Vector3 scale = Vector3.one * cell.Diameter;
            Vector2 velocity = body.GetPointVelocity(center);
            if (_field.TryExtract(cell, Cargo))
            {
                _mined += cell.Yield;
                Color tint = _field.OreTint(material);
                Physics2D.SyncTransforms();
                Vector2 point = DropExit(center);
                _effects.Drop(tint, scale, point, velocity, _miner.position, _field.CargoType(material), cell.Yield);
                bool split = _field.BodyCount > bodyCount;
                _effects.RockBreak(center, _miner.position, tint, cell.Diameter, material.Value > 0, split);
                if (split) Notify("Раскол! Вернитесь на борт и зацепите обломок клавишей T");
            }
        }

        private Vector2 DropExit(Vector2 cellCenter)
        {
            Vector2 towardMiner = _miner.position - cellCenter;
            float travel = Mathf.Max(0, towardMiner.magnitude - 0.50f);
            for (float distance = 0; distance <= travel; distance += 0.08f)
            {
                Vector2 point = cellCenter + towardMiner.normalized * distance;
                if (!Physics2D.OverlapCircle(point, 0.08f, _field.RockMask)) return point;
            }
            return cellCenter;
        }

        private void CancelDig()
        {
            _target = null;
            _digTime = 0;
            _nextToolHit = 0;
            Progress = 0;
        }

        private void OnDisable()
        {
            AdvanceRecoverySave(true);
#if UNITY_WEBGL && !UNITY_EDITOR
            Time.maximumDeltaTime = _previousMaximumDeltaTime;
#endif
            Cursor.visible = true;
            _cable?.Release();
            _parking?.RestoreContact();
            CancelDig();
            _direction = Vector2.zero;
            if (Cargo != null && Pilot) Pilot.linearVelocity = Vector2.zero;
        }

        private void OnDestroy()
        {
#if UNDERGRID_PERFORMANCE && UNITY_WEBGL && !UNITY_EDITOR
            DisposeRecorders();
#endif
            _cabin?.Release();
            _port?.Release();
            if (_sourceSprite) Destroy(_sourceSprite);
            _effects?.Release();
            _sky?.Release();
            _lamps?.Release();
            if (_runMenu != null && _runMenu.IsOpen) Time.timeScale = 1;
        }

        private void Notify(string message)
        {
            _notice = message;
            _noticeUntil = Time.time + 2.5f;
        }
    }
}
