using System.Text;
using System.Collections.Generic;
using DG.Tweening;
using Grid;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Показывает направление инструмента, свободную руду и отклик на действия в рейсе.</summary>
    internal sealed class FlightEffects
    {
        internal static readonly Color ScanColor = new(0.39f, 0.92f, 0.88f);
        internal static readonly Color SaleColor = new(1f, 0.76f, 0.35f);
        private const float DashLength = 0.105f;
        private const float DashPeriod = 0.18f;
        private const float PickupDelay = 0.65f;
        private const int RingSegments = 24;
        private readonly Transform _root;
        private readonly Rigidbody2D _miner;
        private readonly Material _material;
        private readonly LineRenderer[] _dashes = new LineRenderer[24];
        private readonly SpriteRenderer[] _indicators = new SpriteRenderer[4];
        private readonly List<RockCell> _indicatorCells = new(4);
        private readonly ParticleSystem _vapor;
        private readonly FlightSounds _audio;
        private readonly PhysicsMaterial2D _bounce;
        private readonly List<LooseOre> _ore = new();

        private sealed class LooseOre
        {
            internal Transform View;
            internal Rigidbody2D Body;
            internal float ReadyAt;
            internal CargoKind Kind;
        }

        internal FlightEffects(Transform root, Rigidbody2D miner, Material material)
        {
            _root = root;
            _miner = miner;
            _material = material;
            _audio = new FlightSounds(root.gameObject);
            _bounce = new PhysicsMaterial2D("Руда") { bounciness = 0.5f, friction = 0.15f };
            for (int i = 0; i < _dashes.Length; i++)
            {
                _dashes[i] = CreateLine("Пунктир инструмента", 2);
                _dashes[i].widthMultiplier = 0.019f;
                _dashes[i].sortingOrder = 160;
                _dashes[i].enabled = false;
            }

            for (int i = 0; i < _indicators.Length; i++)
            {
                var cell = CreateSprite("Прогресс на гексе");
                cell.enabled = false;
                cell.sortingOrder = 150;
                _indicators[i] = cell;
            }
            _vapor = CreateVapor();
        }

        internal void Aim(bool visible, Vector2 origin, Vector2 cursor, float reach, int mask, RockCell target, float progress)
        {
            Vector2 direction = (cursor - origin).normalized;
            float distance = Mathf.Min(reach, Vector2.Distance(origin, cursor));
            if (visible && distance > 0)
            {
                var hit = Physics2D.Raycast(origin, direction, distance, mask);
                if (hit.collider) distance = hit.distance;
            }

            Color tint = progress > 0 ? SaleColor : ScanColor;
            for (int i = 0; i < _dashes.Length; i++)
            {
                float start = 0.26f + i * DashPeriod;
                LineRenderer dash = _dashes[i];
                dash.enabled = visible && start < distance;
                if (!dash.enabled) continue;
                dash.startColor = dash.endColor = tint;
                dash.SetPosition(0, origin + start * direction);
                dash.SetPosition(1, origin + Mathf.Min(start + DashLength, distance) * direction);
            }

            _indicatorCells.Clear();
            if (visible && target != null && target.Active && progress > 0) target.GetBlock(_indicatorCells);
            for (int i = 0; i < _indicators.Length; i++)
            {
                SpriteRenderer indicator = _indicators[i];
                indicator.enabled = i < _indicatorCells.Count;
                if (indicator.enabled) DrawFill(indicator, _indicatorCells[i], progress);
            }
        }

        private static void DrawFill(SpriteRenderer indicator, RockCell target, float progress)
        {
            indicator.sprite = target.Material.Sprite;
            indicator.color = new Color(1f, 0.83f, 0.46f, 0.7f);
            Bounds bounds = indicator.sprite.bounds;
            float fit = 0.62f / Mathf.Max(0.01f, Mathf.Max(bounds.size.x, bounds.size.y));
            float scale = target.Owner.CellScale * Mathf.Clamp01(progress) * fit;
            Quaternion rotation = target.Owner.transform.rotation;
            indicator.transform.SetPositionAndRotation(
                (Vector3)target.Owner.WorldCenter(target) - rotation * (bounds.center * scale), rotation);
            indicator.transform.localScale = Vector3.one * scale;
        }

        internal void Drop(Sprite sprite, Color color, Vector3 scale, Vector2 center, Vector2 drift,
            Vector2 miner, CargoKind kind)
        {
            SpriteRenderer view = CreateSprite("Добытая руда");
            view.sprite = sprite;
            view.color = Color.Lerp(color, new Color(1f, 0.95f, 0.81f), 0.32f);
            view.transform.position = center;
            Bounds bounds = sprite.bounds;
            float size = scale.x / (3f * Mathf.Max(0.01f, Mathf.Max(bounds.size.x, bounds.size.y)));
            view.transform.localScale = Vector3.one * size;
            var body = view.gameObject.AddComponent<Rigidbody2D>();
            body.gravityScale = 0;
            body.mass = 0.035f;
            body.linearDamping = 1.2f;
            body.angularDamping = 1.1f;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            body.linearVelocity = drift + (miner - center).normalized * 1.8f + Random.insideUnitCircle * 0.32f;
            body.angularVelocity = Random.Range(-230f, 230f);
            var collider = view.gameObject.AddComponent<CircleCollider2D>();
            collider.radius = Mathf.Max(bounds.size.x, bounds.size.y) * 0.43f;
            collider.offset = bounds.center;
            collider.sharedMaterial = _bounce;
            Physics2D.IgnoreCollision(collider, _miner.GetComponent<Collider2D>());
            _ore.Add(new LooseOre { View = view.transform, Body = body, Kind = kind, ReadyAt = Time.time + PickupDelay });
        }

        internal void Play(FlightSounds.Cue cue) => _audio.Play(cue);

        internal void ToolHit(Vector2 center, Vector2 miner)
        {
            Play(FlightSounds.Cue.Tool);
            for (int i = 0; i < 4; i++)
                Emit(center, (miner - center).normalized * 0.9f + Random.insideUnitCircle * 1.1f,
                    SaleColor, 0.14f, 0.033f);
        }

        internal void Release()
        {
            Object.Destroy(_bounce);
            _audio.Release();
        }

        internal string Collect(Sortie cargo, float radius)
        {
            StringBuilder picked = null;
            for (int i = _ore.Count - 1; i >= 0; i--)
            {
                LooseOre drop = _ore[i];
                if (cargo.OnBoard || Time.time < drop.ReadyAt ||
                    Vector2.Distance(drop.View.position, _miner.position) > radius || !cargo.TryMine(drop.Kind, 0))
                    continue;

                _ore.RemoveAt(i);
                drop.Body.simulated = false;
                Play(FlightSounds.Cue.Pickup);
                picked ??= new StringBuilder();
                if (picked.Length > 0) picked.Append("   ");
                picked.Append("+1 ").Append(drop.Kind.Name);
                Transform view = drop.View;
                Vector3 start = view.position;
                view.DOKill();
                DOTween.Sequence()
                    .Join(DOVirtual.Float(0f, 1f, 0.20f, fraction =>
                    {
                        if (_miner) view.position = Vector3.Lerp(start, _miner.transform.position, fraction);
                    }).SetEase(Ease.InCubic))
                    .Join(view.DOScale(0, 0.20f).SetEase(Ease.InQuad))
                    .OnComplete(() => Object.Destroy(view.gameObject))
                    .SetLink(view.gameObject);
            }
            return picked?.ToString();
        }

        internal void Pulse(Vector2 center, Color color, float radius)
        {
            LineRenderer line = CreateLine("Импульс", RingSegments);
            line.loop = true;
            line.widthMultiplier = 0.045f;
            DOVirtual.Float(0f, 1f, 0.38f, fraction =>
            {
                Color fade = new(color.r, color.g, color.b, 1 - fraction);
                line.startColor = line.endColor = fade;
                for (int i = 0; i < RingSegments; i++)
                {
                    float angle = i * (2 * Mathf.PI / RingSegments);
                    Vector2 normal = new(Mathf.Cos(angle), Mathf.Sin(angle));
                    line.SetPosition(i, center + normal * radius * fraction);
                }
            }).SetEase(Ease.OutCubic).OnComplete(() => Object.Destroy(line.gameObject)).SetLink(line.gameObject);
        }

        internal void Burst(Vector2 center, Color color, float radius)
        {
            Play(FlightSounds.Cue.Break);
            Pulse(center, color, radius);
            for (int i = 0; i < 10; i++)
                Emit(center, Random.insideUnitCircle * (radius * 6), color, 0.24f, 0.045f);
        }

        internal void Exhaust(Rigidbody2D body, Vector2 acceleration, float turn, bool ship, bool boost)
        {
            Vector2 local = body.transform.InverseTransformDirection(acceleration);
            Vector2 rotationArm = ship ? Vector2.right : Vector2.up;
            for (int i = 0; i < 4; i++)
            {
                Vector2 direction = Quaternion.Euler(0, 0, i * 90f) * Vector2.right;
                float force = Vector2.Dot(local, direction);
                if (force > 0.3f) Jet(body, -direction * (ship ? 0.63f : 0.19f), -direction, force, ship, boost);
            }

            if (Mathf.Abs(turn) < 0.1f) return;
            Vector2 tangent = -Vector2.Perpendicular(rotationArm) * Mathf.Sign(turn);
            float strength = Mathf.Abs(turn) * 2f;
            rotationArm *= ship ? 0.68f : 0.19f;
            Jet(body, rotationArm, tangent, strength, ship);
            Jet(body, -rotationArm, -tangent, strength, ship);
        }

        private void Jet(Rigidbody2D body, Vector2 nozzle, Vector2 direction, float strength, bool ship, bool boost = false)
        {
            Vector2 exhaust = body.transform.TransformDirection(direction);
            Vector2 p = body.transform.TransformPoint(nozzle);
            float amount = Mathf.Clamp01(strength / (ship ? 3f : 8f));
            var mist = boost ? new Color(1f, 0.67f, 0.35f, 0.88f) : new Color(0.61f, 0.84f, 1f, 0.65f);
            if (Random.value < amount)
                Emit(p, body.GetPointVelocity(p) + exhaust * (1.3f + (boost ? 5.2f : 2.8f) * amount) + Random.insideUnitCircle * 0.36f,
                    mist, 0.24f + 0.13f * amount, ship ? (boost ? 0.16f : 0.11f) : 0.073f);
        }

        private void Emit(Vector2 position, Vector2 velocity, Color tint, float life, float size)
        {
            _vapor.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startColor = tint,
                startLifetime = life,
                startSize = size
            }, 1);
        }

        private ParticleSystem CreateVapor()
        {
            var obj = new GameObject("Струи и осколки");
            obj.transform.SetParent(_root, false);
            var particles = obj.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 320;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var color = particles.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0.95f, 0), new GradientAlphaKey(0, 1) });
            color.color = fade;
            var renderer = obj.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _material;
            renderer.sortingOrder = 2;
            particles.Play();
            return particles;
        }

        private SpriteRenderer CreateSprite(string name)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(_root, false);
            var sprite = obj.AddComponent<SpriteRenderer>();
            sprite.sortingOrder = 5;
            return sprite;
        }

        private LineRenderer CreateLine(string name, int count)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(_root, false);
            var line = obj.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = _material;
            line.positionCount = count;
            line.sortingOrder = 4;
            return line;
        }
    }
}
