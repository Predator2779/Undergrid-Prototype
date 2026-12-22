#if UNITY_WEBGL && !UNITY_EDITOR && UNDERGRID_PERFORMANCE
using System.Runtime.InteropServices;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Передаёт состояние рейса локальному браузерному стенду в диагностической сборке.</summary>
    public sealed partial class FirstFlight
    {
        private int _performanceFixedSteps;
        private readonly System.Collections.Generic.List<ContactPoint2D> _contacts = new();
        private int _visibleCount, _continuousCount, _contactCount, _collections, _reducedCount, _shapeCount;
        private long _managed;
        private Unity.Profiling.ProfilerRecorder _physicsCost, _allocations;
        private bool _startedRecorders;

        private void SampleResources()
        {
            if (!_startedRecorders)
            {
                _startedRecorders = true;
                _physicsCost = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Physics, "Physics2D.Simulate");
                _allocations = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame");
            }
            if (Time.frameCount % 30 != 0) return;
            _managed = System.GC.GetTotalMemory(false);
            _collections = System.GC.CollectionCount(0);
            _visibleCount = _continuousCount = _contactCount = _reducedCount = _shapeCount = 0;
            var bodies = _field.Bodies;
            for (int i = 0; i < bodies.Count; i++)
            {
                var rock = bodies[i];
                if (!rock.gameObject.activeSelf) continue;
                if (rock.Geometry?.Visible == true) _visibleCount++;
                if (!rock.Body.simulated) continue;
                if (rock.Body.collisionDetectionMode == CollisionDetectionMode2D.Continuous) _continuousCount++;
                _contactCount += rock.Body.GetContacts(_contacts);
                if (rock.Geometry == null) continue;
                if (rock.Geometry.Reduced) _reducedCount++;
                _shapeCount += rock.Geometry.ShapeCount;
            }
        }

        private void DisposeRecorders()
        {
            if (_physicsCost.Valid) _physicsCost.Dispose();
            if (_allocations.Valid) _allocations.Dispose();
        }

        [DllImport("__Internal")]
        private static extern void UndergridPerformanceFrame(int frame, float gameTime, float x, float y,
            float speed, float halfHeight, float fuel, int allBodies, int activeBodies, int fixedSteps,
            int boost, int parked, float sectorRadius, double streamMs, double stepMs, double immediateMs,
            int queueSize, int ageFrames, int searches, double indexedMs, double scanMs, int misses,
            int examined, int candidates, int live, int visible, int ccd, int contacts, int poolHits,
            double managed, int collections, double physicsNs, double allocBytes, int reduced, int shapes);

        private void ReportPerformanceFrame()
        {
            SampleResources();
            Vector2 position = Pilot.position;
            UndergridPerformanceFrame(Time.frameCount, Time.time, position.x, position.y,
                Pilot.linearVelocity.magnitude, _camera.orthographicSize, Fuel, _field.BodyCount,
                _field.ActiveBodies.Count, _performanceFixedSteps, _boost ? 1 : 0, _parking.HoldsShip ? 1 : 0,
                _field.SectorRadius,
                _field.PreviousStreamMs, _field.PreviousStepMs, _field.PreviousImmediateMs,
                _field.PreviousQueueSize, _field.PreviousAge, _field.Searches, _field.IndexedMs,
                _field.ScanMs, _field.Misses, _field.Examined, _field.Candidates,
                _field.Bodies.Count, _visibleCount, _continuousCount, _contactCount, _field.Surfaces.Hits,
                _managed, _collections, _physicsCost.Valid && _physicsCost.Count > 0 ? _physicsCost.LastValue : -1,
                _allocations.Valid && _allocations.Count > 0 ? _allocations.LastValue : -1, _reducedCount, _shapeCount);
            _performanceFixedSteps = 0;
#if UNDERGRID_PHASE_TIMINGS
            ReportPhaseTimings();
#endif
        }

#if UNDERGRID_PHASE_TIMINGS
        [DllImport("__Internal")]
        private static extern void UndergridPerformancePhases(int frame, double interest, double regions,
            double selectDeposit, double planRegion, double generate, double pack, double unpack, double preload,
            double immediateSections, double pendingSections, double gravity, double split, double save, double restore, int gcCollections);

        private static int _lastCollectionCount;

        private static void ReportPhaseTimings()
        {
            // Остальные LateUpdate могут идти после FirstFlight, поэтому передаём предыдущий кадр целиком.
            int frame = Time.frameCount - 1;
            UndergridPerformancePhases(frame,
                ExpeditionPhaseTimings.Milliseconds(frame, ExpeditionPhaseTimings.Phase.Interest),
                ExpeditionPhaseTimings.Milliseconds(frame, ExpeditionPhaseTimings.Phase.Regions),
                ExpeditionPhaseTimings.Milliseconds(frame, ExpeditionPhaseTimings.Phase.SelectDeposit),
                ExpeditionPhaseTimings.Milliseconds(frame, ExpeditionPhaseTimings.Phase.PlanRegion),
                ExpeditionPhaseTimings.Milliseconds(frame, ExpeditionPhaseTimings.Phase.Generate),
                ExpeditionPhaseTimings.Milliseconds(frame, ExpeditionPhaseTimings.Phase.Pack),
                ExpeditionPhaseTimings.Milliseconds(frame, ExpeditionPhaseTimings.Phase.Unpack),
                ExpeditionPhaseTimings.Milliseconds(frame, ExpeditionPhaseTimings.Phase.Preload),
                ExpeditionPhaseTimings.Milliseconds(frame, ExpeditionPhaseTimings.Phase.ImmediateSections),
                ExpeditionPhaseTimings.Milliseconds(frame, ExpeditionPhaseTimings.Phase.PendingSections),
                ExpeditionPhaseTimings.Milliseconds(frame, ExpeditionPhaseTimings.Phase.Gravity),
                ExpeditionPhaseTimings.Milliseconds(frame, ExpeditionPhaseTimings.Phase.Split),
                ExpeditionPhaseTimings.Milliseconds(frame, ExpeditionPhaseTimings.Phase.Save),
                ExpeditionPhaseTimings.Milliseconds(frame, ExpeditionPhaseTimings.Phase.Restore),
                _lastCollectionCount);
            _lastCollectionCount = System.GC.CollectionCount(0);
        }
#endif
    }
}
#endif
