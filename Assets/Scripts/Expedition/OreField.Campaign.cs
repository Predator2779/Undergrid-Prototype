using Grid;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
        internal const int RepairSite = 1, CrystalSite = 2, SignalSite = 3;
        internal static readonly Vector2 SourceRoom = new(-3.9f, 0f);

        internal Asteroid CampaignBody(int site)
        {
            return _sites.TryGetValue(site, out var body) ? body : null;
        }

        /// <summary>Создаёт сюжетную цель вне занятых областей. Содержимое доступно при любом профиле руд.</summary>
        internal Asteroid EnsureCampaignBody(int site)
        {
            Asteroid existing = CampaignBody(site);
            if (existing) return existing;
            bool signal = site == SignalSite;
            float radius = signal ? 12 : 5;
            Vector2 desired = site == RepairSite ? new Vector2(16, 20) :
                site == CrystalSite ? new Vector2(44, 32) : new Vector2(98, 64);
            Vector2 point = FindCampaignPoint(desired, radius);
            var body = CreateBody(point, Quaternion.identity, site - 1, new HexLayout(signal ? 0.75f : 0.45f));
            body.Kind = signal ? CelestialKind.AlienBase : site == CrystalSite ? CelestialKind.Crystalloid : CelestialKind.Asteroid;
            body.CampaignSite = site;
            ApplyAppearance(body);
            NameCampaignBody(body);
            if (signal) BuildSignalBody(body);
            else BuildProspect(body, site);
            body.Recalculate(this);
            return body;
        }

        private Vector2 FindCampaignPoint(Vector2 desired, float radius)
        {
            // Сюжетные точки размещаются в зоне ближайших вылетов даже на максимальной карте.
            for (int step = 0; step < 512; step++)
            {
                float angle = step * 2.399963f;
                Vector2 point = desired + Direction(angle) * (6f * Mathf.Sqrt(step));
                if ((point - StationOrigin).sqrMagnitude < (StationClearance + radius) * (StationClearance + radius)) continue;
                if (CampaignSpaceAvailable(point, radius)) return point;
            }
            return desired;
        }

        private bool CampaignSpaceAvailable(Vector2 point, float radius)
        {
            foreach (Asteroid other in _bodies)
                if (Overlaps(point, radius, SectorWrap.Nearest(PositionOf(other), point, _sectorRadius), other.RenderRadius, 4f))
                    return false;
            foreach (var data in _stored)
                if (Overlaps(point, radius, SectorWrap.Nearest(StoredPosition(data, Time.time), point, _sectorRadius), data.renderRadius, 4f))
                    return false;
            foreach (var deposit in _deposits)
                if (Overlaps(point, radius, SectorWrap.Nearest(deposit.point, point, _sectorRadius),
                    deposit.cells * deposit.pitch * 1.15f, 3f)) return false;
            return true;
        }

        private void BuildProspect(Asteroid body, int site)
        {
            // Жилы выходят на кромку и продолжаются вглубь, чтобы образцы можно было взять лопатой.
            foreach (var cell in HexUtils.GenerateHexagon(8))
            {
                ElementDefinition ore = cell.r < 0 ? _iron : _ore;
                if (site == CrystalSite) ore = cell.r < 0 ? _silver : _amethyst;
                if ((cell.q + cell.r * 2) % 4 == 0) ore = _rock;
                AddCell(body, cell.q, cell.r, ore);
            }
        }

        private void BuildSignalBody(Asteroid body)
        {
            body.HasTunnels = true;
            foreach (var cell in HexUtils.GenerateHexagon(16))
            {
                var key = (cell.q, cell.r);
                Vector2 point = body.Layout.Center(key);
                bool inner = Mathf.Max(Mathf.Abs(cell.q), Mathf.Abs(cell.r), Mathf.Abs(cell.q + cell.r)) <= 14;
                bool passage = Mathf.Abs(point.y) < 1.15f;
                bool room = InRoom(point, SourceRoom) || InRoom(point, Vector2.zero) || InRoom(point, -SourceRoom);
                if (inner && (passage || room))
                {
                    body.Caves.Add(key);
                    continue;
                }
                AddCell(body, cell.q, cell.r, inner ? _iron : _rock);
            }

            static bool InRoom(Vector2 point, Vector2 center)
            {
                Vector2 offset = point - center;
                return Mathf.Abs(offset.x) < 1.4f && Mathf.Abs(offset.y) + Mathf.Abs(offset.x) * 0.55f < 2.05f;
            }
        }

        private void NameCampaignBody(Asteroid body)
        {
            if (body.CampaignSite != 0) _sites[body.CampaignSite] = body;
            if (body.CampaignSite == RepairSite) body.DisplayName = "Ремонтная жила";
            else if (body.CampaignSite == CrystalSite) body.DisplayName = "Кристаллоид разведки";
            else if (body.CampaignSite == SignalSite) body.DisplayName = "Неизвестный объект";
        }

        internal void EnsureContractSample()
        {
            if (!ContractSample) GenerateContractSample();
        }
    }
}
