using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Показывает ближайшее действие, состояние груза и направление к цели рейса.</summary>
    [RequireComponent(typeof(FirstFlight))]
    public sealed class FlightHud : MonoBehaviour
    {
        private FirstFlight _flight;
        private GUIStyle _text;
        private GUIStyle _heading;
        private GUIStyle _center;
        private static readonly Color Panel = new(0.035f, 0.066f, 0.12f, 0.94f);
        private static readonly Color Aqua = new(0.39f, 0.92f, 0.88f);
        private static readonly Color Amber = new(1f, 0.7f, 0.35f);

        private void Awake() => _flight = GetComponent<FirstFlight>();

        private void OnGUI()
        {
            if (_flight.Port.IsOpen)
            {
                _flight.Port.Draw(_flight.Cargo);
                return;
            }
            if (Event.current.type != EventType.Repaint) return;
            _text ??= new GUIStyle(GUI.skin.label) { fontSize = 17 };
            _heading ??= new GUIStyle(_text) { fontStyle = FontStyle.Bold };
            _center ??= new GUIStyle(_heading) { alignment = TextAnchor.MiddleCenter };

            Matrix4x4 original = GUI.matrix;
            Color previous = GUI.color;
            float scale = Mathf.Min(Screen.width / 1024f, Screen.height / 576f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            Sortie cargo = _flight.Cargo;
            Fill(new Rect(0, 0, width, 72), Panel);
            Label(24, 9, "UNDERGRID", Aqua, _heading);
            Label(24, 36, cargo.OnBoard ? "ПЕРЕВОЗЧИК" : _flight.Walking ? "НА ПОВЕРХНОСТИ" : "НЕВЕСОМОСТЬ", Color.white, _text);
            Label(212, 9, $"Трюм    {cargo.HoldCount} / {cargo.HoldSize}", Color.white, _text);
            Label(212, 36, $"Ранец    {cargo.PackCount} / {cargo.PackSize}", Color.white, _text);
            Label(420, 9, $"Груз    {cargo.CargoValue} кр.", Amber, _heading);
            Label(420, 36, $"Счёт    {cargo.Credits} кр.", Color.white, _text);
            if (_flight.Tow)
            {
                Label(608, 9, $"Трос    {_flight.Tow.Body.mass:0.#} т", Aqua, _heading);
            }
            float energy = cargo.OnBoard ? _flight.Fuel : cargo.Charge;
            string supply = cargo.OnBoard ? "Топливо" : "Заряд";
            Label(width - 230, 9, $"{supply}    {energy:0}%", Color.white, _text);
            Fill(new Rect(width - 228, 44, 197, 6), Color.gray);
            Fill(new Rect(width - 228, 44, 1.97f * energy, 6), energy > 25 ? Aqua : Amber);

            DrawCompass(width - 91, 158);
            string hint = _flight.Notice ?? _flight.NearbyAction;
            if (hint != null)
            {
                Fill(new Rect(width / 2 - 200, height - 79, 400, 40), Panel);
                GUI.color = Amber;
                GUI.Label(new Rect(width / 2 - 200, height - 76, 400, 32), hint, _center);
            }
            GUI.matrix = original;
            GUI.color = previous;
        }

        private void DrawCompass(float x, float y)
        {
            const float radius = 53f;
            Fill(new Rect(x - 71, y - 69, 142, 153), Panel);
            GUI.color = Color.white;
            for (int i = 0; i < 24; i++)
            {
                float angle = i * Mathf.PI * 2 / 24;
                Vector2 mark = new(x + radius * Mathf.Cos(angle), y + radius * Mathf.Sin(angle));
                float size = i % 6 == 0 ? 4 : 2;
                Fill(new Rect(mark.x - size / 2, mark.y - size / 2, size, size), Color.gray);
            }
            Fill(new Rect(x - 2, y - 2, 4, 4), Color.white);

            Vector2 station = _flight.StationOffset;
            Mark(x, y, radius - 4, station, "С", Aqua);
            if (_flight.Cargo.OnBoard)
                Mark(x, y, radius - 11, _flight.RockOffset, "А", Amber);
            else if (_flight.Docked)
                Mark(x, y, radius - 11, _flight.DockOffset, "Т", Amber);
            else
                Mark(x, y, radius - 11, _flight.LocalDestination, "К", Amber);

            string label = _flight.Docked ? "Платформа" : $"Станция {station.magnitude:0.0} м";
            GUI.color = Aqua;
            GUI.Label(new Rect(x - 70, y + 56, 140, 27), label, _center);
        }

        private void Mark(float x, float y, float radius, Vector2 direction, string label, Color color)
        {
            direction = direction.normalized;
            GUI.color = color;
            GUI.Label(new Rect(x + direction.x * radius - 12, y - direction.y * radius - 12, 24, 24), label, _center);
        }

        private static void Fill(Rect area, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
        }

        private static void Label(float x, float y, string text, Color color, GUIStyle style)
        {
            GUI.color = color;
            GUI.Label(new Rect(x, y, 400, 28), text, style);
        }
    }
}
