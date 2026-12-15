using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Создаёт посадочную площадку и показывает операции терминала у склада.</summary>
    internal sealed class StationPort
    {
        private readonly Transform _root;
        private readonly Sprite _panel;
        private readonly SpriteRenderer _dockLight;
        private static readonly Color IdleLight = new(0.25f, 0.65f, 0.73f);
        private const float PadWidth = 12f;
        private const float PadHeight = 0.44f;
        private const float SurfaceY = -1.28f;
        private const float TerminalX = -4.4f;
        private const float DeckY = -3.2f;
        private const float ExitX = -4.4f;
        private const float ConsoleX = -0.75f;
        private readonly StationMenu _menu;
        private readonly Transform _rooms;
        private readonly Transform _facade;
        private float _deckX;
        internal bool Inside => _rooms.gameObject.activeSelf;
        internal float DeckX => _deckX;
        internal Vector2 Entrance => _root.TransformPoint(new Vector2(TerminalX, SurfaceY + 0.55f));
        internal Vector2 RecoveryBay => _root.TransformPoint(new Vector2(11.5f, SurfaceY + 0.9f));
        internal Vector2 DeckPosition => _root.TransformPoint(new Vector2(_deckX, DeckY + 0.29f));
        internal bool AtDoor => Mathf.Abs(_deckX - ExitX) < 0.52f;
        internal bool AtConsole => Mathf.Abs(_deckX - ConsoleX) < 0.50f;
        internal Rigidbody2D Support { get; }
        internal bool IsOpen
        {
            get => _menu.Visible;
            set { if (!value) _menu.Hide(); }
        }
        internal void Open(Sortie cargo, RecoveryContract contract, float capacity, float reinforcedCapacity,
            float sampleMass) => _menu.Show(cargo, contract, capacity, reinforcedCapacity, sampleMass);
        internal void OpenHold(Sortie cargo) => _menu.ShowHold(cargo);
        internal Vector2 Dock => _root.TransformPoint(new Vector2(1.7f, SurfaceY + 1.21f));
        internal Vector2 Terminal => Inside ? (Vector2)_root.TransformPoint(new Vector2(ConsoleX, DeckY + 0.45f)) : Entrance;

        internal StationPort(Transform station, int supportLayer, UnityEngine.Events.UnityAction confirmed)
        {
            _root = station;
            _panel = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * 0.5f, 1);
            Renderer("Платформа", new Vector2(0, SurfaceY - PadHeight * 0.5f),
                new Vector2(PadWidth, PadHeight), new Color(0.15f, 0.23f, 0.31f), 1);
            var ground = new GameObject("Опора платформы") { layer = supportLayer };
            ground.transform.SetParent(_root, false);
            ground.transform.localPosition = new Vector2(0, SurfaceY - PadHeight * 0.5f);
            Support = ground.AddComponent<Rigidbody2D>();
            Support.bodyType = RigidbodyType2D.Static;
            ground.AddComponent<BoxCollider2D>().size = new Vector2(PadWidth, PadHeight);
            _dockLight = Renderer("Посадочные огни", new Vector2(1.7f, SurfaceY + 0.025f),
                new Vector2(3.2f, 0.055f), IdleLight, 2);
            for (int i = 0; i < 10; i++)
                Renderer("Разметка настила", new Vector2(-5.4f + 1.2f * i, SurfaceY - 0.12f),
                    new Vector2(0.52f, 0.028f), new Color(0.55f, 0.40f, 0.23f), 2);

            Renderer("Здание склада", new Vector2(TerminalX, SurfaceY + 0.68f),
                new Vector2(2.15f, 1.36f), new Color(0.21f, 0.32f, 0.43f), 0);
            Renderer("Крыша", new Vector2(TerminalX, SurfaceY + 1.4f),
                new Vector2(2.34f, 0.15f), new Color(0.36f, 0.52f, 0.63f), 1);
            Renderer("Дверь склада", new Vector2(TerminalX, SurfaceY + 0.38f),
                new Vector2(0.54f, 0.76f), new Color(0.09f, 0.15f, 0.22f), 1);
            Renderer("Огонь терминала", new Vector2(TerminalX + 0.36f, SurfaceY + 0.55f),
                new Vector2(0.12f, 0.12f), new Color(0.45f, 0.95f, 0.76f), 2);
            Renderer("Световая панель приёмки", new Vector2(TerminalX, SurfaceY + 1.06f),
                new Vector2(1.55f, 0.10f), new Color(0.36f, 0.84f, 0.75f), 2);
            _facade = BuildFacade();
            _rooms = BuildRooms();
            _rooms.gameObject.SetActive(false);
            BuildRecoveryBay();
            _menu = new StationMenu(_root, confirmed);
        }

        internal bool IsBreathable(Vector2 point)
        {
            Vector2 local = _root.InverseTransformPoint(point);
            return Mathf.Abs(local.x) < PadWidth * 0.5f && local.y >= SurfaceY && local.y < SurfaceY + 2.8f;
        }

        internal bool NearEntrance(Vector2 point) => Vector2.Distance(point, Entrance) < 0.96f;

        internal void Enter(float x = ExitX)
        {
            _deckX = Mathf.Clamp(x, -4.65f, 4.65f);
            _facade.gameObject.SetActive(false);
            _rooms.gameObject.SetActive(true);
        }

        internal void Walk(float axis, float seconds) => _deckX = Mathf.Clamp(_deckX + axis * seconds * 2.7f, -4.65f, 4.65f);

        internal void Exit()
        {
            _rooms.gameObject.SetActive(false);
            _facade.gameObject.SetActive(true);
        }

        internal bool Contains(Asteroid body, bool expanded)
        {
            float radius = expanded ? 4.6f : 3.25f;
            Vector2 distance = body.Body.worldCenterOfMass - RecoveryBay;
            return distance.sqrMagnitude <= radius * radius;
        }

        private Transform BuildFacade()
        {
            Transform facade = Group("Корпус станции");
            Renderer("Обшивка нижнего уровня", new Vector2(0, -2.48f),
                new Vector2(10.3f, 1.95f), new Color(0.13f, 0.20f, 0.28f), 1, facade);
            for (int i = 0; i < 7; i++)
                Renderer("Иллюминатор", new Vector2(-4.2f + i * 1.40f, -2.15f),
                    new Vector2(0.68f, 0.30f), new Color(0.31f, 0.55f, 0.59f), 2, facade);
            return facade;
        }

        private Transform BuildRooms()
        {
            Transform rooms = Group("Интерьер станции");
            Color frame = new(0.24f, 0.35f, 0.44f);
            Color wall = new(0.07f, 0.14f, 0.20f);
            Color light = new(0.54f, 0.93f, 0.86f);
            Renderer("Задняя стенка", new Vector2(0, DeckY + 0.78f), new Vector2(10.12f, 1.75f), wall, 0, rooms);
            Renderer("Настил", new Vector2(0, DeckY - 0.05f), new Vector2(10.24f, 0.12f), frame, 2, rooms);
            for (int i = 0; i < 5; i++)
            {
                float x = -4f + 2f * i;
                Renderer("Стеновая панель", new Vector2(x, DeckY + 0.72f),
                    new Vector2(1.86f, 1.35f), new Color(0.12f, 0.22f, 0.30f), 1, rooms);
                Renderer("Потолочное освещение", new Vector2(x, DeckY + 1.38f),
                    new Vector2(1.10f, 0.045f), light, 2, rooms);
            }
            Renderer("Лестница к шлюзу", new Vector2(ExitX, DeckY + 0.83f), new Vector2(0.49f, 1.6f), frame, 2, rooms);
            for (int i = 0; i < 8; i++)
                Renderer("Ступень", new Vector2(ExitX, DeckY + 0.16f + i * 0.19f), new Vector2(0.37f, 0.032f), light, 3, rooms);
            Renderer("Торговый терминал", new Vector2(ConsoleX, DeckY + 0.32f),
                new Vector2(0.57f, 0.64f), frame, 2, rooms);
            Renderer("Дисплей", new Vector2(ConsoleX, DeckY + 0.55f),
                new Vector2(0.44f, 0.17f), light, 3, rooms);
            for (int x = 0; x < 3; x++)
            for (int y = 0; y < 2; y++)
            {
                Vector2 center = new(2f + x * 0.91f, DeckY + 0.25f + y * 0.52f);
                Renderer("Складской контейнер", center, new Vector2(0.82f, 0.44f), frame, 2, rooms);
                Renderer("Замок контейнера", center, new Vector2(0.13f, 0.13f), FlightEffects.SaleColor, 3, rooms);
            }
            return rooms;
        }

        private void BuildRecoveryBay()
        {
            const float bayX = 11.5f;
            float y = SurfaceY + 0.9f;
            var bay = Group("Приёмка глыб");
            var baseColor = new Color(0.20f, 0.29f, 0.36f);
            var amber = FlightEffects.SaleColor;
            Renderer("Балка", new Vector2(7.4f, SurfaceY - 0.18f), new Vector2(2.85f, 0.26f), baseColor, 1, bay);
            for (int side = -1; side <= 1; side += 2)
            {
                float edge = bayX + side * 3.25f;
                Renderer("Приёмная стойка", new Vector2(edge, y - 0.65f), new Vector2(0.26f, 2.1f), baseColor, 2, bay);
                Renderer("Угловой маяк", new Vector2(edge - side * 0.48f, y + 0.42f), new Vector2(1.15f, 0.11f), amber, 3, bay);
                for (int i = 0; i < 5; i++)
                    Renderer("Граница приёмки", new Vector2(bayX + side * (0.28f + i * 0.66f), y - 0.9f),
                        new Vector2(0.45f, 0.065f), amber, 2, bay);
            }
        }

        private Transform Group(string name)
        {
            Transform group = new GameObject(name).transform;
            group.SetParent(_root, false);
            return group;
        }

        internal void UpdateLight(bool ready, bool landed) =>
            _dockLight.color = ready || landed ? new Color(0.49f, 0.96f, 0.62f) : IdleLight;

        internal void Release()
        {
            _menu.Release();
            Object.Destroy(_panel);
        }

        private SpriteRenderer Renderer(string name, Vector2 center, Vector2 size, Color color, int order, Transform parent = null)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent ? parent : _root, false);
            obj.transform.localPosition = center;
            obj.transform.localScale = new Vector3(size.x, size.y, 1);
            var renderer = obj.AddComponent<SpriteRenderer>();
            renderer.sprite = _panel;
            renderer.color = color;
            renderer.sortingOrder = order;
            return renderer;
        }
    }
}
