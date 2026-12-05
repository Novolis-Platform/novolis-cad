namespace Novolis.Cad.Dxf;

internal static class DxfPlanXformMap
{
    public static (double X, double Y) Map(DxfPlanXform x, double px, double py)
    {
        var sx = px * x.Sx;
        var sy = py * x.Sy;
        if (System.Math.Abs(x.RotRad) > 1e-12)
        {
            var c = System.Math.Cos(x.RotRad);
            var s = System.Math.Sin(x.RotRad);
            var rx = sx * c - sy * s;
            var ry = sx * s + sy * c;
            sx = rx;
            sy = ry;
        }

        return (sx + x.Ox, sy + x.Oy);
    }
}