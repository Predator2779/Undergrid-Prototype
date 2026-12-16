using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Предоставляет встроенные в сборку шрифты интерфейса с кириллицей.</summary>
    internal static class InterfaceFont
    {
        private static Font _regular;
        private static Font _bold;

        internal static Font Regular => _regular ??= Resources.Load<Font>("NotoSans-Regular");
        internal static Font Bold => _bold ??= Resources.Load<Font>("NotoSans-Bold");
    }
}
