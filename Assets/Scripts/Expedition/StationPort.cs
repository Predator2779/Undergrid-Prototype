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
        private readonly StationMenu _menu;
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
        internal Vector2 Terminal => _root.TransformPoint(new Vector2(TerminalX, SurfaceY + 0.55f));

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
            _menu = new StationMenu(_root, confirmed);
        }

        internal bool IsBreathable(Vector2 point)
        {
            Vector2 local = _root.InverseTransformPoint(point);
            return Mathf.Abs(local.x) < PadWidth * 0.5f && local.y >= SurfaceY && local.y < SurfaceY + 2.8f;
        }

        internal bool NearTerminal(Vector2 point) => Vector2.Distance(point, Terminal) < 1.12f;

        internal void UpdateLight(bool ready, bool landed) =>
            _dockLight.color = ready || landed ? new Color(0.49f, 0.96f, 0.62f) : IdleLight;

        internal void Release() => Object.Destroy(_panel);

        private SpriteRenderer Renderer(string name, Vector2 center, Vector2 size, Color color, int order)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(_root, false);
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
