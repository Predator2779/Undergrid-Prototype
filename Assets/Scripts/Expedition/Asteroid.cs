using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Физика одной связной группы. Гексы хранятся как данные, поверхность имеет общий меш и контур.</summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class Asteroid : MonoBehaviour
    {
        private const float CellInertia = 0.1f;
        private const float MeshUpdateInterval = 0.11f;
        private double _mass, _weightedX, _weightedY, _moment;
        private bool _meshDirty;
        private float _nextMeshUpdate;
        private Vector2 _distantVelocity;
        private float _distantSpin;
        internal readonly Dictionary<(int q, int r), RockCell> Cells = new();
        internal readonly Dictionary<(int q, int r), RockCell> Slots = new();
        internal readonly HashSet<(int q, int r)> Excavated = new();
        internal readonly HashSet<(int q, int r)> Caves = new();
        internal AsteroidSurvey Survey { get; set; }
        internal AsteroidGeometry Geometry { get; set; }
        internal HexLayout Layout { get; set; }
        internal float CellScale => Layout.Scale;
        internal void Add(RockCell cell)
        {
            Cells.Add(cell.Key, cell);
            Slots.Add(cell.Key, cell);
            if (cell.ExtraSlots != null)
                foreach (var key in cell.ExtraSlots) Slots.Add(key, cell);
            cell.Owner = this;
        }

        internal void AssignSlot(RockCell cell, (int q, int r) key)
        {
            Slots.Add(key, cell);
            (cell.ExtraSlots ??= new()).Add(key);
        }

        internal void Remove(RockCell cell)
        {
            Cells.Remove(cell.Key);
            Slots.Remove(cell.Key);
            if (cell.ExtraSlots != null)
                foreach (var key in cell.ExtraSlots) Slots.Remove(key);
        }

        internal Vector2 WorldCenter(RockCell cell) => transform.TransformPoint(cell.Center);
        internal Vector2 Horizon(Vector2 contact, Vector2 outward, float span)
        {
            if (Geometry == null) return outward;
            Vector2 normal = Geometry.Horizon(transform.InverseTransformPoint(contact),
                transform.InverseTransformDirection(outward), span);
            return transform.TransformDirection(normal);
        }

        internal CelestialKind Kind { get; set; }
        internal bool IsDebris { get; set; }
        internal bool HasTunnels { get; set; }
        internal bool IsFragment { get; set; }
        internal bool IsContractSample { get; set; }
        internal int Profile { get; set; }
        internal string DisplayName { get; set; }
        public Rigidbody2D Body { get; private set; }
        internal Vector2 DriftVelocity => gameObject.activeSelf ? Body.linearVelocity : _distantVelocity;
        internal float DriftSpin => gameObject.activeSelf ? Body.angularVelocity : _distantSpin;
        public int Value { get; private set; }
        public int OreCount { get; private set; }
        public float Radius { get; private set; }
        internal float Area { get; private set; }

        private void Awake()
        {
            Body = GetComponent<Rigidbody2D>();
            Body.gravityScale = 0;
            Body.linearDamping = 0;
            Body.angularDamping = 0.025f;
            Body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        }

        internal void SetFieldActive(bool active)
        {
            if (gameObject.activeSelf == active) return;
            if (!active)
            {
                _distantVelocity = Body.linearVelocity;
                _distantSpin = Body.angularVelocity;
                gameObject.SetActive(false);
                return;
            }

            // При выключении Rigidbody2D может потерять свою скорость. Возвращаем движение из данных поля.
            gameObject.SetActive(true);
            Body.linearVelocity = _distantVelocity;
            Body.angularVelocity = _distantSpin;
        }

        private void LateUpdate()
        {
            RefreshGeometry();
            Survey.Draw();
        }

        private void RefreshGeometry()
        {
            if (!_meshDirty || Geometry == null || Time.time < _nextMeshUpdate) return;
            Geometry.Rebuild(this, _backingGap);
            SetMass();
            _meshDirty = false;
            _nextMeshUpdate = Time.time + MeshUpdateInterval;
        }

        private int _backingGap;

        internal void ApplyCut(RockCell cell, float weight)
        {
            _mass -= weight;
            _weightedX -= (double)cell.Center.x * weight;
            _weightedY -= (double)cell.Center.y * weight;
            _moment -= weight * (cell.Center.sqrMagnitude + CellInertia);
            Area -= cell.Area;
            Value -= cell.Material.Value * cell.Yield;
            if (cell.Material.Value > 0) OreCount -= cell.Yield;
            SetMass();
            _meshDirty = true;
            RefreshGeometry();
        }

        private void SetMass()
        {
            Vector2 center = WeightedCenter();
            Body.mass = (float)_mass;
            Body.centerOfMass = center;
            Body.inertia = Mathf.Max(0.001f, (float)(_moment - _mass * center.sqrMagnitude));
        }

        private Vector2 WeightedCenter() => new((float)(_weightedX / _mass), (float)(_weightedY / _mass));

        private void OnDestroy()
        {
            Survey?.Release();
            Geometry?.Release();
        }

        // Центр и момент считаем по составу и координатам гексов.
        internal void Recalculate(OreField field)
        {
            _mass = _moment = _weightedX = _weightedY = 0;
            _backingGap = field.BackingGap;
            Value = 0;
            OreCount = 0;
            Area = 0;
            foreach (RockCell cell in Cells.Values)
            {
                float weight = field.MassOf(cell);
                _mass += weight;
                _moment += weight * (cell.Center.sqrMagnitude + CellInertia);
                Area += cell.Area;
                _weightedX += (double)cell.Center.x * weight;
                _weightedY += (double)cell.Center.y * weight;
                int value = cell.Material.Value;
                Value += value * cell.Yield;
                if (value > 0) OreCount += cell.Yield;
            }

            Vector2 center = WeightedCenter();
            Radius = 0;
            foreach (RockCell cell in Cells.Values)
            {
                Vector2 offset = cell.Center - center;
                Radius = Mathf.Max(Radius, offset.magnitude + cell.Radius);
            }

            Geometry?.Rebuild(this, _backingGap);
            _meshDirty = false;
            _nextMeshUpdate = Time.time + MeshUpdateInterval;
            SetMass();
        }

    }
}
