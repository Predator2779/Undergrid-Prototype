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

        private const float DockRadius = 3.3f;
        private const float BoardRadius = 2f;
        private const float ChargePerSecond = 2f;
        private const float FuelPerSecond = 1.6f;
        private const float SectorRadius = 21f;
        private Hex _target;
        private Vector2 _direction;
        private float _digTime;
        private float _noticeUntil;
        private string _notice;

        public Sortie Cargo { get; private set; }
        public float Fuel { get; private set; } = 100;
        public float Progress { get; private set; }
        public bool AtStation => Vector2.Distance(_ship.position, _station.position) <= DockRadius;
        public bool NearShip => Vector2.Distance(_ship.position, _miner.position) <= BoardRadius;
        public bool Returning => Cargo.HoldCount > 0 || Depleted;
        public Vector2 Destination
        {
            get
            {
                if (!Cargo.OnBoard) return _ship.position;
                return Returning ? _station.position : _field.transform.position;
            }
        }
        public Rigidbody2D Pilot => Cargo.OnBoard ? _ship : _miner;
        public string Notice => Time.time < _noticeUntil ? _notice : null;
        public bool Depleted => _field.RemainingOre == 0;

        private void Awake()
        {
            Cargo = new Sortie(_packSize, _holdSize);
            _miner.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.R))
            {
                SceneManager.LoadScene(gameObject.scene.name);
                return;
            }

            Vector2 direction = new Vector2(
                Axis(KeyCode.D, KeyCode.A), Axis(KeyCode.W, KeyCode.S));
            Vector2 aim = _camera.ScreenToWorldPoint(Input.mousePosition);
            Step(direction, aim, Input.GetKeyDown(KeyCode.E), Input.GetMouseButton(0), Time.deltaTime);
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

            Cargo.UseThruster(_direction.magnitude * seconds * ChargePerSecond);
            Mine(dig ? _field.Locate(_miner.position, aim, _reach) : null, seconds);
            if (Cargo.Charge <= 0) Board("Ранец разряжен. Автовозврат на борт");
        }

        private void UpdateFuel(float seconds)
        {
            if (AtStation)
            {
                Fuel = 100;
                return;
            }

            Fuel = Mathf.Max(0, Fuel - _direction.magnitude * seconds * FuelPerSecond);
            if (Fuel > 0) return;
            _ship.position = (Vector2)_station.position + Vector2.right * 2.5f;
            _ship.linearVelocity = Vector2.zero;
            Fuel = 100;
            Notify("Аварийная буксировка на станцию");
        }

        private void FixedUpdate()
        {
            Rigidbody2D body = Pilot;
            Vector2 velocity = _direction * (Cargo.OnBoard ? _shipSpeed : _minerSpeed);
            if (body.position.magnitude > SectorRadius && Vector2.Dot(body.position, velocity) > 0)
                velocity = Vector2.zero;
            body.linearVelocity = velocity;
        }

        private void LateUpdate()
        {
            float size = Cargo.OnBoard ? 6.5f : 4.2f;
            _camera.orthographicSize = Mathf.Lerp(_camera.orthographicSize, size, 1 - Mathf.Exp(-7 * Time.deltaTime));
            _camera.transform.position = new Vector3(Pilot.position.x, Pilot.position.y, -10);
        }

        private void Interact()
        {
            if (!Cargo.OnBoard)
            {
                if (NearShip) Board("Груз в трюме. Ранец заряжен");
                else Notify("Подлетите ближе к кораблю");
                return;
            }

            if (AtStation && Cargo.HoldCount > 0)
            {
                Notify($"Продано на {Cargo.Sell(AtStation)} кр.");
                return;
            }

            Vector2 exit = _ship.position + Vector2.up * 1.1f;
            if (Physics2D.OverlapCircle(exit, 0.3f, 1 << _field.gameObject.layer))
            {
                Notify("Выход сверху перекрыт. Сместите корабль");
                return;
            }

            if (!Cargo.TryLeave())
            {
                Notify("Трюм полон. Вернитесь на станцию");
                return;
            }

            _ship.linearVelocity = Vector2.zero;
            _ship.bodyType = RigidbodyType2D.Kinematic;
            _miner.position = exit;
            _miner.gameObject.SetActive(true);
            _miner.linearVelocity = Vector2.zero;
            _noticeUntil = 0;
        }

        private void Board(string message)
        {
            CancelDig();
            Cargo.Board();
            _miner.gameObject.SetActive(false);
            _ship.bodyType = RigidbodyType2D.Dynamic;
            Notify(message);
        }

        private void Mine(Hex cell, float seconds)
        {
            if (cell != _target) CancelDig();
            if (!cell) return;

            var material = _field.MaterialAt(cell);
            if (!Cargo.CanMine(material.Value, material.EnergyCost))
            {
                CancelDig();
                Notify("Вернитесь за разгрузкой или зарядом");
                return;
            }

            _target = cell;
            _digTime += seconds;
            Progress = Mathf.Clamp01(_digTime / Mathf.Max(0.01f, material.DigTime));
            _field.Paint(cell, Progress);
            if (Progress < 1) return;
            if (_field.TryExtract(cell, Cargo) && material.Value > 0)
                Notify($"Медь   +{material.Value} кр. в грузе");
            CancelDig();
        }

        private void CancelDig()
        {
            if (_target) _field.Paint(_target, 0);
            _target = null;
            _digTime = 0;
            Progress = 0;
        }

        private void OnDisable()
        {
            CancelDig();
            _direction = Vector2.zero;
            if (Cargo != null && Pilot) Pilot.linearVelocity = Vector2.zero;
        }

        private void Notify(string message)
        {
            _notice = message;
            _noticeUntil = Time.time + 2.5f;
        }
    }
}
