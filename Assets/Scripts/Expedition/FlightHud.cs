using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Показывает параметры скафандра и корабля, задания и навигационные метки у краёв экрана.</summary>
    [RequireComponent(typeof(FirstFlight))]
    public sealed class FlightHud : MonoBehaviour
    {
        private FirstFlight _flight;
        private GUIStyle _body, _large, _center, _small, _right, _objective;
        private readonly GUIContent _objectiveText = new();
        private readonly GUIContent _carrierLabel = new();
        private Rect _lastBeacon;
        private static readonly Color Ink = new(0.026f, 0.045f, 0.071f, 0.91f);
        private static readonly Color Mint = new(0.48f, 0.95f, 0.82f);
        private static readonly Color Ice = new(0.49f, 0.79f, 1f);
        private static readonly Color Amber = new(1f, 0.74f, 0.47f);
        private static readonly Color Dim = new(0.69f, 0.76f, 0.85f);
        private static readonly Color Track = new(0.19f, 0.26f, 0.34f, 0.95f);

        private void Awake() => _flight = GetComponent<FirstFlight>();

        private void OnGUI()
        {
            if (_flight.MenuOpen || _flight.Port.IsOpen || Event.current.type != EventType.Repaint) return;
            _body ??= new GUIStyle(GUI.skin.label) { font = InterfaceFont.Regular, fontSize = 14, alignment = TextAnchor.MiddleLeft };
            _large ??= new GUIStyle(_body) { font = InterfaceFont.Bold, fontSize = 24 };
            _center ??= new GUIStyle(_body) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
            _small ??= new GUIStyle(_body) { fontSize = 12 };
            _right ??= new GUIStyle(_small) { alignment = TextAnchor.MiddleRight };
            _objective ??= new GUIStyle(_small) { wordWrap = true };

            Matrix4x4 matrix = GUI.matrix;
            Color color = GUI.color;
            float scale = Mathf.Min(Screen.width / 1024f, Screen.height / 576f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            Sortie cargo = _flight.Cargo;

            DrawWallet(cargo);
            DrawTelemetry(cargo, width);
            DrawJobs();
            _lastBeacon = default;
            var bounds = Rect.MinMaxRect(78, 123, width - 78, height - 79);
            EdgeBeacon(_flight.StationBeacon, "Станция", Mint, bounds, width, height);
            if (_flight.CarrierBeacon is Vector2 carrier) EdgeBeacon(carrier, "Корабль", Ice, bounds, width, height);
            if (_flight.RecoveryBeacon is Vector2 recovery) EdgeBeacon(recovery, "Приёмка", Amber, bounds, width, height);
            else if (_flight.Contract.Reinforced && _flight.SampleBeacon is Vector2 sample)
                EdgeBeacon(sample, "К-17", Amber, bounds, width, height);
            else if (_flight.CampaignBeacon is { } target)
                EdgeBeacon(target.point, target.title, Ice, bounds, width, height);
            else if (_flight.CrystalBeacon is Vector2 crystal)
                EdgeBeacon(crystal, "Кристаллоид", Ice, bounds, width, height);
            DrawInteractionLabels(width, height, scale);
            DrawPrompt(width, height);
            DrawPointer(cargo, width, height, scale);

            GUI.matrix = matrix;
            GUI.color = color;
        }

        private void DrawWallet(Sortie cargo)
        {
            Fill(new Rect(18, 18, 179, 54), Ink);
            Text(new Rect(31, 21, 147, 15), "КРЕДИТЫ", Dim, _small);
            Text(new Rect(31, 34, 148, 32), cargo.Credits.ToString("N0"), Mint, _large);
            if (cargo.OnBoard && !_flight.InsideCarrier) return;
            int load = Mathf.RoundToInt(cargo.PackCount * 100f / cargo.PackSize);
            Fill(new Rect(18, 73, 179, 27), Ink);
            Text(new Rect(31, 75, 123, 21), "Загруженность", Dim, _small);
            Text(new Rect(118, 75, 65, 21), $"{load}%", load >= 100 ? Amber : Color.white, _right);
        }

        private void DrawTelemetry(Sortie cargo, float width)
        {
            float x = width - 224;
            Fill(new Rect(x, 18, 206, cargo.OnBoard ? 103 : 76), Ink);
            Bar(x + 13, 25, "Кислород", _flight.HasAir ? 100 : _flight.Oxygen, Ice, _flight.HasAir);
            Bar(x + 13, 52, cargo.OnBoard ? "Топливо" : "Энергия", cargo.OnBoard ? _flight.Fuel : cargo.Charge, Mint);
            if (cargo.OnBoard) Bar(x + 13, 79, "Корпус", _flight.Hull, Ice);
        }

        private void DrawJobs()
        {
            int y = 110;
            Fill(new Rect(18, y, 246, 26), Ink);
            Fill(new Rect(18, y, 2, 26), Mint);
            Text(new Rect(31, y + 1, 180, 22), "ЗАДАНИЯ", Color.white, _small);
            Text(new Rect(207, y + 1, 44, 22), "J", Mint, _right);
            y += 27;
            foreach (string job in _flight.HudObjectives())
            {
                _objectiveText.text = job;
                int rowHeight = Mathf.Max(23, Mathf.CeilToInt(_objective.CalcHeight(_objectiveText, 208)) + 4);
                Fill(new Rect(18, y, 246, rowHeight), Ink);
                Fill(new Rect(31, y + 10, 4, 4), Mint);
                GUI.color = Dim;
                GUI.Label(new Rect(42, y, 208, rowHeight), _objectiveText, _objective);
                y += rowHeight + 1;
            }
        }

        private void DrawPrompt(float width, float height)
        {
            string hint = _flight.NearbyAction;
            if (hint != null) Prompt(hint, width, height - 44, Dim, true);
            if (_flight.Notice != null) Prompt(_flight.Notice, width, height - 75, Amber, true);
            if (_flight.PickupLabel != null) Prompt(_flight.PickupLabel, width, height - 53, Mint, false);
        }

        private void Prompt(string label, float width, float y, Color tint, bool right)
        {
            float size = Mathf.Clamp(_small.CalcSize(new GUIContent(label)).x + 25f, 86, width - 40);
            float x = right ? width - size - 18 : (width - size) * 0.5f;
            Fill(new Rect(x, y, size, 24), Ink);
            Fill(new Rect(x, y, 2, 24), tint);
            Text(new Rect(x + 10, y, size - 19, 23), label, tint, _small);
        }

        private void DrawPointer(Sortie cargo, float width, float height, float scale)
        {
            Vector2 pointer = new(Input.mousePosition.x / scale, height - Input.mousePosition.y / scale);
            if (!cargo.OnBoard && !_flight.InsideStation && !_flight.Climbing) Reticle(pointer);
            if (_flight.HoverLabel == null) return;
            float size = Mathf.Clamp(_body.CalcSize(new GUIContent(_flight.HoverLabel)).x + 25, 82, 260);
            float x = pointer.x + size + 23 <= width ? pointer.x + 16 : pointer.x - size - 16;
            x = Mathf.Clamp(x, 8, width - size - 8);
            float y = Mathf.Clamp(pointer.y + 14, 8, height - 32);
            Fill(new Rect(x, y, size, 25), Ink);
            Text(new Rect(x + 9, y + 1, size - 15, 23), _flight.HoverLabel, Color.white, _body);
        }

        private void DrawInteractionLabels(float width, float height, float scale)
        {
            if (_flight.InsideCarrier)
            {
                CarrierLabel(CarrierInterior.Spot.RearHatch, "Задний люк");
                CarrierLabel(CarrierInterior.Spot.Hold, "Трюм");
                CarrierLabel(CarrierInterior.Spot.Helm, "Штурвал");
                CarrierLabel(CarrierInterior.Spot.FrontHatch, "Передний люк");
            }
            else if (_flight.InsideStation)
            {
                Marker(_flight.StationLadder, "Лестница к выходу", _flight.AtInteriorLadder);
                Marker(_flight.StationConsole, "Продажа и контракты", _flight.CanUseStationConsole);
            }
            else if (!_flight.Cargo.OnBoard)
            {
                Marker(_flight.StationDoor, "Вход на станцию", _flight.NearStationDoor);
                Hatch(CarrierInterior.Hatch.Front, "Передний люк");
                Hatch(CarrierInterior.Hatch.Rear, "Задний люк");
            }

            void CarrierLabel(CarrierInterior.Spot spot, string caption) =>
                Marker(_flight.CarrierMarker(spot), caption, _flight.ActiveCarrierSpot == spot);

            void Hatch(CarrierInterior.Hatch hatch, string caption)
            {
                Vector2 marker = _flight.CarrierHatch(hatch);
                if ((marker - _flight.Pilot.position).sqrMagnitude <= 49f)
                    Marker(marker, caption, _flight.ActiveHatch(hatch));
            }

            void Marker(Vector2 world, string label, bool active)
            {
                Vector3 marker = _flight.MarkerScreenPoint(world);
                Vector2 point = new(marker.x / scale, height - marker.y / scale);
                if (marker.z < 0 || point.x < 12 || point.x > width - 12 || point.y < 15 || point.y > height - 45) return;
                _carrierLabel.text = active ? (label == "Лестница к выходу" ? "W/S · " : "F · ") + label : label;
                float labelWidth = Mathf.Clamp(_center.CalcSize(_carrierLabel).x + 17, 90, width - 24);
                float x = Mathf.Clamp(point.x - labelWidth * 0.5f, 12, width - 12 - labelWidth);
                float minY = x < 250 ? 190 : 106;
                float y = Mathf.Clamp(point.y - 36, minY, height - 90);
                Color markerColor = active ? Mint : Ice;
                Fill(new Rect(x, y, labelWidth, 24), Ink);
                Fill(new Rect(x, y, 2, 24), markerColor);
                Fill(new Rect(point.x - 2, point.y - 2, 4, 4), markerColor);
                GUI.color = active ? Color.white : Dim;
                GUI.Label(new Rect(x + 5, y, labelWidth - 9, 24), _carrierLabel, _center);
            }
        }

        private void Bar(float x, float y, string name, float percentage, Color tint, bool infinite = false)
        {
            if (percentage <= 25) tint = Amber;
            Text(new Rect(x, y, 120, 18), name, Dim, _small);
            Text(new Rect(x + 127, y, 53, 18), infinite ? "∞" : $"{percentage:0}%", tint, _right);
            Fill(new Rect(x, y + 19, 180, 3), Track);
            Fill(new Rect(x, y + 19, 180 * Mathf.Clamp01(percentage / 100), 3), tint);
        }

        private void EdgeBeacon(Vector2 world, string name, Color tint, Rect bounds, float width, float height)
        {
            Vector3 view = _flight.BeaconViewport(world);
            if (view.x > 0.04f && view.x < 0.96f && view.y > 0.06f && view.y < 0.94f) return;
            var origin = new Vector2(width * 0.5f, height * 0.5f);
            Vector2 ray = new Vector2(view.x * width, (1 - view.y) * height) - origin;
            float x = ray.x >= 0 ? bounds.xMax - origin.x : origin.x - bounds.xMin;
            float y = ray.y >= 0 ? bounds.yMax - origin.y : origin.y - bounds.yMin;
            Vector2 point = origin + ray * Mathf.Min(x / Mathf.Max(0.001f, Mathf.Abs(ray.x)),
                y / Mathf.Max(0.001f, Mathf.Abs(ray.y)));
            var marker = new Rect(point.x - 59, point.y - 12, 118, 25);
            if (_lastBeacon.Overlaps(marker))
                marker.y += marker.y + 31 < bounds.yMax ? 28 : -28;
            _lastBeacon = marker;
            Fill(marker, Ink);
            var arrow = new Vector2(marker.x + 12, marker.center.y);
            Matrix4x4 matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(ray.y, ray.x) * Mathf.Rad2Deg, arrow);
            Text(new Rect(arrow.x - 8, arrow.y - 11, 16, 22), "›", tint, _center);
            GUI.matrix = matrix;
            int distance = Mathf.RoundToInt(Vector2.Distance(world, _flight.Pilot.position));
            Text(new Rect(marker.x + 24, marker.y, 92, 24), $"{name} {distance} м", tint, _small);
        }

        private static void Reticle(Vector2 p)
        {
            Fill(new Rect(p.x - 12, p.y - 0.55f, 8, 1.1f), Mint);
            Fill(new Rect(p.x + 4, p.y - 0.55f, 8, 1.1f), Mint);
            Fill(new Rect(p.x - 0.55f, p.y - 12, 1.1f, 8), Mint);
            Fill(new Rect(p.x - 0.55f, p.y + 4, 1.1f, 8), Mint);
            Fill(new Rect(p.x - 1, p.y - 1, 2, 2), Color.white);
        }

        private static void Fill(Rect area, Color tint)
        {
            GUI.color = tint;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
        }

        private static void Text(Rect area, string value, Color tint, GUIStyle style)
        {
            GUI.color = tint;
            GUI.Label(area, value, style);
        }
    }
}
