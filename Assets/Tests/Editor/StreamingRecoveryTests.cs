using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Undergrid.Expedition.Tests
{
    /// <summary>Проверяет снимок и отмену чтения на настоящих объектах поля без запуска пользовательского рейса.</summary>
    public sealed class StreamingRecoveryTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        // Сценарии Expedition находятся в Assembly-CSharp, которая недоступна через ссылку asmdef тестов.
        private static object Call(object target, string name, params object[] arguments) =>
            target.GetType().GetMethod(name, Members).Invoke(target, arguments);

        [UnityTest]
        public IEnumerator PartialReadSavesFullArchiveAndResetCancelsIt()
        {
            yield return new EnterPlayMode();
            var root = new GameObject("Isolated streaming field");
            root.SetActive(false);
            var body = new GameObject("Reading asteroid");
            ScriptableObject material = null;
            try
            {
                var type = Type.GetType("Undergrid.Expedition.OreField, Assembly-CSharp", true);
                var field = root.AddComponent(type);
                var world = type.GetField("_world", Members);
                world.SetValue(field, Activator.CreateInstance(world.FieldType));
                var rockField = type.GetField("_rock", Members);
                material = ScriptableObject.CreateInstance(rockField.FieldType);
                rockField.SetValue(field, material);

                var rockType = type.Assembly.GetType("Undergrid.Expedition.Asteroid", true);
                var rock = body.AddComponent(rockType);
                var layout = rockType.GetProperty("Layout", Members);
                layout.SetValue(rock, Activator.CreateInstance(layout.PropertyType, Members, null,
                    new object[] { 0.3f, 0, 0f, 0f, 0f }, null));
                var survey = rockType.GetProperty("Survey", Members);
                survey.SetValue(rock, Activator.CreateInstance(survey.PropertyType, Members, null,
                    new object[] { null, null, 40f }, null));
                var packed = rockType.GetProperty("PackedGeology", Members);
                var data = Activator.CreateInstance(packed.PropertyType);
                var cells = new int[4 * 300];
                for (int i = 0; i < 300; i++) cells[4 * i] = i;
                packed.PropertyType.GetField("cells").SetValue(data, cells);
                packed.PropertyType.GetField("excavated").SetValue(data, Array.Empty<int>());
                packed.PropertyType.GetField("mass").SetValue(data, 300f);
                packed.SetValue(rock, data);
                Call(rock, "RestoreStatistics", data, 1);
                ((IList)type.GetField("_bodies", Members).GetValue(field)).Add(rock);
                Call(field, "RequireSurface", rock);
                Call(field, "RequireSurface", rock);
                var requests = (IDictionary)type.GetField("_requests", Members).GetValue(field);
                Assert.That(requests.Count, Is.EqualTo(1));
                var node = requests[rock];
                var work = node.GetType().GetProperty("Value").GetValue(node);
                Assert.That(Call(field, "StepBody", work), Is.True);
                var live = rockType.GetField("Cells", Members);
                Assert.That(((IDictionary)live.GetValue(rock)).Count, Is.InRange(1, 299));
                var saved = (IList)Call(field, "CaptureBodies");
                Assert.That(packed.PropertyType.GetField("cells").GetValue(saved[0]), Is.EqualTo(cells));

                Call(field, "RestoreRegions", Array.Empty<int>());
                Assert.That(requests.Count, Is.Zero);
                Assert.That(((IDictionary)live.GetValue(rock)).Count, Is.Zero);
                Assert.That(rockType.GetField("Reading", Members).GetValue(rock), Is.Null);
                Assert.That(packed.GetValue(rock), Is.SameAs(data));
            }
            finally
            {
                UnityEngine.Object.Destroy(body);
                UnityEngine.Object.Destroy(root);
                UnityEngine.Object.Destroy(material);
            }
            yield return new ExitPlayMode();
        }
    }
}
