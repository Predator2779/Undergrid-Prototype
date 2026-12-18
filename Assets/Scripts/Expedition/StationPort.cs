using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Создаёт посадочную площадку и показывает операции терминала у склада.</summary>
    internal sealed class StationPort
    {
        private readonly Transform _root;
        private readonly Sprite _panel;
        private readonly SpriteRenderer _dockLight;
        private readonly SpriteRenderer[] _landingLights = new SpriteRenderer[10];
        private SpriteRenderer _beacon;
        internal Collider2D Platform { get; }
        private static readonly Color IdleLight = new(0.25f, 0.65f, 0.73f);
        private const float PadWidth = 12f;
        private const float PadHeight = 0.44f;
        private const float SurfaceY = -1.28f;
        private const float TerminalX = -4.4f;
        private const float DeckY = -3.2f;
        private const float BootsY = 0.29f;
        private const float LadderSpeed = 2.2f;
        private const float LadderTravel = SurfaceY + 0.30f - (DeckY + BootsY);
        private const float ExitX = -4.4f;
        private const float ConsoleX = -0.75f;
        private const float AntennaX = -5.62f;
        internal const float AntennaHeight = 13.5f;
        private const float BayX = AntennaX + 5.2f;
        private const float BayY = SurfaceY + AntennaHeight * (2f / 3f);
        private const float BayRadius = 3.25f;
        private readonly StationMenu _menu;
        private readonly Transform _rooms;
        private readonly Transform _facade;
        private float _deckX;
        private float _ladderTravel;
        internal bool Inside => _rooms.gameObject.activeSelf;
        internal float DeckX => _deckX;
        internal float InteriorLadderHeight => _ladderTravel;
        internal bool OnInteriorLadder => _ladderTravel > 0;
        internal bool AtLadder => OnInteriorLadder || Mathf.Abs(_deckX - ExitX) < 0.52f;
        internal Vector2 InteriorLadder => _root.TransformPoint(new Vector2(ExitX, DeckY + 1.0f));
        internal Vector2 InteriorTerminal => _root.TransformPoint(new Vector2(ConsoleX, DeckY + 0.55f));
        internal Vector2 Entrance => _root.TransformPoint(new Vector2(TerminalX, SurfaceY + 0.30f));
        internal Vector2 RecoveryBay => _root.TransformPoint(new Vector2(BayX, BayY));
        internal Vector2 DeckPosition => _root.TransformPoint(new Vector2(_deckX, DeckY + BootsY + _ladderTravel));
        internal bool AtDoor => _ladderTravel >= LadderTravel;
        internal bool AtConsole => !OnInteriorLadder && Mathf.Abs(_deckX - ConsoleX) < 0.50f;
        internal Rigidbody2D Support { get; }
        internal bool IsOpen
        {
            get => _menu.Visible;
            set { if (!value) _menu.Hide(); }
        }
        internal void Open(Sortie cargo, RecoveryContract contract, System.Func<AssignmentRow[]> assignments,
            System.Func<AssignmentRow[]> campaign, System.Func<(Vector2 point, string label)[]> map,
            System.Func<(string chapter, string objective, bool powered)> campaignState) =>
            _menu.Show(cargo, contract, assignments, campaign, map, campaignState);

        private SpriteRenderer[] _campaignLights;
        private bool _powered = true;

        internal void SetCampaignLights(bool powered, bool receiver, bool radar)
        {
            _powered = powered;
            _campaignLights ??= new[]
            {
                Renderer("Питание", new Vector2(TerminalX - 0.55f, SurfaceY + 0.9f), new Vector2(0.26f, 0.13f), Color.white, 4),
                Renderer("Приёмка", new Vector2(BayX, BayY - 1.15f), new Vector2(0.68f, 0.13f), Color.white, 4),
                Renderer("Радар", new Vector2(AntennaX, SurfaceY + AntennaHeight + 0.35f), new Vector2(0.32f, 0.1f), Color.white, 4)
            };
            Color idle = new(0.48f, 0.12f, 0.11f);
            Color online = new(0.43f, 1f, 0.73f);
            _campaignLights[0].color = powered ? online : idle;
            _campaignLights[1].color = receiver ? online : idle;
            _campaignLights[2].color = radar ? online : idle;
        }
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
            Support = _root.gameObject.AddComponent<Rigidbody2D>();
            Support.mass = 480f;
            Support.gravityScale = 0f;
            Support.linearDamping = 0.45f;
            Support.constraints = RigidbodyConstraints2D.FreezeRotation;
            Support.interpolation = RigidbodyInterpolation2D.Interpolate;
            var platform = ground.AddComponent<BoxCollider2D>();
            platform.size = new Vector2(PadWidth, PadHeight);
            Platform = platform;
            _dockLight = Renderer("Индикатор посадки", new Vector2(1.7f, SurfaceY - 0.16f),
                new Vector2(0.82f, 0.10f), IdleLight, 2);
            for (int i = 0; i < _landingLights.Length; i++)
            {
                float x = -5.4f + 1.2f * i;
                Renderer("Шов секции настила", new Vector2(x, SurfaceY - PadHeight * 0.56f),
                    new Vector2(0.028f, 0.28f), new Color(0.23f, 0.34f, 0.43f), 2);
                _landingLights[i] = Renderer("Посадочный огонь", new Vector2(x, SurfaceY + 0.045f),
                    new Vector2(0.17f, 0.09f), IdleLight, 3);
            }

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
            Renderer("Кромка настила", new Vector2(0, SurfaceY - 0.055f),
                new Vector2(PadWidth, 0.09f), new Color(0.34f, 0.46f, 0.52f), 2);
            _facade = BuildFacade();
            AttachStationCore();
            _rooms = BuildRooms();
            _rooms.gameObject.SetActive(false);
            BuildAntenna();
            BuildRecoveryBay();
            _menu = new StationMenu(_root, confirmed);
        }

        internal bool IsBreathable(Vector2 point)
        {
            Vector2 local = _root.InverseTransformPoint(point);
            return Mathf.Abs(local.x) < PadWidth * 0.5f && local.y >= SurfaceY && local.y < SurfaceY + 2.8f;
        }

        internal float LadderHeight(Vector2 world) =>
            Mathf.Clamp(_root.InverseTransformPoint(world).y - SurfaceY - 0.30f, 0, AntennaHeight);

        internal Vector2 LadderPosition(float height) =>
            _root.TransformPoint(new Vector2(AntennaX, SurfaceY + 0.30f + height));

        internal bool NearLadder(Vector2 world)
        {
            Vector2 point = _root.InverseTransformPoint(world);
            return Mathf.Abs(point.x - AntennaX) < 0.66f && point.y >= SurfaceY && point.y <= SurfaceY + AntennaHeight + 0.58f;
        }

        internal string NameAt(Vector2 point)
        {
            if ((point - RecoveryBay).sqrMagnitude <= BayRadius * BayRadius) return "Приёмка глыб";
            if (NearLadder(point)) return "Антенна";
            Vector2 local = _root.InverseTransformPoint(point);
            if (Mathf.Abs(local.x - TerminalX) < 1.1f && local.y >= SurfaceY && local.y <= SurfaceY + 1.49f)
                return "Терминал станции";
            if (Mathf.Abs(local.x) <= PadWidth * 0.5f && local.y <= SurfaceY && local.y >= SurfaceY - PadHeight)
                return "Платформа станции";
            return null;
        }

        internal bool NearEntrance(Vector2 point) => Vector2.Distance(point, Entrance) < 0.96f;

        internal void Enter(float? savedDeck = null, float savedHeight = 0)
        {
            _ladderTravel = savedDeck.HasValue ? Mathf.Clamp(savedHeight, 0, LadderTravel) : LadderTravel;
            _deckX = OnInteriorLadder ? ExitX : Mathf.Clamp(savedDeck ?? ExitX, -4.65f, 4.65f);
            _facade.gameObject.SetActive(false);
            _rooms.gameObject.SetActive(true);
        }

        internal void Walk(Vector2 direction, float seconds)
        {
            if (OnInteriorLadder || (AtLadder && direction.y > 0))
            {
                _deckX = ExitX;
                _ladderTravel = Mathf.Clamp(_ladderTravel + direction.y * LadderSpeed * seconds, 0, LadderTravel);
                return;
            }
            _deckX = Mathf.Clamp(_deckX + direction.x * seconds * 2.7f, -4.65f, 4.65f);
        }

        internal void Exit()
        {
            _rooms.gameObject.SetActive(false);
            _facade.gameObject.SetActive(true);
        }

        internal bool Contains(Asteroid body, bool expanded)
        {
            float radius = expanded ? 4.6f : BayRadius;
            Vector2 distance = body.Body.worldCenterOfMass - RecoveryBay;
            return distance.sqrMagnitude <= radius * radius;
        }

        private void AttachStationCore()
        {
            var original = _root.GetComponent<SpriteRenderer>();
            if (!original || !original.sprite) return;
            var core = new GameObject("Нижний модуль станции");
            core.transform.SetParent(_facade, false);
            core.transform.localPosition = new Vector2(0, -4.15f);
            core.transform.localScale = Vector3.one * 1.65f;
            var visual = core.AddComponent<SpriteRenderer>();
            visual.sprite = original.sprite;
            visual.sharedMaterial = original.sharedMaterial;
            visual.sortingLayerID = original.sortingLayerID;
            visual.sortingOrder = 0;
            original.enabled = false;
        }

        private Transform BuildFacade()
        {
            Transform facade = Group("Корпус станции");
            Renderer("Обшивка нижнего уровня", new Vector2(0, -2.48f),
                new Vector2(10.3f, 1.95f), new Color(0.13f, 0.20f, 0.28f), 1, facade);
            for (int i = 0; i < 7; i++)
            {
                float x = -4.2f + i * 1.40f;
                Renderer("Рама иллюминатора", new Vector2(x, -2.15f), new Vector2(0.85f, 0.41f),
                    new Color(0.22f, 0.36f, 0.45f), 2, facade);
                Renderer("Иллюминатор", new Vector2(x, -2.13f), new Vector2(0.67f, 0.26f),
                    new Color(0.34f, 0.58f, 0.62f), 3, facade);
                Renderer("Панель обслуживания", new Vector2(x, -2.72f), new Vector2(0.95f, 0.36f),
                    new Color(0.17f, 0.25f, 0.33f), 2, facade);
            }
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
            Renderer("Рама внутреннего люка", new Vector2(ExitX, DeckY + 0.66f),
                new Vector2(0.78f, 1.29f), frame, 2, rooms);
            Renderer("Внутренний люк", new Vector2(ExitX, DeckY + 0.60f),
                new Vector2(0.60f, 1.15f), wall, 2, rooms);
            float ladderTop = SurfaceY + 0.18f;
            Renderer("Шахта лестницы", new Vector2(ExitX, (DeckY + ladderTop) * 0.5f),
                new Vector2(0.58f, ladderTop - DeckY), frame, 2, rooms);
            for (int i = 0; i < 11; i++)
                Renderer("Ступень", new Vector2(ExitX, Mathf.Lerp(DeckY + 0.16f, ladderTop, i / 10f)),
                    new Vector2(0.42f, 0.040f), light, 3, rooms);
            Renderer("Торговый терминал", new Vector2(ConsoleX, DeckY + 0.32f),
                new Vector2(0.57f, 0.64f), frame, 2, rooms);
            Renderer("Дисплей", new Vector2(ConsoleX, DeckY + 0.55f),
                new Vector2(0.44f, 0.17f), light, 3, rooms);
            for (int x = 0; x < 3; x++)
            for (int y = 0; y < 2; y++)
            {
                Vector2 center = new(2f + x * 0.91f, DeckY + 0.25f + y * 0.52f);
                Renderer("Складской контейнер", center, new Vector2(0.82f, 0.44f), frame, 2, rooms);
                Renderer("Панель контейнера", center, new Vector2(0.68f, 0.32f), wall, 3, rooms);
                Renderer("Замок контейнера", center + Vector2.right * 0.19f, new Vector2(0.10f, 0.10f), FlightEffects.SaleColor, 4, rooms);
            }
            return rooms;
        }

        private void BuildAntenna()
        {
            Transform mast = Group("Антенна станции");
            var steel = new Color(0.23f, 0.34f, 0.43f);
            var dark = new Color(0.093f, 0.18f, 0.28f);
            var rung = new Color(0.45f, 0.60f, 0.67f);
            float top = SurfaceY + AntennaHeight;
            Renderer("Основа мачты", new Vector2(AntennaX, SurfaceY + AntennaHeight * 0.49f),
                new Vector2(0.88f, AntennaHeight * 0.98f), dark, -1, mast);
            for (int side = -1; side <= 1; side += 2)
                Renderer("Направляющая лестницы", new Vector2(AntennaX + side * 0.31f, SurfaceY + AntennaHeight * 0.5f),
                    new Vector2(0.092f, AntennaHeight), steel, 1, mast);
            for (int i = 0; i < 29; i++)
                Renderer("Ступень антенны", new Vector2(AntennaX, SurfaceY + 0.16f + i * 0.47f),
                    new Vector2(0.57f, 0.054f), rung, 2, mast);
            Renderer("Верхняя площадка", new Vector2(AntennaX, top + 0.04f),
                new Vector2(1.48f, 0.16f), steel, 2, mast);
            _beacon = Renderer("Маяк антенны", new Vector2(AntennaX, top + 0.63f),
                new Vector2(0.26f, 0.37f), new Color(1f, 0.34f, 0.26f), 3, mast);
            Renderer("Поперечина панелей", new Vector2(AntennaX, top - 1.68f),
                new Vector2(7.7f, 0.14f), steel, 1, mast);
            for (int side = -1; side <= 1; side += 2)
            {
                var panel = Group(side < 0 ? "Левая солнечная панель" : "Правая солнечная панель");
                panel.SetParent(mast, false);
                panel.localPosition = new Vector2(AntennaX + side * 2.45f, top - 1.68f);
                panel.localRotation = Quaternion.Euler(0, 0, side * 7f);
                Renderer("Рамка панели", Vector2.zero, new Vector2(2.8f, 0.96f), steel, 1, panel);
                for (int i = 0; i < 7; i++)
                    Renderer("Фотоэлемент", new Vector2(-1.15f + i * 0.383f, 0),
                        new Vector2(0.32f, 0.78f), Color.Lerp(new Color(0.12f, 0.24f, 0.45f),
                            new Color(0.23f, 0.39f, 0.63f), (i % 3) * 0.28f), 2, panel);
            }
        }

        private void BuildRecoveryBay()
        {
            var bay = Group("Приёмка глыб на мачте");
            var steel = new Color(0.20f, 0.29f, 0.36f);
            var amber = FlightEffects.SaleColor;
            float beamEnd = BayX + BayRadius;
            Renderer("Ферма приёмки", new Vector2((AntennaX + beamEnd) * 0.5f, BayY - 1.35f),
                new Vector2(beamEnd - AntennaX, 0.23f), steel, 1, bay);
            for (int side = -1; side <= 1; side += 2)
            {
                float edge = BayX + side * BayRadius;
                Renderer("Приёмная стойка", new Vector2(edge, BayY - 0.25f),
                    new Vector2(0.22f, 2.12f), steel, 2, bay);
                Renderer("Маяк приёмки", new Vector2(edge - side * 0.44f, BayY + 0.76f),
                    new Vector2(1.08f, 0.105f), amber, 3, bay);
                for (int i = 0; i < 5; i++)
                    Renderer("Граница приёмки", new Vector2(BayX + side * (0.28f + i * 0.66f), BayY - 1.11f),
                        new Vector2(0.45f, 0.065f), amber, 2, bay);
            }
        }

        private Transform Group(string name)
        {
            Transform group = new GameObject(name).transform;
            group.SetParent(_root, false);
            return group;
        }

        internal void UpdateLight(bool ready, bool landed)
        {
            Color live = _powered ? new Color(0.39f, 1f, 0.56f) : new Color(1f, 0.34f, 0.29f);
            float sweep = Mathf.Repeat(Time.time * (ready ? 10f : 6f), _landingLights.Length + 2f);
            _dockLight.color = landed || ready ? live : IdleLight;
            for (int i = 0; i < _landingLights.Length; i++)
            {
                float pulse = Mathf.Clamp01(1f - Mathf.Abs(sweep - i) / 1.2f);
                _landingLights[i].color = Color.Lerp(live * 0.18f, live, pulse);
            }
            float blink = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(Time.time * 3.2f), 6f);
            _beacon.color = Color.Lerp(new Color(0.38f, 0.10f, 0.12f), new Color(1f, 0.48f, 0.35f), blink);
        }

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
