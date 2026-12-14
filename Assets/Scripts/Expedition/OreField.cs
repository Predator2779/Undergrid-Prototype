using System.Collections.Generic;
using Grid;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Хранит породы сектора и разделяет движущиеся тела после добычи.</summary>
    public sealed class OreField : MonoBehaviour
    {
        [SerializeField] private Hex _prefab;
        [SerializeField] private ElementDefinition _rock;
        [SerializeField] private ElementDefinition _ore;
        [SerializeField, Tooltip("Шейдер оболочки и раскрытия породы")] private Shader _shellShader;
        [SerializeField, Range(6, 32), Tooltip("Радиус ближнего астероида в клетках")]
        private int _radius = 30;
        [SerializeField, Range(0.1f, 0.4f), Tooltip("Масштаб гекса и шага сетки")] private float _hexScale = 0.2f;
        [SerializeField, Range(0, 6), Tooltip("Дополнительные астероиды в секторе")] private int _extraAsteroids = 5;
        [SerializeField] private ElementDefinition _silver;
        [SerializeField] private ElementDefinition _amethyst;
        internal float CellScale => _hexScale;
        [SerializeField, Min(0.1f), Tooltip("Масса клетки пустой породы")] private float _rockMass = 1;
        [SerializeField, Min(0.1f), Tooltip("Масса клетки медной руды")] private float _oreMass = 2;
        [SerializeField, Tooltip("Начальный дрейф в метрах в секунду")] private Vector2 _drift = new(0, 0.035f);
        [SerializeField, Tooltip("Вращение в градусах в секунду")] private float _spin = 0.8f;
        [SerializeField, Min(0), Tooltip("Скорость расхождения обломков в м/с")] private float _separation = 0.9f;
        [SerializeField, Min(0), Tooltip("Сила местного притяжения")] private float _gravity = 0.38f;

        public const float SectorRadius = 26f;
        private const float RowHeight = 0.75f;
        private const float ColumnWidth = 0.8660254f;
        private readonly Dictionary<Hex, (int q, int r)> _positions = new();
        private readonly List<Asteroid> _bodies = new();
        public int RemainingOre { get; private set; }
        public IReadOnlyList<Asteroid> Bodies => _bodies;
        public int RockMask => 1 << gameObject.layer;

        private void Awake()
        {
            GenerateRock(transform.position, _radius, 0);
            for (int i = 0; i < _extraAsteroids; i++)
            {
                float angle = (25 + i * (290f / Mathf.Max(1, _extraAsteroids))) * Mathf.Deg2Rad;
                Vector3 center = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * 14f;
                GenerateRock(center, Mathf.Max(5, _radius * (5 + i % 4) / 12), i + 1);
            }
        }

        private void GenerateRock(Vector3 position, int radius, int index)
        {
            Asteroid body = CreateBody(position, Quaternion.Euler(0, 0, index * 51));
            foreach (var coord in HexUtils.GenerateHexagon(radius))
            {
                if (index > 0)
                {
                    float x = (coord.q + coord.r * 0.5f) / radius;
                    float y = (float)coord.r / radius;
                    if (x * x + y * y * (index % 2 == 0 ? 1.7f : 0.8f) > 1f) continue;
                }

                float vein = Mathf.PerlinNoise(coord.q * 0.16f + index * 14.3f, coord.r * 0.19f + 8.2f);
                ElementDefinition material = vein > 0.78f ? _amethyst : vein > 0.67f ? _silver :
                    vein > 0.54f ? _ore : _rock;
                AddCell(body, coord.q, coord.r, material);
            }

            // Узкая перемычка сохраняет понятную возможность отрезать первый груз.
            if (index == 0)
            {
                AddCell(body, -radius - 1, 0, _rock);
                AddCell(body, -radius - 2, 0, _ore);
                AddCell(body, -radius - 3, 0, _silver);
                AddCell(body, -radius - 3, 1, _ore);
            }

            body.Recalculate(this);
            body.Body.linearVelocity = Quaternion.Euler(0, 0, index * 60) * _drift;
            body.Body.angularVelocity = _spin * (index % 2 == 0 ? 1 : -1);
        }

        private Asteroid CreateBody(Vector3 position, Quaternion rotation, AsteroidSurvey survey = null)
        {
            var root = new GameObject("Asteroid");
            root.layer = gameObject.layer;
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(position, rotation);
            var piece = root.AddComponent<Asteroid>();
            piece.Survey = new AsteroidSurvey(_shellShader, survey);
            piece.IsFragment = survey != null;
            _bodies.Add(piece);
            return piece;
        }

        private void AddCell(Asteroid owner, int q, int r, ElementDefinition material)
        {
            Hex cell = Instantiate(_prefab, owner.transform);
            cell.gameObject.layer = gameObject.layer;
            cell.transform.localScale *= _hexScale;
            cell.transform.localPosition = new Vector3(ColumnWidth * (q + r * 0.5f), RowHeight * r) * _hexScale;
            cell.SetHex(new HexData(material));
            cell.GetComponent<SpriteRenderer>().sharedMaterial = owner.Survey.Material;
            owner.Cells.Add((q, r), cell);
            _positions.Add(cell, (q, r));
            if (material.Value > 0) RemainingOre++;
            Paint(cell, 0);
        }

        private void FixedUpdate()
        {
            for (int i = 0; i < _bodies.Count; i++)
            {
                Asteroid first = _bodies[i];
                first.KeepInSector(SectorRadius);
                for (int j = i + 1; j < _bodies.Count; j++)
                {
                    Asteroid second = _bodies[j];
                    Vector2 offset = second.Body.worldCenterOfMass - first.Body.worldCenterOfMass;
                    float radius = first.Radius + second.Radius;
                    Vector2 force = Attraction(offset, radius) * (first.Body.mass * second.Body.mass);
                    first.Body.AddForce(force);
                    second.Body.AddForce(-force);
                }
            }
        }

        private Vector2 Attraction(Vector2 offset, float radius)
        {
            float distance = offset.magnitude;
            float falloff = Mathf.Clamp01(1 - (distance - radius) / 5f);
            float softened = Mathf.Max(1f, Mathf.Max(distance, radius));
            return offset.normalized * (_gravity * falloff / (softened * softened));
        }

        /// <summary>Возвращает суммарное ускорение в точке от ближайших тел сектора.</summary>
        public Vector2 GravityAt(Vector2 position)
        {
            Vector2 result = Vector2.zero;
            foreach (Asteroid piece in _bodies)
                result += Attraction(piece.Body.worldCenterOfMass - position, piece.Radius) * piece.Body.mass;
            return Vector2.ClampMagnitude(result, 2.5f);
        }

        /// <summary>Находит ближайшую клетку для навигации по сектору без раскрытия её состава.</summary>
        public Vector2 NearestRock(Vector2 origin)
        {
            float best = float.PositiveInfinity;
            Vector2 target = origin;
            foreach (Asteroid body in _bodies)
            {
                float lowerBound = Mathf.Max(0, Vector2.Distance(body.Body.worldCenterOfMass, origin) - body.Radius);
                if (lowerBound * lowerBound >= best) continue;
                foreach (Hex cell in body.Cells.Values)
                {
                    Vector2 position = cell.transform.position;
                    float squared = (position - origin).sqrMagnitude;
                    if (squared >= best) continue;
                    best = squared;
                    target = position;
                }
            }
            return target;
        }

        /// <summary>Берёт первую клетку на луче, чтобы инструмент не проходил через породу.</summary>
        public Hex Locate(Vector2 origin, Vector2 aim, float reach)
        {
            var hit = Physics2D.Raycast(origin, aim - origin, reach, RockMask);
            if (!hit.collider || !hit.collider.TryGetComponent(out Hex cell)) return null;
            return _positions.ContainsKey(cell) ? cell : null;
        }

        internal bool TryScan(Vector2 origin, Vector2 aim, float reach, float radius, float duration)
        {
            var hit = Physics2D.Raycast(origin, aim - origin, reach, RockMask);
            if (!hit.rigidbody || !hit.rigidbody.TryGetComponent(out Asteroid body)) return false;
            body.Survey.Pulse(body.transform.InverseTransformPoint(hit.point), radius, duration);
            return true;
        }

        /// <summary>Возвращает настройки породы для активной клетки.</summary>
        public ElementDefinition MaterialAt(Hex cell) => cell.Definition;

        internal float MassOf(Hex cell) => MaterialAt(cell).Value > 0 ? _oreMass : _rockMass;

        internal Color OreTint(ElementDefinition material) => material == _ore
            ? new Color(1f, 0.56f, 0.19f)
            : material.Value > 0 ? material.Color : new Color(0.31f, 0.38f, 0.51f);

        /// <summary>Подсвечивает цель по мере добычи и восстанавливает цвет при отмене.</summary>
        public void Paint(Hex cell, float progress)
        {
            if (!cell || !_positions.TryGetValue(cell, out var coord)) return;
            Color tint = OreTint(MaterialAt(cell));
            if (coord == (-_radius - 1, 0)) tint = new Color(0.39f, 0.92f, 0.88f);
            float shade = 0.82f + 0.18f * Mathf.PerlinNoise(cell.transform.localPosition.x * 2,
                cell.transform.localPosition.y * 2);
            cell.SetColor(Color.Lerp(Color.Lerp(Color.black, tint, shade), Color.white, progress));
        }

        /// <summary>Передаёт породу в ранец ровно один раз и пересчитывает связность изменённого тела.</summary>
        public bool TryExtract(Hex cell, Sortie sortie, bool collect = true)
        {
            if (!cell || !_positions.TryGetValue(cell, out var coord)) return false;
            ElementDefinition material = MaterialAt(cell);
            if (!sortie.CanMine(material.Value, material.EnergyCost) ||
                !sortie.TryMine(collect ? material.Value : 0, material.EnergyCost)) return false;

            var source = cell.GetComponentInParent<Asteroid>();
            source.Survey.RevealExcavation(cell.transform.localPosition);
            if (material.Value > 0) RemainingOre--;
            _positions.Remove(cell);
            source.Cells.Remove(coord);
            Split(source, cell);
            return true;
        }

        private void Split(Asteroid source, Hex removed)
        {
            Rigidbody2D parent = source.Body;
            Vector2 velocity = parent.linearVelocity;
            Vector2 center = parent.worldCenterOfMass;
            float spin = parent.angularVelocity;
            removed.gameObject.SetActive(false);
            Destroy(removed.gameObject);
            var groups = HexConnectivity.Partition(source.Cells.Keys);
            if (groups.Count == 0)
            {
                RemoveBody(source);
                return;
            }

            // У всех фрагментов остаётся исходная локальная сетка, включая поворот и положение гексов.
            var fragments = new List<Asteroid> { source };
            for (int i = 1; i < groups.Count; i++)
            {
                Asteroid piece = CreateBody(source.transform.position, source.transform.rotation, source.Survey);
                foreach (var key in groups[i])
                {
                    Hex cell = source.Cells[key];
                    source.Cells.Remove(key);
                    piece.Cells.Add(key, cell);
                    cell.transform.SetParent(piece.transform, false);
                    cell.GetComponent<SpriteRenderer>().sharedMaterial = piece.Survey.Material;
                }
                fragments.Add(piece);
            }

            foreach (Asteroid piece in fragments)
            {
                piece.Recalculate(this);
                Rigidbody2D body = piece.Body;
                Vector2 arm = body.worldCenterOfMass - center;
                body.linearVelocity = velocity + Vector2.Perpendicular(arm) * (spin * Mathf.Deg2Rad);
                body.angularVelocity = spin;
                if (piece == source) continue;
                Vector2 apart = body.worldCenterOfMass - parent.worldCenterOfMass;
                float reducedMass = body.mass * parent.mass / (body.mass + parent.mass);
                Vector2 impulse = apart.normalized * (_separation * reducedMass);
                body.AddForce(impulse, ForceMode2D.Impulse);
                parent.AddForce(-impulse, ForceMode2D.Impulse);
            }
        }

        internal bool RemoveBody(Asteroid piece)
        {
            if (!_bodies.Remove(piece)) return false;
            foreach (Hex cell in piece.Cells.Values)
            {
                _positions.Remove(cell);
                if (MaterialAt(cell).Value > 0) RemainingOre--;
            }
            piece.gameObject.SetActive(false);
            Destroy(piece.gameObject);
            return true;
        }
    }
}
