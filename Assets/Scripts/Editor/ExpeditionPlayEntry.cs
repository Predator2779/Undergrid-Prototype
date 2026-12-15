using UnityEditor;
using UnityEditor.SceneManagement;

namespace Undergrid.Expedition
{
    /// <summary>При запуске из редактора открывает меню, даже если в редакторе выбрана сцена рейса.</summary>
    internal static class ExpeditionPlayEntry
    {
        [InitializeOnLoadMethod]
        private static void Configure()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/MainMenu.unity");
        }
    }
}
