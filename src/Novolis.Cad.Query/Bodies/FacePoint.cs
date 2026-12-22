using System.Numerics;

namespace Novolis.Cad.Query.Bodies;

/// <summary>A point on a face, with the face-local right and up axes.</summary>
public readonly record struct FacePoint(
    Vector3 World,
    Vector3 Right,
    Vector3 Up,
    Vector3 Normal,
    float TowardRight,
    float TowardUp)
{
    /// <summary>Move in the face frame. <paramref name="dx"/> is right and <paramref name="dy"/> is up.</summary>
    public FacePoint Offset(float dx = 0f, float dy = 0f) =>
        this with { World = World + Right * dx + Up * dy };

    /// <summary>Same as <see cref="Offset"/>.</summary>
    public FacePoint Move(float dx = 0f, float dy = 0f) => Offset(dx, dy);

    public float DistanceTo(FacePoint other) => Vector3.Distance(World, other.World);

    /// <summary>Move a corner toward the face center by the given face-local distances.</summary>
    public FacePoint Inset(float dx, float dy) =>
        Offset(TowardRight * MathF.Abs(dx), TowardUp * MathF.Abs(dy));
}
