using System.Collections.Generic;
using Grid;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Хранит породы сектора и разделяет движущиеся тела после добычи.</summary>
    public sealed class OreField : MonoBehaviour
    {
        [SerializeField, Tooltip("Seed формы и расположения жил сектора")] private int _seed = 913;
        [SerializeField, Min(18), Tooltip("Радиус игрового сектора в метрах")] private float _sectorRadius = 640f;
        [SerializeField] private ElementDefinition _rock;
        [SerializeField] private ElementDefinition _ore;
        [SerializeField, Tooltip("Шейдер оболочки и раскрытия породы")] private Shader _shellShader;
        [SerializeField, Range(6, 96), Tooltip("Радиус ближнего астероида в клетках")]
        private int _radius = 57;
        [SerializeField, Range(0.1f, 0.55f), Tooltip("Масштаб гекса и шага сетки")] private float _hexScale = 0.13f;
        [SerializeField, Range(0, 420), Tooltip("Дополнительные астероиды в секторе")] private int _extraAsteroids = 260;
        [SerializeField] private ElementDefinition _silver;
        [SerializeField] private ElementDefinition _amethyst;
        [SerializeField, Range(1, 10), Tooltip("Максимальный просвет выработки с видимой задней породой, в гексах")]
        private int _backingGap = 5;
        internal int BackingGap => _backingGap;
        internal float CellScale => _hexScale;
        [SerializeField, Min(0.1f), Tooltip("Масса клетки пустой породы")] private float _rockMass = 1;
        [SerializeField, Min(0.1f), Tooltip("Масса клетки медной руды")] private float _oreMass = 2;
        [SerializeField, Tooltip("Начальный дрейф в метрах в секунду")] private Vector2 _drift = new(0, 0.035f);
        [SerializeField, Tooltip("Вращение в градусах в секунду")] private float _spin = 0.8f;
        [SerializeField, Min(0), Tooltip("Скорость расхождения обломков в м/с")] private float _separation = 0.9f;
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
            if (RunArchive.Options != null)
            {
                _seed = RunArchive.Options.seed;
                _sectorRadius = RunArchive.Options.radius;
                _extraAsteroids = RunArchive.Options.count;
            }
            if (RunArchive.WaitingForRestore) return;
            GenerateRock(transform.position, _radius, 0);
            int population = RunArchive.Launching ? _extraAsteroids : 0;
            var placements = new List<(Vector2 point, float radius)>
            {
                (transform.position, _radius * _hexScale),
                (new Vector2(-9, 0), 9),
                ((Vector2)transform.position + _sampleOffset, 2)
            };
            var random = new System.Random(_seed);
            for (int i = 0; i < population; i++)
            {
                int band = i % 4;
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float fraction = band switch
                {
                    0 => Mathf.Lerp(0.055f, 0.28f, (float)random.NextDouble()),
                    1 => Mathf.Lerp(0.34f, 0.53f, (float)random.NextDouble()),
                    2 => Mathf.Lerp(0.55f, 0.72f, (float)random.NextDouble()),
                    _ => Mathf.Lerp(0.74f, 0.95f, (float)random.NextDouble())
                };
                bool planetoid = i % 61 == 43;
                int size = planetoid ? random.Next(42, 56) : i % 23 == 0 ? random.Next(19, 34) :
                    i % 5 == 0 ? random.Next(10, 17) : random.Next(4, 9);
                float scale = planetoid ? 0.44f : ScaleFor(i + 1);
                float extent = size * scale * 1.12f;
                for (int attempt = 0; attempt < 18; attempt++, angle += 0.27f)
                {
                    Vector2 center = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (_sectorRadius * fraction);
                    if (placements.Exists(body =>
                        (body.point - center).sqrMagnitude < Mathf.Pow(body.radius + extent + 2.2f, 2))) continue;
                    placements.Add((center, extent));
                    GenerateRock(center, size, i + 1, scale);
                    break;
                }
            }
            GenerateContractSample();
            SetSimulationOrigin(Vector2.zero, Vector2.zero);
        }

        internal void SetSimulationOrigin(Vector2 observer, Vector2 carrier)
        {
            _observer = observer;
            _carrier = carrier;
            _simulation.Clear();
            foreach (Asteroid body in _bodies)
            {
                float range = body.Radius + 92;
                Vector2 center = body.Body.position;
                bool nearby = (center - _observer).sqrMagnitude < range * range ||
                    (center - _carrier).sqrMagnitude < range * range;
                if (body.gameObject.activeSelf != nearby) body.gameObject.SetActive(nearby);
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
                var cells = new int[rock.Cells.Count * 5];
                var ids = new Dictionary<RockCell[], int>();
                var excavated = new int[rock.Excavated.Count * 2];
                int index = 0;
                foreach (RockCell cell in rock.Cells.Values)
                {
                    cells[index++] = cell.Key.q;
                    cells[index++] = cell.Key.r;
                    cells[index++] = cell.Material == _ore ? 1 : cell.Material == _silver ? 2 : cell.Material == _amethyst ? 3 : 0;
                    cells[index++] = cell.Fracture ? 1 : 0;
                    if (cell.Block == null) cells[index++] = 0;
                    else
                    {
                        if (!ids.TryGetValue(cell.Block, out int id))
                        {
                            id = ids.Count + 1;
                            ids.Add(cell.Block, id);
                        }
                        cells[index++] = id;
                    }
                }
                index = 0;
                foreach (var key in rock.Excavated)
                {
                    excavated[index++] = key.q;
                    excavated[index++] = key.r;
                }
                result.Add(new RunArchive.Body
                {
                    position = rock.Body.position, velocity = rock.Body.linearVelocity, rotation = rock.Body.rotation,
                    spin = rock.Body.angularVelocity, scale = rock.CellScale, profile = rock.Profile,
                    sample = rock.IsContractSample, fragment = rock.IsFragment, cells = cells, excavated = excavated
                });
            }
            return result;
        }

        internal int IndexOf(Asteroid body) => _bodies.IndexOf(body);
        internal Asteroid AtIndex(int index) => index >= 0 && index < _bodies.Count ? _bodies[index] : null;

        internal void RestoreBodies(List<RunArchive.Body> saved)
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
            foreach (RunArchive.Body data in saved)
            {
                Asteroid rock = CreateBody(data.position, Quaternion.Euler(0, 0, data.rotation),
                    Mathf.Clamp(data.profile, 0, ShellColors.Length - 1), scale: data.scale);
                rock.IsContractSample = data.sample;
                rock.IsFragment = data.fragment;
                if (data.sample)
                {
                    ContractSample = rock;
                    rock.DisplayName = "Образец К-17";
                    rock.Survey.Material.SetColor("_ShellTint", new Color(0.35f, 0.30f, 0.15f));
                }
                var blocks = new Dictionary<int, List<RockCell>>();
                for (int i = 0; i + 4 < data.cells.Length; i += 5)
                {
                    var key = (data.cells[i], data.cells[i + 1]);
                    ElementDefinition material = data.cells[i + 2] switch
                    {
                        1 => _ore, 2 => _silver, 3 => _amethyst, _ => _rock
                    };
                    AddCell(rock, key.Item1, key.Item2, material, data.cells[i + 3] == 1);
                    int id = data.cells[i + 4];
                    if (id == 0) continue;
                    if (!blocks.TryGetValue(id, out var group))
                    {
                        group = new List<RockCell>();
                        blocks.Add(id, group);
                    }
                    group.Add(rock.Cells[key]);
                }
                foreach (var group in blocks.Values) SetBlock(group.ToArray());
                for (int i = 0; i + 1 < data.excavated.Length; i += 2)
                {
                    var key = (data.excavated[i], data.excavated[i + 1]);
                    rock.Excavated.Add(key);
                    rock.Survey.RevealExcavation(AsteroidGeometry.CellCenter(key, rock.CellScale));
                }
                rock.Recalculate(this);
                if (!rock.IsFragment && rock.Radius >= 15) rock.DisplayName = $"Планетоид · {rock.DisplayName}";
                rock.Body.linearVelocity = data.velocity;
                rock.Body.angularVelocity = data.spin;
            }
        }

        private void GenerateContractSample()
        {
            // Девятнадцать клеток, из них семь рудных. При базовых массах образец весит 26 т.
            Asteroid sample = CreateBody(transform.position + (Vector3)_sampleOffset, Quaternion.Euler(0, 0, 12), 1, scale: 0.4f);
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
            ContractSample = sample;
        }

        private float ScaleFor(int index) => index == 0 ? _hexScale : 0.15f + (index % 4) * 0.085f;

        private void GenerateRock(Vector3 position, int radius, int index, float? givenScale = null)
        {
            int profile = index == 0 ? 0 : (index + (int)((uint)_seed % 3)) % 3;
            float scale = givenScale ?? ScaleFor(index);
            Asteroid body = CreateBody(position, Quaternion.Euler(0, 0, index * 51), profile, scale: scale);
            var random = new System.Random(unchecked(_seed * 1657 + index));
            float phase = (float)random.NextDouble() * 6.28f;
            float offset = (float)random.NextDouble() * 100f;
            bool regular = index != 0 && random.Next(100) < 4;
            int notchSide = random.Next(2);
            foreach (var coord in HexUtils.GenerateHexagon(radius + (regular ? 0 : radius / 4)))
            {
                float x = (coord.q + coord.r * 0.5f) / radius;
                float y = coord.r * 0.866f / radius;
                float angle = Mathf.Atan2(y, x);
                float edge = 0.93f + 0.13f * Mathf.Sin(angle * 3 + phase) +
                    0.07f * Mathf.Cos(angle * 5 - phase);
                // Вдавленная сторона создаёт карман для посадки; зерно определяет его сторону.
                float notch = Vector2.Distance(new Vector2(x, y), new Vector2(notchSide == 0 ? 0.88f : -0.88f, 0.52f));
                if (!regular && (x * x + y * y > edge * edge || notch < 0.24f)) continue;
                if (index == 0 && coord.r != 0 && coord.q < -radius + 2 && Mathf.Abs(coord.r) < 4) continue;

                float vein = Mathf.PerlinNoise(coord.q * 0.081f + offset, coord.r * 0.095f + 8.2f);
                ElementDefinition material = regular
                    ? Mathf.Max(Mathf.Abs(coord.q), Mathf.Abs(coord.r), Mathf.Abs(coord.q + coord.r)) switch
                    {
                        var ring when ring < radius * 0.3f => _amethyst,
                        var ring when ring < radius * 0.56f => _silver,
                        var ring when ring < radius * 0.76f => _ore,
                        _ => _rock
                    }
                    : PickOre(vein, profile);
                AddCell(body, coord.q, coord.r, material);
            }

            // У части тел выступ держится на одной клетке в выемке.
            if (index == 0 || !regular && random.Next(3) == 0)
                AddFracturedSpur(body, radius, index == 0);

            var groups = HexConnectivity.Partition(body.Cells.Keys);
            for (int i = 1; i < groups.Count; i++)
            foreach (var key in groups[i])
            {
                if (body.Cells[key].Material.Value > 0) RemainingOre--;
                body.Cells.Remove(key);
            }

            BuildOreBlocks(body);
            body.Recalculate(this);
            if (body.Radius >= 15) body.DisplayName = $"Планетоид · {body.DisplayName}";
            body.Body.linearVelocity = Quaternion.Euler(0, 0, index * 60) * _drift;
            body.Body.angularVelocity = _spin * (index % 2 == 0 ? 1 : -1);
        }

        private static void BuildOreBlocks(Asteroid body)
        {
            var patches = new Dictionary<(ElementDefinition material, int q, int r), HashSet<(int q, int r)>>();
            foreach (RockCell cell in body.Cells.Values)
            {
                if (cell.Material.Value == 0 || cell.Fracture) continue;
                int width = cell.Material.Value >= 12 ? 4 : body.Profile == 1 ? 2 : 3;
                int q = Mathf.FloorToInt((float)cell.Key.q / width);
                int r = Mathf.FloorToInt((float)cell.Key.r / width);
                if (((q * 19 ^ r * 31) & 3) == 0) continue;

                var patch = (cell.Material, q, r);
                if (!patches.TryGetValue(patch, out var keys))
                {
                    keys = new HashSet<(int q, int r)>();
                    patches.Add(patch, keys);
                }
                keys.Add(cell.Key);
            }

            foreach (var patch in patches)
            foreach (var group in HexConnectivity.Partition(patch.Value))
            {
                if (group.Count < 2) continue;
                var block = new RockCell[group.Count];
                for (int i = 0; i < group.Count; i++) block[i] = body.Cells[group[i]];
                SetBlock(block);
            }
        }

        private static void SetBlock(RockCell[] block)
        {
            foreach (RockCell part in block)
            {
                part.Block = block.Length > 1 ? block : null;
                part.MiningSeconds = part.Material.DigTime * (1 + 0.27f * (block.Length - 1));
            }
        }

        private void AddFracturedSpur(Asteroid body, int radius, bool guaranteed)
        {
            int edge = -radius * 2;
            while (edge < 0 && !body.Cells.ContainsKey((edge, 0))) edge++;
            if (guaranteed)
            {
                foreach (var key in new[] { (edge, -1), (edge - 1, 1), (edge - 2, 1), (edge - 3, 1) })
                    if (body.Cells.Remove(key, out RockCell cut) && cut.Material.Value > 0) RemainingOre--;
            }
            if (body.Cells.ContainsKey((edge - 1, 0)) || body.Cells.ContainsKey((edge, -1)) ||
                body.Cells.ContainsKey((edge - 1, 1))) return;
            AddCell(body, edge - 1, 0, _rock, true);
            AddCell(body, edge - 2, 0, _ore, guaranteed);
            AddCell(body, edge - 3, 0, _silver, guaranteed);
            AddCell(body, edge - 3, 1, _ore, guaranteed);
        }

        private ElementDefinition PickOre(float richness, int profile)
        {
            if (richness < 0.56f) return _rock;
            if (richness < 0.72f) return profile switch { 1 => _silver, 2 => _amethyst, _ => _ore };
            if (richness < 0.8f) return profile == 1 ? _ore : _silver;
            return _amethyst;
        }

        private Asteroid CreateBody(Vector3 position, Quaternion rotation, int profile, AsteroidSurvey survey = null, float? scale = null)
        {
            var root = new GameObject("Asteroid");
            root.layer = gameObject.layer;
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(position, rotation);
            var piece = root.AddComponent<Asteroid>();
            piece.CellScale = scale ?? _hexScale;
            piece.Profile = profile;
            piece.DisplayName = RockNames[profile];
            piece.Survey = new AsteroidSurvey(_shellShader, survey);
            piece.Survey.Material.SetColor("_ShellTint", ShellColors[profile]);
            piece.Survey.Material.SetFloat("_CellScale", piece.CellScale);
            if (survey != null) piece.Geometry = new AsteroidGeometry(root, piece.Survey.Material);
            piece.IsFragment = survey != null;
            _bodies.Add(piece);
            _simulation.Add(piece);
            return piece;
        }

        private void AddCell(Asteroid owner, int q, int r, ElementDefinition material, bool fracture = false)
        {
            Vector2 point = AsteroidGeometry.CellCenter((q, r), owner.CellScale);
            float shade = 0.8f + 0.2f * Mathf.PerlinNoise(point.x * 2, point.y * 2);
            Color tint = (fracture && material.Value == 0 ? new Color(0.39f, 0.92f, 0.88f) : OreTint(material)) * shade;
            tint.a = 1;
            owner.Cells.Add((q, r), new RockCell((q, r), material, tint, owner, fracture));
            if (material.Value > 0) RemainingOre++;
        }

        private void FixedUpdate()
        {
            for (int i = 0; i < _simulation.Count; i++)
            {
                Asteroid first = _simulation[i];
                first.KeepInSector(SectorRadius);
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

        internal RockCell Locate(Vector2 origin, Vector2 aim, float reach)
        {
            Vector2 direction = (aim - origin).normalized;
            var hit = Physics2D.Raycast(origin, direction, reach, RockMask);
            if (!hit.rigidbody || !hit.rigidbody.TryGetComponent(out Asteroid body)) return null;
            Vector2 inside = hit.point - hit.normal * (body.CellScale * 0.08f);
            AsteroidGeometry.TryPick(body.Cells, body.transform.InverseTransformPoint(inside), body.CellScale, out RockCell cell);
            return cell;
        }

        internal RockCell CellUnderPointer(Vector2 point)
        {
            var collider = Physics2D.OverlapPoint(point, RockMask);
            if (!collider || !collider.TryGetComponent(out Asteroid body)) return null;
            AsteroidGeometry.TryPick(body.Cells, body.transform.InverseTransformPoint(point), body.CellScale, out RockCell cell);
            return cell;
        }

        internal bool TryScan(Vector2 origin, Vector2 aim, float reach, float radius, float duration)
        {
            var hit = Physics2D.Raycast(origin, aim - origin, reach, RockMask);
            if (!hit.rigidbody || !hit.rigidbody.TryGetComponent(out Asteroid body)) return false;
            body.Survey.Pulse(body.transform.InverseTransformPoint(hit.point), radius, duration);
            return true;
        }

        internal float MassOf(RockCell cell)
        {
            float relativeScale = cell.Owner.CellScale / 0.4f;
            return (cell.Material.Value > 0 ? _oreMass : _rockMass) * relativeScale * relativeScale;
        }

        internal Color OreTint(ElementDefinition material) => material == _ore
            ? new Color(1f, 0.56f, 0.19f)
            : material.Value > 0 ? material.Color : new Color(0.31f, 0.38f, 0.51f);

        internal bool TryExtract(RockCell cell, Sortie sortie)
        {
            if (cell == null || !cell.Active || !cell.Owner || cell.Owner.IsContractSample) return false;
            ElementDefinition material = cell.Material;
            if (!sortie.CanMine(material.Value, material.EnergyCost) ||
                !sortie.TryMine(0, material.EnergyCost)) return false;

            Asteroid source = cell.Owner;
            var parts = new List<RockCell>(4);
            cell.GetBlock(parts);
            Vector2 revealedCenter = Vector2.zero;
            foreach (RockCell part in parts)
            {
                revealedCenter += AsteroidGeometry.CellCenter(part.Key, source.CellScale);
                if (part.Material.Value > 0) RemainingOre--;
                part.Active = false;
                source.Cells.Remove(part.Key);
                source.Excavated.Add(part.Key);
            }
            source.Survey.RevealExcavation(revealedCenter / parts.Count);
            Split(source);
            return true;
        }

        private void Split(Asteroid source)
        {
            Rigidbody2D parent = source.Body;
            Vector2 velocity = parent.linearVelocity;
            Vector2 center = parent.worldCenterOfMass;
            float spin = parent.angularVelocity;
            var groups = HexConnectivity.Partition(source.Cells.Keys);
            if (groups.Count == 0)
            {
                RemoveBody(source);
                return;
            }

            // У всех фрагментов остаётся исходная локальная сетка, включая поворот и положение гексов.
            var fragments = new List<Asteroid> { source };
            for (int i = 1; i < groups.Count; i++)
            {
                Asteroid piece = CreateBody(source.transform.position, source.transform.rotation, source.Profile, source.Survey, source.CellScale);
                piece.Excavated.UnionWith(source.Excavated);
                foreach (var key in groups[i])
                {
                    RockCell cell = source.Cells[key];
                    source.Cells.Remove(key);
                    piece.Cells.Add(key, cell);
                    cell.Owner = piece;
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
                Vector2 impulse = apart.normalized * (_separation * reducedMass);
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
                if (cell.Material.Value > 0) RemainingOre--;
            }
            piece.gameObject.SetActive(false);
            Destroy(piece.gameObject);
            return true;
        }
    }
}
