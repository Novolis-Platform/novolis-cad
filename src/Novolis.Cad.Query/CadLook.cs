using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Paint and layered decals on CAD faces. Stock stays on the entity material.</summary>
public static class CadLook
{
    public static CadResolvedLook Resolve(CadDocument document, CadEntity entity) =>
        Resolve(document, entity, null, null);

    public static CadResolvedLook Resolve(
        CadDocument document,
        CadEntity entity,
        IReadOnlyList<System.Numerics.Vector3>? vertices,
        IReadOnlyList<int>? indices)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entity);
        var stock = Stock(document, entity);
        var coating = EffectiveCoating(document, entity);
        var frames = vertices is not null && indices is not null
            ? CadLookFaces.FromMesh(entity, vertices, indices)
            : CadLookFaces.List(document, entity);
        var faces = new List<CadResolvedFaceLook>();
        foreach (var frame in frames)
        {
            var stored = FindFace(entity, frame.Name);
            var faceCoating = stored?.Coating ?? coating;
            var shade = Shade(document, stock, faceCoating);
            var decals = CadDecalOrder.Sort(stored?.Decals);
            faces.Add(new CadResolvedFaceLook
            {
                Name = frame.Name,
                Frame = frame,
                Coating = faceCoating,
                Shade = shade,
                Decals = decals,
            });
        }

        return new CadResolvedLook
        {
            Material = stock,
            Coating = coating,
            Faces = faces,
        };
    }

    public static CadResolvedMaterial Shade(CadDocument document, CadEntity entity, System.Numerics.Vector3 normal)
    {
        if (entity.Faces?.Any(face => !string.IsNullOrWhiteSpace(face.Coating)) != true)
            return Shade(document, Stock(document, entity), EffectiveCoating(document, entity));

        var look = Resolve(document, entity);
        var face = CadLookFaces.Match(look.Faces.Select(item => item.Frame).ToArray(), normal);
        if (face is { } hit)
        {
            var resolved = look.Faces.FirstOrDefault(item =>
                string.Equals(item.Name, hit.Name, StringComparison.OrdinalIgnoreCase));
            if (resolved is not null)
                return resolved.Shade;
        }

        return Shade(document, look.Material, look.Coating);
    }

    public static void Paint(CadDocument document, CadEntity entity, string coating, string? face = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentException.ThrowIfNullOrWhiteSpace(coating);
        coating = coating.Trim();
        bool clear = coating.Equals("none", StringComparison.OrdinalIgnoreCase)
                     || coating.Equals("clear", StringComparison.OrdinalIgnoreCase);
        if (!clear && !CadMaterialLibrary.For(document).IsCoating(coating))
            CadMaterialLibrary.For(document).EnsureCoating(coating);

        if (string.IsNullOrWhiteSpace(face))
        {
            entity.Coating = clear ? null : coating;
            return;
        }

        if (clear)
        {
            var existing = FindFace(entity, face);
            if (existing is not null)
                existing.Coating = null;
            return;
        }

        var frame = CadLookFaces.Require(document, entity, face);
        var look = EnsureFace(entity, frame);
        look.Coating = coating;
    }

    public static CadFaceDecal AddDecal(
        CadDocument document,
        CadEntity entity,
        string face,
        string artwork,
        float u,
        float v,
        float width,
        float height,
        int order = 0,
        float rotationDeg = 0f,
        string? name = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentException.ThrowIfNullOrWhiteSpace(face);
        ArgumentException.ThrowIfNullOrWhiteSpace(artwork);
        if (width <= 0f || height <= 0f)
            throw new ArgumentOutOfRangeException(nameof(width), "Decal size must be positive.");

        var frame = CadLookFaces.Require(document, entity, face);
        var look = EnsureFace(entity, frame);
        look.Decals ??= [];
        var decal = new CadFaceDecal
        {
            Name = string.IsNullOrWhiteSpace(name) ? artwork.Trim() : name.Trim(),
            Artwork = artwork.Trim(),
            Order = order,
            U = u,
            V = v,
            Width = width,
            Height = height,
            RotationDeg = rotationDeg,
        };
        look.Decals.Add(decal);
        try
        {
            CadDecalOccupancy.Validate(frame.Name, look.Decals);
        }
        catch
        {
            look.Decals.Remove(decal);
            throw;
        }

        return decal;
    }

    public static void Validate(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        foreach (var entity in document.Entities)
        {
            if (entity.Faces is null)
                continue;
            foreach (var face in entity.Faces)
                CadDecalOccupancy.Validate(face.Name, face.Decals);
        }
    }

    public static CadResolvedMaterial Stock(CadDocument document, CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entity);
        var source = StockSource(document, entity);
        var library = CadMaterialLibrary.For(document);
        var material = library.IsCoating(source.Material) ? null : source.Material;
        Guid? shapeId = source.ShapeId;
        if (shapeId is Guid id)
        {
            var shape = library.Shapes.Shapes.FirstOrDefault(item => item.Id == id);
            if (shape is not null && library.IsCoating(shape.Extensions?.Material?.Preset ?? shape.Name))
                shapeId = null;
        }

        var probe = new CadEntity
        {
            Material = material,
            ShapeId = shapeId,
            Color = source.Color,
            Properties = source.Properties,
        };
        return library.Resolve(probe);
    }

    private static CadEntity StockSource(CadDocument document, CadEntity entity)
    {
        var current = entity;
        for (var i = 0; i < 16; i++)
        {
            if (!string.IsNullOrWhiteSpace(current.Material) || current.ShapeId is not null)
                return current;
            var parentId = current.TargetId ?? current.LeftId ?? current.SourceId;
            if (parentId is not Guid id)
                return current;
            var parent = document.Entities.FirstOrDefault(item => item.Id == id);
            if (parent is null)
                return current;
            current = parent;
        }

        return current;
    }

    private static string? EffectiveCoating(CadDocument document, CadEntity entity)
    {
        if (!string.IsNullOrWhiteSpace(entity.Coating))
            return entity.Coating;
        return CadMaterialLibrary.For(document).IsCoating(entity.Material) ? entity.Material : null;
    }

    private static CadResolvedMaterial Shade(CadDocument document, CadResolvedMaterial stock, string? coating)
    {
        if (string.IsNullOrWhiteSpace(coating))
            return stock;
        if (CadMaterialLibrary.For(document).TryGetCoating(coating, out var preset))
        {
            return new CadResolvedMaterial
            {
                Name = stock.Name,
                Albedo = [preset.Albedo[0], preset.Albedo[1], preset.Albedo[2]],
                Roughness = preset.Roughness,
                Metalness = preset.Metalness,
                Density = stock.Density,
                Emission = stock.Emission,
                Coat = preset.Coat,
                Sheen = preset.Sheen,
                Transmission = preset.Transmission,
                Ior = preset.Ior,
                Alpha = preset.Alpha,
                Anisotropy = preset.Anisotropy,
                Surface = preset.Surface ?? preset.Name,
            };
        }

        var painted = CadMaterialLibrary.For(document).Resolve(new CadEntity
        {
            Material = stock.Name,
            Coating = coating,
        });
        return new CadResolvedMaterial
        {
            Name = stock.Name,
            Albedo = painted.Albedo,
            Roughness = painted.Roughness,
            Metalness = painted.Metalness,
            Density = stock.Density,
            Emission = stock.Emission,
            Coat = painted.Coat,
            Sheen = painted.Sheen,
            Transmission = painted.Transmission,
            Ior = painted.Ior,
            Alpha = painted.Alpha,
            Anisotropy = painted.Anisotropy,
            Surface = painted.Surface,
        };
    }

    private static CadFaceLook? FindFace(CadEntity entity, string name) =>
        entity.Faces?.FirstOrDefault(face => string.Equals(face.Name, name, StringComparison.OrdinalIgnoreCase));

    private static CadFaceLook EnsureFace(CadEntity entity, CadFaceInfo frame)
    {
        entity.Faces ??= [];
        var existing = FindFace(entity, frame.Name);
        if (existing is not null)
            return existing;
        var created = new CadFaceLook
        {
            Name = frame.Name,
            Sample = [frame.Origin.X, frame.Origin.Y, frame.Origin.Z],
            Normal = [frame.Normal.X, frame.Normal.Y, frame.Normal.Z],
            Right = [frame.Right.X, frame.Right.Y, frame.Right.Z],
            Up = [frame.Up.X, frame.Up.Y, frame.Up.Z],
        };
        entity.Faces.Add(created);
        return created;
    }
}
