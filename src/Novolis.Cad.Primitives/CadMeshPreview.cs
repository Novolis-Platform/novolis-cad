using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>
/// Draft 3D mesh preview. Shell plates, the inner mould, and visual finish stay
/// in the tree and draw when isolated, including hull-hidden and slice views.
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
        IsFullQualityOverlay(entity) && !ShowsOnlyOverlays(document, include);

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
