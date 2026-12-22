using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
        private const float LocalSurfaceRange = 15f;

        private void ChooseContactContour(Asteroid rock, Vector2 center)
        {
            if (!_world.Streamed || rock.Geometry.IsSectioned) return;
            Vector2 drift = rock.DriftVelocity;
            float radius = rock.RenderRadius;
            float margin = LocalSurfaceRange + (rock.Geometry.Reduced ? 0 : RetainMargin);
            bool exact = rock.Body == _collisionTow || rock.Body == _collisionSupport ||
                rock.IsContractSample || rock.CampaignSite != 0 || rock.IsFragment ||
                rock.Survey.Scanning || rock.Excavated.Count != 0 ||
                rock.Kind is CelestialKind.Planetoid or CelestialKind.AlienBase ||
                (center - _observer).sqrMagnitude <= Square(radius + margin + (_pilotVelocity - drift).magnitude * PreparationTime) ||
                (center - _carrier).sqrMagnitude <= Square(radius + margin + (_shipVelocity - drift).magnitude * PreparationTime) ||
                _watchBay && (SectorWrap.Nearest(center, _bay, _sectorRadius) - _bay).sqrMagnitude <=
                    Square(radius + BayRange + margin + drift.magnitude * PreparationTime);
            rock.Geometry.SetContourDetail(rock, exact);
        }

        private const float ExactRange = 40f;

        // Вне радиуса взаимодействия оставляем изображение. Включаем решатель до сближения.
        private bool NeedsPhysics(Asteroid rock, Vector2 center, float clearance, bool protectedBody)
        {
            if (!_world.Streamed || protectedBody || rock.Survey.Scanning || rock.IsContractSample ||
                rock.IsFragment || rock.CampaignSite != 0 || (!rock.ImageOnly && rock.Body.IsTouchingLayers()) ||
                clearance <= ExactRange + (rock.ImageOnly ? 0 : RetainMargin)) return true;

            Vector2 drift = rock.DriftVelocity;
            foreach (var other in _candidates)
            {
                if (rock == other) continue;
                float reach = rock.RenderRadius + other.RenderRadius + AttractionRange +
                    (drift - other.DriftVelocity).magnitude * PreparationTime;
                if ((center - PositionOf(other)).sqrMagnitude <= Square(reach)) return true;
            }
            return false;
        }
    }
}
