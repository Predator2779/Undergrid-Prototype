using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Хранит далёкие тела без компонентов Unity. Геология опубликованной записи неизменяема.</summary>
    public sealed partial class OreField
    {
        private readonly HashSet<RunArchive.Body> _stored = new();
        private readonly HashSet<RunArchive.Body> _incoming = new();
        private int _nextBodyId;
        private float _searchReach;
        internal int BodyCount => _bodies.Count + _stored.Count;

        private void Store(RunArchive.Body data, float now)
        {
            data.epoch = now;
            _stored.Add(data);
            _driftIndex ??= new DriftIndex<RunArchive.Body>(_sectorRadius);
            _driftIndex.Set(data, data.position, data.velocity,
                data.renderRadius + data.velocity.magnitude * PreparationTime, now);
        }

        private Vector2 StoredPosition(RunArchive.Body data, float now) =>
            SectorWrap.Nearest(data.position + (now - data.epoch) * data.velocity, _observer, _sectorRadius);

        private RunArchive.Body SnapshotOf(RunArchive.Body data, float now)
        {
            var copy = data.Copy();
            copy.position = StoredPosition(data, now);
            copy.rotation = Mathf.Repeat(data.rotation + (now - data.epoch) * data.spin, 360);
            return copy;
        }

        private void IndexDormant(Asteroid rock)
        {
            if (!_world.Streamed || rock.Geometry != null || rock.PackedGeology == null ||
                rock.CampaignSite != 0 || rock.IsContractSample || rock.Survey.Scanning ||
                rock.Body == _collisionSupport || rock.Body == _collisionTow) return;
            float now = Time.time;
            Vector2 center = PositionOf(rock, now);
            float keep = _searchReach + RetainMargin + SearchRadius(rock);
            if ((center - _observer).sqrMagnitude <= Square(keep) ||
                (SectorWrap.Nearest(center, _carrier, _sectorRadius) - _carrier).sqrMagnitude <= Square(keep)) return;
            Store(CaptureBody(rock, now), now);
            _resident.Remove(rock);
            _bodies.Remove(rock);
            Destroy(rock.gameObject);
        }

        private void WakeIncoming(float now)
        {
            foreach (var data in _incoming)
            {
                _driftIndex.Remove(data);
                _stored.Remove(data);
                var rock = RestoreBody(SnapshotOf(data, now), 9, 4);
                rock.SetFieldActive(false);
                _candidates.Add(rock);
            }
        }

        internal bool HasStoredFragment()
        {
            foreach (var data in _stored)
                if (data.fragment) return true;
            return false;
        }

        internal Vector2? StoredCrystal(Vector2 dock, float nearest)
        {
            Vector2? target = null;
            float now = Time.time;
            foreach (var data in _stored)
            {
                if (data.kind != (int)CelestialKind.Crystalloid || data.debris || data.fragment) continue;
                Vector2 p = StoredPosition(data, now);
                float distance = (p - dock).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                target = p;
            }
            return target;
        }
    }
}
