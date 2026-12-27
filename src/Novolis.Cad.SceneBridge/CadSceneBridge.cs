using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge.Tessellation;
using Novolis.Math.Geometry;
using Novolis.Modeling;

namespace Novolis.Cad.SceneBridge;

/// <summary>Converts a <see cref="CadDocument"/> into a mesh <see cref="SceneDocument"/>.</summary>
public static class CadSceneBridge
{
    public static SceneDocument ToSceneDocument(CadDocument cad, CadSceneBridgeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(cad);
        options ??= new CadSceneBridgeOptions();

        var doc = CreateBlank(cad.Name);
        var root = doc.Roots().OfType<GroupNode>().First();
        var materials = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);

        var rebuilt = CadFeatureRebuild.Evaluate(cad);
        var consumed = CadConsumedOperands.Collect(cad);
        var library = CadMaterialLibrary.For(cad);
        HashSet<Guid>? selectedRoots = options.SolidIds is { Count: > 0 }
            ? [.. CadRenderSelection.RemainingRoots(cad, options.SolidIds)]
            : null;

        foreach (var entity in cad.Entities)
        {
            if (consumed.Contains(entity.Id))
                continue;
            if (!entity.Visible)
                continue;
            if (options.Classification is { IsEmpty: false }
                && !CadClassificationQuery.Matches(cad, entity, options.Classification))
                continue;

            var kind = entity.Kind.ToLowerInvariant();
            if (selectedRoots is not null
                && kind is not "camera" and not "light" and not "material"
                && !selectedRoots.Contains(entity.Id))
                continue;
            if (kind is "camera")
            {
                AddCamera(doc, root.Id, entity);
                continue;
            }

            if (kind is "light")
            {
                AddLight(doc, root.Id, entity);
                continue;
            }

            if (kind is "material")
            {
                EnsureMaterial(doc, root.Id, materials, entity.Name ?? entity.Id.ToString(), library.Resolve(entity));
                continue;
            }

            EditableMesh? mesh = rebuilt.TryGetValue(entity.Id, out var evaluated)
                ? evaluated
                : kind == "space"
                    ? CadSpaceTessellator.TryTessellate(entity, options.IncludeSpaceCeilings)
                    : CadEntityTessellator.TryTessellate(entity);
            if (mesh is null)
                continue;

            var meshNode = new MeshNode
            {
                Name = string.IsNullOrWhiteSpace(entity.Name) ? entity.Kind : entity.Name,
                ParentId = root.Id,
                Primitive = MeshPrimitiveKind.Box,
            };
            MeshEditBake.WriteBaked(meshNode, mesh);

            var resolved = library.Resolve(entity);
            var materialKey = string.IsNullOrWhiteSpace(resolved.Name) ? entity.Id.ToString("N") : resolved.Name;
            meshNode.MaterialId = EnsureMaterial(doc, root.Id, materials, materialKey, resolved);

            ApplyWallSideMaterials(doc, root.Id, materials, entity, meshNode, library);
            doc.Nodes.Add(meshNode);
        }

        if (options.EnsureStudioLights && !doc.Nodes.OfType<LightNode>().Any())
            EnsureStudioLights(doc, root.Id);

        if (doc.ActiveCameraId is null)
        {
            var cam = doc.Nodes.OfType<CameraNode>().FirstOrDefault();
            if (cam is not null)
                doc.ActiveCameraId = cam.Id;
        }

        doc.ModifiedAt = DateTimeOffset.UtcNow;
        return doc;
    }

    public static void SaveNov3dJson(CadDocument cad, string path, CadSceneBridgeOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var scene = ToSceneDocument(cad, options);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        SceneSerializer.Save(scene, path);
    }

    private static SceneDocument CreateBlank(string? name)
    {
        var doc = new SceneDocument
        {
            Name = string.IsNullOrWhiteSpace(name) ? "Cad Bridge" : name!,
            CreatedAt = DateTimeOffset.UtcNow,
            ModifiedAt = DateTimeOffset.UtcNow,
            Generator = "Novolis.Cad.SceneBridge",
        };
        doc.Nodes.Add(new GroupNode { Name = "Scene" });
        return doc;
    }

    private static void ApplyWallSideMaterials(
        SceneDocument doc,
        Guid rootId,
        Dictionary<string, Guid> materials,
        CadEntity entity,
        MeshNode meshNode,
        CadMaterialLibrary library)
    {
        if (!string.Equals(entity.Kind, "wall", StringComparison.OrdinalIgnoreCase) || entity.Sides is null)
            return;

        var shapeId = entity.Sides.A?.ShapeId ?? entity.Sides.B?.ShapeId;
        if (shapeId is null)
            return;

        var resolved = library.Resolve(new CadEntity
        {
            ShapeId = shapeId,
            Material = entity.Material,
            Color = entity.Color,
        });
        var key = shapeId.Value.ToString("N");
        meshNode.MaterialId = EnsureMaterial(doc, rootId, materials, key, resolved);
    }

    private static Guid EnsureMaterial(
        SceneDocument doc,
        Guid rootId,
        Dictionary<string, Guid> materials,
        string key,
        CadResolvedMaterial resolved)
    {
        if (materials.TryGetValue(key, out var existing))
            return existing;

        var albedo = CadMaterialShade.Normalize(resolved.Albedo);
        var mat = new MaterialNode
        {
            Name = key,
            ParentId = rootId,
            Color = WithOpacity(albedo, resolved),
            Roughness = resolved.Roughness,
            Metallic = resolved.Metalness,
        };
        doc.Nodes.Add(mat);
        materials[key] = mat.Id;
        return mat.Id;
    }

    private static float[] WithOpacity(float[] albedo, CadResolvedMaterial resolved)
    {
        var glass = resolved.Name.Contains("Glass", StringComparison.OrdinalIgnoreCase)
                    || (resolved.Surface?.Contains("Glass", StringComparison.OrdinalIgnoreCase) ?? false);
        if (!glass)
            return albedo;
        return [albedo[0], albedo[1], albedo[2], 56f / 255f];
    }

    private static void AddCamera(SceneDocument doc, Guid rootId, CadEntity entity)
    {
        var pos = entity.Center is not null
            ? CadVec.To(entity.Center)
            : entity.A is not null
                ? CadVec.To(entity.A)
                : new Vector3(5, 3.5f, 7);
        var target = entity.B is not null ? CadVec.To(entity.B) : new Vector3(0, 0.5f, 0);
        var cam = new CameraNode
        {
            Name = string.IsNullOrWhiteSpace(entity.Name) ? "Camera" : entity.Name!,
            ParentId = rootId,
            Transform = new SceneTransform { Position = [pos.X, pos.Y, pos.Z] },
            Target = [target.X, target.Y, target.Z],
            FovDeg = 45f,
        };
        doc.Nodes.Add(cam);
        doc.ActiveCameraId ??= cam.Id;
    }

    private static void AddLight(SceneDocument doc, Guid rootId, CadEntity entity)
    {
        var pos = entity.Center is not null ? CadVec.To(entity.Center) : new Vector3(2, 4, 2);
        var kind = (entity.LightType ?? "omni").ToLowerInvariant() switch
        {
            "spot" => LightKind.Spot,
            "infinite" or "directional" => LightKind.Infinite,
            "area" => LightKind.Area,
            _ => LightKind.Omni,
        };
        doc.Nodes.Add(new LightNode
        {
            Name = string.IsNullOrWhiteSpace(entity.Name) ? "Light" : entity.Name!,
            ParentId = rootId,
            LightKind = kind,
            Intensity = entity.Intensity > 0 ? entity.Intensity : 1f,
            Transform = new SceneTransform { Position = [pos.X, pos.Y, pos.Z] },
        });
    }

    private static void EnsureStudioLights(SceneDocument doc, Guid rootId)
    {
        doc.Nodes.Add(new LightNode
        {
            Name = "Key",
            ParentId = rootId,
            LightKind = LightKind.Spot,
            Intensity = 3.8f,
            ConeAngleDeg = 40f,
            Transform = new SceneTransform { Position = [22f, 16f, 18f], RotationDeg = [40f, -35f, 0f] },
        });
        doc.Nodes.Add(new LightNode
        {
            Name = "Fill",
            ParentId = rootId,
            LightKind = LightKind.Omni,
            Intensity = 2f,
            Transform = new SceneTransform { Position = [0f, 2f, -18f] },
        });
        doc.Nodes.Add(new LightNode
        {
            Name = "Rim",
            ParentId = rootId,
            LightKind = LightKind.Infinite,
            Intensity = 0.55f,
            Transform = new SceneTransform { RotationDeg = [-55f, 30f, 0f] },
        });
    }
}
