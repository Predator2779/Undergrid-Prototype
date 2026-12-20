using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
        private const float RegionTargetSize = 120f;
        private const float StandardDiameterLimit = 24f;
        private const float RegionLoadDistance = 150f;
        private const float StationClearance = 25f;
        private const float StationOutboundRadius = 85f;
        private static readonly Vector2 StationOrigin = new(-9f, 0f);
        private readonly HashSet<int> _exploredRegions = new();
        private readonly List<(int id, float distance)> _nearRegions = new();
        private readonly List<(Vector2 point, float extent, int cells, float pitch, CelestialKind kind)> _landmarks = new();
        private RunArchive.WorldOptions _world;
        private int _regionsPerAxis;
        private float _regionSize;
        private int _landmarkMask;
        private IEnumerator<RegionRock> _regionWork;
        private int _buildingRegion = -1, _regionBuilt;
        private const int GeologyPerFrame = 2;
        private const double GeologyMilliseconds = 2.2;

        private readonly struct RegionRock
        {
            internal readonly Vector2 Point;
            internal readonly int Cells, Index;
            internal readonly float Pitch;
            internal readonly CelestialKind Kind;
            internal readonly bool Debris, Tunnels;

            internal RegionRock(Vector2 point, int cells, int index, float pitch, CelestialKind kind, bool debris, bool tunnels)
            {
                Point = point;
                Cells = cells;
                Index = index;
                Pitch = pitch;
                Kind = kind;
                Debris = debris;
                Tunnels = tunnels;
            }
        }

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
            CancelGeneration();
            _regionWork?.Dispose();
            _regionWork = null;
            _buildingRegion = -1;
            _regionBuilt = 0;
            _nearRegions.Clear();
            _exploredRegions.Clear();
            if (_world.Streamed && regions != null)
                foreach (int id in regions)
                    if (id >= 0 && id < _regionsPerAxis * _regionsPerAxis) _exploredRegions.Add(id);
        }

        private void PrepareRegions()
        {
            // У крупного тела должен помещаться весь опорный контур и оставаться место для центра.
            float targetSize = Mathf.Max(RegionTargetSize, _world.averageDiameter * 2.85f + 4f);
            _regionsPerAxis = Mathf.CeilToInt(2f * _sectorRadius / targetSize);
            _regionSize = 2f * _sectorRadius / _regionsPerAxis;
            var random = new System.Random(_seed);
            int planets = random.Next(1, 4);
            _landmarks.Add((transform.position, 13f, 0, 0, CelestialKind.Asteroid));
            _landmarks.Add(((Vector2)transform.position + _sampleOffset, 4f, 0, 0, CelestialKind.Asteroid));
            _landmarks.Add((StationOrigin, StationClearance, 0, 0, CelestialKind.Asteroid));
            _landmarks.Add((new Vector2(44, 32), 6f, 15, 0.29f, CelestialKind.Crystalloid));
            float phase = Range(random, 0, Mathf.PI * 2f);
            for (int i = 0; i <= planets; i++)
            {
                bool alien = i == planets;
                int cells = alien ? random.Next(27, 38) : random.Next(53, 69);
                float originalPitch = alien ? 0.59f : OriginalPlanetoidPitch;
                float pitch = LandmarkPitch(alien, i);
                cells = Mathf.RoundToInt(cells * originalPitch / pitch);
                float angle = phase + 2f * Mathf.PI * i / (planets + 1);
                Vector2 point = Direction(angle) * (_sectorRadius * Range(random, 0.48f, 0.73f));
                _landmarks.Add((point, cells * pitch * 1.15f, cells, pitch,
                    alien ? CelestialKind.AlienBase : CelestialKind.Planetoid));
            }
        }

        private const int TrainingCrystalloid = 3;

        private void GenerateInitialLandmarks() => BuildLandmark(TrainingCrystalloid, Vector2.zero);

        internal int[] CaptureLandmarks() => _world.Streamed ? new[] { _landmarkMask } : null;

        internal void RestoreLandmarks(int[] data)
        {
            // До отложенной генерации все ориентиры уже были перечислены в снимке тел.
            _landmarkMask = data is { Length: 1 } ? data[0] : -1;
        }

        private void GenerateNearbyLandmark()
        {
            for (int i = TrainingCrystalloid + 1; i < _landmarks.Count; i++)
            {
                if ((_landmarkMask & (1 << i)) != 0) continue;
                var body = _landmarks[i];
                float range = RegionLoadDistance + body.extent;
                Vector2 observerOffset = SectorWrap.Nearest(body.point, _observer, _sectorRadius) - _observer;
                Vector2 carrierOffset = SectorWrap.Nearest(body.point, _carrier, _sectorRadius) - _carrier;
                if (observerOffset.sqrMagnitude >= range * range && carrierOffset.sqrMagnitude >= range * range) continue;
                _scanDeposits = true;
                _deposits.Add(new RunArchive.Deposit { point = body.point, cells = body.cells, index = i + 1,
                    pitch = body.pitch, kind = (int)body.kind, tunnels = body.kind == CelestialKind.AlienBase });
                _landmarkMask |= 1 << i;
                return;
            }
        }

        private void BuildLandmark(int index, Vector2 reference)
        {
            var body = _landmarks[index];
            GenerateRock(SectorWrap.Nearest(body.point, reference, _sectorRadius), body.cells,
                index + 1, body.pitch, body.kind, tunnels: body.kind == CelestialKind.AlienBase);
            _bodies[^1].SetFieldActive(false);
            _landmarkMask |= 1 << index;
        }

        private void PopulateNearbyRegions(Vector2 observer, Vector2 carrier)
        {
            _scanDeposits = true;
            _nearRegions.Clear();
            CollectRegions(observer);
            if ((carrier - observer).sqrMagnitude > 1f) CollectRegions(carrier);
            _nearRegions.Sort((a, b) => a.distance.CompareTo(b.distance));
        }

        internal int[] CaptureRegionProgress() => _buildingRegion < 0 ? null : new[] { _buildingRegion, _regionBuilt };

        internal void RestoreRegionProgress(int[] progress)
        {
            if (!_world.Streamed || progress == null || progress.Length != 2 || progress[0] < 0 ||
                progress[0] >= _regionsPerAxis * _regionsPerAxis || progress[1] < 0 || _exploredRegions.Contains(progress[0])) return;

            _buildingRegion = progress[0];
            _regionBuilt = progress[1];
        }

        private readonly List<RunArchive.Deposit> _deposits = new();
        private bool _scanDeposits = true;
        private RunArchive.Deposit _current;
        private IEnumerator<int> _generation;
        private Asteroid _buildingBody;

        // До завершения всех стадий сохраняется только рецепт. При загрузке повторяем его с начала.
        internal List<RunArchive.Deposit> CaptureDeposits() => new(_deposits);
        internal void RestoreDeposits(List<RunArchive.Deposit> deposits)
        {
            _scanDeposits = true;
            _deposits.Clear();
            if (deposits != null) _deposits.AddRange(deposits);
        }

        private void CancelGeneration()
        {
            _generation?.Dispose();
            _generation = null;
            if (_buildingBody) Destroy(_buildingBody.gameObject);
            _buildingBody = null;
        }

        private void OnDestroy()
        {
            CancelGeneration();
            _regionWork?.Dispose();
        }

        private void SelectDeposit()
        {
#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
            using var timing = ExpeditionPhaseTimings.Measure(ExpeditionPhaseTimings.Phase.SelectDeposit);
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.SelectDeposit.Auto();
#endif
            if (!_scanDeposits) return;
            float best = Mathf.Max(RegionLoadDistance, _viewHalfSize.magnitude + 50f);
            _current = null;
            foreach (var candidate in _deposits)
            {
                float distance = Mathf.Min(
                    (SectorWrap.Nearest(candidate.point, _observer, _sectorRadius) - _observer).magnitude,
                    (SectorWrap.Nearest(candidate.point, _carrier, _sectorRadius) - _carrier).magnitude)
                    - candidate.cells * candidate.pitch * 1.15f;
                if (distance >= best) continue;
                best = distance;
                _current = candidate;
            }
            if (_current == null)
            {
                _scanDeposits = false;
                return;
            }
            _generation = GenerateSteps(SectorWrap.Nearest(_current.point, _observer, _sectorRadius),
                _current.cells, _current.index, _current.pitch, (CelestialKind)_current.kind,
                _current.debris, _current.tunnels, true).GetEnumerator();
        }

        internal void PumpRegions()
        {
#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
            using var timing = ExpeditionPhaseTimings.Measure(ExpeditionPhaseTimings.Phase.Regions);
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.PumpRegions.Auto();
#endif
            Preload();
            if (!_world.Streamed) return;
            GenerateNearbyLandmark();
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            int generated = 0;
            int planned = 0;
            while (generated < GeologyPerFrame && planned < 16)
            {
                if (_generation == null) SelectDeposit();
                if (_generation != null)
                {
                    bool hasGenerationWork;
#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
                    using (ExpeditionPhaseTimings.Measure(ExpeditionPhaseTimings.Phase.Generate))
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
                    using (ExpeditionProfiler.GenerateGeologyStep.Auto())
#endif
                        hasGenerationWork = _generation.MoveNext();
                    if (!hasGenerationWork)
                    {
                        _generation.Dispose();
                        _generation = null;
                        _deposits.Remove(_current);
                        _bodies[^1].SetFieldActive(false);
                        generated++;
                    }
                    else if (_generation.Current != 0) return;
                    if (Elapsed(started) >= GeologyMilliseconds) return;
                    continue;
                }
                if (_buildingRegion < 0)
                {
                    if (_nearRegions.Count == 0) return;
                    foreach (var region in _nearRegions)
                    {
                        if (_exploredRegions.Contains(region.id)) continue;
                        _buildingRegion = region.id;
                        break;
                    }
                    if (_buildingRegion < 0) return;
                }

                if (_regionWork == null)
                {
                    _regionWork = PlanRegion(_buildingRegion).GetEnumerator();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    using (ExpeditionProfiler.ReplayRegionPlan.Auto())
#endif
                        for (int skipped = 0; skipped < _regionBuilt && _regionWork.MoveNext(); skipped++) { }
                }

                bool hasRegionWork;
#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
                using (ExpeditionPhaseTimings.Measure(ExpeditionPhaseTimings.Phase.PlanRegion))
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
                using (ExpeditionProfiler.PlanRegionStep.Auto())
#endif
                    hasRegionWork = _regionWork.MoveNext();
                if (hasRegionWork)
                {
                    RegionRock rock = _regionWork.Current;
                    _scanDeposits = true;
                    _deposits.Add(new RunArchive.Deposit { point = rock.Point, cells = rock.Cells, index = rock.Index,
                        pitch = rock.Pitch, kind = (int)rock.Kind, debris = rock.Debris, tunnels = rock.Tunnels });
                    _regionBuilt++;
                    planned++;
                }
                else
                {
                    _exploredRegions.Add(_buildingRegion);
                    _regionWork.Dispose();
                    _regionWork = null;
                    _buildingRegion = -1;
                    _regionBuilt = 0;
                }

                if (Elapsed(started) >= GeologyMilliseconds) return;
            }
        }

        private static double Elapsed(long start) => (System.Diagnostics.Stopwatch.GetTimestamp() - start) *
            1000d / System.Diagnostics.Stopwatch.Frequency;

        private void CollectRegions(Vector2 reference)
        {
            Vector2 canonical = SectorWrap.Nearest(reference, Vector2.zero, _sectorRadius);
            int column = Mathf.FloorToInt((canonical.x + _sectorRadius) / _regionSize);
            int row = Mathf.FloorToInt((canonical.y + _sectorRadius) / _regionSize);
            bool largeRocks = _world.averageDiameter > StandardDiameterLimit;
            if (largeRocks && _regionsPerAxis == 1)
            {
                if (!_exploredRegions.Contains(0)) _nearRegions.Add((0, 0f));
                return;
            }
            int reach = Mathf.CeilToInt(RegionLoadDistance / _regionSize + (largeRocks ? 0.5f : 0f));
            for (int y = -reach; y <= reach; y++)
            for (int x = -reach; x <= reach; x++)
            {
                int wrappedColumn = WrapIndex(column + x);
                int wrappedRow = WrapIndex(row + y);
                int id = wrappedRow * _regionsPerAxis + wrappedColumn;
                if (_exploredRegions.Contains(id)) continue;
                Vector2 center = RegionMin(wrappedColumn, wrappedRow) + Vector2.one * (_regionSize * 0.5f);
                Vector2 offset = SectorWrap.Nearest(center, canonical, _sectorRadius) - canonical;
                if (largeRocks)
                {
                    // У широкого района сначала становится доступна его ближайшая сторона.
                    float half = _regionSize * 0.5f;
                    offset = new Vector2(Mathf.Max(0f, Mathf.Abs(offset.x) - half),
                        Mathf.Max(0f, Mathf.Abs(offset.y) - half));
                }
                float distance = offset.sqrMagnitude;
                if (distance <= RegionLoadDistance * RegionLoadDistance) _nearRegions.Add((id, distance));
            }
        }

        private Vector2 RegionMin(int column, int row) => new(
            column * _regionSize - _sectorRadius, row * _regionSize - _sectorRadius);

        private int WrapIndex(int value) => (value % _regionsPerAxis + _regionsPerAxis) % _regionsPerAxis;

        private IEnumerable<RegionRock> PlanRegion(int id)
        {
            if (_world.density <= 0f) yield break;
            Vector2 low = RegionMin(id % _regionsPerAxis, id / _regionsPerAxis);
            var random = new System.Random(unchecked(_seed * 397 ^ id * 73856093));
            var placements = new List<(Vector2 point, float extent)>();
            bool largeRocks = _world.averageDiameter > StandardDiameterLimit;
            float sampleArea = largeRocks ? Mathf.Max(10000f, _world.averageDiameter * _world.averageDiameter * 3f) : 10000f;
            float diameterLimit = largeRocks ? Mathf.Min(_regionSize * 0.70f, _sectorRadius * 0.66f) : float.PositiveInfinity;
            float expected = _world.density * (_regionSize * _regionSize / sampleArea);
            int background = Mathf.FloorToInt(expected + Range(random, 0, 1));
            bool clustered = random.Next(100) < _world.clusterFrequency;
            float clusterRadius = _regionSize * 0.32f;
            Vector2 cluster = low + new Vector2(Range(random, 0.42f, 0.58f), Range(random, 0.42f, 0.58f)) * _regionSize;
            int extra = clustered ? Mathf.FloorToInt(_world.density * Mathf.PI * clusterRadius * clusterRadius /
                sampleArea * (_world.clusterDensity / 100f) + Range(random, 0, 1)) : 0;

            for (int i = 0; i < background + extra; i++)
            {
                bool debris = random.Next(100) < _world.debrisPercent;
                int kindRoll = random.Next(1000);
                CelestialKind kind = kindRoll < 18 ? CelestialKind.Metalloid :
                    kindRoll < 210 ? CelestialKind.Crystalloid : CelestialKind.Asteroid;
                float spread = _world.sizeSpread / 100f;
                float diameter = _world.averageDiameter * (1f + Range(random, -spread, spread));
                diameter = Mathf.Max(debris ? 0.45f : 1f, diameter * (debris ? 0.34f : 1f));
                diameter = Mathf.Min(diameter, diameterLimit);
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
                    yield return new RegionRock(candidate, cells, 100 + id * 1024 + i, pitch, kind, debris, tunnels);
                    break;
                }
            }
        }

        private bool SpaceAvailable(Vector2 candidate, float extent, List<(Vector2 point, float extent)> placements)
        {
            foreach (var existing in _landmarks)
                if (Overlaps(candidate, extent, existing.point, existing.extent, 1f)) return false;
            foreach (Asteroid body in _bodies)
                if (body.CampaignSite != 0 && Overlaps(candidate, extent, PositionOf(body), body.RenderRadius, 2f)) return false;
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
            float smallRadius = Mathf.Max(3.1f, Mathf.Min(_world.averageDiameter, StandardDiameterLimit) * 0.65f);
            bool small = body.IsDebris || body.Radius < smallRadius;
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

        private static Vector2 Direction(float angle) => new(Mathf.Cos(angle), Mathf.Sin(angle));
        private static float Range(System.Random random, float min, float max) =>
            Mathf.Lerp(min, max, (float)random.NextDouble());
    }
}
