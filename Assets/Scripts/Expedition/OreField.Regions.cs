using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
        private const float RegionTargetSize = 120f;
        private const float RegionLoadDistance = 150f;
        private const float StationClearance = 25f;
        private const float StationOutboundRadius = 85f;
        private static readonly Vector2 StationOrigin = new(-9f, 0f);
        private readonly HashSet<int> _exploredRegions = new();
        private readonly List<(int id, float distance)> _nearRegions = new();
        private readonly List<(Vector2 point, float extent, int cells, float pitch, CelestialKind kind)> _landmarks = new();
        private RunArchive.WorldOptions _world;
        private int _regionsPerAxis;
        private float _regionSize, _lastOriginUpdate;

        internal int[] CaptureRegions()
        {
            if (!_world.Streamed) return null;
            var result = new int[_exploredRegions.Count];
            _exploredRegions.CopyTo(result);
            System.Array.Sort(result);
            return result;
        }

        internal void RestoreRegions(int[] regions)
        {
            _exploredRegions.Clear();
            if (_world.Streamed && regions != null)
                foreach (int id in regions)
                    if (id >= 0 && id < _regionsPerAxis * _regionsPerAxis) _exploredRegions.Add(id);
        }

        private void PrepareRegions()
        {
            _regionsPerAxis = Mathf.CeilToInt(2f * _sectorRadius / RegionTargetSize);
            _regionSize = 2f * _sectorRadius / _regionsPerAxis;
            var random = new System.Random(_seed);
            int planets = random.Next(1, 4);
            _landmarks.Add((transform.position, 13f, 0, 0, CelestialKind.Asteroid));
            _landmarks.Add(((Vector2)transform.position + _sampleOffset, 4f, 0, 0, CelestialKind.Asteroid));
            _landmarks.Add((StationOrigin, StationClearance, 0, 0, CelestialKind.Asteroid));
            _landmarks.Add((new Vector2(30, 25), 6f, 15, 0.29f, CelestialKind.Crystalloid));
            float phase = Range(random, 0, Mathf.PI * 2f);
            for (int i = 0; i <= planets; i++)
            {
                bool alien = i == planets;
                int cells = alien ? random.Next(27, 38) : random.Next(53, 69);
                float pitch = alien ? 0.59f : 0.78f;
                float angle = phase + 2f * Mathf.PI * i / (planets + 1);
                Vector2 point = Direction(angle) * (_sectorRadius * Range(random, 0.48f, 0.73f));
                _landmarks.Add((point, cells * pitch * 1.15f, cells, pitch,
                    alien ? CelestialKind.AlienBase : CelestialKind.Planetoid));
            }
        }

        private void GenerateLandmarks()
        {
            for (int i = 0; i < _landmarks.Count; i++)
            {
                var body = _landmarks[i];
                if (body.cells == 0) continue;
                GenerateRock(body.point, body.cells, i + 1, body.pitch, body.kind,
                    tunnels: body.kind == CelestialKind.AlienBase);
            }
        }

        private void PopulateNearbyRegions(Vector2 observer, Vector2 carrier)
        {
            _nearRegions.Clear();
            CollectRegions(observer);
            if ((carrier - observer).sqrMagnitude > 1f) CollectRegions(carrier);
            _nearRegions.Sort((a, b) => a.distance.CompareTo(b.distance));
            int generated = 0;
            foreach (var region in _nearRegions)
            {
                if (!_exploredRegions.Add(region.id)) continue;
                GenerateRegion(region.id, observer);
                // Дорогая геометрия дальних участков готовится несколькими порциями.
                if (++generated >= 3) break;
            }
        }

        private void CollectRegions(Vector2 reference)
        {
            Vector2 canonical = SectorWrap.Nearest(reference, Vector2.zero, _sectorRadius);
            int column = Mathf.FloorToInt((canonical.x + _sectorRadius) / _regionSize);
            int row = Mathf.FloorToInt((canonical.y + _sectorRadius) / _regionSize);
            int reach = Mathf.CeilToInt(RegionLoadDistance / _regionSize);
            for (int y = -reach; y <= reach; y++)
            for (int x = -reach; x <= reach; x++)
            {
                int wrappedColumn = WrapIndex(column + x);
                int wrappedRow = WrapIndex(row + y);
                int id = wrappedRow * _regionsPerAxis + wrappedColumn;
                if (_exploredRegions.Contains(id)) continue;
                Vector2 center = RegionMin(wrappedColumn, wrappedRow) + Vector2.one * (_regionSize * 0.5f);
                Vector2 offset = SectorWrap.Nearest(center, canonical, _sectorRadius) - canonical;
                float distance = offset.sqrMagnitude;
                if (distance <= RegionLoadDistance * RegionLoadDistance) _nearRegions.Add((id, distance));
            }
        }

        private Vector2 RegionMin(int column, int row) => new(
            column * _regionSize - _sectorRadius, row * _regionSize - _sectorRadius);

        private int WrapIndex(int value) => (value % _regionsPerAxis + _regionsPerAxis) % _regionsPerAxis;

        private void GenerateRegion(int id, Vector2 reference)
        {
            if (_world.density <= 0f) return;
            Vector2 low = RegionMin(id % _regionsPerAxis, id / _regionsPerAxis);
            var random = new System.Random(unchecked(_seed * 397 ^ id * 73856093));
            var placements = new List<(Vector2 point, float extent)>();
            float expected = _world.density * (_regionSize * _regionSize / 10000f);
            int background = Mathf.FloorToInt(expected + Range(random, 0, 1));
            bool clustered = random.Next(100) < _world.clusterFrequency;
            float clusterRadius = _regionSize * 0.32f;
            Vector2 cluster = low + new Vector2(Range(random, 0.42f, 0.58f), Range(random, 0.42f, 0.58f)) * _regionSize;
            int extra = clustered ? Mathf.FloorToInt(_world.density * Mathf.PI * clusterRadius * clusterRadius /
                10000f * (_world.clusterDensity / 100f) + Range(random, 0, 1)) : 0;

            for (int i = 0; i < background + extra; i++)
            {
                bool debris = random.Next(100) < _world.debrisPercent;
                int kindRoll = random.Next(1000);
                CelestialKind kind = kindRoll < 18 ? CelestialKind.Metalloid :
                    kindRoll < 210 ? CelestialKind.Crystalloid : CelestialKind.Asteroid;
                float spread = _world.sizeSpread / 100f;
                float diameter = _world.averageDiameter * (1f + Range(random, -spread, spread));
                diameter = Mathf.Max(debris ? 0.45f : 1f, diameter * (debris ? 0.34f : 1f));
                float preferredPitch = debris ? 0.26f : 0.24f + diameter * 0.008f;
                int cells = Mathf.Clamp(Mathf.RoundToInt(diameter / (1.73f * preferredPitch)), 2, 48);
                float pitch = diameter / (1.73f * cells);
                float extent = cells * pitch * 1.15f;
                bool tunnels = !debris && kind == CelestialKind.Asteroid && diameter >= 5f && random.Next(100) < _world.tunnelPercent;
                for (int trial = 0; trial < 18; trial++)
                {
                    float padding = extent + 0.5f;
                    Vector2 candidate = i < background
                        ? low + new Vector2(Range(random, padding, _regionSize - padding), Range(random, padding, _regionSize - padding))
                        : cluster + Direction(Range(random, 0, Mathf.PI * 2f)) * (clusterRadius * Mathf.Sqrt(Range(random, 0, 1)));
                    if (candidate.x < low.x + padding || candidate.x > low.x + _regionSize - padding ||
                        candidate.y < low.y + padding || candidate.y > low.y + _regionSize - padding) continue;
                    if (!SpaceAvailable(candidate, extent, placements)) continue;
                    placements.Add((candidate, extent));
                    GenerateRock(SectorWrap.Nearest(candidate, reference, _sectorRadius), cells,
                        100 + id * 1024 + i, pitch, kind, debris, tunnels);
                    break;
                }
            }
        }

        private bool SpaceAvailable(Vector2 candidate, float extent, List<(Vector2 point, float extent)> placements)
        {
            foreach (var existing in _landmarks)
                if (Overlaps(candidate, extent, existing.point, existing.extent, 1f)) return false;
            foreach (var existing in placements)
                if (Overlaps(candidate, extent, existing.point, existing.extent, 0.45f)) return false;
            return true;
        }

        private static bool Overlaps(Vector2 first, float firstRadius, Vector2 second, float secondRadius, float gap)
        {
            float clearance = firstRadius + secondRadius + gap;
            return (first - second).sqrMagnitude < clearance * clearance;
        }

        private void ApplyDrift(Asteroid body, int index)
        {
            var random = new System.Random(unchecked(_seed * 97 + index * 1597));
            bool small = body.IsDebris || body.Radius < Mathf.Max(3.1f, _world.averageDiameter * 0.65f);
            bool fast = index >= 100 && small && random.Next(100) < _world.fastBodies;
            float limit = fast ? _world.fastSpeed : _world.driftSpeed;
            // Первое учебное тело движется медленнее остального пояса.
            if (index == 0) limit *= 0.35f;
            Vector2 direction = Direction(Range(random, 0, Mathf.PI * 2f));
            Vector2 fromStation = SectorWrap.Nearest(body.Body.position, StationOrigin, _sectorRadius) - StationOrigin;
            if (index >= 100 && fromStation.sqrMagnitude < StationOutboundRadius * StationOutboundRadius &&
                Vector2.Dot(direction, fromStation) < 0f)
                direction = Vector2.Reflect(direction, fromStation.normalized);
            body.Body.linearVelocity = direction * Range(random, limit * 0.30f, limit);
            body.Body.angularVelocity = Range(random, _world.spinSpeed * 0.15f, _world.spinSpeed) *
                (random.Next(2) == 0 ? 1f : -1f) * (index == 0 ? 0.35f : 1f);
        }

        private void AdvanceDistantBody(Asteroid rock, float elapsed, Vector2 observer)
        {
            Rigidbody2D body = rock.Body;
            Vector2 velocity = rock.DriftVelocity;
            if (velocity.sqrMagnitude > 0.000001f)
                SectorWrap.Move(body, SectorWrap.Nearest(body.position + velocity * elapsed, observer, _sectorRadius));
            float spin = rock.DriftSpin;
            if (Mathf.Abs(spin) > 0.00001f)
            {
                body.rotation = Mathf.Repeat(body.rotation + spin * elapsed, 360f);
                body.transform.rotation = Quaternion.Euler(0, 0, body.rotation);
            }
        }

        private static Vector2 Direction(float angle) => new(Mathf.Cos(angle), Mathf.Sin(angle));
        private static float Range(System.Random random, float min, float max) =>
            Mathf.Lerp(min, max, (float)random.NextDouble());
    }
}
