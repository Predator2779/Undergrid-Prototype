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

        private void ApplyLocalGravity()
        {
#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
            using var timing = ExpeditionPhaseTimings.Measure(ExpeditionPhaseTimings.Phase.Gravity);
#elif UNITY_EDITOR || DEVELOPMENT_BUILD
            using var profile = ExpeditionProfiler.LocalGravity.Auto();
#endif
            _gravityBodies.Clear();
            float maxRadius = 0;
            foreach (Asteroid rock in _simulation)
            {
                Rigidbody2D body = rock.Body;
                _gravityBodies.Add(new GravityBody { body = body, center = body.worldCenterOfMass, radius = rock.Radius, mass = body.mass });
                maxRadius = Mathf.Max(maxRadius, rock.Radius);
            }

            _gravityBodies.Sort((a, b) => a.center.x.CompareTo(b.center.x));
            for (int i = 0; i < _gravityBodies.Count; i++)
            {
                GravityBody first = _gravityBodies[i];
                float maxX = first.radius + maxRadius + AttractionRange;
                for (int j = i + 1; j < _gravityBodies.Count; j++)
                {
                    GravityBody second = _gravityBodies[j];
                    Vector2 offset = second.center - first.center;
                    if (offset.x >= maxX) break;
                    float radius = first.radius + second.radius;
                    float range = radius + AttractionRange;
                    if (offset.sqrMagnitude >= range * range) continue;
                    Vector2 force = Attraction(offset, radius) * (first.mass * second.mass);
                    first.force += force;
                    second.force -= force;
                    _gravityBodies[j] = second;
                }
                if (first.force.sqrMagnitude > 0) first.body.AddForce(first.force);
            }
        }
    }
}
