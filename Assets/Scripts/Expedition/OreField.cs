using System.Collections.Generic;
using Grid;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Хранит породы сектора и разделяет движущиеся тела после добычи.</summary>
    public sealed partial class OreField : MonoBehaviour
    {
        [SerializeField, Tooltip("Seed формы и расположения жил сектора")] private int _seed = 913;
        [SerializeField, Min(18), Tooltip("Радиус игрового сектора в метрах")] private float _sectorRadius = 640f;
        [SerializeField] private ElementDefinition _rock;
        [SerializeField] private ElementDefinition _ore;
        [SerializeField, Tooltip("Шейдер оболочки и раскрытия породы")] private Shader _shellShader;
        [SerializeField, Range(6, 96), Tooltip("Радиус ближнего астероида в клетках")]
        private int _radius = 59;
        [SerializeField, Range(0.1f, 0.55f), Tooltip("Шаг решётки и диаметр самого крупного гекса")] private float _hexScale = 0.18f;
        [SerializeField, Range(0, 1), Tooltip("Выраженность различий размеров гексов внутри одного астероида")]
        private float _hexVariation = 0.95f;
        [SerializeField, Range(0, 420), Tooltip("Дополнительные астероиды в секторе")] private int _extraAsteroids = 380;
        [SerializeField] private ElementDefinition _silver;
        [SerializeField] private ElementDefinition _amethyst;
        [SerializeField] private ElementDefinition _iron;
        [SerializeField] private ElementDefinition _coal, _gold, _platinum, _crystal;
        [SerializeField, Range(1, 40), Tooltip("Максимальный просвет выработки с видимой задней породой, в гексах")]
        private int _backingGap = 25;
        [SerializeField, Min(1), Tooltip("Цена единицы обычной породы")]
        private int _stonePrice = 1;
        internal int BackingGap => _backingGap;
        internal float CellScale => _hexScale;
        [SerializeField, Min(0.1f), Tooltip("Масса клетки пустой породы")] private float _rockMass = 1;
        [SerializeField, Min(0.1f), Tooltip("Масса клетки медной руды")] private float _oreMass = 2;
        [SerializeField, Tooltip("Начальный дрейф в метрах в секунду")] private Vector2 _drift = new(0, 0.035f);
        [SerializeField, Tooltip("Вращение в градусах в секунду")] private float _spin = 0.8f;
        [SerializeField, Min(0), Tooltip("Скорость расхождения обломков в м/с")] private float _separation = 0.28f;
        private const float MaxSplitImpulse = 0.34f;
        [SerializeField, Min(0), Tooltip("Сила местного притяжения")] private float _gravity = 0.035f;

        internal float SectorRadius => _sectorRadius;
        private readonly List<Asteroid> _bodies = new();
        private readonly List<Asteroid> _simulation = new();
        private Vector2 _observer;
        private Vector2 _carrier;
        public int RemainingOre { get; private set; }
        public IReadOnlyList<Asteroid> Bodies => _bodies;
        public int RockMask => 1 << gameObject.layer;
        internal Asteroid ContractSample { get; private set; }
        [SerializeField, Tooltip("Положение образца К-17 относительно первого астероида")]
        private Vector2 _sampleOffset = new(-17, 19);

        private static readonly Color[] ShellColors =
        {
            new(0.34f, 0.20f, 0.15f), new(0.18f, 0.29f, 0.36f), new(0.27f, 0.19f, 0.34f)
        };
        private static readonly string[] RockNames = { "Медный астероид", "Серебристый астероид", "Аметистовый астероид" };

        private void Awake()
        {
            _world = (RunArchive.Options ?? RunArchive.WorldOptions.Defaults()).Normalized();
            _seed = _world.seed;
            _sectorRadius = _world.radius;
            _extraAsteroids = Mathf.Clamp(_world.count, 0, 800);
            if (_world.Streamed) PrepareRegions();
            if (RunArchive.WaitingForRestore) return;
            GenerateRock(transform.position, _radius, 0);
            if (_world.Streamed) GenerateLandmarks();
            else GenerateBelt(_extraAsteroids);
            GenerateContractSample();
            SetSimulationOrigin(Vector2.zero, Vector2.zero);
        }

        internal void SetSimulationOrigin(Vector2 observer, Vector2 carrier)
        {
            _observer = observer;
            _carrier = carrier;
            if (_world.Streamed) PopulateNearbyRegions(observer, carrier);
            float elapsed = Mathf.Max(0, Time.time - _lastOriginUpdate);
            _lastOriginUpdate = Time.time;
            _simulation.Clear();
            foreach (Asteroid body in _bodies)
            {
                if (_world.Streamed && !body.gameObject.activeSelf && elapsed > 0)
                    AdvanceDistantBody(body, elapsed, observer);
                float range = body.Radius + 92;
                Vector2 center = body.Body.position;
                bool nearby = (center - _observer).sqrMagnitude < range * range ||
                    (center - _carrier).sqrMagnitude < range * range;
                body.SetFieldActive(nearby);
                if (!nearby) continue;
                if (body.Geometry == null) BuildGeometry(body);
                _simulation.Add(body);
            }
        }

        private void BuildGeometry(Asteroid body)
        {
            body.Geometry = new AsteroidGeometry(body.gameObject, body.Survey.Material);
            body.Recalculate(this);
        }

        internal List<RunArchive.Body> CaptureBodies()
        {
            var result = new List<RunArchive.Body>(_bodies.Count);
            foreach (Asteroid rock in _bodies)
            {
                var cells = new int[rock.Cells.Count * 4];
                var diameters = new float[rock.Cells.Count];
                var support = new List<int>();
                var excavated = new int[rock.Excavated.Count * 2];
                int index = 0;
                foreach (RockCell cell in rock.Cells.Values)
                {
                    int cellIndex = index / 4;
                    diameters[cellIndex] = cell.Diameter;
                    if (cell.ExtraSlots != null)
                        foreach (var key in cell.ExtraSlots)
                        {
                            support.Add(cellIndex);
                            support.Add(key.q);
                            support.Add(key.r);
                        }
                    cells[index++] = cell.Key.q;
                    cells[index++] = cell.Key.r;
                    cells[index++] = MaterialCode(cell.Material);
                    cells[index++] = cell.Fracture ? 1 : 0;
                }
                index = 0;
                foreach (var key in rock.Excavated)
                {
                    excavated[index++] = key.q;
                    excavated[index++] = key.r;
                }
                result.Add(new RunArchive.Body
                {
                    position = rock.Body.position, velocity = rock.DriftVelocity, rotation = rock.Body.rotation,
                    spin = rock.DriftSpin, scale = rock.CellScale, profile = rock.Profile,
                    extent = rock.Layout.Extent, angle = rock.Layout.Angle, variation = rock.Layout.Variation, layoutSeed = rock.Layout.Seed, surveyExtent = rock.Survey.Extent,
                    kind = (int)rock.Kind, debris = rock.IsDebris, tunnels = rock.HasTunnels,
                    caves = CaptureCaves(rock),
                    sample = rock.IsContractSample, fragment = rock.IsFragment, cells = cells, excavated = excavated,
                    diameters = diameters, support = support.Count > 0 ? support.ToArray() : null
                });
            }
            return result;
        }

        internal List<Asteroid> ActiveBodies => _simulation;

        internal int IndexOf(Asteroid body) => _bodies.IndexOf(body);
        internal Asteroid AtIndex(int index) => index >= 0 && index < _bodies.Count ? _bodies[index] : null;

        internal void RestoreBodies(List<RunArchive.Body> saved, int archiveVersion)
        {
            foreach (Asteroid old in _bodies)
            {
                old.gameObject.SetActive(false);
                Destroy(old.gameObject);
            }
            _bodies.Clear();
            _simulation.Clear();
            RemainingOre = 0;
            ContractSample = null;
            // У старого формата пятое число было идентификатором группы. Положение прежней сетки сохраняется.
            int stride = archiveVersion == 1 ? 5 : 4;
            foreach (RunArchive.Body data in saved)
            {
                int seed = archiveVersion >= 4 ? data.layoutSeed :
                    unchecked(_seed ^ Mathf.RoundToInt(data.angle * 10000) ^ Mathf.RoundToInt(data.extent * 1000));
                var layout = new HexLayout(data.scale, seed, data.variation, data.extent, data.angle);
                Asteroid rock = CreateBody(data.position, Quaternion.Euler(0, 0, data.rotation),
                    Mathf.Clamp(data.profile, 0, ShellColors.Length - 1), layout, surveyExtent: data.surveyExtent);
                rock.IsContractSample = data.sample;
                rock.Kind = archiveVersion >= 6 ? (CelestialKind)Mathf.Clamp(data.kind, 0, 4) :
                    layout.Porous ? CelestialKind.Crystalloid : CelestialKind.Metalloid;
                rock.IsDebris = data.debris;
                rock.HasTunnels = data.tunnels;
                ApplyAppearance(rock);
                rock.IsFragment = data.fragment;
                if (data.sample)
                {
                    ContractSample = rock;
                    rock.DisplayName = "Образец К-17";
                    rock.Survey.Material.SetColor("_ShellTint", new Color(0.35f, 0.30f, 0.15f));
                }
                for (int i = 0; i + 3 < data.cells.Length; i += stride)
                {
                    var key = (data.cells[i], data.cells[i + 1]);
                    ElementDefinition material = MaterialAt(data.cells[i + 2]);
                    int cellIndex = i / stride;
                    float diameter = data.diameters != null && cellIndex < data.diameters.Length ? data.diameters[cellIndex] : 0;
                    AddCell(rock, key.Item1, key.Item2, material, data.cells[i + 3] == 1, diameter);
                }
                if (data.support != null)
                    for (int i = 0; i + 2 < data.support.Length; i += 3)
                    {
                        int root = data.support[i] * stride;
                        var cell = rock.Cells[(data.cells[root], data.cells[root + 1])];
                        rock.AssignSlot(cell, (data.support[i + 1], data.support[i + 2]));
                    }
                for (int i = 0; i + 1 < data.excavated.Length; i += 2)
                {
                    var key = (data.excavated[i], data.excavated[i + 1]);
                    rock.Excavated.Add(key);
                    rock.Survey.MarkExcavation(rock.Layout.Center(key));
                }
                RestoreCaves(rock, data.caves, archiveVersion);
                rock.Survey.ApplyExcavation();
                rock.Recalculate(this);
                rock.Body.linearVelocity = data.velocity;
                rock.Body.angularVelocity = data.spin;
            }
        }

        private void GenerateContractSample()
        {
            // Девятнадцать клеток, из них семь рудных. При базовых массах образец весит 26 т.
            Asteroid sample = CreateBody(transform.position + (Vector3)_sampleOffset, Quaternion.Euler(0, 0, 12), 1, new HexLayout(0.4f));
            sample.IsContractSample = true;
            sample.DisplayName = "Образец К-17";
            sample.Survey.Material.SetColor("_ShellTint", new Color(0.35f, 0.30f, 0.15f));
            foreach (var coord in HexUtils.GenerateHexagon(2))
            {
                int ring = Mathf.Max(Mathf.Abs(coord.q), Mathf.Abs(coord.r), Mathf.Abs(coord.q + coord.r));
                AddCell(sample, coord.q, coord.r, ring <= 1 ? _silver : _rock);
            }
            sample.Recalculate(this);
            sample.Body.linearVelocity = new Vector2(0.028f, 0.012f);
            sample.Body.angularVelocity = 0.55f;
            if (_world.Streamed)
            {
                sample.Body.linearVelocity *= _world.driftSpeed / RunArchive.WorldOptions.DefaultDriftSpeed;
                sample.Body.angularVelocity *= _world.spinSpeed / RunArchive.WorldOptions.DefaultSpinSpeed;
            }
            ContractSample = sample;
        }

        private float ScaleFor(int index) => index == 0 ? _hexScale : 0.15f + (index % 4) * 0.085f;

        private void GenerateRock(Vector3 position, int radius, int index, float? givenScale = null,
            CelestialKind kind = CelestialKind.Asteroid, bool debris = false, bool tunnels = false)
        {
            int profile = index == 0 ? 0 : (index + (int)((uint)_seed % 3)) % 3;
            float scale = givenScale ?? ScaleFor(index);
            var random = new System.Random(unchecked(_seed * 1657 + index));
            float phase = (float)random.NextDouble() * 6.28f;
            float offset = (float)random.NextDouble() * 100f;
            int notchSide = random.Next(2);
            bool exactOutline = kind is CelestialKind.Planetoid or CelestialKind.AlienBase;
            bool packed = _hexVariation > 0 && !debris && kind is (CelestialKind.Asteroid or CelestialKind.Crystalloid);
            float smallPitch = kind == CelestialKind.Crystalloid ? 0.74f : 0.86f;
            var layout = new HexLayout(packed ? scale * smallPitch : scale, random.Next(), packed ? _hexVariation : 0);
            if (packed) radius = Mathf.RoundToInt(radius / smallPitch);
            float tunnelWidth = Mathf.Clamp(0.69f / (radius * layout.Scale), 0.055f, 0.18f);
            if (kind == CelestialKind.AlienBase) tunnelWidth = Mathf.Max(tunnelWidth, 0.073f);
            Asteroid body = CreateBody(position, Quaternion.Euler(0, 0, index * 51), profile, layout,
                surveyExtent: radius * layout.Scale * 2.45f);
            body.Kind = kind;
            body.IsDebris = debris;
            body.HasTunnels = tunnels;
            ApplyAppearance(body);
            var terrain = new Dictionary<(int q, int r), (ElementDefinition material, bool fracture)>();
            foreach (var coord in HexUtils.GenerateHexagon(exactOutline ? radius : radius + radius / 4))
            {
                float x = (coord.q + coord.r * 0.5f) / radius;
                float y = coord.r * 0.866f / radius;
                float angle = Mathf.Atan2(y, x);
                float edge = 0.93f + 0.13f * Mathf.Sin(angle * 3 + phase) +
                    0.07f * Mathf.Cos(angle * 5 - phase);
                // Вдавленная сторона создаёт карман для посадки; зерно определяет его сторону.
                float notch = Vector2.Distance(new Vector2(x, y), new Vector2(notchSide == 0 ? 0.88f : -0.88f, 0.52f));
                if (!exactOutline && (x * x + y * y > edge * edge || notch < 0.24f)) continue;
                var location = new Vector2(x, y);
                bool baseRoom = kind == CelestialKind.AlienBase;
                int rings = Mathf.Max(Mathf.Abs(coord.q), Mathf.Abs(coord.r), Mathf.Abs(coord.q + coord.r));
                if (tunnels && (!baseRoom || rings < radius - 1) && IsTunnel(location, phase, tunnelWidth, baseRoom))
                {
                    body.Caves.Add((coord.q, coord.r));
                    continue;
                }
                if (index == 0 && coord.r != 0 && coord.q < -radius + 2 && Mathf.Abs(coord.r) < 4) continue;

                float frequency = packed ? smallPitch : 1f;
                float vein = Mathf.PerlinNoise(coord.q * 0.081f * frequency + offset, coord.r * 0.095f * frequency + 8.2f);
                float core = Mathf.Clamp01(1f - (float)rings / radius);
                float richness = kind == CelestialKind.Planetoid ? (float)random.NextDouble() : vein;
                bool plating = baseRoom && core > 0.07f && IsTunnel(location, phase,
                    tunnelWidth + 2.2f / radius, true, 2.2f / radius);
                terrain.Add((coord.q, coord.r), (plating ? _iron : SectorMaterial(kind, profile, richness, core, Mathf.PerlinNoise(x * 8 + offset, y * 8)), false));
            }

            // У части тел выступ держится на одной клетке в выемке.
            if (!exactOutline && !debris && (index == 0 || random.Next(3) == 0))
                AddFracturedSpur(terrain, radius, index == 0);

            var groups = HexConnectivity.Partition(terrain.Keys);
            for (int i = 1; i < groups.Count; i++)
            foreach (var key in groups[i])
                terrain.Remove(key);

            // При стандартных значениях сохраняем проверенную жилу первого рейса.
            if (_world.Streamed && (index != 0 || _world.oreFill != RunArchive.WorldOptions.DefaultOreFill ||
                _world.oreVariety != RunArchive.WorldOptions.DefaultOreVariety))
                DistributeOre(terrain, kind, profile, offset, radius);

            if (packed) PackHexes(body, terrain, radius, random, kind == CelestialKind.Crystalloid);
            else
                foreach (var tile in terrain)
                    AddCell(body, tile.Key.q, tile.Key.r, tile.Value.material, tile.Value.fracture);

            body.Recalculate(this);
            body.Body.linearVelocity = Quaternion.Euler(0, 0, index * 60) * _drift;
            body.Body.angularVelocity = _spin * (index % 2 == 0 ? 1 : -1);
            if (_world.Streamed) ApplyDrift(body, index);
        }

        private void AddFracturedSpur(Dictionary<(int q, int r), (ElementDefinition material, bool fracture)> terrain,
            int radius, bool guaranteed)
        {
            int edge = -radius * 2;
            while (edge < 0 && !terrain.ContainsKey((edge, 0))) edge++;
            if (guaranteed)
            {
                foreach (var key in new[] { (edge, -1), (edge - 1, 1), (edge - 2, 1), (edge - 3, 1) })
                    terrain.Remove(key);
            }
            if (terrain.ContainsKey((edge - 1, 0)) || terrain.ContainsKey((edge, -1)) ||
                terrain.ContainsKey((edge - 1, 1))) return;
            terrain[(edge - 1, 0)] = (_rock, true);
            terrain[(edge - 2, 0)] = (_ore, true);
            terrain[(edge - 3, 0)] = (_silver, true);
            terrain[(edge - 3, 1)] = (_ore, true);
        }

        private ElementDefinition PickOre(float richness, int profile)
        {
            if (richness < 0.57f) return _rock;
            if (richness < 0.64f) return profile == 1 ? _iron : _coal;
            if (richness < 0.73f) return profile switch { 1 => _silver, 2 => _amethyst, _ => _ore };
            if (richness < 0.82f) return profile == 1 ? _ore : _silver;
            return profile == 2 ? _crystal : _gold;
        }

        private Asteroid CreateBody(Vector3 position, Quaternion rotation, int profile, HexLayout layout, AsteroidSurvey survey = null, float surveyExtent = 0)
        {
            var root = new GameObject("Asteroid");
            root.layer = gameObject.layer;
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(position, rotation);
            var piece = root.AddComponent<Asteroid>();
            piece.Layout = layout;
            piece.Profile = profile;
            piece.DisplayName = RockNames[profile];
            piece.Survey = new AsteroidSurvey(_shellShader, survey, surveyExtent);
            piece.Survey.Material.SetColor("_ShellTint", ShellColors[profile]);
            if (survey != null) piece.Geometry = new AsteroidGeometry(root, piece.Survey.Material);
            piece.IsFragment = survey != null;
            _bodies.Add(piece);
            _simulation.Add(piece);
            return piece;
        }

        private void ApplyAppearance(Asteroid body)
        {
            body.DisplayName = BodyName(body);
            int palette = body.Kind == CelestialKind.Crystalloid ? 2 : body.Kind == CelestialKind.Metalloid ? 1 : body.Profile;
            body.Survey.Material.SetColor("_ShellTint", ShellColors[palette]);
        }

        private RockCell AddCell(Asteroid owner, int q, int r, ElementDefinition material, bool fracture = false,
            float diameter = 0)
        {
            Vector2 point = owner.Layout.Center((q, r));
            float shade = 0.8f + 0.2f * Mathf.PerlinNoise(point.x * 2, point.y * 2);
            Color tint = (fracture && material.Value == 0 ? new Color(0.39f, 0.92f, 0.88f) : OreTint(material)) * shade;
            tint.a = 1;
            var cell = new RockCell((q, r), material, tint, owner, fracture, diameter);
            owner.Add(cell);
            if (material.Value > 0) RemainingOre += cell.Yield;
            return cell;
        }

        private void FixedUpdate()
        {
            for (int i = 0; i < _simulation.Count; i++)
            {
                Asteroid first = _simulation[i];
                for (int j = i + 1; j < _simulation.Count; j++)
                {
                    Asteroid second = _simulation[j];
                    Vector2 offset = second.Body.worldCenterOfMass - first.Body.worldCenterOfMass;
                    float radius = first.Radius + second.Radius;
                    if (offset.sqrMagnitude >= (radius + 5) * (radius + 5)) continue;
                    Vector2 force = Attraction(offset, radius) * (first.Body.mass * second.Body.mass);
                    first.Body.AddForce(force);
                    second.Body.AddForce(-force);
                }
            }
        }

        private Vector2 Attraction(Vector2 offset, float radius)
        {
            float distance = offset.magnitude;
            float falloff = Mathf.Clamp01(1 - (distance - radius) / 5f);
            float softened = Mathf.Max(1f, Mathf.Max(distance, radius));
            return offset.normalized * (_gravity * falloff / (softened * softened));
        }

        /// <summary>Возвращает суммарное ускорение в точке от ближайших тел сектора.</summary>
        public Vector2 GravityAt(Vector2 position, float limit = 0.95f)
        {
            Vector2 result = Vector2.zero;
            foreach (Asteroid piece in _simulation)
                result += Attraction(piece.Body.worldCenterOfMass - position, piece.Radius) * piece.Body.mass;
            return Vector2.ClampMagnitude(result, limit);
        }

        /// <summary>Находит ближайшее тело для компаса по его габаритам.</summary>
        public Vector2 NearestRock(Vector2 origin)
        {
            float best = float.PositiveInfinity;
            Vector2 target = origin;
            foreach (Asteroid body in _bodies)
            {
                Vector2 center = body.Body.worldCenterOfMass;
                float distance = Vector2.Distance(center, origin) - body.Radius;
                if (distance >= best) continue;
                best = distance;
                target = center;
            }
            return target;
        }

        internal RockCell Locate(Vector2 origin, Vector2 aim, float reach, out Vector2 contact)
        {
            Vector2 delta = aim - origin;
            float length = Mathf.Min(delta.magnitude, reach);
            Vector2 direction = delta.normalized;
            contact = origin + direction * length;
            if (length <= 0) return null;
            var hit = Physics2D.Raycast(origin, direction, length, RockMask);
            if (!hit.collider) return null;
            if (!hit.rigidbody || !hit.rigidbody.TryGetComponent(out Asteroid body))
            {
                contact = hit.point;
                return null;
            }
            return TraceBody(body, hit.point, contact, out contact);
        }

        private static RockCell TraceBody(Asteroid body, Vector2 start, Vector2 end, out Vector2 contact)
        {
            var frame = body.transform;
            RockCell cell = AsteroidGeometry.Trace(body, frame.InverseTransformPoint(start),
                frame.InverseTransformPoint(end), out Vector2 local);
            contact = cell == null ? end : (Vector2)frame.TransformPoint(local);
            return cell;
        }

        internal RockCell CellUnderPointer(Vector2 point)
        {
            var collider = Physics2D.OverlapPoint(point, RockMask);
            if (!collider || !collider.TryGetComponent(out Asteroid body)) return null;
            return AsteroidGeometry.Pick(body, body.transform.InverseTransformPoint(point));
        }

        internal Asteroid TryScan(Vector2 origin, Vector2 aim, float reach, float radius, float duration)
        {
            var hit = Physics2D.Raycast(origin, aim - origin, reach, RockMask);
            if (!hit.rigidbody || !hit.rigidbody.TryGetComponent(out Asteroid body)) return null;
            body.Survey.Pulse(body.transform.InverseTransformPoint(hit.point), radius, duration);
            return body;
        }

        internal float MassOf(RockCell cell)
        {
            float relativeScale = cell.Diameter / 0.4f;
            return (cell.Material.Value > 0 ? _oreMass : _rockMass) * relativeScale * relativeScale;
        }

        internal CargoKind CargoType(ElementDefinition material)
        {
            if (material == _rock) return new CargoKind("stone", "Каменная порода", _stonePrice);
            return new CargoKind(material.Id, material.Id.ToLowerInvariant() switch
            {
                "copper" => "Медь",
                "silver" => "Серебро",
                "amethyst" => "Аметист",
                "iron" => "Железо",
                "coal" => "Уголь",
                "gold" => "Золото",
                "platinum" => "Платина",
                "crystal" => "Светокристалл",
                _ => material.Id
            }, material.Value);
        }

        internal Color OreTint(ElementDefinition material) => material == _ore
            ? new Color(1f, 0.56f, 0.19f)
            : material.Value > 0 ? material.Color : new Color(0.31f, 0.38f, 0.51f);

        internal bool TryExtract(RockCell cell, Sortie sortie)
        {
            if (cell == null || !cell.Active || !cell.Owner || cell.Owner.IsContractSample || sortie.OnBoard) return false;
            ElementDefinition material = cell.Material;

            Asteroid source = cell.Owner;
            if (material.Value > 0) RemainingOre -= cell.Yield;
            cell.Active = false;
            source.Remove(cell);
            source.Excavated.Add(cell.Key);
            source.Survey.MarkExcavation(cell.Center);
            if (cell.ExtraSlots != null)
                foreach (var key in cell.ExtraSlots)
                {
                    source.Excavated.Add(key);
                    source.Survey.MarkExcavation(source.Layout.Center(key));
                }
            source.Survey.ApplyExcavation();
            if (source.Slots.Count == 0) RemoveBody(source);
            else if (IsLocallyConnected(source, cell)) source.ApplyCut(cell, MassOf(cell));
            else Split(source);
            return true;
        }

        private void Split(Asteroid source)
        {
            Rigidbody2D parent = source.Body;
            Vector2 velocity = parent.linearVelocity;
            Vector2 center = parent.worldCenterOfMass;
            float spin = parent.angularVelocity;
            var groups = HexConnectivity.Partition(source.Slots.Keys);
            if (groups.Count == 0)
            {
                RemoveBody(source);
                return;
            }

            // У всех фрагментов остаётся исходная локальная сетка, включая поворот и положение гексов.
            var fragments = new List<Asteroid> { source };
            for (int i = 1; i < groups.Count; i++)
            {
                Asteroid piece = CreateBody(source.transform.position, source.transform.rotation, source.Profile, source.Layout, source.Survey);
                piece.Kind = source.Kind;
                piece.IsDebris = source.IsDebris;
                piece.HasTunnels = source.HasTunnels;
                ApplyAppearance(piece);
                piece.Excavated.UnionWith(source.Excavated);
                piece.Caves.UnionWith(source.Caves);
                foreach (var key in groups[i])
                {
                    if (!source.Cells.TryGetValue(key, out RockCell cell)) continue;
                    source.Remove(cell);
                    piece.Add(cell);
                }
                fragments.Add(piece);
            }

            foreach (Asteroid piece in fragments)
            {
                piece.Recalculate(this);
                Rigidbody2D body = piece.Body;
                Vector2 arm = body.worldCenterOfMass - center;
                body.linearVelocity = velocity + Vector2.Perpendicular(arm) * (spin * Mathf.Deg2Rad);
                body.angularVelocity = spin;
                if (piece == source) continue;
                Vector2 apart = body.worldCenterOfMass - parent.worldCenterOfMass;
                float reducedMass = body.mass * parent.mass / (body.mass + parent.mass);
                Vector2 impulse = apart.normalized * Mathf.Min(MaxSplitImpulse, _separation * reducedMass);
                body.AddForce(impulse, ForceMode2D.Impulse);
                parent.AddForce(-impulse, ForceMode2D.Impulse);
            }
        }

        internal bool RemoveBody(Asteroid piece)
        {
            if (!_bodies.Remove(piece)) return false;
            _simulation.Remove(piece);
            foreach (RockCell cell in piece.Cells.Values)
            {
                cell.Active = false;
                if (cell.Material.Value > 0) RemainingOre -= cell.Yield;
            }
            piece.gameObject.SetActive(false);
            Destroy(piece.gameObject);
            return true;
        }
    }
}
