using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Undergrid.Expedition
{
    /// <summary>Убирает лишний полноэкранный проход у камеры рейса при сборке для браузера.</summary>
    internal sealed class ExpeditionWebRenderBuild : IProcessSceneWithReport
    {
        private const string ExpeditionScene = "Assets/Scenes/Expedition.unity";

        public int callbackOrder => 0;

        /// <inheritdoc/>
        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.WebGL || scene.path != ExpeditionScene)
                return;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (!root.CompareTag("MainCamera") || !root.TryGetComponent(out Camera camera)) continue;
                // Веб-рейс выводится в SDR без постобработки. URP иначе копирует HDR-буфер в SDR перед выводом.
                camera.allowHDR = false;
                return;
            }
        }
    }
}
