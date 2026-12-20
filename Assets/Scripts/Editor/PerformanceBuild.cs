#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Undergrid.Expedition.Editor
{
    /// <summary>Собирает локальный WebGL-билд для измерений из включённых сцен проекта.</summary>
    public static class PerformanceBuild
    {
        /// <summary>Запускает сборку с аргументом `-undergridOutput` и опциональным `-undergridProfiler`.</summary>
        public static void BuildWebGL()
        {
            string[] args = Environment.GetCommandLineArgs();
            int output = Array.IndexOf(args, "-undergridOutput");
            if (output < 0 || output + 1 >= args.Length || args[output + 1].StartsWith("-", StringComparison.Ordinal))
                throw new BuildFailedException("Укажите каталог сборки через -undergridOutput.");

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
                target = BuildTarget.WebGL,
                locationPathName = Path.GetFullPath(args[output + 1]),
                options = args.Contains("-undergridProfiler") ? BuildOptions.Development : BuildOptions.None,
                extraScriptingDefines = args.Contains("-undergridPhaseTimings")
                    ? new[] { "UNDERGRID_PERFORMANCE", "UNDERGRID_PHASE_TIMINGS" }
                    : new[] { "UNDERGRID_PERFORMANCE" }
            });

            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Результат сборки WebGL: {report.summary.result}.");
            Debug.Log($"EVOLUTION_VERIFY benchmark WebGL build succeeded ({report.summary.totalSize} bytes)");
        }
    }
}
#endif
