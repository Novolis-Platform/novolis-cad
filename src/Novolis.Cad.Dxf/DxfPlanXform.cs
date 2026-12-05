namespace Novolis.Cad.Dxf;

internal readonly record struct DxfPlanXform(double Ox, double Oy, double Sx, double Sy, double RotRad)
{
    public static DxfPlanXform Identity { get; } = new(0, 0, 1, 1, 0);

    public static DxfPlanXform FromInsert(ACadSharp.Entities.Insert ins) =>
        new(
            ins.InsertPoint.X,
            ins.InsertPoint.Y,
            ins.XScale == 0 ? 1 : ins.XScale,
            ins.YScale == 0 ? 1 : ins.YScale,
            ins.Rotation * System.Math.PI / 180.0);
}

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