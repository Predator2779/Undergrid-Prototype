using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Undergrid.Expedition
{
    /// <summary>Хранит параметры генерации и один снимок текущего мира между сессиями.</summary>
    internal static class RunArchive
    {
        private const int Version = 9;
        internal const string TitleScene = "MainMenu";
        internal const string FlightScene = "Expedition";
        private static string PathName => Path.Combine(Application.persistentDataPath, "undergrid-run.gz");
        internal static WorldOptions Options { get; private set; }
        private static Snapshot _pending;
        private static bool _launching;
        internal static bool WaitingForRestore => _pending != null;
        internal static bool Launching => _launching;
        internal static bool HasSave => File.Exists(PathName);

        [Serializable]
        internal sealed class WorldOptions
        {
            internal const int DefaultOreVariety = 75;
            internal const int MaxAverageDiameter = 240;
            internal const int DefaultOreFill = 32;
            internal const float DefaultDriftSpeed = 0.13f;
            internal const float DefaultSpinSpeed = 1.4f;

            public int seed = 913;
            public float radius = 640;
            public int count = 380;
            public int debrisPercent = 62;
            public int tunnelPercent = 38;
            public int beltPercent = 55;
            public int nearbyCount = 18;
            public int generationVersion;
            public float averageDiameter = 5f;
            public int sizeSpread = 70;
            public float density = 8f;
            public int clusterFrequency = 45;
            public int clusterDensity = 260;
            public int oreVariety = DefaultOreVariety;
            public int oreFill = DefaultOreFill;
            public int fastBodies = 32;
            public float fastSpeed = 5f;
            public float driftSpeed = DefaultDriftSpeed;
            public float spinSpeed = DefaultSpinSpeed;

            internal static WorldOptions Defaults() => new() { generationVersion = 1, debrisPercent = 40 };
            internal bool Streamed => generationVersion == 1;

            internal WorldOptions Normalized()
            {
                var result = (WorldOptions)MemberwiseClone();
                result.radius = Bound(radius, 640f, 240f, Streamed ? 8192f : 1280f);
                result.averageDiameter = Bound(averageDiameter, 5f, 1f, MaxAverageDiameter);
                result.sizeSpread = Mathf.Clamp(sizeSpread, 0, 100);
                result.density = Bound(density, 8f, 0f, 48f);
                result.clusterFrequency = Mathf.Clamp(clusterFrequency, 0, 100);
                result.clusterDensity = Mathf.Clamp(clusterDensity, 0, 500);
                result.oreVariety = Mathf.Clamp(oreVariety, 0, 100);
                result.oreFill = Mathf.Clamp(oreFill, 0, 100);
                result.debrisPercent = Mathf.Clamp(debrisPercent, 0, 100);
                result.tunnelPercent = Mathf.Clamp(tunnelPercent, 0, 100);
                result.fastBodies = Mathf.Clamp(fastBodies, 0, 100);
                result.fastSpeed = Bound(fastSpeed, 5f, 0f, 18f);
                result.driftSpeed = Bound(driftSpeed, DefaultDriftSpeed, 0f, 3f);
                result.spinSpeed = Bound(spinSpeed, DefaultSpinSpeed, 0f, 18f);
                return result;
            }

            private static float Bound(float value, float fallback, float min, float max) =>
                float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);
        }

        /// <summary>Состояние игры без массива геологии, отдельно сериализуемое при записи.</summary>
        [Serializable]
        internal class SnapshotHeader
        {
            public int version = Version;
            public WorldOptions options;
            public int[] exploredTiles;
            public int[] regionProgress;
            public int[] deferredLandmarks;
            public List<Deposit> deposits;
            public List<Stack> stacks;
            public List<Drop> drops;
            public int credits;
            public int upgrades;
            public int[] gearLevels;
            public int acceptedJobs, trackedJobs;
            public int campaignChapter;
            public bool receiverReady, campaignSurveyed, carryingSource;
            public int warehouseCapacity;
            public bool reinforced;
            public bool completed;
            public bool emergencyUsed;
            public bool docked;
            public int support = -1;
            public int tow = -1;
            public Vector2 towAnchor;
            public float towLength;
            public int mode;
            public float deckPosition;
            public float stationInteriorHeight;
            public float fuel;
            public float charge;
            public float oxygen;
            public float hull = 100;
            public Vector2 stationPosition, stationVelocity;
            public int journal, mined, sold, recovered, crystalsSold;
            public bool surveyedCrystalloid;
            public bool hasStationPose;
            public Vector2 shipPosition, shipVelocity, minerPosition, minerVelocity;
            public float shipAngle, minerAngle;
            public bool shipFlip;
        }

        /// <summary>Полный снимок v9 и прежних форматов, используемый при загрузке рейса.</summary>
        [Serializable]
        internal sealed class Snapshot : SnapshotHeader
        {
            public List<Body> bodies;
        }

        /// <summary>Параметры ещё не вскрытого тела. Геология восстанавливается по зерну мира и индексу.</summary>
        [Serializable]
        internal sealed class Deposit
        {
            public Vector2 point;
            public int cells, index, kind;
            public float pitch;
            public bool debris, tunnels;
        }

        [Serializable]
        internal sealed class Body
        {
            public int bodyId;
            [NonSerialized] internal float epoch;
            internal Body Copy() => (Body)MemberwiseClone();
            public Vector2 position, velocity;
            public float rotation, spin, scale, extent, angle, variation, surveyExtent;
            public int profile, layoutSeed, kind, campaignSite;
            public bool sample, fragment, debris, tunnels;
            public int[] cells, excavated, support, caves;
            public bool compact;
            public float[] diameters;
            public float mass, inertia, radius, renderRadius, area;
            public Vector2 massCenter;
            public int oreUnits, value;
        }

        [Serializable]
        internal sealed class Drop
        {
            public string id, name;
            public int value, count;
            public Vector2 position, velocity;
        }

        [Serializable]
        internal sealed class Stack
        {
            public string id, name;
            public int value, count, place;
        }

        internal static void Start(WorldOptions options, Snapshot snapshot = null)
        {
            if (_launching) return;
            Options = options.Normalized();
            _pending = snapshot;
            _launching = true;
            Time.timeScale = 1;
            SceneManager.LoadSceneAsync(FlightScene);
        }

        internal static bool ConsumeLaunch(out Snapshot snapshot)
        {
            snapshot = _pending;
            _pending = null;
            bool launching = _launching;
            _launching = false;
            return launching;
        }

        internal static bool ValidBodies(Snapshot snapshot)
        {
            if (snapshot.bodies == null || snapshot.stacks == null) return false;
            if (snapshot.support >= snapshot.bodies.Count || snapshot.tow >= snapshot.bodies.Count) return false;
            var ids = new HashSet<int>();
            foreach (var data in snapshot.bodies)
            {
                if (data == null || data.cells == null || data.excavated == null ||
                    data.bodyId < 0 || data.bodyId == int.MaxValue || data.bodyId != 0 && !ids.Add(data.bodyId) ||
                    !float.IsFinite(data.position.x) || !float.IsFinite(data.position.y) ||
                    !float.IsFinite(data.velocity.x) || !float.IsFinite(data.velocity.y) ||
                    !float.IsFinite(data.scale) || data.scale <= 0 ||
                    !float.IsFinite(data.spin) || !float.IsFinite(data.rotation)) return false;
                int stride = data.compact ? 1 : snapshot.version == 1 ? 5 : 4;
                if (data.cells.Length % stride != 0 || data.excavated.Length % 2 != 0 ||
                    data.caves != null && data.caves.Length % 2 != 0) return false;
                if (data.support == null) continue;
                if (data.support.Length % 3 != 0) return false;
                for (int i = 0; i < data.support.Length; i += 3)
                    if ((uint)data.support[i] >= data.cells.Length / stride) return false;
            }
            return true;
        }

        internal static bool TryRead(out Snapshot snapshot)
        {
            snapshot = null;
            try
            {
                if (!HasSave) return false;
                using var file = File.OpenRead(PathName);
                using var stream = new GZipStream(file, CompressionMode.Decompress);
                using var reader = new StreamReader(stream);
                snapshot = JsonUtility.FromJson<Snapshot>(reader.ReadToEnd());
                return snapshot != null && snapshot.version is >= 1 and <= Version && snapshot.options != null &&
                    ValidBodies(snapshot);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                Debug.LogWarning($"Сохранение Undergrid недоступно: {exception.Message}");
                return false;
            }
        }

        /// <summary>Пишет снимок v9 порциями. Файл заменяется только после завершения gzip.</summary>
        internal sealed class PendingSave : IDisposable
        {
            private readonly IEnumerator<object> _steps;
            internal bool Succeeded { get; private set; }

            internal PendingSave(SnapshotHeader snapshot, List<Body> bodies)
            {
                _steps = WriteSteps(snapshot, bodies);
            }

            // При ручном сохранении и выходе завершаем запись до возврата вызывающему коду.
            internal bool Advance(bool finish)
            {
                double deadline = Time.realtimeSinceStartupAsDouble + 0.003;
                try
                {
                    while (_steps.MoveNext())
                        if (!finish && Time.realtimeSinceStartupAsDouble >= deadline) return false;
                    Succeeded = true;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    Debug.LogWarning($"Не удалось сохранить Undergrid: {exception.Message}");
                }
                Dispose();
                return true;
            }

            public void Dispose() => _steps.Dispose();

            private static IEnumerator<object> WriteSteps(SnapshotHeader snapshot, List<Body> bodies)
            {
                // До публикации не трогаем виртуальную ФС WebGL и не запускаем синхронизацию
                // IndexedDB для каждой порции. Снимок сохраняет порядок индексов опоры и троса.
                using var compressed = new MemoryStream();
                using (var stream = new GZipStream(compressed, System.IO.Compression.CompressionLevel.Fastest, true))
                using (var writer = new StreamWriter(stream))
                {
                    string header = JsonUtility.ToJson(snapshot);
                    writer.Write(header.AsSpan(0, header.Length - 1));
                    writer.Write(",\"bodies\":[");
                    yield return null;
                    const int chunkSize = 8192;
                    for (int i = 0; i < bodies.Count; i++)
                    {
                        if (i != 0) writer.Write(',');
                        string json = JsonUtility.ToJson(bodies[i]);
                        for (int offset = 0; offset < json.Length; offset += chunkSize)
                        {
                            writer.Write(json.AsSpan(offset, Math.Min(chunkSize, json.Length - offset)));
                            yield return null;
                        }
                    }
                    writer.Write("]}");
                }
                yield return null;
                string temporary = PathName + ".tmp";
                using (var file = File.Create(temporary)) compressed.WriteTo(file);
                if (File.Exists(PathName)) File.Replace(temporary, PathName, null);
                else File.Move(temporary, PathName);
            }
        }
    }
}
