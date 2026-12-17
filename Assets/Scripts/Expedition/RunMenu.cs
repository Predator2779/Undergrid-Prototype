using System;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Undergrid.Expedition
{
    /// <summary>Показывает страницы стартового экрана или меню паузы на Canvas.</summary>
    internal sealed class RunMenu
    {
        private enum Page { Title, World, Pause, Audio, Journal }
        private static readonly Color Ink = new(0.048f, 0.076f, 0.11f, 0.99f);
        private static readonly Color Muted = new(0.15f, 0.23f, 0.30f);
        private static readonly Color Accent = new(0.42f, 0.94f, 0.78f);
        private static readonly Color TextColor = new(0.91f, 0.95f, 0.97f);
        internal static float Music { get; private set; } = PlayerPrefs.GetFloat("undergrid.music", 0.30f);
        internal static float Effects { get; private set; } = PlayerPrefs.GetFloat("undergrid.effects", 0.75f);

        private readonly GameObject _canvas;
        private readonly RectTransform _panel;
        private readonly Func<bool> _save;
        private readonly bool _titleScene;
        private enum WorldPage { Map, Minerals, Motion, Structures }
        private WorldPage _worldPage;
        private RunArchive.WorldOptions _draft = RunArchive.WorldOptions.Defaults();
        private GameObject _entries;
        private Page _page;
        private Page _previous;
        private bool _ready;
        private string _message;
        private RunArchive.WorldOptions _pendingWorld;
        private Func<AssignmentRow[]> _journal;
        internal bool IsOpen => _canvas && _canvas.activeSelf;

        internal RunMenu(Transform root, Func<bool> save, Sprite panorama = null, Sprite carrier = null)
        {
            _save = save;
            _titleScene = save == null;
            if (!UnityEngine.Object.FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include))
            {
                var events = new GameObject("Ввод интерфейса", typeof(EventSystem), typeof(StandaloneInputModule));
                events.transform.SetParent(root, false);
            }
            _canvas = new GameObject("Меню рейса", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvas.transform.SetParent(root, false);
            var canvas = _canvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1400;
            var scaler = _canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1024, 576);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var shade = Picture(_canvas.transform, new Color(0.015f, 0.026f, 0.044f, 0.84f));
            var backdrop = (RectTransform)shade.transform;
            backdrop.anchorMin = Vector2.zero;
            backdrop.anchorMax = Vector2.one;
            backdrop.offsetMin = backdrop.offsetMax = Vector2.zero;
            var panel = Picture(backdrop, Ink);
            _panel = (RectTransform)panel.transform;
            _panel.sizeDelta = _titleScene ? new Vector2(510, 526) : new Vector2(438, 480);
            if (_titleScene) BuildTitleBackdrop(shade, panorama, carrier);
            _canvas.SetActive(false);
        }

        internal void ShowTitle() => Open(Page.Title);

        internal void ShowJournal(Func<AssignmentRow[]> entries)
        {
            if (IsOpen)
            {
                if (_page == Page.Journal) Hide();
                return;
            }
            _journal = entries;
            Open(Page.Journal);
        }

        internal void MarkRunning()
        {
            _ready = true;
            Hide();
        }

        internal void Escape()
        {
            if (_pendingWorld != null)
            {
                _pendingWorld = null;
                Draw();
                return;
            }
            if (_page == Page.Audio && IsOpen) { Open(_previous); return; }
            if (_page == Page.World && IsOpen) { Open(Page.Title); return; }
            if (!_ready) return;
            if (IsOpen) Hide();
            else Open(Page.Pause);
        }

        private void Open(Page page)
        {
            _page = page;
            _panel.sizeDelta = _titleScene
                ? new Vector2(510, page == Page.World ? 546 : 526)
                : new Vector2(438, page == Page.Journal ? 540 : 480);
            _pendingWorld = null;
            _message = null;
            _canvas.SetActive(true);
            if (!_titleScene) Time.timeScale = 0;
            Draw();
        }

        private void Hide()
        {
            Time.timeScale = 1;
            _canvas.SetActive(false);
        }

        private void Draw()
        {
            if (_entries)
            {
                _entries.SetActive(false);
                UnityEngine.Object.Destroy(_entries);
            }

            _entries = new GameObject("Действия", typeof(RectTransform), typeof(VerticalLayoutGroup));
            var entries = (RectTransform)_entries.transform;
            entries.SetParent(_panel, false);
            entries.anchorMin = Vector2.zero;
            entries.anchorMax = Vector2.one;
            entries.offsetMin = new Vector2(35, 29);
            entries.offsetMax = new Vector2(-35, -28);
            var layout = entries.GetComponent<VerticalLayoutGroup>();
            layout.spacing = _page == Page.World ? 5 : 8;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            Label("Undergrid", 34, Accent, 52);

            if (RunArchive.Launching)
            {
                Label("Подготовка сектора…", 24, TextColor, 42);
                return;
            }

            if (_pendingWorld != null)
            {
                Label("Заменить сохранённый рейс?", 22, TextColor, 42);
                Label("Новый сектор займёт текущий слот сохранения.", 15, TextColor, 38);
                Button("Начать новый рейс", () => Launch(_pendingWorld), accent: true);
                Button("Вернуться", () => { _pendingWorld = null; Draw(); });
                return;
            }

            switch (_page)
            {
                case Page.Title:
                    Label("Станция  ·  Пояс астероидов", 15, TextColor, 30);
                    Button("Продолжить", () =>
                    {
                        if (RunArchive.TryRead(out var save)) Launch(save.options, save);
                        else { _message = "Сохранённый рейс недоступен"; Draw(); }
                    }, RunArchive.HasSave, true);
                    Button("Начать стандартный рейс", () => StartWorld(RunArchive.WorldOptions.Defaults()));
                    Button("Создать мир", () => Open(Page.World));
                    Button("Громкость", () => Audio(Page.Title));
                    break;
                case Page.World:
                    Label("Новый сектор", 24, TextColor, 34);
                    WorldFields();
                    break;
                case Page.Pause:
                    Label("ПАУЗА", 23, TextColor, 36);
                    Button("Продолжить", Hide, accent: true);
                    Button("Громкость", () => Audio(Page.Pause));
                    Button("Сохранить", () => { _message = _save() ? "Игра сохранена" : "Сохранение недоступно"; Draw(); });
                    Button("Выйти в меню", () =>
                    {
                        Time.timeScale = 1;
                        UnityEngine.SceneManagement.SceneManager.LoadScene(RunArchive.TitleScene);
                    });
                    break;
                case Page.Journal:
                    Label("Журнал заданий", 24, TextColor, 35);
                    var jobs = _journal();
                    if (jobs.Length == 0) Label("Доступные контракты находятся в терминале станции.", 16, TextColor, 48);
                    foreach (var entry in jobs) JournalRow(entry);
                    Button("Вернуться в рейс  ·  J", Hide, accent: true);
                    break;
                case Page.Audio:
                    Label("Громкость", 23, TextColor, 34);
                    Volume("Музыка", Music, value => { Music = value; PlayerPrefs.SetFloat("undergrid.music", value); });
                    Volume("Эффекты", Effects, value => { Effects = value; PlayerPrefs.SetFloat("undergrid.effects", value); });
                    Button("Готово", () => { PlayerPrefs.Save(); Open(_previous); }, accent: true);
                    break;
            }
            if (!string.IsNullOrEmpty(_message)) Label(_message, 15, Accent, 28);
        }

        private void BuildTitleBackdrop(Image shade, Sprite panorama, Sprite carrier)
        {
            shade.color = new Color(0.022f, 0.045f, 0.076f);
            var art = Picture(shade.transform, new Color(0.67f, 0.77f, 0.92f));
            art.sprite = panorama;
            art.type = Image.Type.Tiled;
            Fit(art.rectTransform);
            if (carrier)
            {
                var ship = Picture(shade.transform, Color.white);
                ship.sprite = carrier;
                ship.raycastTarget = false;
                ship.preserveAspect = true;
                var rect = ship.rectTransform;
                rect.anchorMin = new Vector2(0.53f, 0.25f);
                rect.anchorMax = new Vector2(0.95f, 0.75f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                ship.enabled = Screen.width / (float)Screen.height >= 1.65f;
            }
            var side = Picture(shade.transform, new Color(0.023f, 0.044f, 0.070f, 0.98f)).rectTransform;
            side.anchorMin = Vector2.zero;
            side.anchorMax = new Vector2(0.49f, 1);
            side.offsetMin = side.offsetMax = Vector2.zero;
            side.GetComponent<Image>().raycastTarget = false;
            art.raycastTarget = false;
            _panel.SetAsLastSibling();
            _panel.anchorMin = _panel.anchorMax = new Vector2(0.26f, 0.5f);
            // Узкие окна получают полностью видимую форму при любом формате экрана.
            if (Screen.width / (float)Screen.height < 1.65f)
                _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 0.5f);
        }

        private void WorldFields()
        {
            var tabs = Row();
            WorldTab(tabs, WorldPage.Map, "Карта");
            WorldTab(tabs, WorldPage.Minerals, "Руда");
            WorldTab(tabs, WorldPage.Motion, "Движение");
            WorldTab(tabs, WorldPage.Structures, "Типы");

            switch (_worldPage)
            {
                case WorldPage.Map:
                    WorldInteger("Seed сектора", _draft.seed, value => _draft.seed = value);
                    WorldNumber("Ширина карты, м  (480–16 384)", 2f * _draft.radius, value => _draft.radius = value * 0.5f);
                    WorldNumber($"Средний диаметр астероида, м  (1–{RunArchive.WorldOptions.MaxAverageDiameter})",
                        _draft.averageDiameter, value => _draft.averageDiameter = value);
                    WorldInteger("Разброс от среднего, %  (0–100)", _draft.sizeSpread, value => _draft.sizeSpread = value);
                    WorldNumber("Тел на 100 × 100 м  (0–48)", _draft.density, value => _draft.density = value);
                    WorldInteger("Участки со скоплениями, %", _draft.clusterFrequency, value => _draft.clusterFrequency = value);
                    WorldInteger("Плотность скоплений сверх обычной, %  (0–500)", _draft.clusterDensity,
                        value => _draft.clusterDensity = value);
                    break;
                case WorldPage.Minerals:
                    WorldInteger("Разнообразие руды, %", _draft.oreVariety, value => _draft.oreVariety = value);
                    WorldInteger("Заполненность рудами, %", _draft.oreFill, value => _draft.oreFill = value);
                    Label("0% руды даёт только камень. При 100% все блоки состоят из доступных руд. "
                        + "К-17 имеет фиксированный состав.", 15, TextColor, 51);
                    break;
                case WorldPage.Structures:
                    WorldInteger("Мелкие обломки, %", _draft.debrisPercent, value => _draft.debrisPercent = value);
                    WorldInteger("Подходящие астероиды с тоннелями, %", _draft.tunnelPercent, value => _draft.tunnelPercent = value);
                    break;
                case WorldPage.Motion:
                    WorldInteger("Быстрые среди малых и средних тел, %", _draft.fastBodies, value => _draft.fastBodies = value);
                    WorldNumber("Скорость быстрых тел до, м/с  (0–18)", _draft.fastSpeed, value => _draft.fastSpeed = value);
                    WorldNumber("Медленный дрейф до, м/с  (0–3)", _draft.driftSpeed, value => _draft.driftSpeed = value);
                    WorldNumber("Вращение до, град/с  (0–18)", _draft.spinSpeed, value => _draft.spinSpeed = value);
                    Label("Для каждого тела выбираются направление и скорость в пределах заданных значений.", 15, TextColor, 35);
                    break;
            }

            var files = Row();
            Button("Сохранить JSON", () => PresetOperation(false), parent: files, fontSize: 15);
            Button("Загрузить JSON", () => PresetOperation(true), parent: files, fontSize: 15);
            Button("Скопировать путь", () =>
            {
                GUIUtility.systemCopyBuffer = WorldSettingsFile.PathName;
                _message = "Путь к файлу скопирован";
                Draw();
            }, parent: files, fontSize: 15);

            var launch = Row();
            Button("Сгенерировать", () => StartWorld(_draft.Normalized()), accent: true, parent: launch);
            Button("Назад", () => Open(Page.Title), parent: launch);
        }

        private void WorldTab(Transform row, WorldPage page, string title)
        {
            Button(title, () =>
            {
                _worldPage = page;
                _message = null;
                _draft = _draft.Normalized();
                Draw();
            }, accent: _worldPage == page, parent: row);
        }

        private void WorldInteger(string caption, int initial, Action<int> changed)
        {
            InputRow(caption, initial.ToString(CultureInfo.InvariantCulture)).onValueChanged.AddListener(value =>
            {
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result))
                    changed(result);
            });
        }

        private void WorldNumber(string caption, float initial, Action<float> changed)
        {
            InputRow(caption, initial.ToString("0.##", CultureInfo.InvariantCulture), decimalNumber: true)
                .onValueChanged.AddListener(value =>
                {
                    if (float.TryParse(value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float result))
                        changed(result);
                });
        }

        private void PresetOperation(bool load)
        {
            try
            {
                if (load) _draft = WorldSettingsFile.Load();
                else
                {
                    _draft = _draft.Normalized();
                    WorldSettingsFile.Save(_draft);
                }
                _message = load ? "Настройки загружены из JSON" : "Настройки записаны в JSON";
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
            {
                _message = load ? "Не удалось загрузить файл настроек" : "Не удалось сохранить файл настроек";
                Debug.LogWarning($"{_message}: {exception.Message}");
            }
            Draw();
        }

        private void StartWorld(RunArchive.WorldOptions options)
        {
            if (!RunArchive.HasSave)
            {
                Launch(options);
                return;
            }
            _pendingWorld = options;
            Draw();
        }

        private void Launch(RunArchive.WorldOptions world, RunArchive.Snapshot saved = null)
        {
            RunArchive.Start(world, saved);
            Draw();
        }

        private void Audio(Page back)
        {
            _previous = back;
            Open(Page.Audio);
        }

        private void Volume(string title, float value, Action<float> changed)
        {
            Label($"{title}   {value * 100:0}%", 19, TextColor, 30);
            var row = Row();
            Button("Тише", () => { changed(Mathf.Clamp01(value - 0.1f)); Draw(); }, parent: row);
            Button("Громче", () => { changed(Mathf.Clamp01(value + 0.1f)); Draw(); }, parent: row);
        }

        private void JournalRow(AssignmentRow entry)
        {
            var row = Row();
            row.GetComponent<LayoutElement>().preferredHeight = 57;
            var caption = MakeText(row, entry.Title + "\n" + entry.Detail, 14, TextColor, TextAnchor.MiddleLeft);
            var sizing = caption.gameObject.AddComponent<LayoutElement>();
            sizing.minWidth = 0;
            sizing.preferredWidth = 0;
            sizing.flexibleWidth = 1;
            caption.resizeTextForBestFit = true;
            caption.resizeTextMinSize = 12;
            caption.resizeTextMaxSize = 14;
            if (entry.Apply == null) return;
            var column = new GameObject("Отслеживание задания", typeof(RectTransform), typeof(LayoutElement));
            column.transform.SetParent(row, false);
            var layout = column.GetComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = 44;
            var box = Picture(column.transform, entry.Tracked ? Accent : Muted);
            box.rectTransform.sizeDelta = new Vector2(32, 32);
            var toggle = box.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = box;
            var shortStroke = Picture(box.transform, Ink).rectTransform;
            shortStroke.sizeDelta = new Vector2(8, 3);
            shortStroke.anchoredPosition = new Vector2(-4, -2);
            shortStroke.localRotation = Quaternion.Euler(0, 0, -45);
            shortStroke.GetComponent<Image>().raycastTarget = false;
            var longStroke = Picture(box.transform, Ink).rectTransform;
            longStroke.sizeDelta = new Vector2(14, 3);
            longStroke.anchoredPosition = new Vector2(3, 0);
            longStroke.localRotation = Quaternion.Euler(0, 0, 45);
            longStroke.GetComponent<Image>().raycastTarget = false;
            shortStroke.gameObject.SetActive(entry.Tracked);
            longStroke.gameObject.SetActive(entry.Tracked);
            toggle.isOn = entry.Tracked;
            toggle.onValueChanged.AddListener(_ => { entry.Apply(); Draw(); });
        }

        private InputField InputRow(string name, string value, bool decimalNumber = false)
        {
            var row = Row();
            var caption = MakeText(row, name, 16, TextColor, TextAnchor.MiddleLeft);
            var captionLayout = caption.gameObject.AddComponent<LayoutElement>();
            captionLayout.minWidth = 0;
            captionLayout.preferredWidth = 0;
            captionLayout.flexibleWidth = 1;
            caption.resizeTextForBestFit = true;
            caption.resizeTextMinSize = 12;
            caption.resizeTextMaxSize = 16;
            var background = Picture(row, Muted);
            var inputLayout = background.gameObject.AddComponent<LayoutElement>();
            inputLayout.minWidth = inputLayout.preferredWidth = 108;
            var box = background.gameObject.AddComponent<InputField>();
            var label = MakeText(background.transform, string.Empty, 18, TextColor, TextAnchor.MiddleCenter);
            Fit(label.rectTransform);
            box.textComponent = label;
            box.contentType = decimalNumber ? InputField.ContentType.DecimalNumber : InputField.ContentType.IntegerNumber;
            box.characterLimit = 11;
            box.text = value;
            return box;
        }

        private Transform Row()
        {
            var row = new GameObject("Параметр", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(_entries.transform, false);
            row.GetComponent<LayoutElement>().preferredHeight = 32;
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 10;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            return row.transform;
        }

        private void Label(string value, int size, Color tint, float height)
        {
            Text label = MakeText(_entries.transform, value, size, tint, TextAnchor.MiddleLeft);
            label.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = Mathf.Max(11, size - 7);
            label.resizeTextMaxSize = size;
        }

        private void Button(string caption, Action clicked, bool enabled = true, bool accent = false, Transform parent = null, int fontSize = 18)
        {
            var graphic = Picture(parent ? parent : _entries.transform, accent ? Accent : Muted);
            var button = graphic.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(0.83f, 0.93f, 0.98f);
            colors.pressedColor = new Color(0.68f, 0.80f, 0.87f);
            button.colors = colors;
            button.targetGraphic = graphic;
            button.interactable = enabled;
            button.onClick.AddListener(() => clicked());
            var layout = graphic.gameObject.AddComponent<LayoutElement>();
            layout.preferredHeight = 41;
            if (parent) layout.flexibleWidth = 1;
            Text label = MakeText(graphic.transform, caption, fontSize, accent ? Ink : TextColor, TextAnchor.MiddleCenter);
            Fit(label.rectTransform);
        }

        private static Image Picture(Transform parent, Color tint)
        {
            var obj = new GameObject("Панель", typeof(RectTransform), typeof(Image));
            obj.transform.SetParent(parent, false);
            var graphic = obj.GetComponent<Image>();
            graphic.color = tint;
            return graphic;
        }

        private Text MakeText(Transform parent, string value, int size, Color tint, TextAnchor align)
        {
            var obj = new GameObject("Текст", typeof(RectTransform), typeof(Text));
            obj.transform.SetParent(parent, false);
            var label = obj.GetComponent<Text>();
            label.text = value;
            label.font = InterfaceFont.Regular;
            label.fontSize = size;
            label.alignment = align;
            label.color = tint;
            label.raycastTarget = false;
            return label;
        }

        private static void Fit(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
