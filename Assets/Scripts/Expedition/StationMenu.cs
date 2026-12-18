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
        private static readonly Color Ink = new(0.041f, 0.061f, 0.086f);
        private static readonly Color Card = new(0.075f, 0.107f, 0.145f);
        private static readonly Color Border = new(0.115f, 0.159f, 0.204f);
        private static readonly Color Selected = new(0.132f, 0.219f, 0.247f);
        private static readonly Color Primary = new(0.48f, 0.90f, 0.77f);
        private static readonly Color TextColor = new(0.91f, 0.95f, 0.98f);
        private static readonly Color Secondary = new(0.62f, 0.70f, 0.78f);
        private static readonly Color Warning = new(1f, 0.76f, 0.52f);
        private static readonly string[] Tabs = { "Торговля", "Склад", "Улучшения", "Ремонт", "Контракты" };
        private static readonly string[] Places = { "Ранец", "Трюм", "Склад" };
        private readonly GameObject _canvas;
        private readonly RectTransform _panel;
        private readonly Text _heading;
        private readonly Text _subtitle;
        private readonly Sprite _cardShape;
        private readonly Sprite _oreIcon;
        private ScrollRect _stockList;
        private float _stockPosition = 1;
        private bool _holdOnly;
        private readonly UnityAction _confirmed;
        private RectTransform _content;
        private Sortie _cargo;
        private RecoveryContract _contract;
        private System.Func<AssignmentRow[]> _assignments;
        private int _tab;
        private System.Func<(string chapter, string objective, bool powered)> _campaignState;
        private System.Func<AssignmentRow[]> _campaign;
        private System.Func<(Vector2 point, string label)[]> _map;
        private int _source = 1;
        private int _quantity = 1;
        private CargoKind? _selected;
        private string _message;
        private bool _operationSucceeded;
        internal bool Visible => _canvas && _canvas.activeSelf;

        internal StationMenu(Transform station, UnityAction confirmed)
        {
            _confirmed = confirmed;
            _cardShape = CreateCardShape();
            _oreIcon = CreateOreIcon();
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
            Box(screen, "Затемнение", new Rect(0, 0, 1, 1), new Color(0.008f, 0.017f, 0.033f, 0.90f), false)
                .GetComponent<Image>().raycastTarget = true;
            _panel = Box(screen, "Панель терминала", new Rect(0.045f, 0.043f, 0.91f, 0.914f), Ink);
            Box(_panel, "Разделитель", new Rect(0.035f, 0.841f, 0.93f, 0.002f), Border, false);
            _subtitle = Text(_panel, new Rect(0.036f, 0.937f, 0.45f, 0.029f), "СТАНЦИЯ", 13, Primary, bold: true);
            _heading = Text(_panel, new Rect(0.035f, 0.858f, 0.55f, 0.077f), "Терминал", 38, TextColor, bold: true);
            Action(_panel, new Rect(0.852f, 0.878f, 0.113f, 0.066f), "Закрыть", Hide, fontSize: 16);

            if (!Object.FindFirstObjectByType<EventSystem>())
            {
                var events = new GameObject("События терминала", typeof(EventSystem), typeof(StandaloneInputModule));
                events.transform.SetParent(_canvas.transform, false);
            }
            Hide();
        }

        internal void Show(Sortie cargo, RecoveryContract contract, System.Func<AssignmentRow[]> assignments,
            System.Func<AssignmentRow[]> campaign, System.Func<(Vector2 point, string label)[]> map,
            System.Func<(string chapter, string objective, bool powered)> campaignState)
        {
            ResetSelection();
            _holdOnly = false;
            _tab = 3;
            _campaignState = campaignState;
            _campaign = campaign;
            _map = map;
            _source = (int)Sortie.Place.Hold;
            _cargo = cargo;
            _contract = contract;
            _assignments = assignments;
            _canvas.SetActive(true);
            Refresh();
        }

        internal void ShowHold(Sortie cargo)
        {
            ResetSelection();
            _holdOnly = true;
            _source = (int)Sortie.Place.Hold;
            _cargo = cargo;
            _canvas.SetActive(true);
            Refresh();
        }

        private void ResetSelection()
        {
            _message = null;
            _selected = null;
            _stockPosition = 1;
            _stockList = null;
            _quantity = 1;
        }

        internal void Hide()
        {
            if (_canvas) _canvas.SetActive(false);
        }

        internal void Release()
        {
            Object.Destroy(_cardShape.texture);
            Object.Destroy(_cardShape);
            Object.Destroy(_oreIcon.texture);
            Object.Destroy(_oreIcon);
        }

        private void Refresh()
        {
            if (_stockList) _stockPosition = _stockList.verticalNormalizedPosition;
            if (_content)
            {
                _content.gameObject.SetActive(false);
                Object.Destroy(_content.gameObject);
            }
            _stockList = null;
            _content = Place(_panel, "Содержимое терминала", new Rect(0, 0, 1, 1));
            _heading.text = _holdOnly ? "Грузовой отсек" : "Терминал";
            _subtitle.text = _holdOnly ? "ПЕРЕВОЗЧИК" : "СТАНЦИЯ";
            if (_holdOnly)
                Text(_content, new Rect(0.036f, 0.749f, 0.72f, 0.07f),
                    $"Ранец  {_cargo.PackCount}/{_cargo.PackSize}   →   Трюм  {_cargo.HoldCount}/{_cargo.HoldSize}",
                    23, Primary, bold: true);
            if (_holdOnly || DrawStationTabs()) DrawInventory();
            DrawFooter();
        }

        private void DrawInventory()
        {
            var list = Box(_content, "Список запасов", new Rect(0.035f, 0.113f, 0.54f, 0.608f), Card);
            var details = Box(_content, "Операция", new Rect(0.592f, 0.113f, 0.373f, 0.608f), Card);
            DrawStockTabs(list);
            var place = (Sortie.Place)_source;
            var items = _cargo.Items(place);
            DrawStockList(list, items);
            if (_selected is CargoKind selected && items.TryGetValue(selected, out int limit))
            {
                if (_holdOnly && place == Sortie.Place.Hold)
                {
                    Text(details, new Rect(0.08f, 0.64f, 0.84f, 0.15f), selected.Name, 27, TextColor, bold: true);
                    Text(details, new Rect(0.08f, 0.51f, 0.84f, 0.10f), $"В трюме · {limit} ед.", 18, Secondary);
                }
                else DrawOperation(details, place, selected, limit);
            }
            else
            {
                Icon(details, new Rect(0.082f, 0.68f, 0.13f, 0.125f), Secondary);
                Text(details, new Rect(0.08f, 0.51f, 0.82f, 0.14f),
                    items.Count == 0 ? "Отсек пуст" : "Выберите материал", 28, TextColor, bold: true);
                if (items.Count > 0 && (!_holdOnly || place == Sortie.Place.Pack)) Text(details, new Rect(0.08f, 0.39f, 0.84f, 0.1f),
                    "Количество можно изменить перед операцией.", 16, Secondary);
            }
            if (_holdOnly && _cargo.PackCount > 0 && _cargo.HoldCount < _cargo.HoldSize)
                Action(details, new Rect(0.08f, 0.074f, 0.84f, 0.102f), "Выгрузить всё, что помещается", () =>
                {
                    int moved = _cargo.UnloadPack();
                    if (moved > 0) _source = (int)Sortie.Place.Hold;
                    FinishOperation(moved > 0, $"Переложено {moved} ед.", "В трюме нет места");
                }, fontSize: 16);
        }

        private void DrawStockList(RectTransform list, System.Collections.Generic.IReadOnlyDictionary<CargoKind, int> items)
        {
            Text(list, new Rect(0.051f, 0.646f, 0.52f, 0.07f), "МАТЕРИАЛ", 13, Secondary, bold: true);
            Text(list, new Rect(0.55f, 0.646f, 0.16f, 0.07f), "ОСТАТОК", 13, Secondary, TextAnchor.MiddleCenter);
            Text(list, new Rect(0.75f, 0.646f, 0.18f, 0.07f), "ЗА ЕД.", 13, Secondary, TextAnchor.MiddleRight);
            Box(list, "Линия списка", new Rect(0.047f, 0.637f, 0.906f, 0.003f), Border, false);
            if (items.Count == 0)
            {
                Text(list, new Rect(0.047f, 0.38f, 0.90f, 0.14f), "Здесь пока нет материалов", 20, Secondary,
                    TextAnchor.MiddleCenter);
                return;
            }

            var viewport = Place(list, "Прокрутка материалов", new Rect(0.047f, 0.075f, 0.906f, 0.534f));
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            var rows = Place(viewport, "Материалы", new Rect(0, 1, 1, 0));
            rows.pivot = new Vector2(0.5f, 1);
            const float stride = 56;
            rows.sizeDelta = new Vector2(0, items.Count * stride);
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = rows;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 27;
            _stockList = scroll;
            int row = 0;
            foreach (var stack in items.OrderBy(item => item.Key.Name))
            {
                CargoKind kind = stack.Key;
                bool active = _selected is CargoKind picked && picked.Equals(kind);
                float height = 1f / items.Count;
                float y = 1 - height * ++row;
                var button = Action(rows, new Rect(0, y + height * 0.10f, 1, height * 0.90f), kind.Name, () =>
                {
                    _selected = kind;
                    _quantity = 1;
                    _message = null;
                    Refresh();
                }, active, labelVisible: false, tab: true);
                var chip = Box(button, "Материал", new Rect(0.026f, 0.15f, 0.079f, 0.70f),
                    Color.Lerp(Ink, FlightEffects.CargoTint(kind), 0.19f));
                Icon(chip, new Rect(0.20f, 0.18f, 0.60f, 0.64f), FlightEffects.CargoTint(kind));
                Text(button, new Rect(0.131f, 0.02f, 0.42f, 0.96f), kind.Name, 20, TextColor, bold: true);
                Text(button, new Rect(0.56f, 0.02f, 0.16f, 0.96f), stack.Value.ToString(),
                    19, TextColor, TextAnchor.MiddleCenter);
                Text(button, new Rect(0.73f, 0.02f, 0.20f, 0.96f), $"{kind.Value} кр.",
                    18, Secondary, TextAnchor.MiddleRight);
            }
            if (items.Count > 3) scroll.verticalNormalizedPosition = _stockPosition;
        }

        private void DrawOperation(RectTransform details, Sortie.Place place, CargoKind selected, int limit)
        {
            _quantity = Mathf.Clamp(_quantity, 1, limit);
            bool selling = !_holdOnly && _tab == 0;
            Text(details, new Rect(0.081f, 0.87f, 0.84f, 0.066f),
                selling ? "ПРОДАЖА" : _holdOnly ? "РАЗГРУЗКА" : "ПЕРЕМЕЩЕНИЕ", 14, Primary, bold: true);
            var chip = Box(details, "Выбранный материал", new Rect(0.08f, 0.659f, 0.154f, 0.158f),
                Color.Lerp(Ink, FlightEffects.CargoTint(selected), 0.20f));
            Icon(chip, new Rect(0.19f, 0.19f, 0.62f, 0.62f), FlightEffects.CargoTint(selected));
            Text(details, new Rect(0.27f, 0.731f, 0.65f, 0.10f), selected.Name, 28, TextColor, bold: true);
            Text(details, new Rect(0.27f, 0.652f, 0.65f, 0.086f),
                selling ? $"{selected.Value} кр. за единицу" : $"Доступно {limit} ед.", 16, Secondary);
            Text(details, new Rect(0.081f, 0.534f, 0.84f, 0.065f), "Количество", 17, Secondary);
            Action(details, new Rect(0.08f, 0.415f, 0.134f, 0.105f), "−", () => Quantity(_quantity - 1, limit));
            var amount = Box(details, "Количество", new Rect(0.231f, 0.415f, 0.244f, 0.105f), Ink);
            Text(amount, new Rect(0, 0, 1, 1), _quantity.ToString(), 22, TextColor, TextAnchor.MiddleCenter, true);
            Action(details, new Rect(0.491f, 0.415f, 0.134f, 0.105f), "+", () => Quantity(_quantity + 1, limit));
            Action(details, new Rect(0.653f, 0.415f, 0.267f, 0.105f), "Все", () => Quantity(limit, limit));

            if (selling)
            {
                Box(details, "Разделитель итога", new Rect(0.08f, 0.361f, 0.84f, 0.004f), Border, false);
                Text(details, new Rect(0.08f, 0.231f, 0.46f, 0.092f), "К начислению", 17, Secondary);
                Text(details, new Rect(0.48f, 0.221f, 0.44f, 0.113f), $"{_quantity * selected.Value} кр.", 31,
                    Primary, TextAnchor.MiddleRight, true);
                Action(details, new Rect(0.08f, 0.076f, 0.84f, 0.122f), "Продать", () =>
                {
                    int paid = _cargo.Sell(place, selected, _quantity);
                    FinishOperation(paid > 0, $"Продано · +{paid} кр.", "В отсеке больше нет этого материала");
                }, true, 21);
                return;
            }

            if (_holdOnly)
            {
                Action(details, new Rect(0.08f, 0.20f, 0.84f, 0.13f), "Переложить в трюм", () =>
                {
                    bool moved = _cargo.Move(Sortie.Place.Pack, Sortie.Place.Hold, selected, _quantity);
                    if (moved) _source = (int)Sortie.Place.Hold;
                    FinishOperation(moved, $"Переложено {_quantity} ед.", "Недостаточно места в трюме");
                }, true);
                return;
            }

            Text(details, new Rect(0.081f, 0.264f, 0.84f, 0.085f), "Переложить", 17, Secondary);
            int slot = 0;
            for (int i = 0; i < Places.Length; i++)
            {
                if (i == _source) continue;
                var destination = (Sortie.Place)i;
                Action(details, new Rect(0.08f + slot++ * 0.43f, 0.10f, 0.41f, 0.13f),
                    $"В {Places[i].ToLowerInvariant()}", () =>
                    {
                        bool moved = _cargo.Move(place, destination, selected, _quantity);
                        FinishOperation(moved, $"Переложено {_quantity} ед.", "В отсеке не хватает места");
                    }, true, 16);
            }
        }

        private void FinishOperation(bool success, string result, string failure)
        {
            _message = success ? result : failure;
            _operationSucceeded = success;
            if (success) _confirmed?.Invoke();
            Refresh();
        }

        private void DrawFooter()
        {
            Text(_content, new Rect(0.036f, 0.032f, 0.30f, 0.052f), "Esc   Закрыть", 15, Secondary);
            if (_message == null) return;
            var feedback = Box(_content, "Операция завершена", new Rect(0.465f, 0.028f, 0.50f, 0.07f), Selected);
            Text(feedback, new Rect(0.036f, 0.04f, 0.93f, 0.92f), _message,
                17, _operationSucceeded ? Primary : Warning, TextAnchor.MiddleCenter, true);
        }

        private bool DrawStationTabs()
        {
            var balance = Box(_content, "Баланс", new Rect(0.656f, 0.862f, 0.177f, 0.101f), Card);
            Text(balance, new Rect(0.12f, 0.57f, 0.76f, 0.30f), "БАЛАНС", 12, Secondary, bold: true);
            Text(balance, new Rect(0.12f, 0.09f, 0.76f, 0.49f), $"{_cargo.Credits} кр.", 26, Primary, bold: true);
            for (int i = 0; i < Tabs.Length; i++)
            {
                int tab = i;
                Action(_content, new Rect(0.035f + i * 0.188f, 0.747f, 0.178f, 0.064f), Tabs[i], () =>
                {
                    if (!_campaignState().powered && tab != 3) return;
                    _tab = tab;
                    _stockList = null;
                    _stockPosition = 1;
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
                DrawCampaign();
                return false;
            }

            return true;
        }

        private void DrawCampaign()
        {
            var panel = Box(_content, "Молчание сектора", new Rect(0.035f, 0.113f, 0.93f, 0.608f), Card);
            var (chapter, objective, _) = _campaignState();
            Text(panel, new Rect(0.027f, 0.85f, 0.94f, 0.13f), chapter, 29, Primary, bold: true);
            Text(panel, new Rect(0.027f, 0.70f, 0.94f, 0.13f), objective, 17, TextColor);
            var rows = _campaign();
            for (int i = 0; i < rows.Length; i++)
            {
                AssignmentRow entry = rows[i];
                var row = Box(panel, entry.Title, new Rect(0.027f, 0.51f - i * 0.18f, 0.946f, 0.159f), Border);
                Text(row, new Rect(0.025f, 0.52f, 0.69f, 0.4f), entry.Title, 20, TextColor, bold: true);
                Text(row, new Rect(0.025f, 0.07f, 0.70f, 0.4f), entry.Detail, 15, Secondary);
                var button = new Rect(0.75f, 0.18f, 0.22f, 0.64f);
                if (entry.Apply != null) Action(row, button, entry.Button, () =>
                {
                    entry.Apply();
                    Refresh();
                }, true);
                else Text(row, button, entry.Button, 15, Secondary, TextAnchor.MiddleCenter);
            }
            var signals = _map();
            if (signals.Length == 0) return;
            var map = Box(panel, "Карта сектора", new Rect(0.027f, 0.025f, 0.946f, rows.Length > 0 ? 0.45f : 0.63f), Ink);
            Text(map, new Rect(0.025f, 0.84f, 0.8f, 0.13f), "РАДАР СЕКТОРА", 15, Primary, bold: true);
            Vector2 origin = signals[0].point;
            float span = 25;
            foreach (var signal in signals) span = Mathf.Max(span, (signal.point - origin).magnitude);
            foreach (var signal in signals)
            {
                Vector2 p = new Vector2(0.45f, 0.41f) + (signal.point - origin) * (0.28f / span);
                Box(map, signal.label, new Rect(p.x, p.y, 0.014f, 0.04f), Primary);
                Text(map, new Rect(p.x + 0.02f, p.y - 0.024f, 0.25f, 0.095f), signal.label, 13, TextColor);
            }
        }

        private void DrawStockTabs(RectTransform list)
        {
            int[] counts = { _cargo.PackCount, _cargo.HoldCount, _cargo.WarehouseCount };
            int[] limits = { _cargo.PackSize, _cargo.HoldSize, _cargo.WarehouseSize };
            int count = _holdOnly ? 2 : Places.Length;
            float width = 0.914f / count;
            for (int i = 0; i < count; i++)
            {
                int source = i;
                bool active = _source == i;
                var tab = Action(list, new Rect(0.047f + i * width, 0.765f, width - 0.015f, 0.18f), Places[i], () =>
                {
                    _source = source;
                    _stockList = null;
                    _stockPosition = 1;
                    _selected = null;
                    _message = null;
                    Refresh();
                }, active, labelVisible: false, tab: true);
                Text(tab, new Rect(0.075f, 0.52f, 0.85f, 0.40f), Places[i], 17,
                    active ? Primary : TextColor, bold: true);
                if (i == (int)Sortie.Place.Hold && !active && !_holdOnly) continue;
                Text(tab, new Rect(0.075f, 0.20f, 0.85f, 0.30f), $"{counts[i]} / {limits[i]} ед.", 14, Secondary);
                Box(tab, "Ёмкость", new Rect(0.077f, 0.13f, 0.846f, 0.045f), Ink, false);
                float fraction = (float)counts[i] / limits[i];
                if (fraction > 0)
                    Box(tab, "Занято", new Rect(0.077f, 0.13f, 0.846f * fraction, 0.045f),
                        active ? Primary : Secondary, false);
            }
        }

        private void DrawRecovery()
        {
            if (_tab == 2)
            {
                DrawGear();
                return;
            }

            var panel = Box(_content, "Доска контрактов", new Rect(0.035f, 0.113f, 0.93f, 0.608f), Card);
            Text(panel, new Rect(0.027f, 0.87f, 0.92f, 0.10f), "Доступные заказы станции", 24, TextColor, bold: true);
            AssignmentRow[] entries = _assignments();
            for (int i = 0; i < entries.Length; i++)
            {
                AssignmentRow entry = entries[i];
                float y = 0.695f - i * 0.163f;
                var row = Box(panel, entry.Title, new Rect(0.027f, y, 0.946f, 0.149f), Border);
                Text(row, new Rect(0.025f, 0.54f, 0.70f, 0.40f), entry.Title, 20, TextColor, bold: true);
                Text(row, new Rect(0.025f, 0.07f, 0.70f, 0.45f), entry.Detail.Replace('\n', ' '), 15, Secondary);
                var status = new Rect(0.755f, 0.17f, 0.215f, 0.66f);
                if (entry.Apply != null) Action(row, status, entry.Button, () => { entry.Apply(); Refresh(); }, true);
                else Text(row, status, entry.Button, 17, Secondary, TextAnchor.MiddleCenter);
            }
        }

        private void DrawGear()
        {
            var panel = Box(_content, "Оборудование", new Rect(0.035f, 0.113f, 0.93f, 0.608f), Card);
            for (int i = 0; i < GearGroups.Length; i++)
            {
                int group = i;
                Action(panel, new Rect(0.025f + i * 0.192f, 0.86f, 0.184f, 0.105f), GearGroups[i].title,
                    () => { _gearGroup = group; Refresh(); }, _gearGroup == i, tab: true);
            }
            int row = 0;
            foreach (var item in GearGroups[_gearGroup].items)
                GearRow(panel, row++, item.name, item.detail, item.gear);
        }

        private int _gearGroup;
        private static readonly (string title, (RecoveryContract.Gear gear, string name, string detail)[] items)[] GearGroups =
        {
            ("Навыки", new[]
            {
                (RecoveryContract.Gear.Geology, "Геология", "Быстрее добывает породу и уголь"),
                (RecoveryContract.Gear.Metallurgy, "Металлургия", "Ускоряет добычу металлов · бур на II уровне"),
                (RecoveryContract.Gear.Crystals, "Кристаллы", "Ускоряет добычу кристаллов · лазер на III уровне или после К-17")
            }),
            ("Добыча", new[]
            {
                (RecoveryContract.Gear.Reach, "Рабочий радиус", "Дальность добычи всех инструментов"),
                (RecoveryContract.Gear.Speed, "Скорость добычи", "Ускоряет обработку всех пород"),
                (RecoveryContract.Gear.Area, "Лазерный импульс", "Повышает дальность и число соседних блоков"),
                (RecoveryContract.Gear.Scanner, "Сканер", "Увеличивает дальность, радиус и время раскрытия")
            }),
            ("Скафандр", new[]
            {
                (RecoveryContract.Gear.Magnet, "Магнит", "Увеличивает радиус сбора"),
                (RecoveryContract.Gear.Pack, "Ранец", "+1 ед. груза за уровень"),
                (RecoveryContract.Gear.Air, "Кислород", "Больше времени вне станции"),
                (RecoveryContract.Gear.Battery, "Аккумулятор", "Ранец медленнее расходует заряд"),
                (RecoveryContract.Gear.Jetpack, "Сопла ранца", "Усиливают разгон в невесомости")
            }),
            ("Корабль", new[]
            {
                (RecoveryContract.Gear.Tow, "Усиленный трос", "Первый уровень для К-17, следующие дают +4 т"),
                (RecoveryContract.Gear.Drive, "Двигатели", "Увеличивают ускорение"),
                (RecoveryContract.Gear.Fuel, "Топливная система", "Уменьшает расход топлива"),
                (RecoveryContract.Gear.Armor, "Броня", "Снижает урон от столкновений"),
                (RecoveryContract.Gear.Hold, "Трюм", "+5 ед. груза за уровень")
            }),
            ("Станция", new[]
            {
                (RecoveryContract.Gear.Warehouse, "Склад и приёмка", "+40 ед. на складе и растёт допустимый размер глыбы")
            })
        };

        private void GearRow(RectTransform parent, int row, string name, string detail, RecoveryContract.Gear gear)
        {
            int rank = _contract.Level(gear);
            int price = _contract.NextGearPrice(gear);
            float y = 0.68f - 0.154f * row;
            var strip = Box(parent, name, new Rect(0.027f, y, 0.946f, 0.14f), Border);
            Text(strip, new Rect(0.03f, 0.46f, 0.60f, 0.50f), $"{name}   {rank}/{RecoveryContract.MaxGearLevel}", 20, TextColor, bold: true);
            Text(strip, new Rect(0.03f, 0.07f, 0.64f, 0.41f), detail, 16, Secondary);
            if (price == 0 || _cargo.Credits < price)
                Text(strip, new Rect(0.68f, 0.12f, 0.29f, 0.76f),
                    price == 0 ? "Макс. уровень" : $"{price} кр. · не хватает", 17, Secondary, TextAnchor.MiddleCenter);
            else Action(strip, new Rect(0.71f, 0.15f, 0.27f, 0.70f), $"Купить · {price} кр.", () =>
            {
                if (_contract.TryBuyGear(_cargo, gear)) _confirmed?.Invoke();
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
            Color color = accent ? tab ? Selected : Primary : Border;
            var obj = Box(parent, label, area, color);
            var button = obj.gameObject.AddComponent<Button>();
            button.targetGraphic = obj.GetComponent<Image>();
            button.targetGraphic.raycastTarget = true;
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
                Box(obj, "Акцент", new Rect(0.02f, 0.19f, 0.006f, 0.62f), Primary, false);
            return obj;
        }

        private Text Text(RectTransform parent, Rect area, string value, int size, Color tint,
            TextAnchor align = TextAnchor.MiddleLeft, bool bold = false)
        {
            var component = Place(parent, value, area).gameObject.AddComponent<Text>();
            component.font = bold ? InterfaceFont.Bold : InterfaceFont.Regular;
            component.fontSize = size;
            component.alignment = align;
            component.color = tint;
            component.text = value;
            component.resizeTextForBestFit = true;
            component.resizeTextMinSize = 10;
            component.resizeTextMaxSize = size;
            component.raycastTarget = false;
            return component;
        }

        private RectTransform Box(RectTransform parent, string name, Rect area, Color tint, bool rounded = true)
        {
            RectTransform root = Place(parent, name, area);
            var image = root.gameObject.AddComponent<Image>();
            image.color = tint;
            image.raycastTarget = false;
            if (rounded)
            {
                image.sprite = _cardShape;
                image.type = Image.Type.Sliced;
            }
            return root;
        }

        private void Icon(RectTransform parent, Rect area, Color tint)
        {
            var image = Place(parent, "Значок руды", area).gameObject.AddComponent<Image>();
            image.sprite = _oreIcon;
            image.color = tint;
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        private static Sprite CreateCardShape()
        {
            const int size = 32;
            const float radius = 8;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0, Mathf.Abs(x + 0.5f - size * 0.5f) - (size * 0.5f - radius));
                float dy = Mathf.Max(0, Mathf.Abs(y + 0.5f - size * 0.5f) - (size * 0.5f - radius));
                float alpha = Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f, 100, 0,
                SpriteMeshType.FullRect, Vector4.one * (radius + 1));
        }

        private static Sprite CreateOreIcon()
        {
            const int size = 21;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var pixels = new Color32[size * size];
            for (int y = 1; y < size - 1; y++)
            for (int x = 1; x < size - 1; x++)
            {
                int h = x - 10;
                int v = y - 10;
                if (Mathf.Abs(h) > 8 || Mathf.Abs(v) > 8 || Mathf.Abs(h) + Mathf.Abs(v) > 12) continue;
                byte light = v >= h - 2 ? (byte)249 : (byte)125;
                if (h < 0 && v > 1) light = 255;
                if (Mathf.Abs(h) + Mathf.Abs(v) == 12) light = 160;
                pixels[y * size + x] = new Color32(light, light, light, 255);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f);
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
