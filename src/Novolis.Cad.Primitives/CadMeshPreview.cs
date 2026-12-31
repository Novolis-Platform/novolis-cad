using System.Numerics;
using System.Text.Json;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Primitives;

/// <summary>
/// Draft 3D mesh preview. Shell plates, the inner mould, and visual finish stay
/// in the tree and draw when isolated, including hull-hidden and slice views.
/// When the exterior hull carries coating or face decals, that hull is the
/// dressed outer skin, the inner mould stays the interior skin, and the shell
/// plates stay structure.
/// </summary>
public static class CadMeshPreview
{
    public static bool HasExteriorHullMesh(
        CadDocument document,
        Func<CadEntity, bool>? include = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        foreach (var entity in document.Entities)
        {
            if (!entity.Visible || !IsExteriorHullMesh(entity))
                continue;
            if (include is not null && !include(entity))
                continue;
            return true;
        }

        return false;
    }

    public static bool SkipDefaultShade(
        CadDocument document,
        CadEntity entity,
        Func<CadEntity, bool>? include = null) =>
        SkipDefaultShade(document, entity, ShowsOnlyOverlays(document, include));

    public static bool SkipDefaultShade(CadEntity entity, bool overlaysOnly) =>
        IsFullQualityOverlay(entity) && !overlaysOnly;

    public static bool SkipDefaultShade(CadDocument document, CadEntity entity, bool overlaysOnly) =>
        SkipDefaultShade(document, entity, overlaysOnly, ShowsLookOverlays(document), HullCarriesLook(document));

    public static bool SkipDefaultShade(
        CadDocument document,
        CadEntity entity,
        bool overlaysOnly,
        bool showsLookOverlays) =>
        SkipDefaultShade(document, entity, overlaysOnly, showsLookOverlays, HullCarriesLook(document));

    public static bool SkipDefaultShade(
        CadDocument document,
        CadEntity entity,
        bool overlaysOnly,
        bool showsLookOverlays,
        bool hullCarriesLook)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entity);
        if (overlaysOnly)
            return false;
        if (hullCarriesLook)
        {
            if (IsShellPanel(entity))
                return true;
            return IsVisualFinish(entity) && !HasAuthoredLook(entity);
        }

        if (showsLookOverlays)
        {
            if (IsExteriorHullMesh(entity) || IsInnerMould(entity))
                return true;
            return IsFullQualityOverlay(entity) && !HasAuthoredLook(entity);
        }

        return IsFullQualityOverlay(entity);
    }

    public static bool ShowsLookOverlays(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        foreach (var entity in document.Entities)
        {
            if (entity.Visible && IsFullQualityOverlay(entity) && HasAuthoredLook(entity))
                return true;
        }

        return false;
    }

    public static bool HullCarriesLook(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        foreach (var entity in document.Entities)
        {
            if (entity.Visible && IsExteriorHullMesh(entity) && HasHullSkinLook(entity))
                return true;
        }

        return false;
    }

    public static bool HasAuthoredLook(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (!string.IsNullOrWhiteSpace(entity.Material) || !string.IsNullOrWhiteSpace(entity.Coating))
            return true;
        return HasFaceLook(entity);
    }

    public static bool HasHullSkinLook(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (!string.IsNullOrWhiteSpace(entity.Coating))
            return true;
        return HasFaceLook(entity);
    }

    static bool HasFaceLook(CadEntity entity) =>
        entity.Faces?.Any(face =>
            !string.IsNullOrWhiteSpace(face.Coating) || face.Decals is { Count: > 0 }) == true;

    public static bool ShowsOnlyOverlays(
        CadDocument document,
        Func<CadEntity, bool>? include = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var any = false;
        foreach (var entity in document.Entities)
        {
            if (!entity.Visible)
                continue;
            if (include is not null && !include(entity))
                continue;
            if (IsPreviewVolume(entity.Kind))
                continue;
            any = true;
            if (!IsFullQualityOverlay(entity))
                return false;
        }

        return any;
    }

    public static bool IsPreviewVolume(string kind) =>
        kind.Equals("space", StringComparison.OrdinalIgnoreCase)
        || kind.Equals("reference", StringComparison.OrdinalIgnoreCase)
        || kind.Equals("pressureVolume", StringComparison.OrdinalIgnoreCase);

    public static bool IsExteriorHullMesh(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (string.Equals(entity.Name, "ext-oml-hull", StringComparison.OrdinalIgnoreCase))
            return true;
        var role = Text(entity, "role");
        return role is not null
            && role.Contains("outer hull", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsFullQualityOverlay(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return IsShellPanel(entity) || IsInnerMould(entity) || IsVisualFinish(entity);
    }

    public static bool IsShellPanel(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (string.Equals(Text(entity, "cadPartKind"), "ShellPanel", StringComparison.OrdinalIgnoreCase))
            return true;
        return entity.Name is not null
            && entity.Name.StartsWith("shell-panel-", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsInnerMould(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (string.Equals(entity.Name, "int-iml-hull", StringComparison.OrdinalIgnoreCase))
            return true;
        var role = Text(entity, "role");
        if (role is not null && role.Contains("inner mold", StringComparison.OrdinalIgnoreCase))
            return true;
        return Flag(entity, "mouldReference") && !IsExteriorHullMesh(entity);
    }

    public static bool IsVisualFinish(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return string.Equals(Text(entity, "role"), "visual-finish", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Draft 3D pick and software-shade proxy. Open-grating profiles and weldment
    /// gratings keep their manufacturing mesh; the live viewport uses the plate.
    /// </summary>
    public static bool UsesDraftProxy(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (string.Equals(entity.SolidKernel, "grating", StringComparison.OrdinalIgnoreCase))
            return true;
        if (entity.Name is not null
            && entity.Name.Contains("grating", StringComparison.OrdinalIgnoreCase))
            return true;
        return CountSubtractiveProfileOps(entity) >= 8;
    }

    public static EditableMesh DraftMesh(CadEntity entity, EditableMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(mesh);
        if (!UsesDraftProxy(entity) || mesh.TriangleCount <= 12 || mesh.Vertices.Count == 0)
            return mesh;
        return BoxFromVertices(mesh.Vertices);
    }

    private static int CountSubtractiveProfileOps(CadEntity entity)
    {
        if (entity.Properties is null
            || !entity.Properties.TryGetValue("fittedProfile", out var recipe)
            || recipe.ValueKind != JsonValueKind.Object
            || !TryGetProperty(recipe, "operations", out var operations)
            || operations.ValueKind != JsonValueKind.Array)
            return 0;

        var cuts = 0;
        foreach (var operation in operations.EnumerateArray())
        {
            if (operation.ValueKind != JsonValueKind.Object)
                continue;
            if (TryGetProperty(operation, "add", out var add) && add.ValueKind == JsonValueKind.True)
                continue;
            cuts++;
        }

        return cuts;
    }

    private static EditableMesh BoxFromVertices(IReadOnlyList<Vector3> vertices)
    {
        var min = vertices[0];
        var max = vertices[0];
        for (var i = 1; i < vertices.Count; i++)
        {
            min = Vector3.Min(min, vertices[i]);
            max = Vector3.Max(max, vertices[i]);
        }

        Vector3[] corners =
        [
            new(min.X, min.Y, min.Z),
            new(max.X, min.Y, min.Z),
            new(max.X, max.Y, min.Z),
            new(min.X, max.Y, min.Z),
            new(min.X, min.Y, max.Z),
            new(max.X, min.Y, max.Z),
            new(max.X, max.Y, max.Z),
            new(min.X, max.Y, max.Z),
        ];
        int[] indices =
        [
            0, 2, 1, 0, 3, 2,
            4, 5, 6, 4, 6, 7,
            0, 1, 5, 0, 5, 4,
            3, 7, 6, 3, 6, 2,
            0, 4, 7, 0, 7, 3,
            1, 2, 6, 1, 6, 5,
        ];
        return new EditableMesh(corners, indices);
    }

    private static bool TryGetProperty(JsonElement element, string camelName, out JsonElement value)
    {
        if (element.TryGetProperty(camelName, out value))
            return true;
        if (camelName.Length == 0)
            return false;
        var pascal = char.ToUpperInvariant(camelName[0]) + camelName[1..];
        return element.TryGetProperty(pascal, out value);
    }

    private static bool Flag(CadEntity entity, string name) =>
        entity.Properties is not null
        && entity.Properties.TryGetValue(name, out var value)
        && value.ValueKind == JsonValueKind.True;

    private static string? Text(CadEntity entity, string name) =>
        entity.Properties is not null
        && entity.Properties.TryGetValue(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
