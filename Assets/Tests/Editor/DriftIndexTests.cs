using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Undergrid.Expedition.Tests
{
    /// <summary>Сверяет выдачу на торе с независимым полным перебором при движении и изменении тел.</summary>
    public sealed class DriftIndexTests
    {
        [Test]
        public void WrappedQueriesMatchExhaustiveSearch()
        {
            const float edge = 256;
            var type = Type.GetType("Undergrid.Expedition.DriftIndex`1, Assembly-CSharp", true).MakeGenericType(typeof(int));
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var grid = Activator.CreateInstance(type, flags, null, new object[] { edge }, null);
            var bodies = new Dictionary<int, (Vector2 point, Vector2 velocity, float radius, float start)>();
            var random = new System.Random(318);
            var found = new HashSet<int>();
            var expected = new HashSet<int>();
            float time = 0;
            float Signed(float scale) => (float)(random.NextDouble() * 2 - 1) * scale;
            Vector2 Sample(float scale) => new(Signed(scale), Signed(scale));
            void Add(int id, Vector2 p, Vector2 v, float radius)
            {
                bodies[id] = (p, v, radius, time);
                type.GetMethod("Set", flags).Invoke(grid, new object[] { id, p, v, radius, time });
            }
            void Check(Vector2 center, float range)
            {
                found.Clear();
                expected.Clear();
                type.GetMethod("Query", flags).Invoke(grid, new object[] { center, range, time, found });
                foreach (var pair in bodies)
                {
                    var b = pair.Value;
                    Vector2 d = b.point + (time - b.start) * b.velocity - center;
                    d.x -= 2 * edge * Mathf.Round(d.x / (2 * edge));
                    d.y -= 2 * edge * Mathf.Round(d.y / (2 * edge));
                    if (d.sqrMagnitude <= (range + b.radius) * (range + b.radius)) expected.Add(pair.Key);
                }
                Assert.That(found.SetEquals(expected), Is.True, $"t={time}, center={center}, range={range}");
            }

            Add(0, new Vector2(255, 255), Vector2.zero, 2);
            Add(1, new Vector2(128, 0), Vector2.zero, 125);
            Add(2, Vector2.zero, new Vector2(128, -96), 1);
            Check(new Vector2(-255, -255), 1);
            Check(new Vector2(-255, 255), 0);
            Check(Vector2.zero, 3);
            time = 2;
            Check(new Vector2(-256, -192), 0);
            Add(1, new Vector2(128, 0), Vector2.zero, 1);
            Add(3, new Vector2(3, 0), Vector2.left, 1);
            Check(Vector2.zero, 2);
            type.GetMethod("Remove", flags).Invoke(grid, new object[] { 2 });
            bodies.Remove(2);
            Check(Vector2.zero, 512);
            for (int i = 4; i < 404; i++) Add(i, Sample(edge), Sample(18), Mathf.Abs(Signed(12)));
            for (int i = 0; i < 1000; i++)
            {
                time += i % 100 == 0 ? 9f : 0.13f;
                if (i % 9 == 0) Add(random.Next(4, 404), Sample(edge), Sample(10), 4);
                Check(Sample(2 * edge), Mathf.Abs(Signed(100)));
            }
        }
    }
}
