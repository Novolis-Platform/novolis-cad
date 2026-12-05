using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfWallEndpointGeometry
{
    internal static float EndpointDist(float[] p, float x, float z)
    {
        var dx = p[0] - x;
        var dz = p[2] - z;
        return (float)System.Math.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>Move a wall endpoint only when length stretch stays ≤15% and tangent skew ≤~2°.</summary>
    internal static bool TryMoveEndpoint(CadEntity wall, bool isA, float x, float z)
    {
        if (!TryReadOriginalAxis(wall, out var ax, out var az, out var bx, out var bz, out var oldLen, out var otx, out var otz))
            return false;
        if (!TryCandidateAxis(isA, x, z, ax, az, bx, bz, oldLen, otx, otz, out var newLen, out var ntx, out var ntz))
            return false;

        if (isA) wall.A = [x, 0f, z];
        else wall.B = [x, 0f, z];
        return true;
    }

    private static bool TryReadOriginalAxis(
        CadEntity wall,
        out float ax,
        out float az,
        out float bx,
        out float bz,
        out float oldLen,
        out float otx,
        out float otz)
    {
        ax = wall.A![0];
        az = wall.A[2];
        bx = wall.B![0];
        bz = wall.B[2];
        var odx = bx - ax;
        var odz = bz - az;
        oldLen = (float)System.Math.Sqrt(odx * odx + odz * odz);
        if (oldLen < 1e-4f)
        {
            otx = otz = 0;
            return false;
        }

        otx = odx / oldLen;
        otz = odz / oldLen;
        return true;
    }

    private static bool TryCandidateAxis(
        bool isA,
        float x,
        float z,
        float ax,
        float az,
        float bx,
        float bz,
        float oldLen,
        float otx,
        float otz,
        out float newLen,
        out float ntx,
        out float ntz)
    {
        newLen = 0;
        ntx = ntz = 0;
        float nax = ax, naz = az, nbx = bx, nbz = bz;
        if (isA)
        {
            nax = x;
            naz = z;
        }
        else
        {
            nbx = x;
            nbz = z;
        }

        var ndx = nbx - nax;
        var ndz = nbz - naz;
        newLen = (float)System.Math.Sqrt(ndx * ndx + ndz * ndz);
        if (newLen < 1e-4f)
            return false;
        if (newLen > oldLen * 1.15f || newLen < oldLen * 0.85f)
            return false;
        ntx = ndx / newLen;
        ntz = ndz / newLen;
        return System.Math.Abs(otx * ntx + otz * ntz) >= 0.9993f;
    }
}