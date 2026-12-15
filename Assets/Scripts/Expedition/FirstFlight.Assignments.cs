using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class FirstFlight
    {
        private enum MiningTool { Pick, Drill, Cutter }
        private MiningTool _tool;
        private int _journal, _mined, _recovered;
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
            MiningTool.Cutter => "Импульсный резак",
            _ => "Лопата"
        };

        private float ToolReach => _tool == MiningTool.Cutter ? 1.36f : 1f;

        private void SelectMiningTool()
        {
            if (Input.GetKeyDown(KeyCode.Alpha1)) SetTool(MiningTool.Pick);
            if (Input.GetKeyDown(KeyCode.Alpha2))
            {
                if (Contract.HasGear(RecoveryContract.Gear.Drill)) SetTool(MiningTool.Drill);
                else Notify("Бур продаётся в терминале");
            }
            if (Input.GetKeyDown(KeyCode.Alpha3))
            {
                if (Contract.HasGear(RecoveryContract.Gear.Cutter)) SetTool(MiningTool.Cutter);
                else Notify("Резак продаётся в терминале");
            }
        }

        private void SetTool(MiningTool tool)
        {
            if (_tool == tool) return;
            _tool = tool;
            CancelDig();
            Notify(ToolName);
        }

        private float ToolSpeed(RockCell cell) => _tool switch
        {
            MiningTool.Drill => cell.Material.DigTime >= 1.4f ? 2.25f : 1.3f,
            MiningTool.Cutter => 0.82f,
            _ => 1f
        };

        private RockCell[] CutterTargets(RockCell cell)
        {
            var result = new RockCell[2];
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
                    if (!body.Slots.TryGetValue(key, out RockCell neighbor) || neighbor == cell || neighbor == result[0] ||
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
                if ((_journal & bit) != 0 || JobProgress(i) < job.target) continue;
                _journal |= bit;
                PayAssignment(job.title, job.reward);
            }

            if (Contract.Completed && _surveyedCrystalloid && (_journal & CrystalDeliveryBit) == 0 &&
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
            if (!Contract.Completed || _surveyedCrystalloid || body.Kind != CelestialKind.Crystalloid ||
                body.IsDebris || body.IsFragment) return;
            _surveyedCrystalloid = true;
            _surveyTarget = null;
            PayAssignment("Кристаллоид разведан", SurveyReward);
        }

        internal Vector2? CrystalBeacon
        {
            get
            {
                if (!Contract.Completed || _surveyedCrystalloid) return null;
                if (!_surveyTarget)
                {
                    float nearest = float.PositiveInfinity;
                    foreach (Asteroid body in _field.Bodies)
                    {
                        if (body.Kind != CelestialKind.Crystalloid || body.IsDebris || body.IsFragment) continue;
                        float distance = (body.Body.position - _port.Dock).sqrMagnitude;
                        if (distance >= nearest) continue;
                        nearest = distance;
                        _surveyTarget = body;
                    }
                }
                return _surveyTarget ? _surveyTarget.Body.worldCenterOfMass : null;
            }
        }

        private string CrystalObjective => (_journal & CrystalDeliveryBit) != 0
            ? "Кристаллическая жила · контракт выполнен"
            : _surveyedCrystalloid
                ? $"Кристаллическая жила · {Mathf.Min(Cargo.CrystalUnitsSold, CrystalTarget)}/{CrystalTarget}\nПродайте аметист или светокристалл · {CrystalReward} кр."
                : $"Кристаллическая жила · разведка · {SurveyReward} кр.\nПодлетите к отметке и просканируйте кристаллоид клавишей C";

        private string[] JournalEntries()
        {
            var entries = new string[Jobs.Length + (Contract.Completed ? 2 : 1)];
            for (int i = 0; i < Jobs.Length; i++)
            {
                var job = Jobs[i];
                entries[i] = $"{job.title} · {Mathf.Min(JobProgress(i), job.target)}/{job.target} · {job.reward} кр.\n{job.detail}";
            }
            entries[Jobs.Length] = ContractObjective;
            if (Contract.Completed) entries[^1] = CrystalObjective;
            return entries;
        }

        internal IEnumerable<string> HudObjectives()
        {
            if ((_journal & 1) == 0)
            {
                yield return $"Сканируйте породу (C) и добудьте {Jobs[0].target} ед.";
                yield break;
            }
            if ((_journal & 2) == 0)
            {
                yield return $"Продайте в терминале  {Cargo.UnitsSold}/{Jobs[1].target}";
                yield break;
            }
            if (!Contract.Completed)
            {
                yield return Contract.Reinforced ? "К-17 · буксировка и сдача на G" :
                    $"К-17 · купите трос за {Contract.UpgradePrice} кр.";
            }
            else if ((_journal & CrystalDeliveryBit) == 0)
                yield return _surveyedCrystalloid
                    ? $"Продайте кристаллы  {Mathf.Min(Cargo.CrystalUnitsSold, CrystalTarget)}/{CrystalTarget}"
                    : "Просканируйте кристаллоид (C)";
            if ((_journal & 4) == 0) yield return "Обычная глыба · доставьте в приёмку";
        }
    }
}
