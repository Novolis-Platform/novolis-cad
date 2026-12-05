using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfWallCollinearOpeningGap
{
    internal static bool TryGap(
        CadEntity a,
        CadEntity b,
        DxfImportOptions options,
        out float g0,
        out float g1,
        out float union0,
        out float union1)
    {
        g0 = g1 = union0 = union1 = 0;
        if (!DxfCollinearWallAxis.TryAlignedPair(a, b, options, out var axis))
            return false;

        return DxfCollinearGapAlongAxis.TryBetween(axis, b, options, out g0, out g1, out union0, out union1);
    }

    internal static bool HasOpeningSizedCollinearNeighbor(
        CadEntity wall,
        List<CadEntity> walls,
        DxfImportOptions options)
    {
        foreach (var other in walls)
        {
            if (ReferenceEquals(other, wall)) continue;
            if (TryGap(wall, other, options, out _, out _, out _, out _))
                return true;
        }

        return false;
    }
}