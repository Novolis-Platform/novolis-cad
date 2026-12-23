using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Math.Geometry;

namespace Novolis.Cad.SceneBridge.Tessellation;

/// <summary>Tessellates an elevator car at its current travel percent.</summary>
public static class CadElevatorTessellator
{
    public static EditableMesh? TryTessellate(CadEntity elevator)
    {
        ArgumentNullException.ThrowIfNull(elevator);
        if (!CadElevators.IsElevator(elevator) || elevator.Footprint is not { Count: >= 3 } || elevator.Travel is null)
            return null;

        var ring = elevator.Footprint.Select(point => CadVec.To(point)).ToArray();
        var min = ring[0];
        var max = ring[0];
        foreach (var point in ring)
        {
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }

        var height = MathF.Max(0.2f, elevator.Height <= 0f ? 2.2f : elevator.Height);
        var half = new Vector3(
            MathF.Max(0.05f, (max.X - min.X) * 0.5f),
            height * 0.5f,
            MathF.Max(0.05f, (max.Z - min.Z) * 0.5f));
        var y = elevator.Travel.Position() + half.Y;
        var center = new Vector3((min.X + max.X) * 0.5f, y, (min.Z + max.Z) * 0.5f);
        var mesh = CadSolidTessellator.Box(half);
        mesh.Transform(Matrix4x4.CreateTranslation(center));
        return mesh;
    }
}
