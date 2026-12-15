using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class FirstFlight
    {
        private enum MiningTool { Pick, Drill, Cutter }
        private MiningTool _tool;
        private int _journal, _mined, _recovered;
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
            ("Первые керны", "Добудьте 10 ед. породы или руды", 10, 25),
            ("Пробная партия", "Продайте в терминале 20 ед. ресурсов", 20, 45),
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
                Cargo.AddCredits(job.reward);
                Notify($"{job.title} · +{job.reward} кр.");
                _effects.Play(FlightSounds.Cue.Pickup);
                SaveRun();
            }
        }

        private string[] JournalEntries()
        {
            var entries = new string[Jobs.Length + 1];
            for (int i = 0; i < Jobs.Length; i++)
            {
                var job = Jobs[i];
                entries[i] = $"{job.title} · {Mathf.Min(JobProgress(i), job.target)}/{job.target} · {job.reward} кр.\n{job.detail}";
            }
            entries[^1] = ContractObjective;
            return entries;
        }

        internal IEnumerable<string> HudObjectives()
        {
            for (int i = 0; i < Jobs.Length; i++)
                if ((_journal & (1 << i)) == 0)
                    yield return $"{Jobs[i].title}  {JobProgress(i)}/{Jobs[i].target}";
            if (!Contract.Completed) yield return Contract.Reinforced ? "Доставить образец К-17" : "К-17 · приобрести усиленный трос";
        }
    }
}
