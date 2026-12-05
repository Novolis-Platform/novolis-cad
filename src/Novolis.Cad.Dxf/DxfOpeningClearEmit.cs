using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfOpeningClearEmit
{
    internal static bool TryEmitFromClear(
        CadDocument doc,
        Guid layerId,
        WallFace clear,
        string layer,
        WallHostMatch hostMatch,
        DxfImportOptions options,
        List<(float X, float Z)> existing,
        out int added)
    {
        added = 0;
        var kind = DxfOpeningKinds.Classify(hostMatch.T1 - hostMatch.T0, layer);
        added = DxfOpeningFaceGaps.TryEmit(
            doc, layerId, hostMatch.Wall, hostMatch.Ax, hostMatch.Az, hostMatch.Tx, hostMatch.Tz,
            hostMatch.Nx, hostMatch.Nz, hostMatch.Thick,
            hostMatch.Wlen, hostMatch.T0, hostMatch.T1, options, kind);
        if (added <= 0)
            return false;

        existing.Add((clear.Mx, clear.Mz));
        return true;
    }
}