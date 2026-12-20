#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Profiling;

namespace Undergrid.Expedition
{
    /// <summary>Отмечает участки рейса для сравнения их длительности в Unity Profiler.</summary>
    internal static class ExpeditionProfiler
    {
        internal static readonly ProfilerMarker RefreshInterest = new("Undergrid.RefreshInterest");
        internal static readonly ProfilerMarker ActivateBody = new("Undergrid.ActivateBody");
        internal static readonly ProfilerMarker PackGeology = new("Undergrid.PackGeology");
        internal static readonly ProfilerMarker UnpackGeology = new("Undergrid.UnpackGeology");
        internal static readonly ProfilerMarker PreloadGeology = new("Undergrid.PreloadGeology");
        internal static readonly ProfilerMarker PumpRegions = new("Undergrid.PumpRegions");
        internal static readonly ProfilerMarker SelectDeposit = new("Undergrid.SelectDeposit");
        internal static readonly ProfilerMarker LocalGravity = new("Undergrid.LocalGravity");
        internal static readonly ProfilerMarker ImmediateSections = new("Undergrid.ImmediateSections");
        internal static readonly ProfilerMarker PendingSections = new("Undergrid.PendingSections");
        internal static readonly ProfilerMarker BuildSection = new("Undergrid.BuildSection");
        internal static readonly ProfilerMarker ApplyCollider = new("Undergrid.ApplyCollider");
        internal static readonly ProfilerMarker FinishMesh = new("Undergrid.FinishMesh");
        internal static readonly ProfilerMarker Split = new("Undergrid.Split");
        internal static readonly ProfilerMarker WrapSector = new("Undergrid.WrapSector");
        internal static readonly ProfilerMarker ExpeditionStart = new("Undergrid.ExpeditionStart");
        internal static readonly ProfilerMarker Save = new("Undergrid.Save");
        internal static readonly ProfilerMarker Restore = new("Undergrid.Restore");
        internal static readonly ProfilerMarker CampaignSite = new("Undergrid.CampaignSite");
        internal static readonly ProfilerMarker GenerateGeologyStep = new("Undergrid.GenerateGeologyStep");
        internal static readonly ProfilerMarker ReplayRegionPlan = new("Undergrid.ReplayRegionPlan");
        internal static readonly ProfilerMarker PlanRegionStep = new("Undergrid.PlanRegionStep");
    }
}
#endif
