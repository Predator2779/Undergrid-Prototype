using UnityAction = UnityEngine.Events.UnityAction;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Undergrid.Expedition
{
    /// <summary>Показывает полноэкранный терминал станции и применяет операции к грузовым отсекам.</summary>
    internal sealed class StationMenu
    {
        private static readonly Color Ink = new(0.046f, 0.066f, 0.095f);
        private static readonly Color Card = new(0.072f, 0.103f, 0.148f);
        private static readonly Color Border = new(0.125f, 0.181f, 0.245f);
        private static readonly Color Primary = new(0.39f, 0.91f, 0.77f);
        private static readonly Color TextColor = new(0.89f, 0.93f, 0.98f);
        private static readonly Color Secondary = new(0.64f, 0.72f, 0.83f);
        private static readonly string[] Tabs = { "Торговля", "Склад", "Улучшения", "Строительство", "Контракт" };
        private static readonly string[] Places = { "Ранец", "Трюм", "Склад" };
        private readonly GameObject _canvas;
        private readonly RectTransform _panel;
        private readonly Font _font;
        private readonly Text _heading;
        private readonly Text _subtitle;
        private bool _holdOnly;
        private readonly UnityAction _confirmed;
        private RectTransform _content;
        private Sortie _cargo;
        private RecoveryContract _contract;
        private float _baseCapacity;
        private float _reinforcedCapacity;
        private float _sampleMass;
        private int _tab;
        private int _source = 1;
        private int _quantity = 1;
        private CargoKind? _selected;
        private string _message;
        internal bool Visible => _canvas && _canvas.activeSelf;

        internal StationMenu(Transform station, UnityAction confirmed)
        {
            _confirmed = confirmed;
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _canvas = new GameObject("Терминал · интерфейс", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvas.transform.SetParent(station, false);
            var canvas = _canvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var scaler = _canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1200, 720);
            scaler.matchWidthOrHeight = 0.5f;

            var screen = (RectTransform)_canvas.transform;
            Box(screen, "Затемнение", new Rect(0, 0, 1, 1), new Color(0.015f, 0.025f, 0.05f, 0.92f));
            _panel = Box(screen, "Панель терминала", new Rect(0.035f, 0.045f, 0.93f, 0.91f), Ink);
            Box(_panel, "Акцент", new Rect(0, 0.993f, 1, 0.007f), Primary);
            _heading = Text(_panel, new Rect(0.042f, 0.891f, 0.52f, 0.07f), "Приёмка и хранение", 35, TextColor, bold: true);
            _subtitle = Text(_panel, new Rect(0.042f, 0.846f, 0.52f, 0.048f), "UNDERGRID  /  ТЕРМИНАЛ СТАНЦИИ", 14, Secondary);
            Action(_panel, new Rect(0.855f, 0.884f, 0.11f, 0.065f), "Закрыть", Hide);

            if (!Object.FindFirstObjectByType<EventSystem>())
            {
                var events = new GameObject("События терминала", typeof(EventSystem), typeof(StandaloneInputModule));
                events.transform.SetParent(_canvas.transform, false);
            }
            Hide();
        }

        internal void Show(Sortie cargo, RecoveryContract contract, float capacity, float reinforcedCapacity, float sampleMass)
        {
            ResetSelection();
            _holdOnly = false;
            _cargo = cargo;
            _contract = contract;
            _baseCapacity = capacity;
            _reinforcedCapacity = reinforcedCapacity;
            _sampleMass = sampleMass;
            _canvas.SetActive(true);
            Refresh();
        }

        internal void ShowHold(Sortie cargo)
        {
            ResetSelection();
            _holdOnly = true;
            _cargo = cargo;
            _canvas.SetActive(true);
            Refresh();
        }

        private void ResetSelection()
        {
            _message = null;
            _selected = null;
            _quantity = 1;
        }

        internal void Hide()
        {
            if (_canvas) _canvas.SetActive(false);
        }

        private void Refresh()
        {
            if (_content)
            {
                _content.gameObject.SetActive(false);
                Object.Destroy(_content.gameObject);
            }
            _content = Place(_panel, "Содержимое терминала", new Rect(0, 0, 1, 1));
            _heading.text = _holdOnly ? "Грузовой отсек" : "Приёмка и хранение";
            _subtitle.text = _holdOnly ? "ПЕРЕВОЗЧИК  /  РАНЕЦ → ТРЮМ" : "UNDERGRID  /  ТЕРМИНАЛ СТАНЦИИ";
            if (!_holdOnly)
            {
                if (!DrawStationTabs()) return;
            }
            else
            {
                Text(_content, new Rect(0.035f, 0.746f, 0.52f, 0.077f),
                    $"Трюм  {_cargo.HoldCount}/{_cargo.HoldSize}     Ранец  {_cargo.PackCount}/{_cargo.PackSize}",
                    22, Primary, bold: true);
            }

            var list = Box(_content, "Список запасов", new Rect(0.035f, 0.09f, 0.52f, 0.62f), Card);
            var details = Box(_content, "Операция", new Rect(0.575f, 0.09f, 0.39f, 0.62f), Card);
            if (_holdOnly)
                Text(list, new Rect(0.045f, 0.80f, 0.91f, 0.11f), "Содержимое ранца", 25, TextColor, bold: true);
            else DrawStockTabs(list);
            Text(list, new Rect(0.045f, 0.65f, 0.9f, 0.105f), "МАТЕРИАЛ", 13, Secondary, bold: true);
            Text(list, new Rect(0.67f, 0.65f, 0.27f, 0.105f), "ОСТАТОК   ·   ЦЕНА", 13, Secondary, TextAnchor.MiddleRight, true);
            Text(details, new Rect(0.08f, 0.914f, 0.84f, 0.065f),
                _holdOnly ? "РАЗГРУЗКА" : _tab == 0 ? "ПРОДАЖА" : "ПЕРЕМЕЩЕНИЕ", 13, Secondary, bold: true);

            var place = _holdOnly ? Sortie.Place.Pack : (Sortie.Place)_source;
            var items = _cargo.Items(place);
            int row = 0;
            foreach (var stack in items.OrderBy(item => item.Key.Name))
            {
                CargoKind kind = stack.Key;
                bool active = _selected.HasValue && _selected.Value.Equals(kind);
                var oreRow = Action(list, new Rect(0.045f, 0.55f - row++ * 0.125f, 0.91f, 0.105f),
                    kind.Name, () =>
                    {
                        _selected = kind;
                        _quantity = 1;
                        _message = null;
                        Refresh();
                    }, active, labelVisible: false, tab: true);
                Color stone = kind.Id == "copper" ? new Color(0.96f, 0.58f, 0.33f)
                    : kind.Id == "silver" ? new Color(0.65f, 0.80f, 0.91f) : new Color(0.74f, 0.57f, 0.91f);
                Box(oreRow, "Цвет материала", new Rect(0.029f, 0.36f, 0.022f, 0.28f), stone).GetComponent<Image>().raycastTarget = false;
                Text(oreRow, new Rect(0.075f, 0.06f, 0.47f, 0.88f), kind.Name, 19, TextColor, bold: true);
                Text(oreRow, new Rect(0.59f, 0.06f, 0.36f, 0.88f), $"{stack.Value} ед.    ·    {kind.Value} кр.",
                    17, Secondary, TextAnchor.MiddleRight);
            }
            if (row == 0) Text(list, new Rect(0.045f, 0.5f, 0.91f, 0.12f), "Отсек пуст", 20, Secondary);

            if (_selected is CargoKind selected && items.TryGetValue(selected, out int limit))
            {
                _quantity = Mathf.Clamp(_quantity, 1, limit);
                Text(details, new Rect(0.08f, 0.76f, 0.84f, 0.16f), selected.Name, 28, TextColor, bold: true);
                Text(details, new Rect(0.08f, 0.64f, 0.84f, 0.11f), $"Доступно {limit} ед.", 17, Secondary);
                Action(details, new Rect(0.08f, 0.46f, 0.14f, 0.13f), "−", () => Quantity(_quantity - 1, limit));
                Text(details, new Rect(0.24f, 0.46f, 0.27f, 0.13f), _quantity.ToString(), 22, TextColor, TextAnchor.MiddleCenter);
                Action(details, new Rect(0.53f, 0.46f, 0.14f, 0.13f), "+", () => Quantity(_quantity + 1, limit));
                Action(details, new Rect(0.69f, 0.46f, 0.23f, 0.13f), "Все", () => Quantity(limit, limit));
                if (_holdOnly)
                    Action(details, new Rect(0.08f, 0.24f, 0.84f, 0.13f), "Переложить в трюм", () =>
                    {
                        bool moved = _cargo.Move(Sortie.Place.Pack, Sortie.Place.Hold, selected, _quantity);
                        if (moved) _confirmed?.Invoke();
                        _message = moved ? $"Переложено {_quantity} ед." : "Недостаточно места в трюме";
                        Refresh();
                    }, true);
                else if (_tab == 0)
                    Action(details, new Rect(0.08f, 0.24f, 0.84f, 0.13f), $"Продать · {_quantity * selected.Value} кр.", () =>
                    {
                        int paid = _cargo.Sell(place, selected, _quantity);
                        if (paid > 0) _confirmed?.Invoke();
                        _message = $"Продано на {paid} кр.";
                        Refresh();
                    }, true);
                else
                {
                    int slot = 0;
                    for (int i = 0; i < Places.Length; i++)
                    {
                        if (i == _source) continue;
                        var destination = (Sortie.Place)i;
                        Action(details, new Rect(0.08f + slot++ * 0.43f, 0.24f, 0.4f, 0.13f), $"В {Places[i].ToLowerInvariant()}", () =>
                        {
                            _message = _cargo.Move(place, destination, selected, _quantity)
                                ? "Груз перемещён" : "В отсеке не хватает места";
                            Refresh();
                        }, true, 16);
                    }
                }
            }
            else Text(details, new Rect(0.08f, 0.63f, 0.84f, 0.22f), "Выберите руду слева", 23, Secondary);
            if (_holdOnly && _cargo.PackCount > 0 && _cargo.HoldCount < _cargo.HoldSize)
                Action(details, new Rect(0.08f, 0.075f, 0.84f, 0.105f), "Выгрузить всё, что помещается", () =>
                {
                    int moved = _cargo.UnloadPack();
                    if (moved > 0) _confirmed?.Invoke();
                    _message = $"Переложено {moved} ед.";
                    Refresh();
                }, false, 16);
            if (_message != null)
                Text(details, new Rect(0.08f, _holdOnly ? 0.0f : 0.065f, 0.84f, _holdOnly ? 0.068f : 0.12f),
                    _message, 17, Primary);
            Text(_content, new Rect(0.035f, 0.02f, 0.88f, 0.045f), "ESC   Закрыть терминал", 14, Secondary);
        }

        private bool DrawStationTabs()
        {
            Text(_content, new Rect(0.66f, 0.885f, 0.17f, 0.06f), $"{_cargo.Credits} кр.", 25, Primary,
                TextAnchor.MiddleRight, true);
            for (int i = 0; i < Tabs.Length; i++)
            {
                int tab = i;
                Action(_content, new Rect(0.035f + i * 0.188f, 0.746f, 0.173f, 0.077f), Tabs[i], () =>
                {
                    _tab = tab;
                    _message = null;
                    Refresh();
                }, _tab == i, tab: true);
            }
            if (_tab == 2 || _tab == 4)
            {
                DrawRecovery();
                return false;
            }
            if (_tab == 3)
            {
                var empty = Box(_content, "Состояние", new Rect(0.035f, 0.09f, 0.93f, 0.62f), Card);
                Text(empty, new Rect(0.07f, 0.5f, 0.86f, 0.2f),
                    "Строительство", 30, TextColor, bold: true);
                Text(empty, new Rect(0.07f, 0.36f, 0.86f, 0.16f), "Пока нет доступных предложений", 18, Secondary);
                return false;
            }

            return true;
        }

        private void DrawStockTabs(RectTransform list)
        {
            int[] counts = { _cargo.PackCount, _cargo.HoldCount, _cargo.WarehouseCount };
            int[] limits = { _cargo.PackSize, _cargo.HoldSize, _cargo.WarehouseSize };
            for (int i = 0; i < Places.Length; i++)
            {
                int source = i;
                Action(list, new Rect(0.045f + i * 0.31f, 0.79f, 0.29f, 0.13f),
                    $"{Places[i]}  {counts[i]}/{limits[i]}", () =>
                    {
                        _source = source;
                        _selected = null;
                        _message = null;
                        Refresh();
                    }, _source == i, 16);
            }
        }

        private void DrawRecovery()
        {
            if (_tab == 2)
            {
                DrawGear();
                return;
            }
            var panel = Box(_content, "Заказ и оборудование", new Rect(0.035f, 0.09f, 0.93f, 0.62f), Card);
            Text(panel, new Rect(0.06f, 0.77f, 0.88f, 0.16f),
                "Доставить образец К-17", 31, TextColor, bold: true);
            Text(panel, new Rect(0.06f, 0.60f, 0.88f, 0.14f),
                _contract.Completed ? $"Образец принят. Выплачено {_contract.Reward} кр."
                : $"Целый образец · {_sampleMass:0.#} т     Награда · {_contract.Reward} кр.", 22, Primary);
            Text(panel, new Rect(0.06f, 0.39f, 0.88f, 0.17f),
                _contract.Reinforced
                    ? $"Трос установлен · до {_reinforcedCapacity:0.#} т. Ищите К-17 по отметке К на компасе."
                    : $"Грузоподъёмность  {_baseCapacity:0.#} → {_reinforcedCapacity:0.#} т. Для оплаты продайте руду.",
                19, Secondary);

            if (!_contract.Reinforced)
            {
                if (_cargo.Credits >= _contract.UpgradePrice)
                {
                    Action(panel, new Rect(0.06f, 0.14f, 0.37f, 0.17f),
                        $"Купить трос · {_contract.UpgradePrice} кр.", () =>
                        {
                            _contract.TryBuyReinforcement(_cargo);
                            Refresh();
                        }, true);
                }
                else Text(panel, new Rect(0.06f, 0.15f, 0.88f, 0.15f),
                    $"До покупки не хватает {_contract.UpgradePrice - _cargo.Credits} кр.", 20, TextColor);
            }
        }

        private void DrawGear()
        {
            var panel = Box(_content, "Оборудование", new Rect(0.035f, 0.09f, 0.93f, 0.70f), Card);
            GearRow(panel, 0, "Усиленный трос", $"Грузоподъёмность  {_baseCapacity:0.#} → {_reinforcedCapacity:0.#} т",
                _contract.UpgradePrice, _contract.Reinforced, () => _contract.TryBuyReinforcement(_cargo));
            GearRow(panel, 1, "Магнит ранца", "Радиус подбора ×1,65", RecoveryContract.Gear.Magnet);
            GearRow(panel, 2, "Усиленный бур", "Скорость добычи +40%", RecoveryContract.Gear.Drill);
            GearRow(panel, 3, "Маневровые двигатели", "Разгон перевозчика +35%", RecoveryContract.Gear.Drive);
            GearRow(panel, 4, "Модуль склада", "+40 ед. хранения и увеличенная зона переработки", RecoveryContract.Gear.Warehouse);
        }

        private void GearRow(RectTransform parent, int row, string name, string detail, RecoveryContract.Gear gear) =>
            GearRow(parent, row, name, detail, RecoveryContract.GearPrice(gear), _contract.HasGear(gear),
                () => _contract.TryBuyGear(_cargo, gear));

        private void GearRow(RectTransform parent, int row, string name, string detail, int price, bool installed,
            System.Func<bool> purchase)
        {
            float y = 0.79f - 0.185f * row;
            var strip = Box(parent, name, new Rect(0.027f, y, 0.946f, 0.17f), Border);
            Text(strip, new Rect(0.03f, 0.41f, 0.62f, 0.56f), name, 23, TextColor, bold: true);
            Text(strip, new Rect(0.03f, 0.04f, 0.64f, 0.44f), detail, 17, Secondary);
            if (installed || _cargo.Credits < price)
                Text(strip, new Rect(0.68f, 0.12f, 0.29f, 0.76f),
                    installed ? "Установлено" : $"{price} кр. · не хватает", 17, Secondary, TextAnchor.MiddleCenter);
            else Action(strip, new Rect(0.71f, 0.15f, 0.27f, 0.70f), $"Купить · {price} кр.", () =>
            {
                if (purchase()) _confirmed?.Invoke();
                Refresh();
            }, true);
        }

        private void Quantity(int desired, int limit)
        {
            _quantity = Mathf.Clamp(desired, 1, limit);
            Refresh();
        }

        private RectTransform Action(RectTransform parent, Rect area, string label, UnityEngine.Events.UnityAction callback,
            bool accent = false, int fontSize = 18, bool labelVisible = true, bool tab = false)
        {
            Color color = accent && !tab ? Primary : Border;
            if (accent && tab) color = new Color(0.12f, 0.23f, 0.26f);
            var obj = Box(parent, label, area, color);
            var button = obj.gameObject.AddComponent<Button>();
            button.targetGraphic = obj.GetComponent<Image>();
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.84f, 0.95f, 1f);
            colors.pressedColor = new Color(0.64f, 0.78f, 0.87f);
            colors.selectedColor = colors.normalColor;
            button.colors = colors;
            button.onClick.AddListener(callback);
            if (labelVisible)
                Text(obj, new Rect(0.025f, 0, 0.95f, 1), label, fontSize,
                    accent ? tab ? Primary : Ink : TextColor, TextAnchor.MiddleCenter, true);
            if (accent && tab)
                Box(obj, "Акцент", new Rect(0, 0, 1, 0.045f), Primary).GetComponent<Image>().raycastTarget = false;
            return obj;
        }

        private Text Text(RectTransform parent, Rect area, string value, int size, Color tint,
            TextAnchor align = TextAnchor.MiddleLeft, bool bold = false)
        {
            var component = Place(parent, value, area).gameObject.AddComponent<Text>();
            component.font = _font;
            component.fontSize = size;
            component.alignment = align;
            component.color = tint;
            component.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            component.text = value;
            component.resizeTextForBestFit = true;
            component.resizeTextMinSize = 10;
            component.resizeTextMaxSize = size;
            component.raycastTarget = false;
            return component;
        }

        private static RectTransform Box(RectTransform parent, string name, Rect area, Color tint)
        {
            RectTransform root = Place(parent, name, area);
            root.gameObject.AddComponent<Image>().color = tint;
            return root;
        }

        private static RectTransform Place(RectTransform parent, string name, Rect area)
        {
            var root = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            root.SetParent(parent, false);
            root.anchorMin = area.min;
            root.anchorMax = area.max;
            root.offsetMin = root.offsetMax = Vector2.zero;
            return root;
        }
    }
}
