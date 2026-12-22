using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Распределяет работу стриминга между кадрами одного мира.</summary>
    public sealed partial class OreField
    {
        private const double StreamBudgetMs = 2;
        private const int MaxStepsPerFrame = 128;
        private enum StreamPriority { Contact, Approach, Nearby, Background }
        private enum StreamTask { Prepare, Sections, Retire }

        /// <summary>Один запрос на тело. Смена назначения отменяет старое поколение работы.</summary>
        private sealed class Request
        {
            internal Asteroid Rock;
            internal StreamTask Task;
            internal int Created;
            internal bool Activate, Visible, Pack;
            internal IEnumerator<int> Packing;
        }

        private readonly LinkedList<Request>[] _queues = { new(), new(), new(), new() };
        private readonly Dictionary<Asteroid, LinkedListNode<Request>> _requests = new();
        private int _streamFrame = -1, _turn, _regionSince = -1;
        private double _spentMs, _worstStepMs, _immediateMs;
        private bool _regionsPending;
        private bool _waitingForSurface;
        private float _previousScale;
        internal bool WaitingForSurface => _waitingForSurface;

#if UNDERGRID_PERFORMANCE && UNITY_WEBGL && !UNITY_EDITOR
        internal double PreviousStreamMs { get; private set; }
        internal double PreviousStepMs { get; private set; }
        internal double PreviousImmediateMs { get; private set; }
        internal int PreviousQueueSize { get; private set; }
        internal int PreviousAge { get; private set; }

        private void RecordStreaming(int frame)
        {
            PreviousStreamMs = _spentMs;
            PreviousStepMs = _worstStepMs;
            PreviousImmediateMs = _immediateMs;
            PreviousQueueSize = _requests.Count + (_regionsPending ? 1 : 0);
            int oldest = _regionSince < 0 ? frame : _regionSince;
            foreach (var node in _requests.Values)
                oldest = Mathf.Min(oldest, node.Value.Created);
            PreviousAge = frame - oldest;
        }
#endif

        internal long StartStreamStep()
        {
            int frame = Time.frameCount;
            if (frame != _streamFrame)
            {
#if UNDERGRID_PERFORMANCE && UNITY_WEBGL && !UNITY_EDITOR
                RecordStreaming(frame);
#endif
                _streamFrame = frame;
                _spentMs = _worstStepMs = _immediateMs = 0;
            }
            return Stopwatch.GetTimestamp();
        }

        internal void EndStreamStep(long started, bool immediate)
        {
            double elapsed = (Stopwatch.GetTimestamp() - started) * 1000d / Stopwatch.Frequency;
            _spentMs += elapsed;
            _worstStepMs = System.Math.Max(_worstStepMs, elapsed);
            if (immediate) _immediateMs += elapsed;
        }

        private Request Schedule(Asteroid rock, StreamTask task, StreamPriority priority)
        {
            if (_requests.TryGetValue(rock, out var node) && node.Value.Task != task)
            {
                CancelRequest(rock);
                node = null;
            }
            if (node == null)
            {
                node = new LinkedListNode<Request>(new Request { Rock = rock, Task = task, Created = Time.frameCount });
                _requests.Add(rock, node);
            }
            var queue = _queues[(int)priority];
            if (node.List != queue)
            {
                node.List?.Remove(node);
                queue.AddLast(node);
            }
            return node.Value;
        }

        private void CancelRequest(Asteroid rock)
        {
            if (!_requests.Remove(rock, out var node)) return;
            node.List?.Remove(node);
            node.Value.Packing?.Dispose();
            if (rock && node.Value.Task == StreamTask.Prepare && rock.Geometry == null) rock.Survey?.Release();
            if (rock && node.Value.Task == StreamTask.Sections) rock.Geometry?.CancelPending();
            if (rock && rock.Reading != null)
            {
                rock.Reading.Dispose();
                rock.Reading = null;
                rock.ForgetLiveCells();
            }
        }

        private void ResetStreaming()
        {
            foreach (var queue in _queues)
                while (queue.First != null) CancelRequest(queue.First.Value.Rock);
            _regionsPending = false;
            _regionSince = -1;
            HoldForSurface(false);
        }

        // При загрузке прямо на поверхность не даём физике опередить обязательный контур.
        private void HoldForSurface(bool hold)
        {
            if (hold == _waitingForSurface) return;
            if (hold) _previousScale = Time.timeScale;
            Time.timeScale = hold ? 0 : _previousScale;
            _waitingForSurface = hold;
        }

        private void WakeRegions()
        {
            if (!_regionsPending) _regionSince = Time.frameCount;
            _regionsPending = true;
        }

        private void PumpStream()
        {
            long setup = StartStreamStep();
            if (_world.Streamed) GenerateNearbyLandmark();
            EndStreamStep(setup, false);
            int generated = 0, planned = 0;
            for (int step = 0; step < MaxStepsPerFrame && _spentMs < StreamBudgetMs; step++)
            {
                bool regions = _regionsPending && generated < GeologyPerFrame && planned < 16;
                // Опора, сближение, видимые секции, фон и районы получают 2:2:2:1:1.
                int slot = _turn++ & 7;
                var priority = slot switch
                {
                    1 or 4 => StreamPriority.Approach,
                    2 or 5 => StreamPriority.Nearby,
                    6 => StreamPriority.Background,
                    _ => StreamPriority.Contact
                };
                var queue = _queues[(int)priority];
                if (queue.Count == 0)
                    foreach (var next in _queues)
                        if (next.Count > 0)
                        {
                            queue = next;
                            break;
                        }
                long started = Stopwatch.GetTimestamp();
                bool contact = false;
                if (regions && (slot == 7 || queue.Count == 0))
                {
                    _regionsPending = StepRegion(ref generated, ref planned);
                    if (!_regionsPending) _regionSince = -1;
                }
                else if (queue.First != null)
                {
                    contact = queue == _queues[(int)StreamPriority.Contact];
                    var node = queue.First;
                    queue.RemoveFirst();
                    var work = node.Value;
                    if (StepBody(work)) queue.AddLast(node);
                    else _requests.Remove(work.Rock);
                }
                else break;
                EndStreamStep(started, contact);
            }
            HoldForSurface(_queues[(int)StreamPriority.Contact].Count != 0);
        }

        private bool StepBody(Request work)
        {
            Asteroid rock = work.Rock;
            if (!rock) return false;
            if (work.Task == StreamTask.Retire)
            {
                if (rock.Geometry != null)
                {
                    if (rock.Geometry.ReleaseSection()) return true;
                    rock.ReleaseDetail();
                    return work.Pack;
                }
                if (!work.Pack || rock.PackedGeology != null) return false;
                work.Packing ??= PackSteps(rock).GetEnumerator();
                if (work.Packing.MoveNext()) return true;
                work.Packing.Dispose();
                return false;
            }
            if (work.Task == StreamTask.Sections)
                return rock.AdvanceDetail();

            if (rock.PackedGeology != null)
            {
                rock.Reading ??= ReadCells(rock, rock.PackedGeology, 4, 7).GetEnumerator();
                if (rock.Reading.MoveNext()) return true;
                rock.Reading.Dispose();
                rock.Reading = null;
                rock.PackedGeology = null;
                return work.Activate;
            }
            if (!work.Activate) return false;
            if (!rock.Survey.PrepareVisuals(rock)) return true;
            float now = Time.time;
            Activate(rock, PositionOf(rock, now), now, work.Visible);
            return false;
        }

        internal void RequireSurface(Asteroid rock)
        {
            if (!rock) return;
            if (rock.Geometry != null)
            {
                rock.Geometry.SetContourDetail(rock, true);
                return;
            }
            Track(rock);
            rock.KeepPhysics = true;
            var work = Schedule(rock, StreamTask.Prepare, StreamPriority.Contact);
            work.Activate = true;
            work.Visible = true;
        }

        internal void QueueDetail(Asteroid rock)
        {
            if (rock.gameObject.activeSelf && !_requests.ContainsKey(rock))
                Schedule(rock, StreamTask.Sections, StreamPriority.Nearby);
        }
    }
}
