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
                if (options.IncludeCameras)
                    AddCamera(doc, root.Id, entity);
                continue;
            }

            if (kind is "light")
            {
                if (options.IncludeCadLights)
                    AddLight(doc, root.Id, entity);
                continue;
            }

            if (kind is "material")
            {
                EnsureMaterial(doc, root.Id, materials, entity.Name ?? entity.Id.ToString(), library.Resolve(entity));
                continue;
            }

            if (CadImportedModel.Is(entity))
            {
                doc.Nodes.Add(new GroupNode
                {
                    Id = entity.Id,
                    Name = string.IsNullOrWhiteSpace(entity.Name) ? "Model" : entity.Name,
                    ParentId = root.Id,
                });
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
                Id = entity.Id,
                Name = string.IsNullOrWhiteSpace(entity.Name) ? entity.Kind : entity.Name,
                ParentId = root.Id,
                Primitive = MeshPrimitiveKind.Box,
            };
            MeshEditBake.WriteBaked(meshNode, mesh);

            var resolved = library.Resolve(entity);
            ApplyFaceSlots(doc, root.Id, materials, entity, meshNode, library);
            var materialKey = string.IsNullOrWhiteSpace(resolved.Name) ? entity.Id.ToString("N") : resolved.Name;
            meshNode.MaterialId = EnsureMaterial(doc, root.Id, materials, materialKey, resolved);

            ApplyWallSideMaterials(doc, root.Id, materials, entity, meshNode, library);
            doc.Nodes.Add(meshNode);

            if (options.IncludeFixtureLights && kind is not "light")
                AddFixtureLight(doc, root.Id, entity, library.Resolve(entity));
        }

        if (options.EnsureStudioLights && !doc.Nodes.OfType<LightNode>().Any())
            EnsureStudioLights(doc, root.Id);

        if (options.IncludeEnvironmentSun)
            AddSun(doc, root.Id, CadEnvironment.Resolve(cad));

        if (doc.ActiveCameraId is null)
        {
            var cam = doc.Nodes.OfType<CameraNode>().FirstOrDefault();
            if (cam is not null)
                doc.ActiveCameraId = cam.Id;
        }

        CadSceneHierarchy.Apply(doc, cad, root.Id);

        var linkedIds = cad.Entities.Select(entity => entity.Id).ToList();
        foreach (var group in doc.Nodes.OfType<GroupNode>())
        {
            if (group.Id != root.Id)
                linkedIds.Add(group.Id);
        }

        doc.CadLinks =
        [
            new SceneCadLink
            {
                Path = options.SourcePath ?? "",
                Stamp = CadDocumentStamp.Compute(cad),
                EntityIds = linkedIds,
            },
        ];
        doc.SchemaVersion = SceneSchemaMigration.CurrentSchemaVersion;
        doc.ModifiedAt = DateTimeOffset.UtcNow;
        return doc;
    }

    public static SceneDocument RefreshLinkedScene(
        SceneDocument existing,
        CadDocument cad,
        CadSceneBridgeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(cad);
        options ??= new CadSceneBridgeOptions();
        if (string.IsNullOrWhiteSpace(options.SourcePath)
            && existing.CadLinks is { Count: > 0 })
        {
            options.SourcePath = existing.CadLinks[0].Path;
        }

        var bridged = ToSceneDocument(cad, options);
        return SceneCadRefresh.Apply(existing, bridged);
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

    private static void ApplyFaceSlots(
        SceneDocument doc,
        Guid rootId,
        Dictionary<string, Guid> materials,
        CadEntity entity,
        MeshNode meshNode,
        CadMaterialLibrary library)
    {
        if (entity.Faces is not { Count: > 0 })
            return;

        meshNode.MaterialSlots = [];
        foreach (var face in entity.Faces)
        {
            if (string.IsNullOrWhiteSpace(face.Name))
                continue;
            var resolved = library.Resolve(new CadEntity
            {
                Material = entity.Material,
                Coating = face.Coating ?? entity.Coating,
                Color = entity.Color,
            });
            var key = string.IsNullOrWhiteSpace(resolved.CoatingRecipeId)
                ? resolved.Name + ":" + face.Name
                : resolved.CoatingRecipeId + ":" + face.Name;
            meshNode.MaterialSlots.Add(new SceneMaterialSlot
            {
                Name = face.Name,
                Face = face.Name,
                MaterialId = EnsureMaterial(doc, rootId, materials, key, resolved),
                RecipeId = resolved.CoatingRecipeId ?? resolved.RecipeId,
            });
        }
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
            Coat = resolved.Coat,
            Sheen = resolved.Sheen,
            Transmission = resolved.Transmission,
            Ior = resolved.Ior,
            Alpha = resolved.Alpha,
            GrainMm = resolved.GrainMm,
            ReliefMm = resolved.ReliefMm,
            Anisotropy = resolved.Anisotropy,
            RecipeId = resolved.RecipeId,
            CoatingRecipeId = resolved.CoatingRecipeId,
        };
        doc.Nodes.Add(mat);
        materials[key] = mat.Id;
        return mat.Id;
    }

    private static float[] WithOpacity(float[] albedo, CadResolvedMaterial resolved)
    {
        var alpha = resolved.Alpha;
        if (resolved.Transmission > 0.01f)
            alpha = System.Math.Min(alpha, 1f - 0.75f * resolved.Transmission);
        if (alpha >= 0.999f)
            return albedo;
        return [albedo[0], albedo[1], albedo[2], alpha];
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

    private static void AddFixtureLight(SceneDocument doc, Guid rootId, CadEntity entity, CadResolvedMaterial material)
    {
        float watts = entity.Intensity;
        if (watts <= 0f && material.Emission > 0f)
        {
            float area = 0.04f;
            if (CadBoxGeometry.TryGetBox(entity, out _, out var half))
                area = MathF.Max(0.01f, 4f * half.X * half.Z);
            watts = material.Emission * area * 80f;
        }

        if (watts <= 0f)
            return;

        var pos = entity.Center is not null
            ? CadVec.To(entity.Center)
            : CadBoxGeometry.TryGetBox(entity, out var center, out _)
                ? center
                : Vector3.Zero;
        doc.Nodes.Add(new LightNode
        {
            Name = string.IsNullOrWhiteSpace(entity.Name) ? "Fixture" : entity.Name!,
            ParentId = rootId,
            LightKind = LightKind.Area,
            Intensity = watts,
            Transform = new SceneTransform { Position = [pos.X, pos.Y, pos.Z] },
        });
    }

    private static void AddSun(SceneDocument doc, Guid rootId, CadEnvironment environment)
    {
        if (environment.SunIrradiance <= 0f)
            return;
        var toward = environment.ResolveSunDirection();
        doc.Nodes.Add(new LightNode
        {
            Name = "Sun",
            ParentId = rootId,
            LightKind = LightKind.Infinite,
            Intensity = environment.SunIrradiance,
            Transform = new SceneTransform
            {
                Position = [toward.X * 40f, toward.Y * 40f, toward.Z * 40f],
            },
        });
    }

    private static float StudioKeyIntensity(float span) =>
        System.Math.Max(6f, span * span * 0.07f);

    private static void EnsureStudioLights(SceneDocument doc, Guid rootId)
    {
        var (center, span) = SceneBounds(doc);
        var lift = System.Math.Max(span * 0.9f, 0.35f);
        var key = StudioKeyIntensity(span);
        doc.Nodes.Add(new LightNode
        {
            Name = "Key",
            ParentId = rootId,
            LightKind = LightKind.Spot,
            Intensity = key,
            ConeAngleDeg = 40f,
            Transform = new SceneTransform
            {
                Position = [center.X + span * 1.1f, center.Y + lift, center.Z + span * 1.2f],
                RotationDeg = [40f, -35f, 0f],
            },
        });
        doc.Nodes.Add(new LightNode
        {
            Name = "Fill",
            ParentId = rootId,
            LightKind = LightKind.Omni,
            Intensity = key * 0.45f,
            Transform = new SceneTransform { Position = [center.X - span * 1.2f, center.Y + lift * 0.6f, center.Z - span] },
        });
        doc.Nodes.Add(new LightNode
        {
            Name = "Rim",
            ParentId = rootId,
            LightKind = LightKind.Infinite,
            Intensity = 1.2f,
            Transform = new SceneTransform { RotationDeg = [-55f, 30f, 0f] },
        });
    }

    private static (Vector3 Center, float Span) SceneBounds(SceneDocument doc)
    {
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        var any = false;
        foreach (var mesh in doc.Nodes.OfType<MeshNode>())
        {
            if (mesh.Vertices is not { Length: >= 3 } vertices)
                continue;
            for (var i = 0; i + 2 < vertices.Length; i += 3)
            {
                var point = new Vector3(vertices[i], vertices[i + 1], vertices[i + 2]);
                min = Vector3.Min(min, point);
                max = Vector3.Max(max, point);
                any = true;
            }
        }

        if (!any)
            return (Vector3.Zero, 2f);
        var size = max - min;
        return ((min + max) * 0.5f, System.Math.Max(size.Length() * 0.5f, 0.2f));
    }
}
