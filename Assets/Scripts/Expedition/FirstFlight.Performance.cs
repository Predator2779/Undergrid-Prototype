#if UNITY_WEBGL && !UNITY_EDITOR && UNDERGRID_PERFORMANCE
using System.Runtime.InteropServices;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Передаёт состояние рейса локальному браузерному стенду в диагностической сборке.</summary>
    public sealed partial class FirstFlight
    {
        private int _performanceFixedSteps;

        [DllImport("__Internal")]
        private static extern void UndergridPerformanceFrame(int frame, float gameTime, float x, float y,
            float speed, float halfHeight, float fuel, int allBodies, int activeBodies, int fixedSteps,
            int boost, int parked, float sectorRadius);

        private void ReportPerformanceFrame()
        {
            Vector2 position = Pilot.position;
            UndergridPerformanceFrame(Time.frameCount, Time.time, position.x, position.y,
                Pilot.linearVelocity.magnitude, _camera.orthographicSize, Fuel, _field.Bodies.Count,
                _field.ActiveBodies.Count, _performanceFixedSteps, _boost ? 1 : 0, _parking.HoldsShip ? 1 : 0,
                _field.SectorRadius);
            _performanceFixedSteps = 0;
        }
    }
}
#endif
