using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query.Bodies;
using Novolis.Cad.SceneBridge;

namespace Novolis.Cad.Query;

/// <summary>
/// Mutable CAD document session. Open an existing <c>.cadjson</c>, add or edit named solids, then save.
/// Units are meters. +Y is up.
/// </summary>
public sealed class CadSession
{
    private CadSession(CadDocument document)
    {
        Document = document;
        CadVec.EnsureDefaultLayer(document);
        if (string.IsNullOrWhiteSpace(document.CreatedAt))
            document.CreatedAt = DateTime.UtcNow.ToString("O");
        document.Generator ??= new CadGenerator { Name = "Novolis.Cad.Query", Version = "2027.0.0" };
    }

    public CadDocument Document { get; }

    public static CadSession Create(string? name = null)
    {
        var document = new CadDocument
        {
            Name = string.IsNullOrWhiteSpace(name) ? "Untitled" : name,
            CreatedAt = DateTime.UtcNow.ToString("O"),
            Generator = new CadGenerator { Name = "Novolis.Cad.Query", Version = "2027.0.0" },
        };
        CadVec.EnsureDefaultLayer(document);
        return new CadSession(document);
    }

    public static CadSession Open(string path) => new(CadQuery.Load(path));

    public static CadSession FromDocument(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new CadSession(document);
    }

    public void Save(string path) => CadQuery.Save(Document, path);

    public IReadOnlyList<string> RootNames() =>
        CadSolidCopy.Roots(Document)
            .Select(entity => entity.Name ?? entity.Id.ToString("N"))
            .ToArray();

    public Body Solid(string name) => Body.Open(Document, name);

    public CadEntity RequireRoot(string name) => CadSolidCopy.RequireRoot(Document, name);

    public IReadOnlyList<CadEntity> Pick(CadPick pick) => CadWorkingSet.Pick(Document, pick);

    public CadSession Isolate(CadPick pick, bool local = false) =>
        FromDocument(CadWorkingSet.Isolate(Document, pick, local));

    public void Commit(CadSession isolated)
    {
        ArgumentNullException.ThrowIfNull(isolated);
        CadWorkingSet.Commit(Document, isolated.Document);
        Touch();
    }

    public void Commit(CadDocument isolated)
    {
        ArgumentNullException.ThrowIfNull(isolated);
        CadWorkingSet.Commit(Document, isolated);
        Touch();
    }

    /// <summary>Translate a named solid graph in place. IDs, layer, material, and properties stay.</summary>
    public void Move(string name, float x, float y, float z)
    {
        var root = RequireRoot(name);
        var delta = new Vector3(x, y, z);
        foreach (var node in CadSolidGraph.RequireOrder(Document, root.Id))
        {
            CadDocumentXform.Apply(node.Entity, delta, 0f);
            ShiftRelationshipOffset(node.Entity, x, y, z);
        }

        Touch();
    }

    internal static CadEntity RequireRoot(CadDocument document, string name) =>
        CadSolidCopy.RequireRoot(document, name);

    public CadMannequinRig Mannequin(
        string name,
        CadMannequinPose pose = CadMannequinPose.Stand,
        float height = CadMannequin.DefaultHeightMeters,
        float x = 0f,
        float y = 0f,
        float z = 0f,
        float yawDegrees = 0f)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (RootNames().Any(existing => string.Equals(existing, name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"A root named '{name}' already exists.");
        CadMannequinAuthoring.Add(Document, name, pose, height, new Vector3(x, y, z), yawDegrees);
        Touch();
        return new CadMannequinRig(this, name);
    }

    public CadMannequinRig Rig(string name)
    {
        CadMannequinAuthoring.Require(Document, name);
        return new CadMannequinRig(this, name);
    }

    public CadMannequinRig Pose(string name, CadMannequinPose pose) => Rig(name).Pose(pose);

    internal void TouchMannequin() => Touch();

    public string Add(Body body, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        var rootId = CadSolidCopy.Import(Document, body.Document, body.RootId);
        var root = Document.Entities.First(entity => entity.Id == rootId);
        if (!string.IsNullOrWhiteSpace(name))
        {
            if (RootNames().Any(existing =>
                    string.Equals(existing, name, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(existing, root.Name, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"A root solid named '{name}' already exists.");
            root.Name = name;
        }

        Touch();
        return root.Name ?? root.Id.ToString("N");
    }

    public string Replace(string name, Body next)
    {
        ArgumentNullException.ThrowIfNull(next);
        var root = RequireRoot(name);
        var keep = root.Name ?? name;
        var keepId = root.Id;
        var keepLayer = root.LayerId;
        var keepParent = root.ParentId;
        var keepTags = root.Tags?.ToList();
        var keepSpaces = root.SpaceIds?.ToList();
        var keepShape = root.ShapeId;
        var keepMaterial = root.Material;
        var keepLevel = root.Level;
        var keepProperties = root.Properties;
        CadSolidCopy.RemoveGraph(Document, root.Id);
        var imported = CadSolidCopy.Import(Document, next.Document, next.RootId);
        var replaced = Document.Entities.First(entity => entity.Id == imported);
        replaced.Name = keep;
        replaced.Id = keepId;
        replaced.LayerId = keepLayer ?? replaced.LayerId;
        replaced.ParentId = keepParent;
        replaced.Tags = keepTags;
        replaced.SpaceIds = keepSpaces;
        replaced.ShapeId = keepShape ?? replaced.ShapeId;
        replaced.Material = keepMaterial ?? replaced.Material;
        replaced.Level = keepLevel;
        replaced.Properties = keepProperties ?? replaced.Properties;
        foreach (var entity in Document.Entities)
        {
            if (entity.Id == keepId)
                continue;
            if (entity.TargetId == imported)
                entity.TargetId = keepId;
            if (entity.LeftId == imported)
                entity.LeftId = keepId;
            if (entity.SourceId == imported)
                entity.SourceId = keepId;
            if (string.Equals(entity.Name, keep, StringComparison.OrdinalIgnoreCase))
                entity.Name = CadSolidCopy.NextName(Document, keep + "Stock");
        }
        if (next.Root.Color is { } color)
            replaced.Color = color;
        Touch();
        return keep;
    }

    public string Hole(string name, string face, float diameter, float? depth = null, float dx = 0f, float dy = 0f, float? wallDegrees = null)
    {
        var body = Solid(name);
        var faceRef = face.Trim().ToLowerInvariant() switch
        {
            "top" => body.Top,
            "bottom" => body.Bottom,
            "front" => body.Front,
            "back" => body.Back,
            "left" => body.Left,
            "right" => body.Right,
            "wall" => body.WallAt(wallDegrees ?? 0f),
            "surface" => body.Surface,
            _ => body.Face(face),
        };
        var at = faceRef.Center.Move(dx, dy);
        var hole = CadFeatureAuthoring.AddHole(Document, body.RootId, at.World, faceRef.Normal, diameter, depth, name);
        hole.Name = name;
        Touch();
        return name;
    }

    public string Fillet(string name, float radius)
    {
        var root = RequireRoot(name);
        var fillet = CadFeatureAuthoring.AddFillet(Document, root.Id, radius, name);
        fillet.Name = name;
        Touch();
        return name;
    }

    public string Chamfer(string name, float distance)
    {
        var root = RequireRoot(name);
        var chamfer = CadFeatureAuthoring.AddChamfer(Document, root.Id, distance, name);
        chamfer.Name = name;
        Touch();
        return name;
    }

    public void Remove(string name)
    {
        var root = RequireRoot(name);
        CadSolidCopy.RemoveGraph(Document, root.Id);
        Touch();
    }

    public void Rename(string name, string next)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(next);
        if (RootNames().Any(existing =>
                string.Equals(existing, next, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(existing, name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"A root solid named '{next}' already exists.");
        RequireRoot(name).Name = next;
        Touch();
    }

    public void Color(string name, float r, float g, float b)
    {
        RequireRoot(name).Color = [r, g, b];
        Touch();
    }

    public void Material(string name, string material)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(material);
        RequireRoot(name).Material = material.Trim();
        Touch();
    }

    public void Paint(string name, string coating, string? face = null)
    {
        CadLook.Paint(Document, RequireRoot(name), coating, face);
        Touch();
    }

    public CadFaceDecal Decal(
        string name,
        string face,
        string artwork,
        float u,
        float v,
        float width,
        float height,
        int order = 0,
        float rotationDeg = 0f,
        string? decalName = null)
    {
        var decal = CadLook.AddDecal(Document, RequireRoot(name), face, artwork, u, v, width, height, order, rotationDeg, decalName);
        Touch();
        return decal;
    }

    public CadResolvedLook Looks(string name) => CadLook.Resolve(Document, RequireRoot(name));

    /// <summary>Add tags to a named solid graph. Existing tags stay.</summary>
    public void Tag(string name, params string[] tags) => Tag(CadPick.Named(name), tags);

    /// <summary>Add tags to every entity in a pick. Existing tags stay.</summary>
    public void Tag(CadPick pick, params string[] tags)
    {
        ArgumentNullException.ThrowIfNull(pick);
        var wanted = NormalizeTags(tags);
        foreach (var entity in CadWorkingSet.Pick(Document, pick))
            AddTags(entity, wanted);
        Touch();
    }

    /// <summary>Assign a named space to a named solid graph.</summary>
    public void AssignSpace(string name, string spaceName) => AssignSpace(CadPick.Named(name), spaceName);

    /// <summary>Assign a named space to every entity in a pick.</summary>
    public void AssignSpace(CadPick pick, string spaceName)
    {
        ArgumentNullException.ThrowIfNull(pick);
        ArgumentException.ThrowIfNullOrWhiteSpace(spaceName);
        foreach (var entity in CadWorkingSet.Pick(Document, pick))
        {
            var space = ResolveSpace(entity, spaceName);
            entity.SpaceIds ??= [];
            if (!entity.SpaceIds.Contains(space.Id))
                entity.SpaceIds.Add(space.Id);
        }

        Touch();
    }

    public string AddMesh(string name, IReadOnlyList<Vector3> vertices, IReadOnlyList<int> indices, float[]? color = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(vertices);
        ArgumentNullException.ThrowIfNull(indices);
        if (vertices.Count < 3 || indices.Count < 3)
            throw new ArgumentException("Mesh needs vertices and triangle indices.");
        if (RootNames().Any(existing => string.Equals(existing, name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"A root solid named '{name}' already exists.");

        var entity = new CadEntity
        {
            Name = name,
            Kind = CadKinds.ToSchema(CadEntityKind.Mesh),
            Color = color,
            MeshVertices = vertices.Select(CadVec.From).ToList(),
            MeshIndices = indices.ToList(),
            LayerId = CadVec.EnsureDefaultLayer(Document),
        };
        Document.Entities.Add(entity);
        Touch();
        return name;
    }

    public string ImportStl(string path, string? name = null)
    {
        var mesh = CadStlReader.Read(path);
        var solid = string.IsNullOrWhiteSpace(name)
            ? Path.GetFileNameWithoutExtension(path)
            : name;
        return AddMesh(solid, mesh.Vertices, mesh.Indices);
    }

    public IReadOnlyList<string> ImportObj(string path, string? name = null) =>
        ImportMeshes(CadObjReader.Read(path), name, Path.GetFileNameWithoutExtension(path));

    public IReadOnlyList<string> ImportStep(string path, string? name = null) =>
        ImportMeshes(CadStepReader.Read(path), name, Path.GetFileNameWithoutExtension(path));

    public void ExportObj(string path, string? name = null, CadClassificationFilter? classification = null) =>
        CadObjWriter.Write(Document, path, name is null ? null : RequireRoot(name).Id, classification);

    public void ExportStep(string path, string? name = null, CadClassificationFilter? classification = null) =>
        CadStepWriter.Write(Document, path, name is null ? null : RequireRoot(name).Id, classification);

    public IReadOnlyList<CadFaceInfo> Faces(string name)
    {
        var body = Solid(name);
        var faces = new List<CadFaceInfo>();
        foreach (var faceName in FaceNames(body).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var face = faceName switch
                {
                    "top" => body.Top,
                    "bottom" => body.Bottom,
                    "front" => body.Front,
                    "back" => body.Back,
                    "left" => body.Left,
                    "right" => body.Right,
                    "wall" => body.Wall,
                    "surface" => body.Surface,
                    _ => body.Face(faceName),
                };
                faces.Add(new CadFaceInfo(
                    face.Name,
                    face.Origin,
                    face.Normal,
                    face.Right,
                    face.Up,
                    face.Width,
                    face.Height));
            }
            catch (InvalidOperationException)
            {
                // A named sample can miss after a cut. Skip it in the report.
            }
        }

        return faces;
    }

    public CadSessionReport Report(string? selected = null)
    {
        CadQueryBounds? bounds = null;
        if (CadQuery.TryBounds(Document, out var measured))
            bounds = measured;
        IReadOnlyList<CadFaceInfo> faces = [];
        if (!string.IsNullOrWhiteSpace(selected))
            faces = Faces(selected);
        if (!string.IsNullOrWhiteSpace(selected))
        {
            var root = RequireRoot(selected);
            bounds = CadQuery.Bounds(Document, selected);
            return new CadSessionReport
            {
                Name = Document.Name,
                Summary = CadQuery.Describe(Document),
                Roots = [root.Name ?? selected],
                Entities = CadQuery.Find(Document, name: root.Name ?? selected)
                    .Where(hit => hit.Id == root.Id || string.Equals(hit.Name, root.Name, StringComparison.OrdinalIgnoreCase))
                    .ToArray(),
                Bounds = bounds,
                Selected = root.Name ?? selected,
                Faces = faces,
            };
        }

        return new CadSessionReport
        {
            Name = Document.Name,
            Summary = CadQuery.Describe(Document),
            Roots = RootNames(),
            Entities = CadQuery.Find(Document),
            Bounds = bounds,
            Selected = selected,
            Faces = faces,
        };
    }

    public void ExportStl(string path, string? name = null, CadClassificationFilter? classification = null) =>
        CadStlWriter.Write(Document, path, name is null ? null : RequireRoot(name).Id, classification);

    public void ExportPng(string path, CadView? view = null, string? name = null, CadClassificationFilter? classification = null) =>
        CadPreview.WritePng(Document, path, view, name is null ? null : RequireRoot(name).Id, classification);

    public void ExportSvg(string path, CadView? view = null, string? name = null, CadClassificationFilter? classification = null) =>
        CadPreview.WriteSvg(Document, path, view, name is null ? null : RequireRoot(name).Id, classification);

    public void Snapshot(string path, string? name = null, CadClassificationFilter? classification = null) =>
        CadPreview.WriteContactSheet(Document, path, name is null ? null : RequireRoot(name).Id, classification);

    public IReadOnlyList<string> RenderCycles(
        string folder,
        Novolis.Cad.Rendering.RenderPreset preset = Novolis.Cad.Rendering.RenderPreset.Preview,
        string? name = null,
        CadClassificationFilter? classification = null,
        IReadOnlyList<string>? views = null,
        IReadOnlyList<CadRenderView>? cameras = null,
        string? group = null) =>
        CadCycles.RenderDocument(
            folder,
            Document,
            preset,
            name is null ? null : RequireRoot(name).Id,
            classification,
            views,
            cameras: cameras,
            group: group);

    public void ExportScene(string path, CadClassificationFilter? classification = null) =>
        CadSceneBridge.SaveNov3dJson(Document, path, new CadSceneBridgeOptions { Classification = classification });

    public void ExportPhys(string path)
    {
        var exporter = new Novolis.Cad.Evaluation.CadPhysExporter();
        exporter.Write(exporter.Build(Document), path);
    }

    public Novolis.Cad.Evaluation.CadMassReport Measure(
        string? name = null,
        CadClassificationFilter? classification = null,
        float fluidDensityKgPerM3 = CadMaterials.FreshWaterDensity) =>
        CadQuery.Measure(Document, name, classification, fluidDensityKgPerM3);

    public void ExportBom(string path, CadClassificationFilter? classification = null) =>
        Novolis.Cad.Evaluation.CadMassProperties.WriteBom(CadQuery.Bom(Document, classification), path);

    public Novolis.Cad.Evaluation.CadValidationReport Validate(CadClassificationFilter? classification = null) =>
        CadQuery.Validate(Document, classification);

    public float Gap(string aName, string bName) =>
        CadQuery.Gap(Document, aName, bName);

    public Novolis.Cad.Evaluation.CadContactPath ContactPath(
        string leafName,
        string seatName,
        IReadOnlyList<System.Numerics.Vector3> stations,
        float squeezeM = 0f) =>
        CadQuery.ContactPath(Document, leafName, seatName, stations, squeezeM);

    public float PlanArea(string name, System.Numerics.Vector3? axis = null) =>
        CadQuery.PlanArea(Document, name, axis);

    public Novolis.Cad.Evaluation.CadExposedPlan ExposedPlan(
        IReadOnlyList<string> names,
        System.Numerics.Vector3 facing) =>
        CadQuery.ExposedPlan(Document, names, facing);

    private static IEnumerable<string> FaceNames(Body body)
    {
        foreach (var face in body.FaceTable)
            yield return face.Name;
        yield return "top";
        yield return "bottom";
        yield return "front";
        yield return "back";
        yield return "left";
        yield return "right";
    }

    private IReadOnlyList<string> ImportMeshes(IReadOnlyList<CadNamedMesh> meshes, string? name, string fallback)
    {
        var modelName = string.IsNullOrWhiteSpace(name) ? fallback : name;
        var added = CadMeshImport.Add(Document, meshes, modelName);
        Touch();
        return added;
    }

    /// <summary>Place a relative unit file. Resolve copies that unit in as ordinary entities.</summary>
    public string Insert(string parentPath, string unitPath, string name, float x, float y, float z, float yawDegrees = 0f)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(parentPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!File.Exists(unitPath))
            throw new InvalidOperationException($"Insert source not found: {Path.GetFullPath(unitPath)}");
        if (Document.Entities.Any(entity => string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"An entity named '{name}' already exists.");

        var insert = CadInsert.Create(
            name,
            CadInsert.RelativeSource(parentPath, unitPath),
            new Vector3(x, y, z),
            yawDegrees * (MathF.PI / 180f));
        insert.WithLayer(Document);
        Document.Entities.Add(insert);
        Touch();
        return insert.Name!;
    }

    /// <summary>Copy a unit document into this session as ordinary entities. Nested inserts resolve first.</summary>
    public void MergeFrom(string unitPath, string? namePrefix, float x, float y, float z, float yawDegrees = 0f)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(unitPath);
        if (!File.Exists(unitPath))
            throw new InvalidOperationException($"Unit file not found: {Path.GetFullPath(unitPath)}");
        var child = CadQuery.Load(unitPath);
        CadDocumentResolve.Resolve(child, unitPath);
        CadDocumentMerge.Merge(
            Document,
            child,
            new CadTransform
            {
                Center = [x, y, z],
                RotationY = yawDegrees * (MathF.PI / 180f),
            },
            namePrefix);
        Touch();
    }

    /// <summary>Flatten insert placements. The saved document needs no sibling unit files.</summary>
    public void ResolveInserts(string documentPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentPath);
        CadDocumentResolve.Resolve(Document, documentPath);
        Touch();
    }

    public IReadOnlyList<CadStateChannel> States() => CadStates.Discover(Document);

    public float SetState(string id, float value)
    {
        var written = CadStates.Set(Document, id, value);
        Touch();
        return written;
    }

    public float SetState(CadEntity entity, CadStateKind kind, float value, int leafIndex = 0)
    {
        var written = CadStates.Set(Document, entity, kind, value, leafIndex);
        Touch();
        return written;
    }

    public float SetState(CadEntity entity, CadMannequinJoint joint, float degrees)
    {
        var written = CadStates.Set(Document, entity, joint, degrees);
        Touch();
        return written;
    }

    public float SetState(CadEntity entity, CadColorChannel channel, float value)
    {
        var written = CadStates.Set(Document, entity, channel, value);
        Touch();
        return written;
    }

    public void SetRgb(CadEntity entity, float red, float green, float blue)
    {
        CadStates.SetRgb(Document, entity, red, green, blue);
        Touch();
    }

    public void SetState(CadEntity entity, CadMannequinPose pose)
    {
        CadStates.Set(Document, entity, pose);
        Touch();
    }

    public CadNamedState CaptureState(string name)
    {
        var snapshot = CadStates.Capture(Document, name);
        Touch();
        return snapshot;
    }

    public void ApplyState(string name)
    {
        CadStates.Apply(Document, name);
        Touch();
    }

    private CadEntity ResolveSpace(CadEntity entity, string spaceName)
    {
        var spaces = CadClassification.SpacesNamed(Document, spaceName);
        if (spaces.Count == 0)
            throw new InvalidOperationException($"No space named '{spaceName}'.");
        if (spaces.Count == 1)
            return spaces[0];

        var onLevel = spaces.Where(space => space.Level == entity.Level).ToArray();
        if (onLevel.Length == 1)
            return onLevel[0];

        throw new InvalidOperationException($"Space name '{spaceName}' is ambiguous.");
    }

    private static string[] NormalizeTags(string[] tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        var wanted = tags
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Select(tag => tag.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (wanted.Length == 0)
            throw new ArgumentException("Tag needs at least one tag.");
        return wanted;
    }

    private static void AddTags(CadEntity entity, IReadOnlyList<string> tags)
    {
        entity.Tags ??= [];
        foreach (var tag in tags)
        {
            if (!CadClassification.HasTag(entity, tag))
                entity.Tags.Add(tag);
        }
    }

    private void Touch() => Document.ModifiedAt = DateTime.UtcNow.ToString("O");

    private static void ShiftRelationshipOffset(CadEntity entity, float x, float y, float z)
    {
        if (entity.Properties is null
            || !entity.Properties.TryGetValue("physicalRelationship", out var relationship)
            || relationship.ValueKind != System.Text.Json.JsonValueKind.Object
            || !relationship.TryGetProperty("offsetM", out var offset)
            || offset.ValueKind != System.Text.Json.JsonValueKind.Array
            || offset.GetArrayLength() < 3)
            return;

        var values = offset.EnumerateArray().Select(item => item.GetSingle()).ToArray();
        values[0] += x;
        values[1] += y;
        values[2] += z;
        var rewritten = System.Text.Json.Nodes.JsonNode.Parse(relationship.GetRawText())!.AsObject();
        rewritten["offsetM"] = new System.Text.Json.Nodes.JsonArray(values[0], values[1], values[2]);
        entity.Properties["physicalRelationship"] = System.Text.Json.JsonSerializer.SerializeToElement(rewritten);
    }
}
