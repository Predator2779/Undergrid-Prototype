#if UNDERGRID_PHASE_TIMINGS && UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Diagnostics;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Суммирует длительности фаз главного потока диагностического WebGL-билда.</summary>
    internal static class ExpeditionPhaseTimings
    {
        internal enum Phase
        {
            Interest, Regions, SelectDeposit, PlanRegion, Generate, Pack, Unpack, Preload,
            ImmediateSections, PendingSections, Gravity, Split, Save, Restore, Count
        }

        private static readonly int[] Frames = { -1, -1 };
        private static readonly long[,] Ticks = new long[2, (int)Phase.Count];
        private static readonly double MillisecondsPerTick = 1000d / Stopwatch.Frequency;

        internal static Scope Measure(Phase phase) => new(phase);
        internal static double Milliseconds(int frame, Phase phase) =>
            Frames[frame & 1] == frame ? Ticks[frame & 1, (int)phase] * MillisecondsPerTick : 0;

        /// <summary>Сохраняет время операции в том кадре, в котором она началась.</summary>
        internal readonly struct Scope : IDisposable
        {
            private readonly Phase _phase;
            private readonly int _frame;
            private readonly long _started;

            internal Scope(Phase phase)
            {
                _phase = phase;
                _frame = Time.frameCount;
                _started = Stopwatch.GetTimestamp();
            }

            public void Dispose()
            {
                long elapsed = Stopwatch.GetTimestamp() - _started;
                int slot = _frame & 1;
                if (Frames[slot] != _frame)
                {
                    for (int i = 0; i < (int)Phase.Count; i++) Ticks[slot, i] = 0;
                    Frames[slot] = _frame;
                }
                Ticks[slot, (int)_phase] += elapsed;
            }
        }
    }
}
#endif
