using System.Numerics;

namespace Novolis.Cad.Query.Bodies;

internal sealed record FaceSeed(
    string Name,
    Vector3 Origin,
    Vector3 Right,
    Vector3 Up,
    Vector3 Normal,
    float Width,
    float Height,
    bool Rectangular)
{
    public FaceRef Bind(Body body) =>
        new(body, Name, Origin, Right, Up, Normal, Width, Height, Rectangular);

    public FaceSeed Moved(Vector3 delta) => this with { Origin = Origin + delta };

    public FaceSeed Rotated(Vector3 pivot, Quaternion rotation) => this with
    {
        Origin = pivot + Vector3.Transform(Origin - pivot, rotation),
        Right = Vector3.Transform(Right, rotation),
        Up = Vector3.Transform(Up, rotation),
        Normal = Vector3.Transform(Normal, rotation),
    };

    public FaceSeed Mirrored(Plane plane)
    {
        var origin = ReflectPoint(Origin, plane);
        var right = ReflectVector(Right, plane);
        var up = ReflectVector(Up, plane);
        var normal = ReflectVector(Normal, plane);
        if (Vector3.Dot(Vector3.Cross(right, up), normal) < 0f)
            up = -up;
        return this with { Origin = origin, Right = right, Up = up, Normal = normal };
    }

    private static Vector3 ReflectPoint(Vector3 point, Plane plane)
    {
        var distance = Plane.DotCoordinate(plane, point);
        return point - 2f * distance * plane.Normal;
    }

    private static Vector3 ReflectVector(Vector3 vector, Plane plane) =>
        vector - 2f * Vector3.Dot(vector, plane.Normal) * plane.Normal;
}
