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
        private const float PickupDelay = 0.21f;
        private const int RingSegments = 24;
        private readonly Transform _root;
        private readonly Rigidbody2D _miner;
        private readonly Material _material;
        private readonly LineRenderer[] _dashes = new LineRenderer[24];
        private readonly SpriteRenderer _indicator;
        private readonly ParticleSystem _vapor;
        private readonly List<LooseOre> _ore = new();

        private sealed class LooseOre
        {
            internal Transform View;
            internal Vector2 Velocity;
            internal float ReadyAt;
            internal CargoKind Kind;
        }

        internal FlightEffects(Transform root, Rigidbody2D miner, Material material)
        {
            _root = root;
            _miner = miner;
            _material = material;
            for (int i = 0; i < _dashes.Length; i++)
            {
                _dashes[i] = CreateLine("Пунктир инструмента", 2);
                _dashes[i].widthMultiplier = 0.019f;
                _dashes[i].sortingOrder = 160;
                _dashes[i].enabled = false;
            }

            _indicator = CreateSprite("Прогресс на гексе");
            _indicator.enabled = false;
            _indicator.sortingOrder = 150;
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

            _indicator.enabled = visible && target != null && target.Active && progress > 0;
            if (!_indicator.enabled) return;
            _indicator.sprite = target.Material.Sprite;
            _indicator.color = new Color(1f, 0.83f, 0.46f, 0.92f);
            // Вписываем прямоугольник спрайта в гекс даже при полном заполнении.
            Bounds bounds = _indicator.sprite.bounds;
            float fit = 0.62f / Mathf.Max(0.01f, Mathf.Max(bounds.size.x, bounds.size.y));
            float scale = target.Owner.CellScale * Mathf.Clamp01(progress) * fit;
            Quaternion rotation = target.Owner.transform.rotation;
            _indicator.transform.SetPositionAndRotation(
                (Vector3)target.Owner.WorldCenter(target) - rotation * (bounds.center * scale), rotation);
            _indicator.transform.localScale = Vector3.one * scale;
        }

        internal void Drop(Sprite sprite, Color color, Vector3 scale, Vector2 center, Vector2 drift,
            Vector2 miner, CargoKind kind)
        {
            SpriteRenderer view = CreateSprite("Добытая руда");
            view.sprite = sprite;
            view.color = color;
            view.transform.position = center;
            view.transform.localScale = scale * 0.35f;
            view.transform.DOScale(scale * 0.78f, 0.23f).SetEase(Ease.OutBack).SetLink(view.gameObject);
            view.transform.DORotate(new Vector3(0, 0, Random.Range(-100f, 100f)), 0.35f)
                .SetEase(Ease.OutCubic).SetLink(view.gameObject);
            _ore.Add(new LooseOre
            {
                View = view.transform,
                Kind = kind,
                ReadyAt = Time.time + PickupDelay,
                Velocity = drift + (miner - center).normalized * 0.95f + Random.insideUnitCircle * 0.25f
            });
        }

        internal string Collect(Sortie cargo, float radius)
        {
            StringBuilder picked = null;
            for (int i = _ore.Count - 1; i >= 0; i--)
            {
                LooseOre drop = _ore[i];
                drop.View.position += (Vector3)(drop.Velocity * Time.deltaTime);
                drop.Velocity *= Mathf.Exp(-2f * Time.deltaTime);
                if (cargo.OnBoard || Time.time < drop.ReadyAt ||
                    Vector2.Distance(drop.View.position, _miner.position) > radius || !cargo.TryMine(drop.Kind, 0))
                    continue;

                _ore.RemoveAt(i);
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
            Pulse(center, color, radius);
            for (int i = 0; i < 10; i++)
                Emit(center, Random.insideUnitCircle * (radius * 6), color, 0.24f, 0.045f);
        }

        internal void Exhaust(Rigidbody2D body, Vector2 acceleration, float turn, bool ship)
        {
            Vector2 local = body.transform.InverseTransformDirection(acceleration);
            Vector2 rotationArm = ship ? Vector2.right : Vector2.up;
            for (int i = 0; i < 4; i++)
            {
                Vector2 direction = Quaternion.Euler(0, 0, i * 90f) * Vector2.right;
                float force = Vector2.Dot(local, direction);
                if (force > 0.3f) Jet(body, -direction * (ship ? 0.63f : 0.19f), -direction, force, ship);
            }

            if (Mathf.Abs(turn) < 0.1f) return;
            Vector2 tangent = -Vector2.Perpendicular(rotationArm) * Mathf.Sign(turn);
            float strength = Mathf.Abs(turn) * 2f;
            rotationArm *= ship ? 0.68f : 0.19f;
            Jet(body, rotationArm, tangent, strength, ship);
            Jet(body, -rotationArm, -tangent, strength, ship);
        }

        private void Jet(Rigidbody2D body, Vector2 nozzle, Vector2 direction, float strength, bool ship)
        {
            Vector2 exhaust = body.transform.TransformDirection(direction);
            Vector2 p = body.transform.TransformPoint(nozzle);
            float amount = Mathf.Clamp01(strength / (ship ? 3f : 8f));
            var mist = new Color(0.61f, 0.84f, 1f, 0.52f);
            if (Random.value < amount)
                Emit(p, body.GetPointVelocity(p) + exhaust * (1.3f + 2.4f * amount) + Random.insideUnitCircle * 0.36f,
                    mist, 0.24f + 0.13f * amount, ship ? 0.10f : 0.073f);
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
