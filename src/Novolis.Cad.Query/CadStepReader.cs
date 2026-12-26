using System.Globalization;
using System.Numerics;
using System.Text;

namespace Novolis.Cad.Query;

/// <summary>
/// Reads tessellated and faceted STEP solids into triangle meshes.
/// Analytic B-rep faces are kept when they already carry poly loops or tessellation.
/// </summary>
public static class CadStepReader
{
    public static IReadOnlyList<CadNamedMesh> Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return ReadText(File.ReadAllText(path), Path.GetFileNameWithoutExtension(path));
    }

    public static IReadOnlyList<CadNamedMesh> ReadText(string text, string fallbackName)
    {
        ArgumentNullException.ThrowIfNull(text);
        var model = StepFile.ParseModel(text);
        var entities = model.Entities;
        var meshes = new List<CadNamedMesh>();

        foreach (var entity in entities.Values)
        {
            if (entity.Type is "FACETED_BREP" or "MANIFOLD_SOLID_BREP")
                TryAddSolid(entities, entity, fallbackName, meshes);
            else if (entity.Type is "SHELL_BASED_SURFACE_MODEL")
                TryAddSurfaceModel(entities, entity, fallbackName, meshes);
            else if (entity.Type is "TESSELLATED_SOLID" or "TESSELLATED_SHELL")
                TryAddTessellated(entities, entity, fallbackName, meshes);
        }

        if (meshes.Count == 0)
        {
            foreach (var entity in entities.Values)
            {
                if (entity.Type is "TRIANGULATED_FACE" or "COMPLEX_TRIANGULATED_FACE")
                    TryAddTessellatedFace(entities, entity, fallbackName, meshes);
            }
        }

        if (meshes.Count == 0)
        {
            var weld = new CadMeshWeld();
            foreach (var entity in entities.Values)
            {
                if (entity.Type is "FACE" or "FACE_SURFACE" or "ADVANCED_FACE")
                    AddFace(entities, entity, weld);
            }

            if (weld.TriangleCount > 0)
                meshes.Add(weld.Finish(fallbackName));
        }

        if (meshes.Count == 0)
            throw new InvalidOperationException(
                "STEP file has no tessellated or faceted faces. Export a mesh STEP, or convert analytic solids to STL first.");
        return CadStepLengthScale.ToMetres(model, meshes);
    }

    private static void TryAddSolid(
        Dictionary<int, StepEntity> entities,
        StepEntity solid,
        string fallbackName,
        List<CadNamedMesh> meshes)
    {
        var name = solid.Args.Count > 0 && solid.Args[0] is StepString label && !string.IsNullOrWhiteSpace(label.Value)
            ? label.Value
            : fallbackName;
        if (solid.Args.Count < 2 || solid.Args[1] is not StepRef shellRef)
            return;
        if (!entities.TryGetValue(shellRef.Id, out var shell))
            return;

        var weld = new CadMeshWeld();
        AddShell(entities, shell, weld);
        if (weld.TriangleCount > 0)
            meshes.Add(weld.Finish(name));
    }

    private static void TryAddSurfaceModel(
        Dictionary<int, StepEntity> entities,
        StepEntity model,
        string fallbackName,
        List<CadNamedMesh> meshes)
    {
        var name = model.Args.Count > 0 && model.Args[0] is StepString label && !string.IsNullOrWhiteSpace(label.Value)
            ? label.Value
            : fallbackName;
        if (model.Args.Count < 2 || model.Args[1] is not StepList shells)
            return;

        var weld = new CadMeshWeld();
        foreach (var item in shells.Items)
        {
            if (item is StepRef shellRef && entities.TryGetValue(shellRef.Id, out var shell))
                AddShell(entities, shell, weld);
        }

        if (weld.TriangleCount > 0)
            meshes.Add(weld.Finish(name));
    }

    private static void TryAddTessellated(
        Dictionary<int, StepEntity> entities,
        StepEntity solid,
        string fallbackName,
        List<CadNamedMesh> meshes)
    {
        var name = solid.Args.Count > 0 && solid.Args[0] is StepString label && !string.IsNullOrWhiteSpace(label.Value)
            ? label.Value
            : fallbackName;
        var weld = new CadMeshWeld();
        foreach (var arg in solid.Args)
            CollectTessellated(entities, arg, weld);
        if (weld.TriangleCount > 0)
            meshes.Add(weld.Finish(name));
    }

    private static void TryAddTessellatedFace(
        Dictionary<int, StepEntity> entities,
        StepEntity face,
        string fallbackName,
        List<CadNamedMesh> meshes)
    {
        var weld = new CadMeshWeld();
        AddTriangulatedFace(entities, face, weld);
        if (weld.TriangleCount > 0)
            meshes.Add(weld.Finish(fallbackName));
    }

    private static void CollectTessellated(Dictionary<int, StepEntity> entities, StepValue value, CadMeshWeld weld)
    {
        switch (value)
        {
            case StepRef reference when entities.TryGetValue(reference.Id, out var entity):
                if (entity.Type is "TRIANGULATED_FACE" or "COMPLEX_TRIANGULATED_FACE")
                    AddTriangulatedFace(entities, entity, weld);
                else if (entity.Type is "TESSELLATED_SHELL" or "TESSELLATED_SOLID")
                {
                    foreach (var arg in entity.Args)
                        CollectTessellated(entities, arg, weld);
                }
                else if (entity.Type is "CLOSED_SHELL" or "OPEN_SHELL" or "ORIENTED_CLOSED_SHELL")
                    AddShell(entities, entity, weld);
                break;
            case StepList list:
                foreach (var item in list.Items)
                    CollectTessellated(entities, item, weld);
                break;
        }
    }

    private static void AddShell(Dictionary<int, StepEntity> entities, StepEntity shell, CadMeshWeld weld)
    {
        foreach (var arg in shell.Args)
        {
            if (arg is not StepList faces)
                continue;
            foreach (var item in faces.Items)
            {
                if (item is StepRef faceRef && entities.TryGetValue(faceRef.Id, out var face))
                    AddFace(entities, face, weld);
            }
        }
    }

    private static void AddFace(Dictionary<int, StepEntity> entities, StepEntity face, CadMeshWeld weld)
    {
        if (face.Type is "TRIANGULATED_FACE" or "COMPLEX_TRIANGULATED_FACE")
        {
            AddTriangulatedFace(entities, face, weld);
            return;
        }

        if (face.Type is "ORIENTED_FACE" or "FACE_SURFACE" or "ADVANCED_FACE" or "FACE")
        {
            foreach (var arg in face.Args)
            {
                if (arg is StepRef faceRef
                    && entities.TryGetValue(faceRef.Id, out var nested)
                    && nested.Type is "FACE" or "FACE_SURFACE" or "ADVANCED_FACE")
                {
                    AddFace(entities, nested, weld);
                    return;
                }
            }
        }

        foreach (var arg in face.Args)
        {
            if (arg is not StepList bounds)
                continue;
            foreach (var item in bounds.Items)
            {
                if (item is not StepRef boundRef || !entities.TryGetValue(boundRef.Id, out var bound))
                    continue;
                var loop = ResolveLoop(entities, bound);
                if (loop.Count >= 3)
                    Fan(weld, loop);
            }
        }
    }

    private static List<Vector3> ResolveLoop(Dictionary<int, StepEntity> entities, StepEntity bound)
    {
        foreach (var arg in bound.Args)
        {
            if (arg is not StepRef loopRef || !entities.TryGetValue(loopRef.Id, out var loop))
                continue;
            if (loop.Type == "POLY_LOOP")
                return PointsOf(entities, loop);
            if (loop.Type is "EDGE_LOOP" or "FACE_BOUND" or "FACE_OUTER_BOUND")
                return EdgeLoopPoints(entities, loop);
        }

        return [];
    }

    private static List<Vector3> PointsOf(Dictionary<int, StepEntity> entities, StepEntity loop)
    {
        var points = new List<Vector3>();
        foreach (var arg in loop.Args)
        {
            if (arg is not StepList list)
                continue;
            foreach (var item in list.Items)
            {
                if (item is StepRef pointRef && TryPoint(entities, pointRef.Id, out var point))
                    points.Add(point);
            }
        }

        return points;
    }

    private static List<Vector3> EdgeLoopPoints(Dictionary<int, StepEntity> entities, StepEntity loop)
    {
        var points = new List<Vector3>();
        foreach (var arg in loop.Args)
        {
            if (arg is not StepList edges)
                continue;
            foreach (var item in edges.Items)
            {
                if (item is not StepRef edgeRef || !entities.TryGetValue(edgeRef.Id, out var edge))
                    continue;
                foreach (var point in OrientedEdgePoints(entities, edge))
                {
                    if (points.Count == 0 || (points[^1] - point).LengthSquared() > 1e-12f)
                        points.Add(point);
                }
            }
        }

        return points;
    }

    private static IEnumerable<Vector3> OrientedEdgePoints(Dictionary<int, StepEntity> entities, StepEntity edge)
    {
        var current = edge;
        var reverse = false;
        if (current.Type == "ORIENTED_EDGE")
        {
            reverse = current.Args.Count > 0 && current.Args[^1] is StepEnum flag && flag.Value is "F" or "FALSE";
            foreach (var arg in current.Args)
            {
                if (arg is StepRef edgeRef && entities.TryGetValue(edgeRef.Id, out var nested)
                    && nested.Type is "EDGE_CURVE" or "ORIENTED_EDGE")
                {
                    current = nested;
                    break;
                }
            }
        }

        Vector3? start = null;
        Vector3? end = null;
        foreach (var arg in current.Args)
        {
            if (arg is not StepRef vertexRef || !entities.TryGetValue(vertexRef.Id, out var vertex))
                continue;
            if (vertex.Type != "VERTEX_POINT")
                continue;
            foreach (var vertexArg in vertex.Args)
            {
                if (vertexArg is StepRef pointRef && TryPoint(entities, pointRef.Id, out var point))
                {
                    if (start is null)
                        start = point;
                    else
                        end = point;
                }
            }
        }

        if (start is { } a)
            yield return reverse ? end ?? a : a;
        if (end is { } b)
            yield return reverse ? start ?? b : b;
    }

    private static void AddTriangulatedFace(Dictionary<int, StepEntity> entities, StepEntity face, CadMeshWeld weld)
    {
        List<Vector3>? points = null;
        foreach (var arg in face.Args)
        {
            if (arg is StepRef listRef
                && entities.TryGetValue(listRef.Id, out var list)
                && list.Type == "CARTESIAN_POINT_LIST_3D")
            {
                points = PointList(list);
                break;
            }
        }

        if (points is null || points.Count == 0)
            return;

        foreach (var arg in face.Args)
        {
            if (arg is not StepList triangles)
                continue;
            foreach (var item in triangles.Items)
            {
                if (item is not StepList triple || triple.Items.Count < 3)
                    continue;
                if (triple.Items[0] is not StepNumber ia
                    || triple.Items[1] is not StepNumber ib
                    || triple.Items[2] is not StepNumber ic)
                    continue;
                var a = (int)ia.Value - 1;
                var b = (int)ib.Value - 1;
                var c = (int)ic.Value - 1;
                if (a < 0 || b < 0 || c < 0 || a >= points.Count || b >= points.Count || c >= points.Count)
                    continue;
                weld.Add(points[a], points[b], points[c]);
            }
        }
    }

    private static List<Vector3> PointList(StepEntity list)
    {
        var points = new List<Vector3>();
        foreach (var arg in list.Args)
        {
            if (arg is not StepList rows)
                continue;
            foreach (var row in rows.Items)
            {
                if (row is StepList xyz && xyz.Items.Count >= 3
                    && xyz.Items[0] is StepNumber x
                    && xyz.Items[1] is StepNumber y
                    && xyz.Items[2] is StepNumber z)
                {
                    points.Add(new Vector3((float)x.Value, (float)y.Value, (float)z.Value));
                }
            }
        }

        return points;
    }

    private static bool TryPoint(Dictionary<int, StepEntity> entities, int id, out Vector3 point)
    {
        point = default;
        if (!entities.TryGetValue(id, out var entity) || entity.Type != "CARTESIAN_POINT")
            return false;
        foreach (var arg in entity.Args)
        {
            if (arg is StepList xyz && xyz.Items.Count >= 3
                && xyz.Items[0] is StepNumber x
                && xyz.Items[1] is StepNumber y
                && xyz.Items[2] is StepNumber z)
            {
                point = new Vector3((float)x.Value, (float)y.Value, (float)z.Value);
                return true;
            }
        }

        return false;
    }

    private static void Fan(CadMeshWeld weld, List<Vector3> loop)
    {
        for (var i = 1; i + 1 < loop.Count; i++)
            weld.Add(loop[0], loop[i], loop[i + 1]);
    }

    internal abstract record StepValue;

    internal sealed record StepRef(int Id) : StepValue;

    internal sealed record StepNumber(double Value) : StepValue;

    internal sealed record StepString(string Value) : StepValue;

    internal sealed record StepEnum(string Value) : StepValue;

    internal sealed record StepList(List<StepValue> Items) : StepValue;

    internal sealed record StepNull : StepValue;

    internal sealed record StepEntity(int Id, string Type, List<StepValue> Args);

    internal sealed record StepPart(string Type, List<StepValue> Args);

    internal sealed class StepModel
    {
        public Dictionary<int, StepEntity> Entities { get; } = [];
        public Dictionary<int, List<StepPart>> Complexes { get; } = [];
    }

    internal sealed class StepFile
    {
        public static Dictionary<int, StepEntity> Parse(string text) => ParseModel(text).Entities;

        public static StepModel ParseModel(string text)
        {
            var data = ExtractData(text);
            var model = new StepModel();
            var i = 0;
            while (i < data.Length)
            {
                Skip(data, ref i);
                if (i >= data.Length)
                    break;
                if (data[i] != '#')
                {
                    i++;
                    continue;
                }

                i++;
                var id = ReadInt(data, ref i);
                Skip(data, ref i);
                if (i >= data.Length || data[i] != '=')
                    continue;
                i++;
                Skip(data, ref i);
                if (i < data.Length && data[i] == '(')
                {
                    model.Complexes[id] = ReadComplex(data, ref i);
                    continue;
                }

                var type = ReadIdent(data, ref i);
                Skip(data, ref i);
                var args = ReadList(data, ref i);
                model.Entities[id] = new StepEntity(id, type, args);
                Skip(data, ref i);
                if (i < data.Length && data[i] == ';')
                    i++;
            }

            return model;
        }

        private static List<StepPart> ReadComplex(string text, ref int i)
        {
            var parts = new List<StepPart>();
            if (i < text.Length && text[i] == '(')
                i++;
            while (i < text.Length)
            {
                Skip(text, ref i);
                if (i >= text.Length)
                    break;
                if (text[i] == ')')
                {
                    i++;
                    break;
                }

                var type = ReadIdent(text, ref i);
                Skip(text, ref i);
                var args = i < text.Length && text[i] == '(' ? ReadList(text, ref i) : [];
                parts.Add(new StepPart(type, args));
            }

            Skip(text, ref i);
            if (i < text.Length && text[i] == ';')
                i++;
            return parts;
        }

        private static string ExtractData(string text)
        {
            var start = text.IndexOf("DATA;", StringComparison.OrdinalIgnoreCase);
            if (start < 0)
                return text;
            start += 5;
            var end = text.IndexOf("ENDSEC;", start, StringComparison.OrdinalIgnoreCase);
            return end < 0 ? text[start..] : text[start..end];
        }

        private static List<StepValue> ReadList(string text, ref int i)
        {
            var items = new List<StepValue>();
            if (i >= text.Length || text[i] != '(')
                return items;
            i++;
            while (i < text.Length)
            {
                Skip(text, ref i);
                if (i >= text.Length)
                    break;
                if (text[i] == ')')
                {
                    i++;
                    break;
                }

                items.Add(ReadValue(text, ref i));
                Skip(text, ref i);
                if (i < text.Length && text[i] == ',')
                    i++;
            }

            return items;
        }

        private static StepValue ReadValue(string text, ref int i)
        {
            Skip(text, ref i);
            if (i >= text.Length)
                return new StepNull();
            var c = text[i];
            if (c == '#')
            {
                i++;
                return new StepRef(ReadInt(text, ref i));
            }

            if (c == '\'')
                return new StepString(ReadString(text, ref i));
            if (c == '(')
                return new StepList(ReadList(text, ref i));
            if (c == '$' || c == '*')
            {
                i++;
                return new StepNull();
            }

            if (c == '.')
                return new StepEnum(ReadEnum(text, ref i));
            if (c == '+' || c == '-' || char.IsDigit(c))
                return new StepNumber(ReadNumber(text, ref i));
            if (char.IsLetter(c) || c == '_')
            {
                var ident = ReadIdent(text, ref i);
                Skip(text, ref i);
                if (i < text.Length && text[i] == '(')
                    return new StepList(ReadList(text, ref i));
                return new StepEnum(ident);
            }

            i++;
            return new StepNull();
        }

        private static void Skip(string text, ref int i)
        {
            while (i < text.Length)
            {
                if (char.IsWhiteSpace(text[i]))
                {
                    i++;
                    continue;
                }

                if (i + 1 < text.Length && text[i] == '/' && text[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/'))
                        i++;
                    i = System.Math.Min(text.Length, i + 2);
                    continue;
                }

                break;
            }
        }

        private static int ReadInt(string text, ref int i)
        {
            var start = i;
            while (i < text.Length && char.IsDigit(text[i]))
                i++;
            return int.Parse(text[start..i], CultureInfo.InvariantCulture);
        }

        private static double ReadNumber(string text, ref int i)
        {
            var start = i;
            if (text[i] is '+' or '-')
                i++;
            while (i < text.Length && (char.IsDigit(text[i]) || text[i] is '.' or 'e' or 'E' or '+' or '-'))
            {
                if (text[i] is '+' or '-' && i > start && text[i - 1] is not ('e' or 'E'))
                    break;
                i++;
            }

            return double.Parse(text[start..i], CultureInfo.InvariantCulture);
        }

        private static string ReadIdent(string text, ref int i)
        {
            var start = i;
            while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_'))
                i++;
            return text[start..i].ToUpperInvariant();
        }

        private static string ReadString(string text, ref int i)
        {
            var sb = new StringBuilder();
            i++;
            while (i < text.Length)
            {
                if (text[i] == '\'')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\'')
                    {
                        sb.Append('\'');
                        i += 2;
                        continue;
                    }

                    i++;
                    break;
                }

                sb.Append(text[i++]);
            }

            return sb.ToString();
        }

        private static string ReadEnum(string text, ref int i)
        {
            i++;
            var start = i;
            while (i < text.Length && text[i] != '.')
                i++;
            var value = text[start..i];
            if (i < text.Length)
                i++;
            return value.ToUpperInvariant();
        }
    }
}
