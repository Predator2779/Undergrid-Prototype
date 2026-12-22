using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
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
