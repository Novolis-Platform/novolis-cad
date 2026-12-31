using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Query;

/// <summary>Tessellates remaining CAD roots into walkthrough / Cycles solids.</summary>
public static class CadTourSolids
{
    /// <summary>
    /// Evaluates remaining solids, including boolean, hole, fillet, and moved meshes.
    /// Operand cutters stay out of the scene. A whole-document collect skips mannequins
    /// and preview volumes such as spaces. Isolate still draws a requested volume.
    /// </summary>
    public static List<CadTourSolid> Remaining(
        CadDocument document,
        Guid? solidId = null,
        CadClassificationFilter? classification = null,
        IReadOnlyCollection<Guid>? solidIds = null,
        float? clipY = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var includeReferences = CadStlWriter.IncludesNamedMannequin(document, solidId, solidIds);
        var parts = CadStlWriter.CollectTourParts(
            document, solidId, classification, includeReferences, solidIds);
        DropFullQualityOverlay(document, parts);
        var solids = new List<CadTourSolid>();
        foreach (var (id, name, mesh, color) in parts)
        {
            if (!TryClipOverhead(mesh, clipY, out var clipped))
                continue;
            if (clipped.TriangleCount == 0 || clipped.VertexCount == 0)
                continue;

            var vertices = clipped.Vertices.ToArray();
            var indices = clipped.Indices.ToArray();
            var lo = vertices.Aggregate(Vector3.Min);
            var hi = vertices.Aggregate(Vector3.Max);
            var solid = new CadTourSolid(
                vertices,
                indices,
                (lo + hi) * 0.5f,
                (hi - lo) * 0.5f,
                Rgb(color),
                name,
                id);
            var entity = document.Entities.FirstOrDefault(item => item.Id == id);
            if (entity?.Tags is { Count: > 0 })
                solid = solid with { Tags = entity.Tags };
            solids.Add(solid);
        }

        return solids;
    }

    internal static void DropFullQualityOverlay(
        CadDocument document,
        List<(Guid Id, string Name, EditableMesh Mesh, float[]? Color)> parts)
    {
        var overlayOnly = parts.Count > 0;
        foreach (var part in parts)
        {
            var entity = document.Entities.FirstOrDefault(item => item.Id == part.Id);
            if (entity is null || CadMeshPreview.IsPreviewVolume(entity.Kind))
                continue;
            if (!CadMeshPreview.IsFullQualityOverlay(entity))
            {
                overlayOnly = false;
                break;
            }
        }

        if (overlayOnly)
            return;

        var hullLook = CadMeshPreview.HullCarriesLook(document);
        var lookOverlays = CadMeshPreview.ShowsLookOverlays(document);
        parts.RemoveAll(part =>
        {
            var entity = document.Entities.FirstOrDefault(item => item.Id == part.Id);
            if (entity is null)
                return false;
            if (hullLook && CadMeshPreview.IsShellPanel(entity))
                return true;
            if (!hullLook && lookOverlays && (CadMeshPreview.IsExteriorHullMesh(entity) || CadMeshPreview.IsInnerMould(entity)))
                return true;
            return CadMeshPreview.SkipDefaultShade(document, entity, overlaysOnly: false, lookOverlays, hullLook);
        });
    }

    static bool TryClipOverhead(EditableMesh mesh, float? clipY, out EditableMesh clipped)
    {
        clipped = mesh;
        if (clipY is not { } clip)
            return true;
        if (CadMeshSectionClip.Crosses(mesh, clip))
            clipped = CadMeshSectionClip.ClipBelow(mesh, clip);
        else if (mesh.Vertices.Count > 0 && mesh.Vertices.Min(vertex => vertex.Y) > clip)
            return false;
        return clipped.TriangleCount > 0;
    }

    private static Vector3 Rgb(float[]? color)
    {
        if (color is { Length: >= 3 })
        {
            return new Vector3(
                Channel(color[0]),
                Channel(color[1]),
                Channel(color[2]));
        }

        return new Vector3(0xA4, 0xB7, 0xC0);
    }

    private static float Channel(float value) =>
        System.Math.Clamp(MathF.Round(value * 255f), 0f, 255f);
}
