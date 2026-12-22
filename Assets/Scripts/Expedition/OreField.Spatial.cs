using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Подвижные и ещё не упакованные тела проверяются напрямую, остальные дрейфуют в индексе.</summary>
    public sealed partial class OreField
    {
        // S03: p99 возраста непустой очереди 15 кадров при 60 Гц плюс один период обзора.
        private const float PreparationTime = 0.25f + 0.15f;
        private const float BayRange = 4.6f;
        private const float RetainMargin = 4f;
        private readonly HashSet<Asteroid> _resident = new();
        private readonly HashSet<Asteroid> _candidates = new();
        private readonly Dictionary<int, Asteroid> _sites = new();
        private DriftIndex<RunArchive.Body> _driftIndex;
        private Vector2 _pilotVelocity, _shipVelocity, _bay;
        private float _braking = 3.2f;
        private bool _watchBay;

        private void ResetIndex()
        {
            _driftIndex = null;
            _stored.Clear();
            _incoming.Clear();
            _sites.Clear();
            _resident.Clear();
            _candidates.Clear();
        }

        private void Track(Asteroid rock)
        {
            _resident.Add(rock);
        }

        private static float SearchRadius(Asteroid rock) =>
            rock.RenderRadius + rock.DriftVelocity.magnitude * PreparationTime;

        private float StoppingDistance(Vector2 velocity) =>
            velocity.sqrMagnitude / (2 * _braking);

        private bool InCorridor(Vector2 delta, Vector2 velocity, Vector2 drift, float radius)
        {
            Vector2 sweep = (velocity - drift) * PreparationTime + velocity.normalized * StoppingDistance(velocity);
            float t = Mathf.Clamp01(Vector2.Dot(delta, sweep) / Mathf.Max(0.001f, sweep.sqrMagnitude));
            return (delta - sweep * t).sqrMagnitude <= Square(radius + ImmediateRange);
        }

        private void FindCandidates(float now, float preload)
        {
#if UNDERGRID_PERFORMANCE && UNITY_WEBGL && !UNITY_EDITOR
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
            _candidates.Clear();
            if (!_world.Streamed)
            {
                _candidates.UnionWith(_bodies);
                return;
            }
            _driftIndex ??= new DriftIndex<RunArchive.Body>(_sectorRadius);
            float speed = Mathf.Max(_pilotVelocity.magnitude, _shipVelocity.magnitude);
            float stopping = Mathf.Max(StoppingDistance(_pilotVelocity), StoppingDistance(_shipVelocity));
            float reach = Mathf.Max(Mathf.Max(preload + RetainMargin, ImmediateRange + stopping),
                CollisionMargin + 2 * LargeBodyRadius + 1 + _world.fastSpeed * PreparationTime);
            reach += speed * PreparationTime;
            if (_viewHalfSize.x > 0 && (_viewCenter - _observer).sqrMagnitude <= Square(50))
                reach = Mathf.Max(reach, (_viewCenter - _observer).magnitude + _viewHalfSize.magnitude + ViewMargin + _observerLead);
            _searchReach = reach;
            _incoming.Clear();
            _candidates.UnionWith(_resident);
            _driftIndex.Query(_observer, reach, now, _incoming);
            if ((_carrier - _observer).sqrMagnitude > 0)
                _driftIndex.Query(_carrier, reach, now, _incoming);
            if (_watchBay) _driftIndex.Query(_bay, BayRange, now, _incoming);
            WakeIncoming(now);
            IncludeSupport(_collisionSupport);
            IncludeSupport(_collisionTow);
#if UNDERGRID_PERFORMANCE && UNITY_WEBGL && !UNITY_EDITOR
            CheckSearch(started, now, reach);
#endif
        }

        private void IncludeSupport(Rigidbody2D support)
        {
            if (support && support.TryGetComponent<Asteroid>(out var rock) && rock.Field == this)
                _candidates.Add(rock);
        }

#if UNDERGRID_PERFORMANCE && UNITY_WEBGL && !UNITY_EDITOR
        private long _auditTicks;
        internal int Searches, Misses, Examined, Candidates;
        internal double IndexedMs, ScanMs;

        // Контрольный поиск существует только в измерительной сборке. Не меняет состав симуляции.
        private void CheckSearch(long started, float now, float reach)
        {
            long begin = System.Diagnostics.Stopwatch.GetTimestamp();
            #if UNDERGRID_SEARCH_AUDIT
            foreach (var rock in _bodies)
            {
                Vector2 point = rock.gameObject.activeSelf ? rock.Body.position : rock.DormantPosition(now);
                float radius = SearchRadius(rock);
                bool nearby = (SectorWrap.Nearest(point, _observer, _sectorRadius) - _observer).sqrMagnitude <= Square(reach + radius) ||
                    _carrier != _observer && (SectorWrap.Nearest(point, _carrier, _sectorRadius) - _carrier).sqrMagnitude <= Square(reach + radius) ||
                    _watchBay && (SectorWrap.Nearest(point, _bay, _sectorRadius) - _bay).sqrMagnitude <= Square(BayRange + radius);
                if (nearby && !_candidates.Contains(rock)) Misses++;
            }
            foreach (var data in _stored)
            {
                var p = StoredPosition(data, now);
                float r = data.renderRadius + data.velocity.magnitude * PreparationTime;
                if ((p - _observer).sqrMagnitude <= Square(reach + r) ||
                    (SectorWrap.Nearest(p, _carrier, _sectorRadius) - _carrier).sqrMagnitude <= Square(reach + r) ||
                    _watchBay && (SectorWrap.Nearest(p, _bay, _sectorRadius) - _bay).sqrMagnitude <= Square(BayRange + r)) Misses++;
            }
            #endif
            long end = System.Diagnostics.Stopwatch.GetTimestamp();
            double scale = 1000d / System.Diagnostics.Stopwatch.Frequency;
            IndexedMs += (begin - started) * scale;
            ScanMs += (end - begin) * scale;
            Searches++;
            Examined += BodyCount;
            Candidates += _candidates.Count;
            _auditTicks = end - begin;
        }
#endif
    }
}
