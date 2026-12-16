using System;
using System.IO;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Хранит параметры генерации отдельным переносимым JSON-файлом.</summary>
    internal static class WorldSettingsFile
    {
        private const int Version = 1;
        internal static string PathName => Path.Combine(Application.persistentDataPath, "undergrid-world-settings.json");

        [Serializable]
        private sealed class Preset
        {
            public int version;
            public RunArchive.WorldOptions options;
        }

        internal static void Save(RunArchive.WorldOptions options)
        {
            string temporary = PathName + ".tmp";
            File.WriteAllText(temporary, JsonUtility.ToJson(new Preset { version = Version, options = options.Normalized() }, true));
            if (File.Exists(PathName)) File.Replace(temporary, PathName, null);
            else File.Move(temporary, PathName);
        }

        internal static RunArchive.WorldOptions Load()
        {
            var preset = JsonUtility.FromJson<Preset>(File.ReadAllText(PathName));
            if (preset == null || preset.version != Version || preset.options == null || !preset.options.Streamed)
                throw new InvalidDataException("Формат настроек Undergrid не распознан.");
            return preset.options.Normalized();
        }
    }
}
