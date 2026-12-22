using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class FirstFlight
    {
        internal enum MiningTool { Pick, Drill, Cutter }
        private MiningTool _tool;
        private int _journal, _mined, _recovered;
        private int _acceptedJobs, _trackedJobs;
        private const int SampleJobBit = 1 << 4;
        private bool _surveyedCrystalloid;
        private Asteroid _surveyTarget;
        private const int SurveyReward = 35;
        private const int CrystalTarget = 6;
        private const int CrystalReward = 140;
        private const int CrystalDeliveryBit = 1 << 3;
        private static readonly (int q, int r)[] Adjacent =
        {
            (1, 0), (0, 1), (-1, 1), (-1, 0), (0, -1), (1, -1)
        };

        internal string ToolName => _tool switch
        {
            MiningTool.Drill => "Бур",
            MiningTool.Cutter => "Лазер",
            _ => "Лопата"
        };

        private float ToolReach => (_tool == MiningTool.Cutter ? 1.36f + 0.035f * Contract.Level(RecoveryContract.Gear.Area) : 1f) *
            (1f + Contract.Bonus(RecoveryContract.Gear.Reach, 0.16f, 0.075f));

        private void SelectMiningTool()
        {
            if (Input.GetKeyDown(KeyCode.Alpha1)) SetTool(MiningTool.Pick);
            if (Input.GetKeyDown(KeyCode.Alpha2))
            {
                if (Contract.HasGear(RecoveryContract.Gear.Drill) || Contract.Level(RecoveryContract.Gear.Metallurgy) >= 2)
                    SetTool(MiningTool.Drill);
                else Notify("Бур открывается на II уровне металлургии");
            }
            if (Input.GetKeyDown(KeyCode.Alpha3))
            {
                if (Contract.HasGear(RecoveryContract.Gear.Cutter) || Contract.Completed || Contract.Level(RecoveryContract.Gear.Crystals) >= 3)
                    SetTool(MiningTool.Cutter);
                else Notify("Лазер открывается на III уровне кристаллов или после К-17");
            }
        }

        private void SetTool(MiningTool tool)
        {
            if (_tool == tool) return;
            _tool = tool;
            CancelDig();
            Notify(ToolName);
        }

        private string MissingMiningSkill(RockCell cell)
        {
            var skill = RecoveryContract.MineralSkill(cell.Material.Id);
            int level = cell.Material.Id switch
            {
                "gold" or "platinum" => 2,
                "iron" or "silver" or "amethyst" or "crystal" => 1,
                _ => 0
            };
            // Сюжетные жилы позволяют получить обязательные образцы даже с базовой лопатой.
            if (cell.Owner.CampaignSite != 0 && level <= 1 || Contract.Level(skill) >= level) return null;
            string name = skill == RecoveryContract.Gear.Metallurgy ? "Металлургия" : "Кристаллы";
            return $"Нужен навык «{name}» · уровень {level}";
        }

        private float ToolSpeed(RockCell cell)
        {
            var skill = RecoveryContract.MineralSkill(cell.Material.Id);
            float knowledge = Contract.Bonus(skill, 0.16f, 0.09f);
            float calibration = Contract.Bonus(RecoveryContract.Gear.Speed, 0.14f, 0.07f);
            float mode = _tool == MiningTool.Drill ? 1.24f : _tool == MiningTool.Cutter ? 0.92f : 1f;
            return (1f + knowledge + calibration) * mode;
        }

        private RockCell[] CutterTargets(RockCell cell)
        {
            var result = new RockCell[2 + (Contract.Level(RecoveryContract.Gear.Area) + 2) / 3];
            int count = 0;
            Asteroid body = cell.Owner;
            Vector2 origin = body.transform.InverseTransformPoint(_miner.position);
            float reach = _reach * ToolReach;
            FindNeighbors(cell.Key);
            if (cell.ExtraSlots != null)
                foreach (var slot in cell.ExtraSlots)
                {
                    if (count == result.Length) break;
                    FindNeighbors(slot);
                }
            return result;

            void FindNeighbors((int q, int r) slot)
            {
                foreach (var direction in Adjacent)
                {
                    var key = (slot.q + direction.q, slot.r + direction.r);
                    if (!body.Slots.TryGetValue(key, out RockCell neighbor) || neighbor == cell || System.Array.IndexOf(result, neighbor, 0, count) >= 0 ||
                        (neighbor.Center - origin).sqrMagnitude > reach * reach) continue;
                    // Режущая волна захватывает соседей только с открытой стороны породы.
                    if (AsteroidGeometry.Trace(body, origin, neighbor.Center, out _) != neighbor) continue;
                    result[count++] = neighbor;
                    if (count == result.Length) break;
                }
            }
        }

        private static readonly (string title, string detail, int target, int reward)[] Jobs =
        {
            ("Первые керны", "Добудьте 8 ед. породы или руды", 8, 25),
            ("Пробная партия", "Вернитесь и продайте 8 ед. любых ресурсов", 8, 50),
            ("Груз на приёмку", "Отцепите одну глыбу в зоне переработки", 1, 75)
        };

        private int JobProgress(int index) => index switch { 0 => _mined, 1 => Cargo.UnitsSold, _ => _recovered };

        private void UpdateAssignments()
        {
            for (int i = 0; i < Jobs.Length; i++)
            {
                var job = Jobs[i];
                int bit = 1 << i;
                if (!JobAccepted(bit) || (_journal & bit) != 0 || JobProgress(i) < job.target) continue;
                _journal |= bit;
                PayAssignment(job.title, job.reward);
            }

            if (JobAccepted(CrystalDeliveryBit) && Contract.Completed && _surveyedCrystalloid && (_journal & CrystalDeliveryBit) == 0 &&
                Cargo.CrystalUnitsSold >= CrystalTarget)
            {
                _journal |= CrystalDeliveryBit;
                PayAssignment("Контракт «Кристаллическая жила» закрыт", CrystalReward);
            }
        }

        private void PayAssignment(string title, int reward)
        {
            Cargo.AddCredits(reward);
            Notify($"{title} · +{reward} кр.");
            _effects.Play(FlightSounds.Cue.Pickup);
            SaveRun();
        }

        private void RecordCrystalSurvey(Asteroid body)
        {
            if (!JobAccepted(CrystalDeliveryBit) || !Contract.Completed || _surveyedCrystalloid || body.Kind != CelestialKind.Crystalloid ||
                body.IsDebris || body.IsFragment) return;
            _surveyedCrystalloid = true;
            _surveyTarget = null;
            PayAssignment("Кристаллоид разведан", SurveyReward);
        }

        internal Vector2? CrystalBeacon
        {
            get
            {
                if (!JobTracked(CrystalDeliveryBit) || !Contract.Completed || _surveyedCrystalloid) return null;
                if (!_surveyTarget)
                {
                    float nearest = float.PositiveInfinity;
                    foreach (Asteroid body in _field.Bodies)
                    {
                        if (body.Kind != CelestialKind.Crystalloid || body.IsDebris || body.IsFragment) continue;
                        float distance = (_field.PositionOf(body) - _port.Dock).sqrMagnitude;
                        if (distance >= nearest) continue;
                        nearest = distance;
                        _surveyTarget = body;
                    }
                    var stored = _field.StoredCrystal(_port.Dock, nearest);
                    if (stored.HasValue)
                    {
                        _surveyTarget = null;
                        return stored;
                    }
                }
                return _surveyTarget ? _field.PositionOf(_surveyTarget) : null;
            }
        }

        private string CrystalObjective => (_journal & CrystalDeliveryBit) != 0
            ? "Кристаллическая жила · контракт выполнен"
            : _surveyedCrystalloid
                ? $"Кристаллическая жила · {Mathf.Min(Cargo.CrystalUnitsSold, CrystalTarget)}/{CrystalTarget}\nПродайте аметист или светокристалл · {CrystalReward} кр."
                : $"Кристаллическая жила · разведка · {SurveyReward} кр.\nПодлетите к отметке и просканируйте кристаллоид клавишей C";

        private bool JobAccepted(int bit) => (_acceptedJobs & bit) != 0;
        private bool JobTracked(int bit) => JobAccepted(bit) && (_trackedJobs & bit) != 0;

        private void AcceptJob(int bit)
        {
            _acceptedJobs |= bit;
            _trackedJobs |= bit;
            UpdateAssignments();
            SaveRun();
        }

        private void ToggleJobTracking(int bit)
        {
            _trackedJobs ^= bit;
            SaveRun();
        }

        private AssignmentRow[] JournalEntries() => AssignmentEntries(false);
        private AssignmentRow[] ContractEntries() => AssignmentEntries(true);

        private AssignmentRow[] AssignmentEntries(bool terminal)
        {
            var entries = new System.Collections.Generic.List<AssignmentRow>();
            for (int i = 0; i < Jobs.Length; i++)
            {
                if (i == 2 && !ReceiverOnline) continue;
                var job = Jobs[i];
                int bit = 1 << i;
                Add(bit, job.title,
                    $"{job.detail} · {Mathf.Min(JobProgress(i), job.target)}/{job.target} · {job.reward} кр.",
                    (_journal & bit) != 0);
            }
            if (ReceiverOnline) Add(SampleJobBit, "Образец К-17", ContractObjective, Contract.Completed);
            if (Contract.Completed)
                Add(CrystalDeliveryBit, "Кристаллическая жила", CrystalObjective, (_journal & CrystalDeliveryBit) != 0);
            return entries.ToArray();

            void Add(int bit, string title, string detail, bool completed)
            {
                bool accepted = JobAccepted(bit);
                if (!terminal && !accepted) return;
                string label;
                System.Action apply = null;
                if (completed) label = "Выполнено";
                else if (terminal)
                {
                    label = accepted ? "Принят" : "Взять";
                    if (!accepted) apply = () => AcceptJob(bit);
                }
                else
                {
                    label = "";
                    apply = () => ToggleJobTracking(bit);
                }
                entries.Add(new AssignmentRow(title, detail, label, apply, JobTracked(bit)));
            }
        }

        internal IEnumerable<string> HudObjectives()
        {
            yield return ChapterTitle;
            yield return CampaignObjective;
            for (int i = 0; i < Jobs.Length; i++)
            {
                int bit = 1 << i;
                if (!JobTracked(bit) || (_journal & bit) != 0) continue;
                yield return $"{Jobs[i].title}  {Mathf.Min(JobProgress(i), Jobs[i].target)}/{Jobs[i].target}";
            }
            if (JobTracked(SampleJobBit) && !Contract.Completed)
            {
                yield return Contract.Reinforced ? "К-17 · буксировка и сдача на G" :
                    $"К-17 · купите трос за {Contract.UpgradePrice} кр.";
            }
            if (JobTracked(CrystalDeliveryBit) && Contract.Completed && (_journal & CrystalDeliveryBit) == 0)
            {
                yield return _surveyedCrystalloid
                    ? $"Продайте кристаллы  {Mathf.Min(Cargo.CrystalUnitsSold, CrystalTarget)}/{CrystalTarget}"
                    : "Просканируйте кристаллоид (C)";
            }

        }
    }
}
