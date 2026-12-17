using System.Text;
using System.Collections.Generic;
using DG.Tweening;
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
        private const float PickupDelay = 0.92f;
        private Sprite _nugget;
        private Texture2D _nuggetTexture;
        private const int RingSegments = 24;
        private readonly Transform _root;
        private readonly Rigidbody2D _miner;
        private readonly Material _material;
        private readonly LineRenderer[] _dashes = new LineRenderer[24];
        private float _nextCarrierParticles;
        private Asteroid _aimAsteroid;
        private Tween _kickTween;
        private float _toolFlashUntil;
        internal Vector2 MiningKick { get; private set; }
        private readonly ParticleSystem _vapor;
        private readonly FlightSounds _audio;
        private readonly PhysicsMaterial2D _bounce;
        private readonly List<LooseOre> _ore = new();
        private readonly List<LooseOre> _nearOre = new();

        private sealed class LooseOre
        {
            internal Transform View;
            internal Rigidbody2D Body;
            internal float ReadyAt;
            internal Vector2 DormantVelocity;
            internal CargoKind Kind;
            internal int Count;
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

            _vapor = CreateVapor();
        }

        internal void Aim(bool visible, Vector2 origin, Vector2 end, RockCell target, float progress, FirstFlight.MiningTool tool)
        {
            Vector2 ray = end - origin;
            Vector2 direction = ray.normalized;
            float distance = ray.magnitude;

            bool laser = tool == FirstFlight.MiningTool.Cutter && progress > 0;
            Color tint = laser ? new Color(0.39f, 0.96f, 1f) : progress > 0 ? SaleColor : ScanColor;
            for (int i = 0; i < _dashes.Length; i++)
            {
                float start = 0.26f + i * DashPeriod;
                LineRenderer dash = _dashes[i];
                dash.enabled = visible && start < distance && (!laser || i == 0);
                if (!dash.enabled) continue;
                float flash = ToolFlash();
                dash.widthMultiplier = laser ? Mathf.Lerp(0.032f, 0.061f, flash) : Mathf.Lerp(0.018f, 0.031f, flash);
                dash.startColor = dash.endColor = Color.Lerp(tint, Color.white, flash * 0.7f);
                dash.SetPosition(0, origin + start * direction);
                dash.SetPosition(1, laser ? end : origin + Mathf.Min(start + DashLength, distance) * direction);
            }

            Asteroid asteroid = visible && target != null && target.Active && progress > 0 ? target.Owner : null;
            if (_aimAsteroid && _aimAsteroid != asteroid) _aimAsteroid.Survey.ShowTool(Vector2.zero, 0);
            _aimAsteroid = asteroid;
            if (asteroid) asteroid.Survey.ShowTool(target.Center, progress, ToolFlash());
        }

        internal void Drop(Color color, Vector3 scale, Vector2 center, Vector2 drift,
            Vector2 miner, CargoKind kind, int count)
        {
            SpriteRenderer view = CreateSprite("Добытая руда");
            view.sprite = Nugget();
            view.color = Color.Lerp(color, new Color(1f, 0.95f, 0.81f), 0.32f);
            Bounds bounds = view.sprite.bounds;
            float size = Mathf.Max(0.085f, scale.x * 0.36f);
            Vector2 forward = (miner - center).normalized;
            view.transform.position = center + forward * Mathf.Max(0.09f, scale.x * 0.45f);
            view.transform.localScale = Vector3.one * size;
            view.sortingOrder = 32;
            var body = view.gameObject.AddComponent<Rigidbody2D>();
            body.gravityScale = 0;
            body.mass = 0.012f;
            body.linearDamping = 2.2f;
            body.angularDamping = 1.1f;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            body.linearVelocity = drift + (miner - center).normalized * 0.95f + Random.insideUnitCircle * 0.23f;
            body.angularVelocity = Random.Range(-230f, 230f);
            var collider = view.gameObject.AddComponent<CircleCollider2D>();
            collider.radius = Mathf.Max(bounds.size.x, bounds.size.y) * 0.22f;
            collider.offset = bounds.center;
            collider.sharedMaterial = _bounce;
            Physics2D.IgnoreCollision(collider, _miner.GetComponent<Collider2D>());
            var drop = new LooseOre { View = view.transform, Body = body, Kind = kind, Count = count, ReadyAt = Time.time + PickupDelay };
            _ore.Add(drop);
            _nearOre.Add(drop);
        }

        internal void UpdateDropInterest(Camera view, Vector2 observer, Vector2 carrier, float sectorRadius)
        {
            _nearOre.Clear();
            float viewRange = view.orthographicSize * Mathf.Sqrt(1f + view.aspect * view.aspect) + 6f;
            Vector2 cameraCenter = view.transform.position;
            foreach (LooseOre ore in _ore)
            {
                bool wasActive = ore.View.gameObject.activeSelf;
                Vector2 original = wasActive ? ore.Body.position : (Vector2)ore.View.position;
                Vector2 center = SectorWrap.Nearest(original, observer, sectorRadius);
                bool near = (center - cameraCenter).sqrMagnitude <= viewRange * viewRange ||
                    (center - observer).sqrMagnitude <= 20f * 20f || (center - carrier).sqrMagnitude <= 15f * 15f;
                if (near != wasActive)
                {
                    if (!near)
                    {
                        ore.DormantVelocity = ore.Body.linearVelocity;
                        ore.View.gameObject.SetActive(false);
                    }
                    else
                    {
                        SectorWrap.Move(ore.Body, center);
                        ore.View.gameObject.SetActive(true);
                        ore.Body.linearVelocity = ore.DormantVelocity;
                    }
                }
                if (near) _nearOre.Add(ore);
            }
        }

        internal void WrapDrops(Vector2 observer, Vector2 shift, float edge)
        {
            foreach (LooseOre ore in _ore)
            {
                Vector2 current = ore.Body.position;
                Vector2 next = SectorWrap.Nearest(current + shift, observer, edge);
                if ((next - current).sqrMagnitude > 1f) SectorWrap.Move(ore.Body, next);
            }
            if (shift == Vector2.zero) return;
            var particles = new ParticleSystem.Particle[_vapor.particleCount];
            int count = _vapor.GetParticles(particles);
            for (int i = 0; i < count; i++) particles[i].position += (Vector3)shift;
            _vapor.SetParticles(particles, count);
        }

        internal List<RunArchive.Drop> CaptureDrops()
        {
            var result = new List<RunArchive.Drop>(_ore.Count);
            foreach (LooseOre ore in _ore)
                result.Add(new RunArchive.Drop
                {
                    id = ore.Kind.Id, name = ore.Kind.Name, value = ore.Kind.Value, count = ore.Count,
                    position = ore.View.gameObject.activeSelf ? ore.Body.position : (Vector2)ore.View.position,
                    velocity = ore.View.gameObject.activeSelf ? ore.Body.linearVelocity : ore.DormantVelocity
                });
            return result;
        }

        internal void RestoreDrop(RunArchive.Drop data)
        {
            var kind = new CargoKind(data.id, data.name, data.value);
            Drop(CargoTint(kind), Vector3.one * 0.32f, data.position, data.velocity, data.position, kind, Mathf.Max(1, data.count));
            _ore[^1].Body.linearVelocity = data.velocity;
        }

        internal static Color CargoTint(CargoKind kind) => kind.Id.ToLowerInvariant() switch
        {
            "stone" => new Color(0.61f, 0.67f, 0.79f),
            "copper" => new Color(0.98f, 0.54f, 0.27f),
            "silver" => new Color(0.65f, 0.89f, 1f),
            "amethyst" => new Color(0.81f, 0.56f, 1f),
            "coal" => new Color(0.40f, 0.44f, 0.52f),
            "gold" => new Color(1f, 0.74f, 0.28f),
            "platinum" => new Color(0.77f, 0.92f, 0.92f),
            "crystal" => new Color(0.34f, 1f, 0.85f),
            "iron" => new Color(0.68f, 0.60f, 0.52f),
            _ => SaleColor
        };

        private Sprite Nugget()
        {
            if (_nugget) return _nugget;
            const int side = 17;
            _nuggetTexture = new Texture2D(side, side, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var pixels = new Color32[side * side];
            for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                Vector2 local = new((x + 0.5f) / side - 0.5f, (y + 0.5f) / side - 0.5f);
                float edge = Mathf.Max(Mathf.Abs(local.x), Mathf.Abs(local.x * 0.5f) + Mathf.Abs(local.y) * 0.8660254f);
                if (edge > HexLayout.HalfWidth) continue;
                byte tone = edge > HexLayout.HalfWidth - 0.055f
                    ? (y > side / 2 ? (byte)255 : (byte)160)
                    : (y > side / 2 ? (byte)240 : (byte)211);
                pixels[y * side + x] = new Color32(tone, tone, tone, 255);
            }
            _nuggetTexture.SetPixels32(pixels);
            _nuggetTexture.Apply();
            _nugget = Sprite.Create(_nuggetTexture, new Rect(0, 0, side, side), Vector2.one * 0.5f, side);
            return _nugget;
        }

        internal void Play(FlightSounds.Cue cue) => _audio.Play(cue);

        internal void ToolHit(Vector2 center, Vector2 miner, Color tint, bool ore, FirstFlight.MiningTool tool)
        {
            _toolFlashUntil = Time.time + 0.16f;
            Play(tool switch
            {
                FirstFlight.MiningTool.Drill => FlightSounds.Cue.Drill,
                FirstFlight.MiningTool.Cutter => FlightSounds.Cue.Laser,
                _ => ore ? FlightSounds.Cue.ToolOre : FlightSounds.Cue.Tool
            });
            Vector2 outward = (miner - center).normalized;
            Color flash = tool == FirstFlight.MiningTool.Cutter ? ScanColor : SaleColor;
            int particles = tool == FirstFlight.MiningTool.Drill ? 14 : 9;
            float spread = tool == FirstFlight.MiningTool.Drill ? 1.65f : 0.9f;
            if (tool == FirstFlight.MiningTool.Cutter) Pulse(center, flash, 0.24f);
            for (int i = 0; i < particles; i++)
                Emit(center, outward * Random.Range(1.0f, 3.5f) + Random.insideUnitCircle * spread,
                    Color.Lerp(tint, flash, 0.68f), Random.Range(0.10f, 0.23f), Random.Range(0.042f, 0.075f));
        }

        private float ToolFlash() => Mathf.Clamp01((_toolFlashUntil - Time.time) / 0.16f);

        internal void Release()
        {
            _kickTween?.Kill();
            Object.Destroy(_bounce);
            _audio.Release();
            Object.Destroy(_nugget);
            Object.Destroy(_nuggetTexture);
        }

        internal string NameAt(Vector2 point, float reach)
        {
            float nearest = reach * reach;
            string name = null;
            foreach (LooseOre ore in _nearOre)
            {
                float distance = (ore.Body.position - point).sqrMagnitude;
                if (distance > nearest) continue;
                nearest = distance;
                name = ore.Count > 1 ? $"{ore.Kind.Name} ×{ore.Count}" : ore.Kind.Name;
            }
            return name;
        }

        internal string Collect(Sortie cargo, float radius)
        {
            if (cargo.OnBoard) return null;
            StringBuilder picked = null;
            for (int i = _nearOre.Count - 1; i >= 0; i--)
            {
                LooseOre drop = _nearOre[i];
                if (Time.time < drop.ReadyAt || (drop.Body.position - _miner.position).sqrMagnitude > radius * radius)
                    continue;
                int amount = cargo.Collect(drop.Kind, drop.Count);
                if (amount == 0) continue;

                drop.Count -= amount;
                Vector2 catchPoint = drop.Body.position;
                for (int particle = 0; particle < 4; particle++)
                    Emit(catchPoint, Random.insideUnitCircle * 1.25f, CargoTint(drop.Kind), 0.22f, 0.038f);
                picked ??= new StringBuilder();
                if (picked.Length > 0) picked.Append("   ");
                picked.Append('+').Append(amount).Append(' ').Append(drop.Kind.Name);
                if (drop.Count > 0) continue;

                _nearOre.RemoveAt(i);
                _ore.Remove(drop);
                drop.Body.simulated = false;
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
            if (picked != null) Play(FlightSounds.Cue.Pickup);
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

        internal void RockBreak(Vector2 center, Vector2 miner, Color tint, float diameter, bool ore, bool split)
        {
            Vector2 outward = (miner - center).normalized;
            float radius = Mathf.Clamp(diameter * 1.9f, 0.2f, 0.64f);
            Pulse(center, Color.Lerp(tint, SaleColor, 0.30f), split ? 0.95f : radius);
            int count = split ? 26 : ore ? 18 : 13;
            for (int i = 0; i < count; i++)
            {
                bool chip = i % 3 == 0;
                Vector2 speed = Random.insideUnitCircle * (chip ? 2.4f : 1.4f) + outward * (chip ? 1.7f : 0.58f);
                Emit(center, speed, chip ? Color.Lerp(tint, SaleColor, 0.56f) : tint,
                    chip ? 0.31f : 0.23f, chip ? 0.072f : 0.046f);
            }

            float distance = split ? 0.12f : Mathf.Clamp(diameter * 0.27f, 0.036f, 0.084f);
            _kickTween?.Kill();
            MiningKick = outward * distance;
            _kickTween = DOVirtual.Float(1, 0, 0.17f, value => MiningKick = outward * (distance * value))
                .SetEase(Ease.OutCubic).SetLink(_root.gameObject);
        }

        internal void DrawCarrierJets(Rigidbody2D carrier, SpriteRenderer hull, Vector2 localThrust, float turn, bool boost)
        {
            if (Time.timeScale == 0 || Time.time < _nextCarrierParticles) return;
            _nextCarrierParticles = Time.time + 0.015f;
            if (!hull || !hull.sprite) return;
            float mirror = hull.flipX ? -1f : 1f;
            Bounds artwork = hull.sprite.bounds;
            float artThrust = localThrust.x * mirror / 3.2f;
            DrawJet(new Vector2(0.01f, 0.5f), Vector2.left, artThrust, boost);
            DrawJet(new Vector2(0.99f, 0.5f), Vector2.right, -artThrust, boost);
            DrawJet(new Vector2(0.34f, 0.02f), Vector2.down, localThrust.y / 3.2f, false);
            DrawJet(new Vector2(0.34f, 0.98f), Vector2.up, -localThrust.y / 3.2f, false);
            bool noseDown = turn * mirror > 0f;
            DrawJet(new Vector2(0.77f, noseDown ? 0.25f : 0.83f),
                noseDown ? Vector2.down : Vector2.up, Mathf.Abs(turn), false);
            DrawJet(new Vector2(0.26f, noseDown ? 0.98f : 0.02f),
                noseDown ? Vector2.up : Vector2.down, Mathf.Abs(turn), false);

            void DrawJet(Vector2 nozzle, Vector2 direction, float intensity, bool hot)
            {
                if (intensity <= 0.08f) return;
                float power = Mathf.Clamp01(intensity);
                // Сопла размечены на пикселях обшивки и отражаются вместе со спрайтом.
                Vector2 exhaust = hull.transform.TransformDirection(new Vector2(direction.x * mirror, direction.y));
                Vector2 anchor = new(Mathf.Lerp(artwork.min.x, artwork.max.x, nozzle.x) * mirror,
                    Mathf.Lerp(artwork.min.y, artwork.max.y, nozzle.y));
                Vector2 origin = hull.transform.TransformPoint(anchor);
                Color mist = hot ? new Color(1f, 0.73f, 0.48f, 0.78f) : new Color(0.69f, 0.89f, 1f, 0.72f);
                float speed = Mathf.Lerp(3.4f, hot ? 8f : 5.2f, power);
                int count = 2 + Mathf.RoundToInt(power * 3f);
                for (int i = 0; i < count; i++)
                    Emit(origin + exhaust * Random.Range(0f, 0.024f),
                        carrier.GetPointVelocity(origin) + exhaust * (speed + Random.Range(-0.65f, 0.65f)) + Random.insideUnitCircle * 0.24f,
                        mist, Random.Range(0.07f, hot ? 0.12f : 0.10f), Random.Range(0.028f, hot ? 0.087f : 0.058f));
            }
        }

        internal void Exhaust(Rigidbody2D body, Vector2 acceleration, float turn, bool boost)
        {
            Vector2 local = body.transform.InverseTransformDirection(acceleration);
            Vector2 rotationArm = Vector2.up;
            for (int i = 0; i < 4; i++)
            {
                Vector2 direction = Quaternion.Euler(0, 0, i * 90f) * Vector2.right;
                float force = Vector2.Dot(local, direction);
                if (force > 0.3f) Jet(body, -direction * 0.19f, -direction, force, boost);
            }

            if (Mathf.Abs(turn) < 0.1f) return;
            Vector2 tangent = -Vector2.Perpendicular(rotationArm) * Mathf.Sign(turn);
            float strength = Mathf.Abs(turn) * 2f;
            rotationArm *= 0.19f;
            Jet(body, rotationArm, tangent, strength);
            Jet(body, -rotationArm, -tangent, strength);
        }

        private void Jet(Rigidbody2D body, Vector2 nozzle, Vector2 direction, float strength, bool boost = false)
        {
            Vector2 exhaust = body.transform.TransformDirection(direction);
            Vector2 p = body.transform.TransformPoint(nozzle);
            float amount = Mathf.Clamp01(strength / 8f);
            var mist = boost ? new Color(1f, 0.67f, 0.35f, 0.88f) : new Color(0.61f, 0.84f, 1f, 0.65f);
            int count = Mathf.FloorToInt(amount * 2.5f + Random.value);
            for (int i = 0; i < count; i++)
                Emit(p, body.GetPointVelocity(p) + exhaust * (1.3f + (boost ? 5.2f : 2.8f) * amount) + Random.insideUnitCircle * 0.36f,
                    mist, 0.16f + 0.075f * amount, Random.Range(0.028f, 0.053f));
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
            renderer.sortingOrder = 5;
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
