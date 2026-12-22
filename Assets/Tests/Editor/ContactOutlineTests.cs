using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Undergrid.Expedition.Tests
{
    /// <summary>Сверяет выпуклые формы Box2D и область опоры на зубчатой границе.</summary>
    public sealed class ContactOutlineTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static Type Find(string type) => Type.GetType("Undergrid.Expedition." + type + ", Assembly-CSharp", true);

        private static Vector2[] Outline()
        {
            var points = new Vector2[160];
            for (int i = 0; i < points.Length; i++)
            {
                float a = 2 * Mathf.PI * i / points.Length;
                points[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (10 + (i % 2) * 0.15f);
            }
            return points;
        }

        [Test]
        public void ReducedBoundaryStaysWithinToleranceAndPreservesWinding()
        {
            var source = Outline();
            var simplify = Find("AsteroidGeometry").GetMethod("ReduceOutline", BindingFlags.Static | BindingFlags.NonPublic);
            var reduced = (Vector2[])simplify.Invoke(null, new object[] { source, 0.8f });
            Assert.NotNull(reduced);
            Assert.Less(reduced.Length, source.Length / 2);
            foreach (Vector2 point in source)
            {
                float dist = float.PositiveInfinity;
                for (int i = 0; i < reduced.Length; i++)
                {
                    Vector2 start = reduced[i], end = reduced[(i + 1) % reduced.Length];
                    Vector2 d = end - start;
                    Assert.Greater(start.x * end.y - start.y * end.x, 0f);
                    var closest = start + d * Mathf.Clamp01(Vector2.Dot(point - start, d) / d.sqrMagnitude);
                    dist = Mathf.Min(dist, (point - closest).magnitude);
                }
                Assert.LessOrEqual(dist, 0.3201f);
            }
            Assert.IsNull(simplify.Invoke(null, new object[] { new Vector2[6], 1f }));
        }

        [UnityTest]
        public IEnumerator SlowSupportKeepsCcdLocalUntilFastImpact()
        {
            yield return new EnterPlayMode();
            var scene = SceneManager.CreateScene("CCD group", new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            var root = new GameObject("Field");
            root.SetActive(false);
            SceneManager.MoveGameObjectToScene(root, scene);
            try
            {
                var fieldType = Find("OreField");
                var field = root.AddComponent(fieldType);
                var world = fieldType.GetField("_world", Members);
                world.SetValue(field, world.FieldType.GetMethod("Defaults", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, null));
                var simulation = (IList)fieldType.GetField("_simulation", Members).GetValue(field);
                var bodies = new Rigidbody2D[3];
                for (int i = 0; i < bodies.Length; i++)
                {
                    var obj = new GameObject($"Rock {i}");
                    SceneManager.MoveGameObjectToScene(obj, scene);
                    var rock = obj.AddComponent(Find("Asteroid"));
                    var layout = rock.GetType().GetProperty("Layout", Members);
                    layout.SetValue(rock, Activator.CreateInstance(layout.PropertyType, Members, null,
                        new object[] { 0.4f, 0, 0f, 0f, 0f }, null));
                    bodies[i] = obj.GetComponent<Rigidbody2D>();
                    bodies[i].position = Vector2.right * (i * 1.5f);
                    obj.AddComponent<CircleCollider2D>().radius = 0.75f;
                    simulation.Add(rock);
                }
                Physics2D.SyncTransforms();
                fieldType.GetMethod("ProtectFlightContacts", Members).Invoke(field, new object[] { null, bodies[0] });
                var refresh = fieldType.GetMethod("RefreshCollisionModes", Members);
                refresh.Invoke(field, null);
                Assert.AreEqual(CollisionDetectionMode2D.Continuous, bodies[0].collisionDetectionMode);
                Assert.AreEqual(CollisionDetectionMode2D.Discrete, bodies[1].collisionDetectionMode);
                Assert.AreEqual(CollisionDetectionMode2D.Discrete, bodies[2].collisionDetectionMode);

                // Удар по дальнему концу цепи должен вернуть CCD всем возможным получателям импульса.
                bodies[2].linearVelocity = Vector2.left * 18;
                refresh.Invoke(field, null);
                foreach (var body in bodies)
                    Assert.AreEqual(CollisionDetectionMode2D.Continuous, body.collisionDetectionMode);
                bodies[2].linearVelocity = Vector2.zero;
                refresh.Invoke(field, null);
                Assert.AreEqual(CollisionDetectionMode2D.Discrete, bodies[1].collisionDetectionMode);
            }
            finally { SceneManager.UnloadSceneAsync(scene); }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ColliderRestoresExactPathWithoutChangingMomentum()
        {
            yield return new EnterPlayMode();
            Scene scene = SceneManager.CreateScene("Contour switch", new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            var obj = new GameObject("Test asteroid");
            SceneManager.MoveGameObjectToScene(obj, scene);
            var resources = Activator.CreateInstance(Find("SurfaceResources"));
            try
            {
                var rock = obj.AddComponent(Find("Asteroid"));
                var layout = rock.GetType().GetProperty("Layout", Members);
                layout.SetValue(rock, Activator.CreateInstance(layout.PropertyType, Members, null,
                    new object[] { 0.8f, 0, 0f, 0f, 0f }, null));
                var type = Find("AsteroidGeometry");
                var geometry = Activator.CreateInstance(type, Members, null,
                    new object[] { obj, resources, null, false, 0.8f }, null);
                rock.GetType().GetProperty("Geometry", Members).SetValue(rock, geometry);
                var outline = Outline();
                var contours = (IList)type.GetField("_contours", Members).GetValue(geometry);
                var contour = type.GetNestedType("SurfaceContour", BindingFlags.NonPublic);
                contours.Add(Activator.CreateInstance(contour, Members, null,
                    new object[] { new System.Collections.Generic.List<Vector2>(outline) }, null));
                var collider = obj.GetComponent<PolygonCollider2D>();
                collider.points = outline;
                var rb = obj.GetComponent<Rigidbody2D>();
                rb.mass = 17;
                rb.centerOfMass = new Vector2(1, 0);
                rb.inertia = 22;
                rb.angularVelocity = 8;
                rb.linearVelocity = Vector2.left;
                Physics2D.SyncTransforms();
                int full = collider.shapeCount;
                var change = type.GetMethod("SetContourDetail", Members);
                change.Invoke(geometry, new object[] { rock, false });
                int coarse = collider.shapeCount;
                Debug.Log($"EVOLUTION_VERIFY Box2D shapes {full} -> {coarse}");
                Assert.That(coarse, Is.InRange(1, full - 1));
                change.Invoke(geometry, new object[] { rock, true });
                Assert.That(collider.shapeCount, Is.EqualTo(full));
                CollectionAssert.AreEqual(outline, collider.GetPath(0));
                Assert.That(rb.linearVelocity, Is.EqualTo(Vector2.left));
                Assert.AreEqual(8f, rb.angularVelocity);
                Assert.AreEqual(17f, rb.mass);
                Assert.AreEqual(22f, rb.inertia);
                Assert.AreEqual(Vector2.right, rb.centerOfMass);
            }
            finally
            {
                resources.GetType().GetMethod("Close", Members).Invoke(resources, null);
                SceneManager.UnloadSceneAsync(scene);
            }
            yield return new ExitPlayMode();
        }
    }
}