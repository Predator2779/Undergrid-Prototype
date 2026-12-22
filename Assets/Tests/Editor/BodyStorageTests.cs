using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Undergrid.Expedition.Tests
{
    /// <summary>Проверяет движение, неизменяемость снимка и возврат ресурсов при смене представления.</summary>
    public sealed class BodyStorageTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static Type Find(string name) => Type.GetType("Undergrid.Expedition." + name + ", Assembly-CSharp", true);
        private static object Call(object obj, string method, params object[] args) =>
            obj.GetType().GetMethod(method, Members).Invoke(obj, args);

        [Test]
        public void MovingRecordKeepsExactGeologyAndEpochAcrossSnapshots()
        {
            var root = new GameObject("Archived sector");
            root.SetActive(false);
            try
            {
                var field = root.AddComponent(Find("OreField"));
                var body = Find("RunArchive+Body");
                var data = Activator.CreateInstance(body);
                var removed = new[] { 3, -7 };
                body.GetField("bodyId").SetValue(data, 72);
                body.GetField("fragment").SetValue(data, true);
                body.GetField("excavated").SetValue(data, removed);
                body.GetField("position").SetValue(data, new Vector2(639, 0));
                body.GetField("velocity").SetValue(data, new Vector2(2, 0));
                body.GetField("spin").SetValue(data, 9f);
                Call(field, "Store", data, 5f);
                var first = Call(field, "SnapshotOf", data, 7f);
                var second = Call(field, "SnapshotOf", data, 9f);
                Assert.AreEqual(new Vector2(-637, 0), body.GetField("position").GetValue(first));
                Assert.AreEqual(new Vector2(-633, 0), body.GetField("position").GetValue(second));
                Assert.AreEqual(36f, body.GetField("rotation").GetValue(second));
                Assert.AreEqual(72, body.GetField("bodyId").GetValue(first));
                Assert.AreEqual(removed, body.GetField("excavated").GetValue(second));
                Assert.IsTrue((bool)Call(field, "HasStoredFragment"));
                Assert.AreEqual(0, root.transform.childCount);
                Call(field, "ResetIndex");
                Assert.IsFalse((bool)Call(field, "HasStoredFragment"));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void InvalidSupportSlotRejectedBeforeWorldReplacement()
        {
            var type = Find("RunArchive+Snapshot");
            var snapshot = Activator.CreateInstance(type);
            var archive = Find("RunArchive");
            var valid = archive.GetMethod("ValidBodies", BindingFlags.Static | BindingFlags.NonPublic);
            var body = Find("RunArchive+Body");
            var data = Activator.CreateInstance(body);
            body.GetField("cells").SetValue(data, new int[4]);
            body.GetField("excavated").SetValue(data, Array.Empty<int>());
            body.GetField("scale").SetValue(data, 1f);
            foreach (string name in new[] { "bodies", "stacks" })
            {
                var f = type.GetField(name);
                var list = (IList)Activator.CreateInstance(f.FieldType);
                if (name == "bodies") list.Add(data);
                f.SetValue(snapshot, list);
            }
            Assert.IsTrue((bool)valid.Invoke(null, new[] { snapshot }));
            body.GetField("support").SetValue(data, new[] { 1, 3, 2 });
            Assert.IsFalse((bool)valid.Invoke(null, new[] { snapshot }));
        }

        [UnityTest]
        public IEnumerator PhysicsRoundTripAndPooledMeshPreserveIsolation()
        {
            yield return new EnterPlayMode();
            var root = new GameObject("Drift test");
            var pool = Activator.CreateInstance(Find("SurfaceResources"));
            try
            {
                var rock = root.AddComponent(Find("Asteroid"));
                var body = root.GetComponent<Rigidbody2D>();
                // Box2D adjusts linear velocity when the centre moves on a rotating body.
                body.centerOfMass = new Vector2(1, 0);
                body.angularVelocity = 17;
                body.linearVelocity = new Vector2(3, -1);
                Assert.AreEqual(new Vector2(3, -1), body.linearVelocity);
                for (int i = 0; i < 3; i++)
                {
                    Call(rock, "SetImageOnly", true);
                    Assert.IsFalse(body.simulated);
                    Call(rock, "SetImageOnly", false);
                    Assert.IsTrue(body.simulated);
                    Assert.AreEqual(new Vector2(3, -1), body.linearVelocity);
                    Assert.AreEqual(17f, body.angularVelocity);
                    Assert.AreEqual(Vector2.right, body.centerOfMass);
                }
                var mesh = (Mesh)Call(pool, "Rent");
                mesh.vertices = new[] { Vector3.up, Vector3.left, Vector3.right };
                Call(pool, "Return", mesh);
                var reused = (Mesh)Call(pool, "Rent");
                Assert.AreSame(mesh, reused);
                Assert.AreEqual(0, reused.vertexCount);
                Call(pool, "Return", reused);
            }
            finally
            {
                Call(pool, "Close");
                Object.Destroy(root);
            }
            yield return new ExitPlayMode();
        }
    }
}
