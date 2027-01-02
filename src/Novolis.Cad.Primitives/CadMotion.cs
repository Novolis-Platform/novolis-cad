using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>A local-space constraint driven by the occurrence's position percentage.
/// Interpolate inside [Start, End] and hold the endpoints outside that interval.</summary>
public sealed record CadMotion(List<Guid> Members, string Mode, float[] Vector,
    float Start = 0, float End = 100, float[]? Pivot = null, float Degrees = 0)
{
    private static Vector3 Read(float[]? v) =>
        v is { Length: 3 } && v.All(float.IsFinite)
            ? new(v[0], v[1], v[2])
            : throw new InvalidDataException("Expected three finite motion coordinates");

    internal Matrix4x4 Evaluate(float position)
    {
        if (!(Start >= 0 && End <= 100 && Start < End) ||
            Members is not { Count: > 0 } || Members.Distinct().Count() != Members.Count)
            throw new InvalidDataException("Invalid motion interval or member list");
        var t = System.Math.Clamp((position - Start) / (End - Start), 0, 1);
        var v = Read(Vector);
        if (Mode == "slide") return Matrix4x4.CreateTranslation(v * t);
        var pivot = Read(Pivot);
        if (Mode == "scale" && v.X > 0 && v.Y > 0 && v.Z > 0)
            return Matrix4x4.CreateScale(Vector3.Lerp(Vector3.One, v, t), pivot);
        if (Mode != "swing" || !float.IsFinite(Degrees) ||
            !float.IsFinite(v.LengthSquared()) || v.LengthSquared() < 1e-12f)
            throw new InvalidDataException("Invalid assembly motion: " + Mode);
        return Matrix4x4.CreateTranslation(-pivot)
            * Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(v), Degrees * (MathF.PI / 180) * t)
            * Matrix4x4.CreateTranslation(pivot);
    }

    internal static Dictionary<Guid, Matrix4x4> Compose(List<CadMotion> tracks, float position, HashSet<Guid> ids)
    {
        var result = new Dictionary<Guid, Matrix4x4>();
        foreach (var track in tracks)
        {
            var transform = track.Evaluate(position);
            foreach (var id in track.Members)
            {
                if (!ids.Contains(id)) throw new InvalidDataException("Unknown motion member " + id);
                result[id] = result.GetValueOrDefault(id, Matrix4x4.Identity) * transform;
            }
        }
        return result;
    }

    internal static void Transform(CadEntity part, Matrix4x4 matrix)
    {
        if (part.Kind != "mesh" || part.MeshVertices is not { Count: > 0 } || part.RotationY != 0)
            throw new InvalidDataException("Motion requires a local, baked mesh: " + part.Name);
        if (matrix.IsIdentity) return;
        foreach (var point in part.MeshVertices)
        {
            var v = Vector3.Transform(Read(point), matrix);
            point[0] = v.X;
            point[1] = v.Y;
            point[2] = v.Z;
        }

        if (part.Faces is null)
            return;
        foreach (var face in part.Faces)
        {
            CadFaceTangents.Ensure(face);
            if (face.Sample is { Length: 3 } sample)
            {
                var point = Vector3.Transform(Read(sample), matrix);
                face.Sample = [point.X, point.Y, point.Z];
            }

            if (face.Normal is { Length: 3 } normal)
                face.Normal = Turn(normal, matrix);
            if (face.Right is { Length: 3 } right)
                face.Right = Turn(right, matrix);
            if (face.Up is { Length: 3 } up)
                face.Up = Turn(up, matrix);
        }
    }

    private static float[] Turn(float[] axis, Matrix4x4 matrix)
    {
        var turned = Vector3.TransformNormal(Read(axis), matrix);
        if (turned.LengthSquared() > 1e-12f)
            turned = Vector3.Normalize(turned);
        return [turned.X, turned.Y, turned.Z];
    }
}
