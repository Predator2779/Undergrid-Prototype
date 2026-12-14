using System.Linq;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Создаёт посадочную площадку и показывает операции терминала у склада.</summary>
    internal sealed class StationPort
    {
        private readonly Transform _root;
        private readonly Sprite _panel;
        private readonly SpriteRenderer _dockLight;
        private static readonly string[] Tabs = { "Торговля", "Склад", "Улучшения", "Строительство" };
        private static readonly string[] Sources = { "Ранец", "Трюм", "Склад" };
        private static readonly Color IdleLight = new(0.25f, 0.65f, 0.73f);
        private const float PadWidth = 12f;
        private const float PadHeight = 0.44f;
        private const float SurfaceY = -1.28f;
        private const float TerminalX = -4.4f;
        private int _tab;
        private int _source = 1;
        private int _quantity = 1;
        private CargoKind? _selected;
        private Vector2 _scroll;
        private string _message;
        internal bool IsOpen { get; set; }
        internal Vector2 Dock => _root.TransformPoint(new Vector2(1.7f, SurfaceY + 1.21f));
        internal Vector2 Terminal => _root.TransformPoint(new Vector2(TerminalX, SurfaceY + 0.55f));

        internal StationPort(Transform station, int supportLayer)
        {
            _root = station;
            _panel = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * 0.5f, 1);
            Renderer("Платформа", new Vector2(0, SurfaceY - PadHeight * 0.5f),
                new Vector2(PadWidth, PadHeight), new Color(0.15f, 0.23f, 0.31f), 1);
            var ground = new GameObject("Опора платформы") { layer = supportLayer };
            ground.transform.SetParent(_root, false);
            ground.transform.localPosition = new Vector2(0, SurfaceY - PadHeight * 0.5f);
            ground.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Static;
            ground.AddComponent<BoxCollider2D>().size = new Vector2(PadWidth, PadHeight);
            _dockLight = Renderer("Посадочные огни", new Vector2(1.7f, SurfaceY + 0.025f),
                new Vector2(3.2f, 0.055f), IdleLight, 2);

            Renderer("Здание склада", new Vector2(TerminalX, SurfaceY + 0.68f),
                new Vector2(2.15f, 1.36f), new Color(0.21f, 0.32f, 0.43f), 0);
            Renderer("Крыша", new Vector2(TerminalX, SurfaceY + 1.4f),
                new Vector2(2.34f, 0.15f), new Color(0.36f, 0.52f, 0.63f), 1);
            Renderer("Дверь склада", new Vector2(TerminalX, SurfaceY + 0.38f),
                new Vector2(0.54f, 0.76f), new Color(0.09f, 0.15f, 0.22f), 1);
            Renderer("Огонь терминала", new Vector2(TerminalX + 0.36f, SurfaceY + 0.55f),
                new Vector2(0.12f, 0.12f), new Color(0.45f, 0.95f, 0.76f), 2);
        }

        internal bool CanLand(Rigidbody2D ship) =>
            ship.position.y >= Dock.y - 0.3f && Vector2.Distance(ship.position, Dock) < 2.4f &&
            ship.linearVelocity.sqrMagnitude < 2.25f;

        internal bool NearTerminal(Vector2 point) => Vector2.Distance(point, Terminal) < 1.12f;

        internal void UpdateLight(bool ready, bool landed) =>
            _dockLight.color = ready || landed ? new Color(0.49f, 0.96f, 0.62f) : IdleLight;

        internal void Release() => Object.Destroy(_panel);

        internal void Draw(Sortie cargo)
        {
            if (!IsOpen) return;
            float width = Mathf.Min(640, Screen.width - 32);
            float height = Mathf.Min(470, Screen.height - 32);
            GUILayout.BeginArea(new Rect((Screen.width - width) / 2, (Screen.height - height) / 2, width, height), GUI.skin.box);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Терминал станции   ·   Счёт {cargo.Credits} кр.");
            if (GUILayout.Button("Закрыть", GUILayout.Width(90))) IsOpen = false;
            GUILayout.EndHorizontal();

            _tab = GUILayout.Toolbar(_tab, Tabs);
            if (_tab < 2) DrawStorage(cargo);
            else GUILayout.Label(_tab == 2 ? "Улучшения пока недоступны" : "Развитие станции появится позже");
            GUILayout.EndArea();
        }

        private void DrawStorage(Sortie cargo)
        {
            string[] labels = { $"{Sources[0]} {cargo.PackCount}/{cargo.PackSize}",
                $"{Sources[1]} {cargo.HoldCount}/{cargo.HoldSize}",
                $"{Sources[2]} {cargo.WarehouseCount}/{cargo.WarehouseSize}" };
            int source = GUILayout.Toolbar(_source, labels);
            if (source != _source)
            {
                _source = source;
                _selected = null;
                _quantity = 1;
                _message = null;
            }

            var place = (Sortie.Place)_source;
            var items = cargo.Items(place);
            GUILayout.Label("Руда");
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.MinHeight(100), GUILayout.MaxHeight(180));
            if (items.Count == 0) GUILayout.Label("Пусто");
            foreach (var stack in items.OrderBy(pair => pair.Key.Name))
            {
                string prefix = _selected.HasValue && _selected.Value.Equals(stack.Key) ? "› " : "";
                if (!GUILayout.Button($"{prefix}{stack.Key.Name}  × {stack.Value}     {stack.Key.Value} кр. / ед.")) continue;
                _selected = stack.Key;
                _quantity = 1;
                _message = null;
            }
            GUILayout.EndScrollView();
            if (_selected is CargoKind kind && items.TryGetValue(kind, out int limit))
            {
                _quantity = Mathf.Clamp(_quantity, 1, limit);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("−", GUILayout.Width(40))) _quantity = Mathf.Max(1, _quantity - 1);
                GUILayout.Label($"{_quantity} / {limit}", GUILayout.Width(70));
                if (GUILayout.Button("+", GUILayout.Width(40))) _quantity = Mathf.Min(limit, _quantity + 1);
                if (GUILayout.Button("Все", GUILayout.Width(50))) _quantity = limit;
                GUILayout.EndHorizontal();

                if (_tab == 0 && GUILayout.Button($"Продать {_quantity} · {_quantity * kind.Value} кр."))
                    _message = $"Продано на {cargo.Sell(place, kind, _quantity)} кр.";
                if (_tab == 1)
                {
                    GUILayout.BeginHorizontal();
                    for (int i = 0; i < Sources.Length; i++)
                    {
                        if (i == _source || !GUILayout.Button($"В {Sources[i].ToLowerInvariant()}")) continue;
                        _message = cargo.Move(place, (Sortie.Place)i, kind, _quantity)
                            ? "Груз перемещён" : "Недостаточно места";
                        break;
                    }
                    GUILayout.EndHorizontal();
                }
            }

            if (_message != null) GUILayout.Label(_message);
        }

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
