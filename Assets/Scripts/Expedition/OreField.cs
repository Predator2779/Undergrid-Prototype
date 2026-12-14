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
        [SerializeField, Range(3, 10), Tooltip("Радиус ближнего астероида в клетках")]
        private int _radius = 5;
        [SerializeField, Min(0.1f), Tooltip("Масса клетки пустой породы")] private float _rockMass = 1;
        [SerializeField, Min(0.1f), Tooltip("Масса клетки медной руды")] private float _oreMass = 2;
        [SerializeField, Tooltip("Начальный дрейф в метрах в секунду")] private Vector2 _drift = new(0, 0.035f);
        [SerializeField, Tooltip("Вращение в градусах в секунду")] private float _spin = 0.8f;
        [SerializeField, Min(0), Tooltip("Скорость расхождения обломков в м/с")] private float _separation = 0.9f;
        [SerializeField, Min(0), Tooltip("Сила местного притяжения")] private float _gravity = 0.38f;

        public const float SectorRadius = 21f;
        private const float RowHeight = 0.75f;
        private const float ColumnWidth = 0.8660254f;
        private readonly Dictionary<Hex, (int q, int r)> _positions = new();
        private readonly List<Asteroid> _bodies = new();
        public int RemainingOre { get; private set; }
        public IReadOnlyList<Asteroid> Bodies => _bodies;
        public int RockMask => 1 << gameObject.layer;

        private void Awake()
        {
            Asteroid ridge = CreateBody(transform.position, Quaternion.identity);
            foreach (var coord in HexUtils.GenerateHexagon(_radius))
            {
                bool vein = coord.r == 0 || (coord.q == 0 && coord.r > 0) ||
                            (coord.r == -2 && coord.q > 0);
                AddCell(ridge, coord.q, coord.r, vein ? _ore : _rock);
            }

            // Выступ соединён с основной массой одним гексом. Любой разрез обрабатывается одинаково.
            AddCell(ridge, -_radius - 1, 3, _rock);
            AddCell(ridge, -_radius - 2, 3, _ore);
            AddCell(ridge, -_radius - 3, 3, _ore);
            AddCell(ridge, -_radius - 2, 4, _rock);
            AddCell(ridge, -_radius - 3, 4, _ore);
            ridge.Recalculate(this);
            ridge.Body.linearVelocity = _drift;
            ridge.Body.angularVelocity = _spin;
        }

        private Asteroid CreateBody(Vector3 position, Quaternion rotation, AsteroidSurvey survey = null)
        {
            var root = new GameObject("Asteroid");
            root.layer = gameObject.layer;
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(position, rotation);
            var piece = root.AddComponent<Asteroid>();
            piece.Survey = new AsteroidSurvey(_shellShader, survey);
            _bodies.Add(piece);
            return piece;
        }

        private void AddCell(Asteroid owner, int q, int r, ElementDefinition material)
        {
            Hex cell = Instantiate(_prefab, owner.transform);
            cell.gameObject.layer = gameObject.layer;
            cell.transform.localScale *= 0.96f;
            cell.transform.localPosition = new Vector3(ColumnWidth * (q + r * 0.5f), RowHeight * r);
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
            foreach (var pair in _positions)
            {
                Vector2 position = pair.Key.transform.position;
                float squared = (position - origin).sqrMagnitude;
                if (squared >= best) continue;
                best = squared;
                target = position;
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

        internal float MassOf(Hex cell) => MaterialAt(cell) == _ore ? _oreMass : _rockMass;

        /// <summary>Подсвечивает цель по мере добычи и восстанавливает цвет при отмене.</summary>
        public void Paint(Hex cell, float progress)
        {
            if (!cell || !_positions.TryGetValue(cell, out var coord)) return;
            Color tint = MaterialAt(cell) == _ore ? new Color(1f, 0.56f, 0.19f) : new Color(0.31f, 0.38f, 0.51f);
            if (coord == (-_radius - 1, 3)) tint = new Color(0.39f, 0.92f, 0.88f);
            float shade = 0.82f + 0.18f * Mathf.PerlinNoise(cell.transform.localPosition.x * 2,
                cell.transform.localPosition.y * 2);
            cell.SetColor(Color.Lerp(Color.Lerp(Color.black, tint, shade), Color.white, progress));
        }

        /// <summary>Передаёт породу в ранец ровно один раз и пересчитывает связность изменённого тела.</summary>
        public bool TryExtract(Hex cell, Sortie sortie)
        {
            if (!cell || !_positions.TryGetValue(cell, out var coord)) return false;
            ElementDefinition material = MaterialAt(cell);
            if (!sortie.TryMine(material.Value, material.EnergyCost)) return false;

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
