using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfWallEntityAdd
{
    internal static void Add(
        CadDocument doc,
        Guid layerId,
        float ax,
        float az,
        float bx,
        float bz,
        float thickness,
        DxfImportOptions options)
    {
        doc.Entities.Add(new CadEntity
        {
            Kind = "wall",
            Name = $"W-{doc.Entities.Count(e => e.Kind == "wall") + 1}",
            Level = 0,
            A = [ax, 0, az],
            B = [bx, 0, bz],
            Thickness = thickness,
            Height = options.WallHeightMeters,
            LayerId = layerId,
        });
    }
}