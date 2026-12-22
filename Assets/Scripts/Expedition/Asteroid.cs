using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Физика одной связной группы. Гексы хранятся как данные, участки поверхности разделяют один Rigidbody2D.</summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class Asteroid : MonoBehaviour
    {
        private const float CellInertia = 0.1f;
        private const float MeshUpdateInterval = 0.11f;
        private const float LargeMeshUpdateInterval = 0.20f;
        private double _mass, _weightedX, _weightedY, _moment;
        private bool _meshDirty;
        private float _nextMeshUpdate;
        private Vector2 _distantVelocity;
        private float _distantSpin;
        internal Dictionary<(int q, int r), RockCell> Cells = new();
        internal Dictionary<(int q, int r), RockCell> Slots = new();
        internal HashSet<(int q, int r)> Excavated = new();
        internal HashSet<(int q, int r)> Caves = new();
        internal ChunkConnectivity Connectivity;
        internal OreField Field;
        internal int BodyId;
        internal IEnumerator<int> Reading;
        internal RunArchive.Body PackedGeology { get; set; }
        internal AsteroidSurvey Survey { get; set; }
        internal AsteroidGeometry Geometry { get; set; }
        internal HexLayout Layout { get; set; }
        internal float CellScale => Layout.Scale;
        internal Vector2 Low { get; private set; } = Vector2.positiveInfinity;
        internal Vector2 High { get; private set; } = Vector2.negativeInfinity;

        internal void Add(RockCell cell)
        {
            Low = Vector2.Min(Low, cell.Center - Vector2.one * cell.Diameter);
            High = Vector2.Max(High, cell.Center + Vector2.one * cell.Diameter);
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
            Connectivity?.Remove(cell.Key);
            Cells.Remove(cell.Key);
            Slots.Remove(cell.Key);
            if (cell.ExtraSlots != null)
                foreach (var key in cell.ExtraSlots)
                {
                    Connectivity?.Remove(key);
                    Slots.Remove(key);
                }
        }

        internal Vector2 WorldCenter(RockCell cell) => transform.TransformPoint(cell.Center);
        internal Vector2 Horizon(Vector2 contact, Vector2 outward, float span)
        {
            if (Geometry == null) return outward;
            Vector2 normal = Geometry.Horizon(transform.InverseTransformPoint(contact),
                transform.InverseTransformDirection(outward), span);
            return transform.TransformDirection(normal);
        }

        internal int CampaignSite { get; set; }
        internal CelestialKind Kind { get; set; }
        internal bool IsDebris { get; set; }
        internal bool HasTunnels { get; set; }
        internal bool IsFragment { get; set; }
        internal bool IsContractSample { get; set; }
        internal int Profile { get; set; }
        internal string DisplayName { get; set; }
        public Rigidbody2D Body { get; private set; }
        internal bool ImageOnly { get; private set; }
        internal bool KeepPhysics = true;
        private Vector2 _imageCenter;
        private float _imageAngle, _imageTime;

        internal void SetImageOnly(bool value)
        {
            if (value == ImageOnly) return;
            if (value)
            {
                _distantVelocity = Body.linearVelocity;
                _distantSpin = Body.angularVelocity;
                _imageCenter = Body.worldCenterOfMass;
                _imageAngle = Body.rotation;
                _imageTime = Time.time;
                Body.simulated = false;
            }
            else
            {
                MoveImage();
                Body.simulated = true;
                Body.linearVelocity = _distantVelocity;
                Body.angularVelocity = _distantSpin;
            }
            ImageOnly = value;
        }

        private void MoveImage()
        {
            float elapsed = Time.time - _imageTime;
            float angle = _imageAngle + elapsed * _distantSpin;
            Quaternion rotation = Quaternion.Euler(0, 0, angle);
            Vector2 position = _imageCenter + elapsed * _distantVelocity - (Vector2)(rotation * Body.centerOfMass);
            Body.position = position;
            Body.rotation = angle;
            transform.SetPositionAndRotation(position, rotation);
        }

        internal Vector2 DriftVelocity => gameObject.activeSelf && !ImageOnly ? Body.linearVelocity : _distantVelocity;
        internal float DormantSince { get; private set; }
        internal float DriftSpin => gameObject.activeSelf && !ImageOnly ? Body.angularVelocity : _distantSpin;
        public int Value { get; private set; }
        public int OreCount { get; private set; }
        public float Radius { get; private set; }
        internal float Area { get; private set; }
        internal float RenderRadius { get; private set; }

        internal Vector2 DormantPosition(float now) => (Vector2)transform.position + _distantVelocity * Mathf.Max(0, now - DormantSince);
        internal float DormantRotation(float now) => Mathf.Repeat(transform.eulerAngles.z + _distantSpin * Mathf.Max(0, now - DormantSince), 360f);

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
                SetImageOnly(false);
                _distantVelocity = Body.linearVelocity;
                _distantSpin = Body.angularVelocity;
                DormantSince = Time.time;
                gameObject.SetActive(false);
                return;
            }

            // При выключении Rigidbody2D может потерять свою скорость. Возвращаем движение из данных поля.
            gameObject.SetActive(true);
            Body.linearVelocity = _distantVelocity;
            Body.angularVelocity = _distantSpin;
        }

        internal void CaptureStatistics(RunArchive.Body stored)
        {
            stored.mass = (float)_mass;
            stored.massCenter = WeightedCenter();
            stored.inertia = InertiaAt(stored.massCenter);
            stored.radius = Radius;
            stored.renderRadius = RenderRadius;
            stored.area = Area;
            stored.oreUnits = OreCount;
            stored.value = Value;
        }

        internal void RestoreStatistics(RunArchive.Body stored, int backingGap)
        {
            _backingGap = backingGap;
            _mass = stored.mass;
            _weightedX = stored.massCenter.x * _mass;
            _weightedY = stored.massCenter.y * _mass;
            _moment = stored.inertia + _mass * stored.massCenter.sqrMagnitude;
            SetMass();
            Radius = stored.radius;
            RenderRadius = stored.renderRadius;
            Area = stored.area;
            OreCount = stored.oreUnits;
            Value = stored.value;
        }

        internal void ForgetLiveCells()
        {
            Connectivity = null;
            Cells = new Dictionary<(int, int), RockCell>();
            Slots = new Dictionary<(int, int), RockCell>();
            Excavated = new HashSet<(int, int)>();
            Caves = new HashSet<(int, int)>();
        }

        internal void ReleaseDetail()
        {
            Geometry?.Release();
            Geometry = null;
            Survey.Release();
        }

        internal void RebuildDetail(Vector2? localFocus)
        {
            Geometry.Rebuild(this, _backingGap, localFocus);
            SetMass();
        }

        private void LateUpdate()
        {
            if (ImageOnly) MoveImage();
            if (_meshDirty && Geometry != null && Time.time >= _nextMeshUpdate)
            {
                long started = Field.StartStreamStep();
                RefreshGeometry();
                Field.EndStreamStep(started, true);
            }
            if (Survey.NeedsUpload || Geometry?.HasPending == true) Field.QueueDetail(this);
            Survey.Draw();
        }

        internal bool AdvanceDetail()
        {
            if (Survey.NeedsUpload) Survey.ApplyExcavation();
            else Geometry?.StepSection(_backingGap);
            return Geometry?.HasPending == true;
        }

        private void RefreshGeometry()
        {
            if (!_meshDirty || Geometry == null || Time.time < _nextMeshUpdate) return;
            Geometry.RebuildCuts(this, _backingGap);
            SetMass();
            _meshDirty = false;
            _nextMeshUpdate = Time.time + (Geometry.IsSectioned ? LargeMeshUpdateInterval : MeshUpdateInterval);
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
            Geometry?.MarkCut(this, cell, _backingGap);
            _meshDirty = true;
            RefreshGeometry();
        }

        private void SetMass()
        {
            Vector2 center = WeightedCenter();
            Body.mass = (float)_mass;
            Body.centerOfMass = center;
            Body.inertia = InertiaAt(center);
        }

        private float InertiaAt(Vector2 center) => Mathf.Max(0.001f, (float)(_moment - _mass * center.sqrMagnitude));

        private Vector2 WeightedCenter() => new((float)(_weightedX / _mass), (float)(_weightedY / _mass));

        private void OnDestroy()
        {
            Reading?.Dispose();
            Survey?.Release();
            Geometry?.Release();
        }

        // Центр и момент считаем по составу и координатам гексов.
        internal void Recalculate(OreField field)
        {
            foreach (int step in Measure(field)) { }
        }

        internal IEnumerable<int> Measure(OreField field)
        {
            int processed = 0;
            _mass = _moment = _weightedX = _weightedY = 0;
            _backingGap = field.BackingGap;
            Value = 0;
            OreCount = 0;
            Area = 0;
            foreach (RockCell cell in Cells.Values)
            {
                if ((++processed & 255) == 0) yield return 0;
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
                if ((++processed & 255) == 0) yield return 0;
                Vector2 offset = cell.Center - center;
                Radius = Mathf.Max(Radius, offset.magnitude + cell.Radius);
            }

            RenderRadius = Radius + center.magnitude;
            Geometry?.Rebuild(this, _backingGap);
            _meshDirty = false;
            _nextMeshUpdate = Time.time + MeshUpdateInterval;
            SetMass();
        }

    }
}
