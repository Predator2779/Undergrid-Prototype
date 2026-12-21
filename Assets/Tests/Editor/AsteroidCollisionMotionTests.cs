using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Undergrid.Expedition.Tests
{
    public sealed class AsteroidCollisionMotionTests
    {
        [Test]
        public void NearbyCoMovingBodiesCanUseDiscreteDetection()
        {
            // Движение отдельного тела за шаг больше порога пары. Относительное — меньше.
            Assert.That(AsteroidCollisionMotion.RequiresContinuous(0.13f, 0.0155f, true), Is.False);
        }

        [TestCase(0.045f)]
        [TestCase(0.19f)]
        [TestCase(float.NaN)]
        public void FastOrUnknownRelativeTravelRequiresContinuousDetection(float travel)
        {
            Assert.That(AsteroidCollisionMotion.RequiresContinuous(0.13f, travel, false), Is.True);
        }

        [Test]
        public void FastPairUsesContinuousDetectionEvenWithLargeCells()
        {
            Assert.That(AsteroidCollisionMotion.RequiresContinuous(2.89f, 0.08f, false), Is.True);
        }

        [UnityTest]
        public IEnumerator FastBodyHitsSlowDiscreteTargetInOneStep()
        {
            yield return new EnterPlayMode();
            Scene scene = SceneManager.CreateScene("Asteroid CCD test", new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            try
            {
                Rigidbody2D target = CreateBody(scene, Vector2.zero, 0f, 100f);
                Rigidbody2D fast = CreateBody(scene, Vector2.left * 0.45f, 40f, 1f);
                Assert.That(target.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode2D.Discrete));
                Assert.That(fast.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode2D.Continuous));

                Physics2D.SyncTransforms();
                Assert.That(scene.GetPhysicsScene2D().Simulate(0.02f), Is.True);
                Assert.That(fast.position.x, Is.LessThan(target.position.x - 0.01f));
            }
            finally
            {
                SceneManager.UnloadSceneAsync(scene);
            }
            yield return new ExitPlayMode();
        }

        private static Rigidbody2D CreateBody(Scene scene, Vector2 position, float speed, float mass)
        {
            var obj = new GameObject("Asteroid");
            SceneManager.MoveGameObjectToScene(obj, scene);
            obj.transform.position = position;
            var body = obj.AddComponent<Rigidbody2D>();
            body.gravityScale = 0;
            body.mass = mass;
            body.linearVelocity = Vector2.right * speed;
            obj.AddComponent<BoxCollider2D>().size = Vector2.one * 0.13f;
            body.collisionDetectionMode = AsteroidCollisionMotion.RequiresContinuous(
                0.13f, speed * 0.02f, true)
                ? CollisionDetectionMode2D.Continuous
                : CollisionDetectionMode2D.Discrete;
            return body;
        }

        [Test]
        public void HysteresisKeepsExistingModeBetweenThresholds()
        {
            Assert.That(AsteroidCollisionMotion.RequiresContinuous(0.16f, 0.036f, true), Is.True);
            Assert.That(AsteroidCollisionMotion.RequiresContinuous(0.16f, 0.036f, false), Is.False);
        }
    }
}
