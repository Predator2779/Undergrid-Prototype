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
                Label(608, 36, $"Глыба    {_flight.Tow.Value} кр.", Amber, _text);
            }
            float energy = cargo.OnBoard ? _flight.Fuel : cargo.Charge;
            string supply = cargo.OnBoard ? "Топливо" : "Заряд";
            Label(width - 230, 9, $"{supply}    {energy:0}%", Color.white, _text);
            Fill(new Rect(width - 228, 44, 197, 6), Color.gray);
            Fill(new Rect(width - 228, 44, 1.97f * energy, 6), energy > 25 ? Aqua : Amber);

            Vector2 offset = _flight.LocalDestination;
            string target = !cargo.OnBoard ? "Корабль" :
                _flight.Returning ? "Станция" : "Медная жила";
            if (cargo.OnBoard ? !_flight.Returning || !_flight.AtStation : !_flight.NearShip)
            {
                string horizontal = Mathf.Abs(offset.x) < 1 ? "" : offset.x > 0 ? " вправо" : " влево";
                string vertical = Mathf.Abs(offset.y) < 1 ? "" : offset.y > 0 ? " вверх" : " вниз";
                Label(24, 85, $"{target}    {offset.magnitude:0.0} м  /{horizontal}{vertical}", Aqua, _heading);
            }

            float x = width / 2;
            if (_flight.Progress > 0)
            {
                Fill(new Rect(x - 70, height / 2 + 44, 140, 6), Panel);
                Fill(new Rect(x - 70, height / 2 + 44, 140 * _flight.Progress, 6), Amber);
            }
            Fill(new Rect(0, height - 79, width, 79), Panel);
            GUI.color = Amber;
            GUI.Label(new Rect(0, height - 74, width, 32), _flight.Notice ?? Hint(cargo), _center);
            GUI.color = Color.white;
            string controls = cargo.OnBoard ? "F   Выйти / продать       T   Зацепить" : "Q/E   Вращение       ЛКМ   Копать       F   На борт";
            if (_flight.Tow) controls = "F   Продать       T   Отцепить";
            string move = _flight.Walking ? "A/D   Идти       W   Взлететь" : "WASD   Движение";
            if (_flight.Walking) controls = "ЛКМ   Копать       F   На борт";
            GUI.Label(new Rect(0, height - 41, width, 30),
                $"{move}       {controls}       R   Заново", _center);
            GUI.matrix = original;
            GUI.color = previous;
        }

        private string Hint(Sortie cargo)
        {
            if (!cargo.OnBoard)
            {
                if (_flight.NearShip && cargo.PackCount > 0)
                    return "F   Перенести руду в трюм и вернуться на борт";
                if (cargo.PackCount == cargo.PackSize || cargo.HoldCount + cargo.PackCount >= cargo.HoldSize)
                    return "Вернитесь к кораблю и нажмите F для разгрузки";
                return "Удерживайте ЛКМ на меди или срежьте бирюзовую перемычку";
            }
            if (_flight.Tow)
            {
                if (!_flight.AtStation) return "Доставьте глыбу на станцию";
                return _flight.TowInPort ? "F   Сдать глыбу вместе с трюмом" : "Подтяните глыбу ближе к станции";
            }
            if (_flight.HasFragments && !_flight.AtStation)
                return "Наведите на обломок и нажмите T для захвата тросом";
            if (cargo.HoldCount > 0)
                return _flight.AtStation ? "Нажмите F, чтобы продать груз" : "Доставьте руду на станцию";
            if (_flight.Depleted) return "Жила исчерпана. Нажмите R, чтобы повторить рейс";
            if (_flight.AtStation && cargo.Credits > 0)
                return "Рейс завершён. Можно лететь за новой партией";
            return "Подлетите к астероиду и нажмите F у поверхности";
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
