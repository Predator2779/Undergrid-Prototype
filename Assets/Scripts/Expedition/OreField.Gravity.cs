using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
        private const float AttractionRange = 5f;

        private struct GravityBody
        {
            internal Rigidbody2D body;
            internal Vector2 center, force;
            internal float radius, mass;
        }

        private readonly List<GravityBody> _gravityBodies = new();

        private readonly List<GravityBody> _giants = new();

        private void ApplyLocalGravity()
        {
#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
            using var timing = ExpeditionPhaseTimings.Measure(ExpeditionPhaseTimings.Phase.Gravity);
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.LocalGravity.Auto();
#endif
            _gravityBodies.Clear();
            _giants.Clear();
            float maxRadius = 0;
            foreach (Asteroid rock in _simulation)
            {
                Rigidbody2D body = rock.Body;
                var group = rock.Radius > LargeBodyRadius ? _giants : _gravityBodies;
                group.Add(new GravityBody { body = body, center = body.worldCenterOfMass, radius = rock.Radius, mass = body.mass });
                if (group == _gravityBodies) maxRadius = Mathf.Max(maxRadius, rock.Radius);
            }

            _gravityBodies.Sort((a, b) => a.center.x.CompareTo(b.center.x));
            for (int i = 0; i < _gravityBodies.Count; i++)
            {
                GravityBody first = _gravityBodies[i];
                float maxX = first.radius + maxRadius + AttractionRange;
                for (int j = i + 1; j < _gravityBodies.Count; j++)
                {
                    GravityBody second = _gravityBodies[j];
                    if (second.center.x - first.center.x >= maxX) break;
                    Accumulate(ref first, ref second);
                    _gravityBodies[j] = second;
                }
                AddGiants(ref first, 0);
                if (first.force.sqrMagnitude > 0) first.body.AddForce(first.force);
            }
            for (int i = 0; i < _giants.Count; i++)
            {
                GravityBody first = _giants[i];
                AddGiants(ref first, i + 1);
                if (first.force.sqrMagnitude > 0) first.body.AddForce(first.force);
            }
        }

        private void AddGiants(ref GravityBody first, int start)
        {
            for (int i = start; i < _giants.Count; i++)
            {
                var second = _giants[i];
                Accumulate(ref first, ref second);
                _giants[i] = second;
            }
        }

        private void Accumulate(ref GravityBody first, ref GravityBody second)
        {
            Vector2 offset = second.center - first.center;
            float radius = first.radius + second.radius;
            if (offset.sqrMagnitude >= Square(radius + AttractionRange)) return;
            Vector2 force = Attraction(offset, radius) * (first.mass * second.mass);
            first.force += force;
            second.force -= force;
        }
    }
}
