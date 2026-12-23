using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Elevator cars with limited vertical travel.</summary>
public static class CadElevators
{
    public static bool IsElevator(CadEntity entity) =>
        entity.Kind.Equals("elevator", StringComparison.OrdinalIgnoreCase);

    public static CadEntity Shaft(
        string name,
        IReadOnlyList<Vector3> footprint,
        float minY,
        float maxY,
        float carHeight = 2.2f,
        float percent = 0f)
    {
        if (footprint.Count < 3)
            throw new ArgumentException("Elevator shaft needs a footprint.", nameof(footprint));
        if (maxY < minY)
            throw new ArgumentException("Elevator travel max is below min.");

        var travel = new CadTravel { Min = minY, Max = maxY, Percent = 0f };
        travel.Percent = travel.ClampPercent(percent);
        return new CadEntity
        {
            Kind = "elevator",
            Name = name,
            Height = carHeight,
            Footprint = footprint.Select(point => CadVec.From(point)).ToList(),
            Center = CadVec.From(Centroid(footprint, travel.Position())),
            Travel = travel,
            Tags = ["elevator"],
        };
    }

    public static void SetPercent(CadEntity elevator, float percent)
    {
        ArgumentNullException.ThrowIfNull(elevator);
        if (elevator.Travel is null)
            throw new InvalidOperationException("Elevator has no travel.");
        elevator.Travel.Percent = elevator.Travel.ClampPercent(percent);
        if (elevator.Footprint is { Count: > 0 })
        {
            var points = elevator.Footprint.Select(point => CadVec.To(point)).ToList();
            elevator.Center = CadVec.From(Centroid(points, elevator.Travel.Position()));
        }
    }

    public static void Validate(CadEntity elevator)
    {
        ArgumentNullException.ThrowIfNull(elevator);
        if (!IsElevator(elevator))
            throw new InvalidOperationException("Entity is not an elevator.");
        if (elevator.Travel is null)
            throw new InvalidOperationException($"Elevator '{elevator.Name}' has no travel.");
        if (elevator.Travel.Max < elevator.Travel.Min)
            throw new InvalidOperationException($"Elevator '{elevator.Name}' travel range is inverted.");
        if (elevator.Footprint is not { Count: >= 3 })
            throw new InvalidOperationException($"Elevator '{elevator.Name}' needs a shaft footprint.");
    }

    private static Vector3 Centroid(IReadOnlyList<Vector3> footprint, float y)
    {
        var sum = Vector3.Zero;
        foreach (var point in footprint)
            sum += point;
        var center = sum / footprint.Count;
        return new Vector3(center.X, y, center.Z);
    }
}
