using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Undergrid.Expedition
{
    /// <summary>Показывает главное меню, генератор мира и паузу в сцене рейса.</summary>
    internal sealed class RunMenu
    {
        private enum Page { Title, World, Pause, Audio }
        private static readonly Color Ink = new(0.048f, 0.076f, 0.11f, 0.99f);
        private static readonly Color Muted = new(0.15f, 0.23f, 0.30f);
        private static readonly Color Accent = new(0.42f, 0.94f, 0.78f);
        private static readonly Color TextColor = new(0.91f, 0.95f, 0.97f);
        internal static float Music { get; private set; } = PlayerPrefs.GetFloat("undergrid.music", 0.30f);
        internal static float Effects { get; private set; } = PlayerPrefs.GetFloat("undergrid.effects", 0.75f);

        private readonly GameObject _canvas;
        private readonly RectTransform _panel;
        private readonly Font _font;
        private readonly Func<bool> _save;
        private GameObject _entries;
        private Page _page;
        private Page _previous;
        private bool _ready;
        private bool _confirmRestart;
        private string _message;
        private RunArchive.WorldOptions _pendingWorld;
        internal bool IsOpen => _canvas && _canvas.activeSelf;

        internal RunMenu(Transform root, Func<bool> save)
        {
            _save = save;
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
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
            scaler.matchWidthOrHeight = 0.5f;
            var shade = Picture(_canvas.transform, new Color(0.015f, 0.026f, 0.044f, 0.84f));
            var backdrop = (RectTransform)shade.transform;
            backdrop.anchorMin = Vector2.zero;
            backdrop.anchorMax = Vector2.one;
            backdrop.offsetMin = backdrop.offsetMax = Vector2.zero;
            var panel = Picture(backdrop, Ink);
            _panel = (RectTransform)panel.transform;
            _panel.sizeDelta = new Vector2(438, 480);
            _canvas.SetActive(false);
        }

        internal void ShowTitle() => Open(Page.Title);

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
            _confirmRestart = false;
            _pendingWorld = null;
            _message = null;
            _canvas.SetActive(true);
            Time.timeScale = 0;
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
            layout.spacing = 8;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            Label("UNDERGRID", 32, Accent, 49);

            if (_pendingWorld != null)
            {
                Label("Заменить сохранённый рейс?", 22, TextColor, 42);
                Label("Новый сектор займёт текущий слот сохранения.", 15, TextColor, 38);
                Button("Начать новый рейс", () => RunArchive.Start(_pendingWorld), accent: true);
                Button("Вернуться", () => { _pendingWorld = null; Draw(); });
                return;
            }

            switch (_page)
            {
                case Page.Title:
                    Label("Станция  ·  Пояс астероидов", 15, TextColor, 30);
                    Button("Продолжить", () =>
                    {
                        if (RunArchive.TryRead(out var save)) RunArchive.Start(save.options, save);
                        else { _message = "Сохранённый рейс недоступен"; Draw(); }
                    }, RunArchive.HasSave, true);
                    Button("Начать стандартный рейс", () => StartWorld(new RunArchive.WorldOptions()));
                    Button("Создать мир", () => Open(Page.World));
                    Button("Громкость", () => Audio(Page.Title));
                    break;
                case Page.World:
                    Label("Новый сектор", 24, TextColor, 34);
                    var seed = InputRow("Seed", "913");
                    var radius = InputRow("Радиус, м   320–1280", "640");
                    var count = InputRow("Плотность   40–400 тел", "260");
                    Button("Сгенерировать", () =>
                    {
                        if (!int.TryParse(seed.text, out int number)) number = 913;
                        if (!int.TryParse(radius.text, out int meters)) meters = 640;
                        if (!int.TryParse(count.text, out int bodies)) bodies = 260;
                        StartWorld(new RunArchive.WorldOptions
                        {
                            seed = number, radius = Mathf.Clamp(meters, 320, 1280), count = Mathf.Clamp(bodies, 40, 400)
                        });
                    }, accent: true);
                    Button("Назад", () => Open(Page.Title));
                    break;
                case Page.Pause:
                    Label("Рейс приостановлен", 23, TextColor, 34);
                    Button("Продолжить", Hide, accent: true);
                    Button("Громкость", () => Audio(Page.Pause));
                    Button("Сохранить рейс", () => { _message = _save() ? "Рейс сохранён" : "Сохранение недоступно"; Draw(); });
                    Button(_confirmRestart ? "Подтвердить перезапуск" : "Начать рейс заново", () =>
                    {
                        if (_confirmRestart) RunArchive.Start(RunArchive.Options ?? new RunArchive.WorldOptions());
                        else { _confirmRestart = true; _message = "Текущий рейс будет сброшен"; Draw(); }
                    });
                    Button("Сохранить и выйти в меню", () =>
                    {
                        if (!_save()) { _message = "Сохранение недоступно"; Draw(); return; }
                        Time.timeScale = 1;
                        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
                    });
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

        private void StartWorld(RunArchive.WorldOptions options)
        {
            if (!RunArchive.HasSave)
            {
                RunArchive.Start(options);
                return;
            }
            _pendingWorld = options;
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

        private InputField InputRow(string name, string value)
        {
            var row = Row();
            MakeText(row, name, 16, TextColor, TextAnchor.MiddleLeft);
            var background = Picture(row, Muted);
            background.GetComponent<RectTransform>().sizeDelta = new Vector2(108, 38);
            var box = background.gameObject.AddComponent<InputField>();
            var label = MakeText(background.transform, string.Empty, 18, TextColor, TextAnchor.MiddleCenter);
            Fit(label.rectTransform);
            box.textComponent = label;
            box.contentType = InputField.ContentType.IntegerNumber;
            box.characterLimit = 11;
            box.text = value;
            return box;
        }

        private Transform Row()
        {
            var row = new GameObject("Параметр", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(_entries.transform, false);
            row.GetComponent<LayoutElement>().preferredHeight = 38;
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 10;
            return row.transform;
        }

        private void Label(string value, int size, Color tint, float height)
        {
            Text label = MakeText(_entries.transform, value, size, tint, TextAnchor.MiddleLeft);
            label.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
        }

        private void Button(string caption, Action clicked, bool enabled = true, bool accent = false, Transform parent = null)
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
            graphic.gameObject.AddComponent<LayoutElement>().preferredHeight = 41;
            Text label = MakeText(graphic.transform, caption, 18, accent ? Ink : TextColor, TextAnchor.MiddleCenter);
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
            label.font = _font;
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
