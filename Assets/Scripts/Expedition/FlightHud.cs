using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Показывает параметры рейса, цели компаса и подсказки у прицела.</summary>
    [RequireComponent(typeof(FirstFlight))]
    public sealed class FlightHud : MonoBehaviour
    {
        private FirstFlight _flight;
        private GUIStyle _body;
        private GUIStyle _title;
        private GUIStyle _center;
        private GUIStyle _small;
        private static readonly Color Panel = new(0.035f, 0.057f, 0.09f, 0.91f);
        private static readonly Color Aqua = new(0.43f, 0.94f, 0.79f);
        private static readonly Color Ice = new(0.48f, 0.76f, 0.99f);
        private static readonly Color Amber = new(1f, 0.73f, 0.41f);
        private static readonly Color Dim = new(0.69f, 0.76f, 0.85f);
        private static readonly Color Track = new(0.24f, 0.30f, 0.39f, 0.8f);

        private void Awake() => _flight = GetComponent<FirstFlight>();

        private void OnGUI()
        {
            if (_flight.MenuOpen) return;
            if (_flight.Port.IsOpen || Event.current.type != EventType.Repaint) return;
            _body ??= new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleLeft };
            _title ??= new GUIStyle(_body) { fontSize = 19, fontStyle = FontStyle.Bold };
            _center ??= new GUIStyle(_body) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _small ??= new GUIStyle(_body) { fontSize = 12 };
            Matrix4x4 original = GUI.matrix;
            Color previous = GUI.color;
            float scale = Mathf.Min(Screen.width / 1024f, Screen.height / 576f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            Sortie cargo = _flight.Cargo;

            Card(new Rect(18, 18, 236, 84), Aqua);
            Text(new Rect(31, 26, 201, 26), _flight.InsideStation ? "СТАНЦИЯ" : _flight.InsideCarrier ? "ПАЛУБА" : cargo.OnBoard ? "ПЕРЕВОЗЧИК" : "СТАРАТЕЛЬ", Color.white, _title);
            Text(new Rect(31, 54, 220, 22), $"Трюм {cargo.HoldCount}/{cargo.HoldSize}     Ранец {cargo.PackCount}/{cargo.PackSize}", Dim, _body);
            Text(new Rect(31, 77, 220, 19), $"{cargo.Credits} кр.     Груз {cargo.CargoValue} кр.", Amber, _small);

            Card(new Rect(width - 254, 18, 236, 84), Ice);
            Bar(width - 240, 26, _flight.HasAir ? "Кислород   ∞" : $"Кислород   {_flight.Oxygen:0}%",
                _flight.Oxygen, _flight.Oxygen <= 22 ? Amber : Ice);
            Bar(width - 240, 59, cargo.OnBoard ? $"Топливо   {_flight.Fuel:0}%" : $"Заряд   {cargo.Charge:0}%",
                cargo.OnBoard ? _flight.Fuel : cargo.Charge, Aqua);

            if (_flight.InsideCarrier) DrawCarrierLabels(width, height, scale);
            else DrawCompass(width - 89, 180);
            Card(new Rect(18, 110, 388, 32), Aqua);
            Text(new Rect(30, 111, 369, 29), _flight.ContractObjective, Aqua, _small);
            string hint = _flight.Notice ?? _flight.NearbyAction;
            if (hint != null)
            {
                Card(new Rect(width / 2 - 235, height - 65, 470, 43), Amber);
                Text(new Rect(width / 2 - 229, height - 61, 458, 34), hint, Color.white, _center);
            }
            if (_flight.PickupLabel != null)
            {
                Card(new Rect(width / 2 - 128, height - 114, 256, 34), Aqua);
                Text(new Rect(width / 2 - 123, height - 111, 246, 27), _flight.PickupLabel, Aqua, _center);
            }

            Vector2 pointer = new(Input.mousePosition.x / scale, height - Input.mousePosition.y / scale);
            if (!cargo.OnBoard && !_flight.InsideStation && !_flight.Climbing) Reticle(pointer);
            if (_flight.HoverLabel != null)
            {
                float labelWidth = Mathf.Clamp(_body.CalcSize(new GUIContent(_flight.HoverLabel)).x + 25, 82, 260);
                float x = pointer.x + labelWidth + 23 <= width ? pointer.x + 16 : pointer.x - labelWidth - 16;
                x = Mathf.Clamp(x, 8, width - labelWidth - 8);
                float y = Mathf.Clamp(pointer.y + 14, 8, height - 32);
                Card(new Rect(x, y, labelWidth, 25), Aqua);
                Text(new Rect(x + 9, y + 1, labelWidth - 15, 23), _flight.HoverLabel, Color.white, _body);
            }

            GUI.matrix = original;
            GUI.color = previous;
        }

        private void DrawCarrierLabels(float width, float height, float scale)
        {
            CarrierLabel(CarrierInterior.Spot.RearHatch, "Задний люк", width, height, scale);
            CarrierLabel(CarrierInterior.Spot.Hold, "Трюм", width, height, scale);
            CarrierLabel(CarrierInterior.Spot.Helm, "Кабина", width, height, scale);
            CarrierLabel(CarrierInterior.Spot.FrontHatch, "Передний люк", width, height, scale);
        }

        private void CarrierLabel(CarrierInterior.Spot spot, string label, float width, float height, float scale)
        {
            Vector3 marker = _flight.CarrierMarker(spot);
            float x = Mathf.Clamp(marker.x / scale - 53, 12, width - 118);
            float y = Mathf.Clamp(height - marker.y / scale - 30, 106, height - 90);
            Card(new Rect(x, y, 106, 23), Ice);
            Text(new Rect(x + 4, y, 98, 23), label, Dim, _center);
        }

        private void Bar(float x, float y, string name, float percentage, Color color)
        {
            Text(new Rect(x, y, 205, 19), name, Dim, _small);
            Fill(new Rect(x, y + 21, 208, 4), Track);
            Fill(new Rect(x, y + 21, 208 * Mathf.Clamp01(percentage / 100), 4), color);
        }

        private void DrawCompass(float x, float y)
        {
            const float radius = 43;
            Card(new Rect(x - 64, y - 64, 128, 132), Aqua);
            for (int i = 0; i < 16; i++)
            {
                float angle = i * Mathf.PI * 2 / 16;
                Vector2 mark = new(x + radius * Mathf.Cos(angle), y + radius * Mathf.Sin(angle));
                float size = i % 4 == 0 ? 3 : 2;
                Fill(new Rect(mark.x - size / 2, mark.y - size / 2, size, size), Track);
            }
            Fill(new Rect(x - 2, y - 2, 4, 4), Dim);
            Vector2 station = _flight.StationOffset;
            Mark(x, y, radius - 5, station, "С", Aqua);
            if (_flight.Cargo.OnBoard)
            {
                if (!_flight.Contract.Reinforced || _flight.Contract.Completed)
                    Mark(x, y, radius - 10, _flight.RockOffset, "А", Amber);
                if (_flight.SampleOffset is Vector2 sample)
                    Mark(x, y, radius - 16, sample, "К", Color.white);
                if (_flight.RecoveryOffset is Vector2 recovery)
                    Mark(x, y, radius - 10, recovery, "П", Amber);
            }
            else if (_flight.Docked)
                Mark(x, y, radius - 10, _flight.DockOffset, "Т", Amber);
            else
                Mark(x, y, radius - 10, _flight.LocalDestination, "К", Amber);
            string label = _flight.Docked ? "Платформа" : $"Станция {station.magnitude:0.0} м";
            Text(new Rect(x - 62, y + 46, 124, 21), label, Aqua, _center);
        }

        private void Mark(float x, float y, float radius, Vector2 direction, string label, Color color)
        {
            if (direction.sqrMagnitude < 0.5f) return;
            direction = direction.normalized;
            Text(new Rect(x + direction.x * radius - 12, y - direction.y * radius - 12, 24, 24), label, color, _center);
        }

        private static void Reticle(Vector2 p)
        {
            Fill(new Rect(p.x - 12, p.y - 0.55f, 8, 1.1f), Aqua);
            Fill(new Rect(p.x + 4, p.y - 0.55f, 8, 1.1f), Aqua);
            Fill(new Rect(p.x - 0.55f, p.y - 12, 1.1f, 8), Aqua);
            Fill(new Rect(p.x - 0.55f, p.y + 4, 1.1f, 8), Aqua);
            Fill(new Rect(p.x - 1, p.y - 1, 2, 2), Color.white);
        }

        private static void Card(Rect rect, Color accent)
        {
            Fill(rect, Panel);
            Fill(new Rect(rect.x, rect.y, 3, rect.height), accent);
        }

        private static void Fill(Rect area, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
        }

        private static void Text(Rect area, string value, Color color, GUIStyle style)
        {
            GUI.color = color;
            GUI.Label(area, value, style);
        }
    }
}
