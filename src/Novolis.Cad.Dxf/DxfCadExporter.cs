using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using ACadSharp.Types.Units;
using CSMath;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Dxf;

/// <summary>
/// Writes a <see cref="Novolis.Cad.Primitives.CadDocument"/> as DXF. Plan entities use the importer axis map:
/// CAD (X, Y, Z) with +Y up becomes DXF (X, Z, Y).
/// </summary>
public static class DxfCadExporter
{
    public static void Write(
        Novolis.Cad.Primitives.CadDocument document,
        string path,
        CadClassificationFilter? classification = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var dxf = Build(document, classification);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        DxfWriter.Write(path, dxf, false, new DxfWriterConfiguration(), null);
    }

    public static ACadSharp.CadDocument Build(
        Novolis.Cad.Primitives.CadDocument document,
        CadClassificationFilter? classification = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var dxf = new ACadSharp.CadDocument();
        dxf.Header.InsUnits = UnitsType.Meters;
        EnsureLayer(dxf, "SPACE");
        var layers = new Dictionary<Guid, Layer>();
        foreach (var layer in document.Layers)
        {
            var table = new Layer(string.IsNullOrWhiteSpace(layer.Name) ? "0" : layer.Name);
            dxf.Layers.Add(table);
            layers[layer.Id] = table;
        }

        var evaluator = new CadModelEvaluator();
        var cache = evaluator.Evaluate(document);
        foreach (var entity in document.Entities)
        {
            if (classification is { IsEmpty: false }
                && !CadClassificationQuery.Matches(document, entity, classification))
                continue;

            var layer = LayerOf(dxf, layers, entity);
            switch (entity.Kind.ToLowerInvariant())
            {
                case "wall" when entity.A is { Length: >= 3 } && entity.B is { Length: >= 3 }:
                    AddWallPoche(dxf, layer, entity);
                    break;
                case "space":
                case "elevator":
                    AddRing(dxf, SpaceLayer(dxf), entity.Footprint ?? entity.Points);
                    break;
                case "opening":
                    AddRing(dxf, layer, entity.Footprint ?? entity.Points);
                    break;
                case "line" when entity.A is { Length: >= 3 } && entity.B is { Length: >= 3 }:
                    dxf.Entities.Add(new Line(ToDxf(entity.A), ToDxf(entity.B)) { Layer = layer });
                    break;
                case "circle" when entity.Center is { Length: >= 3 }:
                    dxf.Entities.Add(new Circle(ToDxf(entity.Center), entity.Radius) { Layer = layer });
                    break;
                case "polyline" or "rect":
                    AddRing(dxf, layer, entity.Points ?? entity.Footprint, entity.Closed || entity.Kind == "rect");
                    break;
                default:
                    AddMesh(dxf, layer, entity, cache);
                    break;
            }
        }

        return dxf;
    }

    private static void AddMesh(
        ACadSharp.CadDocument dxf,
        Layer layer,
        CadEntity entity,
        CadEvaluationCache cache)
    {
        EditableMesh? mesh = null;
        if (cache.CadMeshes.TryGetValue(entity.Id, out var evaluated) && evaluated.TriangleCount > 0)
            mesh = evaluated;
        else
            mesh = CadEntityTessellator.TryTessellate(entity);
        if (mesh is null || mesh.TriangleCount == 0)
            return;

        for (var i = 0; i + 2 < mesh.Indices.Count; i += 3)
        {
            var a = ToDxf(mesh.Vertices[mesh.Indices[i]]);
            var b = ToDxf(mesh.Vertices[mesh.Indices[i + 1]]);
            var c = ToDxf(mesh.Vertices[mesh.Indices[i + 2]]);
            dxf.Entities.Add(new Face3D
            {
                FirstCorner = a,
                SecondCorner = b,
                ThirdCorner = c,
                FourthCorner = c,
                Layer = layer,
            });
        }
    }

    private static void AddWallPoche(ACadSharp.CadDocument dxf, Layer layer, CadEntity wall)
    {
        var a = CadVec.To(wall.A);
        var b = CadVec.To(wall.B);
        var along = b - a;
        along.Y = 0f;
        if (along.LengthSquared() < 1e-8f)
            return;
        along = System.Numerics.Vector3.Normalize(along);
        var thick = wall.Thickness > 1e-4f ? wall.Thickness : 0.15f;
        var nx = -along.Z * thick * 0.5f;
        var nz = along.X * thick * 0.5f;
        AddRing(dxf, layer,
        [
            CadVec.Xyz(a.X + nx, a.Y, a.Z + nz),
            CadVec.Xyz(b.X + nx, b.Y, b.Z + nz),
            CadVec.Xyz(b.X - nx, b.Y, b.Z - nz),
            CadVec.Xyz(a.X - nx, a.Y, a.Z - nz),
        ]);
    }

    private static Layer SpaceLayer(ACadSharp.CadDocument dxf) => EnsureLayer(dxf, "SPACE");

    private static Layer EnsureLayer(ACadSharp.CadDocument dxf, string name)
    {
        if (dxf.Layers.Contains(name))
            return dxf.Layers[name];
        var layer = new Layer(name);
        dxf.Layers.Add(layer);
        return layer;
    }

    private static void AddRing(
        ACadSharp.CadDocument dxf,
        Layer layer,
        List<float[]>? ring,
        bool closed = true)
    {
        if (ring is not { Count: >= 2 })
            return;
        var poly = new LwPolyline { IsClosed = closed, Layer = layer };
        foreach (var point in ring)
        {
            var mapped = ToDxf(point);
            poly.Vertices.Add(new LwPolyline.Vertex(new XY(mapped.X, mapped.Y)));
            poly.Elevation = mapped.Z;
        }

        dxf.Entities.Add(poly);
    }

    private static Layer LayerOf(
        ACadSharp.CadDocument dxf,
        Dictionary<Guid, Layer> layers,
        CadEntity entity)
    {
        if (entity.LayerId is { } id && layers.TryGetValue(id, out var layer))
            return layer;
        if (dxf.Layers.Contains("0"))
            return dxf.Layers["0"];
        var fallback = new Layer("0");
        dxf.Layers.Add(fallback);
        return fallback;
    }

    private static XYZ ToDxf(float[] point) =>
        point.Length >= 3
            ? new XYZ(point[0], point[2], point[1])
            : new XYZ(point[0], point.Length > 1 ? point[1] : 0, 0);

    private static XYZ ToDxf(System.Numerics.Vector3 point) => new(point.X, point.Z, point.Y);
}
