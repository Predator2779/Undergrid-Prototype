using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Запускает стартовый экран в собственной сцене, без генерации игрового мира.</summary>
    public sealed class MainMenu : MonoBehaviour
    {
        [SerializeField, Tooltip("Фоновая панорама стартового экрана")] private Sprite _panorama;
        [SerializeField, Tooltip("Спрайт корабля на стартовом экране")] private Sprite _carrier;

        private void Awake()
        {
            Time.timeScale = 1;
            var backdrop = gameObject.AddComponent<Camera>();
            backdrop.clearFlags = CameraClearFlags.SolidColor;
            backdrop.backgroundColor = new Color(0.022f, 0.045f, 0.076f);
            backdrop.cullingMask = 0;
            backdrop.orthographic = true;
            Cursor.visible = true;
            new RunMenu(transform, null, _panorama, _carrier).ShowTitle();
        }
    }
}
