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