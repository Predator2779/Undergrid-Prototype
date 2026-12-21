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
        public void SlowDriftDoesNotRequireContinuousDetection()
        {
            Assert.That(AsteroidCollisionMotion.RequiresContinuous(0.13f, 0.02f, 3f, 0.15f, 0.01f, 0.03f, 0f, true), Is.False);
        }

        [TestCase(12f, 0f, 0f, 0f)]
        [TestCase(0f, 80f, 0f, 0f)]
        [TestCase(0f, 0f, 0.5f, 0f)]
        [TestCase(0f, 0f, 0f, 30f)]
        public void TranslationAccelerationAndSpinCanRequireContinuousDetection(
            float speed, float acceleration, float angularSpeed, float angularAcceleration)
        {
            Assert.That(AsteroidCollisionMotion.RequiresContinuous(0.13f, 0.02f, 4f,
                speed, acceleration, angularSpeed, angularAcceleration, false), Is.True);
        }

        [Test]
        public void FastBodyUsesContinuousDetectionEvenWithLargeCells()
        {
            Assert.That(AsteroidCollisionMotion.RequiresContinuous(2.89f, 0.02f, 100f, 4f, 0f, 0f, 0f, false), Is.True);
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
                0.13f, 0.02f, 0.1f, speed, 0f, 0f, 0f, true)
                ? CollisionDetectionMode2D.Continuous
                : CollisionDetectionMode2D.Discrete;
            return body;
        }

        [Test]
        public void HysteresisKeepsExistingModeBetweenThresholds()
        {
            Assert.That(AsteroidCollisionMotion.RequiresContinuous(0.16f, 0.02f, 1f, 0.9f, 0f, 0f, 0f, true), Is.True);
            Assert.That(AsteroidCollisionMotion.RequiresContinuous(0.16f, 0.02f, 1f, 0.9f, 0f, 0f, 0f, false), Is.False);
        }
    }
}
