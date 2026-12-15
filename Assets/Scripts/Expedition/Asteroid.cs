using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Физика одной связной группы. Гексы хранятся как данные, поверхность имеет общий меш и контур.</summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class Asteroid : MonoBehaviour
    {
        private const float CellInertia = 0.1f;
        internal readonly Dictionary<(int q, int r), RockCell> Cells = new();
        internal readonly Dictionary<(int q, int r), RockCell> Slots = new();
        internal readonly HashSet<(int q, int r)> Excavated = new();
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

        internal bool IsFragment { get; set; }
        internal bool IsContractSample { get; set; }
        internal int Profile { get; set; }
        internal string DisplayName { get; set; }
        public Rigidbody2D Body { get; private set; }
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

        private void LateUpdate() => Survey.Draw();

        private void OnDestroy()
        {
            Survey?.Release();
            Geometry?.Release();
        }

        // Центр и момент считаем по составу и координатам гексов.
        internal void Recalculate(OreField field)
        {
            float mass = 0;
            Vector2 sum = Vector2.zero;
            Value = 0;
            OreCount = 0;
            Area = 0;
            foreach (RockCell cell in Cells.Values)
            {
                float weight = field.MassOf(cell);
                mass += weight;
                Area += cell.Area;
                sum += weight * cell.Center;
                int value = cell.Material.Value;
                Value += value * cell.Yield;
                if (value > 0) OreCount += cell.Yield;
            }

            Vector2 center = sum / mass;
            float inertia = 0;
            Radius = 0;
            foreach (RockCell cell in Cells.Values)
            {
                Vector2 offset = cell.Center - center;
                inertia += field.MassOf(cell) * (offset.sqrMagnitude + CellInertia);
                Radius = Mathf.Max(Radius, offset.magnitude + cell.Radius);
            }

            Geometry?.Rebuild(this, field.BackingGap);
            Body.mass = mass;
            Body.centerOfMass = center;
            Body.inertia = inertia;
        }

        internal void KeepInSector(float limit)
        {
            Vector2 center = Body.worldCenterOfMass;
            float excess = center.magnitude + Radius - limit;
            if (excess <= 0) return;

            Vector2 normal = center.normalized;
            float outward = Vector2.Dot(Body.linearVelocity, normal);
            if (outward > 0) Body.linearVelocity -= normal * (1.5f * outward);
            Body.AddForce(-normal * (excess * Body.mass));
        }
    }
}
