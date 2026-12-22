using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query.Bodies;

internal static class BodyFaces
{
    public static List<FaceSeed> Seed(Body body)
    {
        var faces = new List<FaceSeed>();
        if (CadSolidBounds.TryGet(body.Document, body.Root, out var min, out var max))
        {
            AddAxis(faces, "top", min, max, Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ);
            AddAxis(faces, "bottom", min, max, -Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ);
            AddAxis(faces, "right", min, max, Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY);
            AddAxis(faces, "left", min, max, -Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY);
            AddAxis(faces, "back", min, max, Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY);
            AddAxis(faces, "front", min, max, -Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY);
        }

        var root = body.Root;
        if (CadKinds.Is(root, CadEntityKind.Cylinder) && root.Center is not null)
        {
            var center = CadVec.To(root.Center);
            faces.Add(new FaceSeed(
                "wall",
                center + new Vector3(root.Radius, 0f, 0f),
                -Vector3.UnitZ,
                Vector3.UnitY,
                Vector3.UnitX,
                root.Radius * 2f,
                root.Height,
                false));
        }

        if (CadKinds.Is(root, CadEntityKind.Sphere) && root.Center is not null)
        {
            var center = CadVec.To(root.Center);
            faces.Add(new FaceSeed(
                "surface",
                center + new Vector3(0f, root.Radius, 0f),
                Vector3.UnitX,
                -Vector3.UnitZ,
                Vector3.UnitY,
                0f,
                0f,
                false));
        }

        if (CadKinds.Is(root, CadEntityKind.Cone) && root.Center is not null)
        {
            var center = CadVec.To(root.Center);
            var radius = root.Radius * 0.5f;
            var normal = Vector3.Normalize(new Vector3(root.Height, root.Radius, 0f));
            var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, normal));
            if (right.LengthSquared() < 1e-8f)
                right = -Vector3.UnitZ;
            var up = Vector3.Normalize(Vector3.Cross(normal, right));
            faces.Add(new FaceSeed("surface", center + new Vector3(radius, 0f, 0f), right, up, normal, 0f, 0f, false));
        }

        return faces;
    }

    public static List<FaceSeed> ExtrudeCaps(FacePoint at, float amount, float width, float height, bool rectangular)
    {
        var axis = Vector3.Normalize(at.Normal);
        return
        [
            new FaceSeed("start", at.World, at.Right, at.Up, -axis, width, height, rectangular),
            new FaceSeed("end", at.World + axis * amount, at.Right, at.Up, axis, width, height, rectangular),
        ];
    }

    public static List<FaceSeed> Merge(Body result, Body left, Body right)
    {
        var faces = new List<FaceSeed>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var face in left.FaceTable)
        {
            if (!BodySurface.HitsPlane(result, face.Origin, face.Normal))
                continue;
            faces.Add(face);
            used.Add(face.Name);
        }

        var prefix = string.IsNullOrWhiteSpace(right.Name) ? "part" : right.Name;
        foreach (var face in right.FaceTable)
        {
            if (!BodySurface.HitsPlane(result, face.Origin, face.Normal))
                continue;
            var name = used.Contains(face.Name) ? $"{prefix}.{face.Name}" : face.Name;
            faces.Add(face with { Name = name });
            used.Add(name);
        }

        return faces;
    }

    public static FaceSeed? Find(Body body, string name)
    {
        foreach (var face in body.FaceTable)
        {
            if (string.Equals(face.Name, name, StringComparison.OrdinalIgnoreCase))
                return face;
        }

        return null;
    }

    private static void AddAxis(
        List<FaceSeed> faces,
        string name,
        Vector3 min,
        Vector3 max,
        Vector3 normal,
        Vector3 right,
        Vector3 up)
    {
        var size = max - min;
        var center = (min + max) * 0.5f;
        var origin = center + normal * (Vector3.Dot(size, Vector3.Abs(normal)) * 0.5f);
        faces.Add(new FaceSeed(
            name,
            origin,
            right,
            up,
            normal,
            Vector3.Dot(size, Vector3.Abs(right)),
            Vector3.Dot(size, Vector3.Abs(up)),
            true));
    }
}
