using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
        private const float CollisionMargin = 20f;
        private const float ImmediateRange = 13f;
        private const float ViewMargin = 6f;
        private const float DetailKeepSeconds = 2.5f;
        private const float LargeDetailKeepSeconds = 9f;
        private const float LargeBodyRadius = 22f;
        private const int SectionThreshold = 1200;
        private const int MeshBuildsPerRefresh = 3;
        private Vector2 _viewCenter, _viewRight, _viewUp, _viewHalfSize;
        private float _observerLead, _carrierLead;
        private readonly List<(Asteroid rock, float distance, bool immediate)> _detailsNeeded = new();

        private readonly List<(Asteroid rock, Vector2 center, float radius, Vector2 velocity)> _collisionNeighbors = new();

        internal void ObserveViewport(Camera view, Vector2 velocity, Vector2 carrierVelocity)
        {
            _viewCenter = view.transform.position;
            _viewRight = view.transform.right;
            _viewUp = view.transform.up;
            _viewHalfSize = new Vector2(view.orthographicSize * view.aspect, view.orthographicSize);
            _observerLead = velocity.magnitude * 0.28f;
            _carrierLead = carrierVelocity.magnitude * 0.28f;
        }

        // Вне зоны корабля спящие тела летят по прямой. Пробуждаем их до входа
        // в контур соседней глыбы, иначе Box2D получает глубокое пересечение за один шаг.
        private void CollectCollisionNeighbors(float now)
        {
            _collisionNeighbors.Clear();
            if (!_world.Streamed) return;
            foreach (Asteroid rock in _bodies)
            {
                float radius = rock.RenderRadius;
                if (radius > LargeBodyRadius || radius < (CollisionMargin - ImmediateRange) * 0.5f) continue;
                Vector2 center = PositionOf(rock, now);
                if ((center - _observer).sqrMagnitude > Square(radius + CollisionMargin + _observerLead) &&
                    (center - _carrier).sqrMagnitude > Square(radius + CollisionMargin + _carrierLead)) continue;
                _collisionNeighbors.Add((rock, center, radius, rock.DriftVelocity));
            }
        }

        private bool ApproachesNeighbor(Asteroid body, Vector2 center, float radius)
        {
            if (_collisionNeighbors.Count == 0 || radius > LargeBodyRadius) return false;
            Vector2 velocity = body.DriftVelocity;
            foreach (var neighbor in _collisionNeighbors)
            {
                if (body == neighbor.rock) continue;
                // Два периода обновления интереса с запасом на один кадр.
                float reach = radius + neighbor.radius + 1f + (velocity - neighbor.velocity).magnitude * 0.36f;
                if ((center - neighbor.center).sqrMagnitude <= Square(reach)) return true;
            }
            return false;
        }

        private void RefreshInterest()
        {
#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
            using var timing = ExpeditionPhaseTimings.Measure(ExpeditionPhaseTimings.Phase.Interest);
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.RefreshInterest.Auto();
#endif
            float now = Time.time;
            float viewportMargin = ViewMargin + _observerLead;
            bool useViewport = _viewHalfSize.x > 0 && (_viewCenter - _observer).sqrMagnitude <= 50f * 50f;
            CollectCollisionNeighbors(now);
            _simulation.Clear();
            _detailsNeeded.Clear();
            int packed = 0;
            float preloadDistance = Mathf.Max(_viewHalfSize.magnitude + 35, 70);
            float closest = float.PositiveInfinity;
            _warming = null;

            foreach (Asteroid body in _bodies)
            {
                Vector2 center = PositionOf(body, now);
                float radius = body.RenderRadius;
                float observerDistance = (center - _observer).sqrMagnitude;
                float carrierDistance = (center - _carrier).sqrMagnitude;
                bool inView = useViewport && InViewport(center, radius, viewportMargin);
                bool approaching = ApproachesNeighbor(body, center, radius);
                bool near = approaching || observerDistance < Square(radius + CollisionMargin + _observerLead) ||
                    carrierDistance < Square(radius + CollisionMargin + _carrierLead) || inView;

                float clearance = Mathf.Sqrt(Mathf.Min(observerDistance, carrierDistance)) - radius;
                bool preload = (radius > LargeBodyRadius || body.Slots.Count >= SectionThreshold ||
                    body.PackedGeology?.diameters?.Length >= SectionThreshold) && clearance < preloadDistance;
                if (preload && body.PackedGeology != null && clearance < closest)
                {
                    closest = clearance;
                    _warming = body;
                }
                if (!preload && body.Reading != null)
                {
                    body.Reading.Dispose();
                    body.Reading = null;
                    body.ForgetLiveCells();
                }
                if (!near || !approaching && preload && body.PackedGeology != null && clearance > ImmediateRange)
                {
                    body.SetFieldActive(false);
                    float keep = radius > LargeBodyRadius ? LargeDetailKeepSeconds : DetailKeepSeconds;
                    if (now - body.DormantSince > keep)
                    {
                        if (body.Geometry != null) body.ReleaseDetail();
                        if (!preload && packed < 4 && body.PackedGeology == null && !body.IsContractSample)
                        {
                            PackGeology(body);
                            packed++;
                        }
                    }
                    continue;
                }

                bool immediate = approaching || observerDistance < Square(radius + ImmediateRange + _observerLead) ||
                    carrierDistance < Square(radius + ImmediateRange + _carrierLead);
                if (body.Geometry == null && (!immediate || radius > LargeBodyRadius))
                {
                    body.SetFieldActive(false);
                    _detailsNeeded.Add((body, Mathf.Min(observerDistance, carrierDistance), immediate));
                    continue;
                }

                Activate(body, center, now, !useViewport || inView);
            }

            _detailsNeeded.Sort((left, right) => left.immediate != right.immediate
                ? (left.immediate ? -1 : 1)
                : left.distance.CompareTo(right.distance));
            for (int i = 0; i < Mathf.Min(MeshBuildsPerRefresh, _detailsNeeded.Count); i++)
            {
                Asteroid body = _detailsNeeded[i].rock;
                bool large = body.RenderRadius > LargeBodyRadius || body.Slots.Count >= SectionThreshold;
                if (large && i != 0) break;
                Vector2 center = PositionOf(body, now);
                Activate(body, center, now, !useViewport || InViewport(center, body.RenderRadius, viewportMargin));
                if (large) break;
            }
        }

        internal Vector2 PositionOf(Asteroid body) => PositionOf(body, Time.time);

        private Vector2 PositionOf(Asteroid body, float now) =>
            _world.Streamed && !body.gameObject.activeSelf
                ? SectorWrap.Nearest(body.DormantPosition(now), _observer, _sectorRadius)
                : body.Body.position;

        private void Activate(Asteroid body, Vector2 center, float now, bool visible)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.ActivateBody.Auto();
#endif
            if (_world.Streamed && !body.gameObject.activeSelf)
            {
                float rotation = body.DormantRotation(now);
                body.Body.position = center;
                body.Body.rotation = rotation;
                body.transform.SetPositionAndRotation(center, Quaternion.Euler(0, 0, rotation));
            }
            body.SetFieldActive(true);
            if (body.Geometry == null)
            {
                Vector2 focus = (_carrier - center).sqrMagnitude < (_observer - center).sqrMagnitude ? _carrier : _observer;
                BuildGeometry(body, body.transform.InverseTransformPoint(focus));
            }
            if (body.Geometry.IsSectioned)
            {
                float range = Mathf.Max(18, _viewHalfSize.magnitude + ViewMargin + _observerLead);
                body.Geometry.UpdateWindow(body.transform.InverseTransformPoint(_observer),
                    body.transform.InverseTransformPoint(_carrier), range);
            }
            body.Geometry.SetVisible(visible);
            _simulation.Add(body);
        }

        private bool InViewport(Vector2 position, float radius, float margin)
        {
            Vector2 offset = position - _viewCenter;
            return Mathf.Abs(Vector2.Dot(offset, _viewRight)) <= _viewHalfSize.x + radius + margin &&
                Mathf.Abs(Vector2.Dot(offset, _viewUp)) <= _viewHalfSize.y + radius + margin;
        }

        private static float Square(float value) => value * value;
    }
}
