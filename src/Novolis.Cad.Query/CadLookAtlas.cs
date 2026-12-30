using System.Numerics;
using Novolis.Cad.Primitives;
using SkiaSharp;
using System.Linq;

namespace Novolis.Cad.Query;

/// <summary>Bakes per-face coatings and ordered decals into one solid texture.</summary>
public static class CadLookAtlas
{
    public static bool TryBake(
        CadDocument document,
        CadTourSolid solid,
        CadEntity entity,
        out string texturePath,
        out float[][] uv) =>
        TryBake(document, solid.Vertices, solid.Indices, entity, out texturePath, out uv);

    public static bool TryBake(
        CadDocument document,
        IReadOnlyList<Vector3> vertices,
        IReadOnlyList<int> indices,
        CadEntity entity,
        out string texturePath,
        out float[][] uv)
    {
        texturePath = "";
        uv = [];
        if (!NeedsAtlas(entity))
            return false;
        var look = CadLook.Resolve(document, entity, vertices, indices);
        if (!look.Faces.Any(face => face.Decals.Count > 0 || !string.IsNullOrWhiteSpace(face.Coating)))
            return false;

        var tile = look.Faces.Max(TileSize);
        var columns = System.Math.Max(1, (int)System.Math.Ceiling(System.Math.Sqrt(look.Faces.Count)));
        var rows = System.Math.Max(1, (int)System.Math.Ceiling(look.Faces.Count / (double)columns));
        var atlasWidth = columns * tile;
        var atlasHeight = rows * tile;

        var tiles = new Dictionary<string, SKRectI>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < look.Faces.Count; i++)
        {
            var face = look.Faces[i];
            var col = i % columns;
            var row = i / columns;
            tiles[face.Name] = new SKRectI(col * tile, row * tile, (col + 1) * tile, (row + 1) * tile);
        }

        var artwork = look.Faces
            .SelectMany(face => face.Decals)
            .Select(decal => ArtworkStamp(document, decal.Artwork))
            .ToArray();
        var faceNames = look.Faces.Select(face => face.Name).ToArray();
        var hash = CadFingerprints.Of(new { entity.Id, entity.Coating, entity.Faces, entity.Material, artwork, faceNames, tile });
        var folder = Path.Combine(CadFingerprints.CacheRoot, "looks");
        Directory.CreateDirectory(folder);
        texturePath = Path.Combine(folder, hash + ".png");
        if (!File.Exists(texturePath))
        {
            using var atlas = new SKBitmap(atlasWidth, atlasHeight, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(atlas);
            canvas.Clear(SKColors.Transparent);
            for (var i = 0; i < look.Faces.Count; i++)
                PaintFace(canvas, tiles[look.Faces[i].Name], look.Faces[i], document);
            using var image = SKImage.FromBitmap(atlas);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var output = File.Create(texturePath);
            data.SaveTo(output);
        }

        uv = new float[indices.Count][];
        for (var i = 0; i + 2 < indices.Count; i += 3)
        {
            var a = vertices[indices[i]];
            var b = vertices[indices[i + 1]];
            var c = vertices[indices[i + 2]];
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.LengthSquared() < 1e-16f)
            {
                uv[i] = [0f, 0f];
                uv[i + 1] = [0f, 0f];
                uv[i + 2] = [0f, 0f];
                continue;
            }

            normal = Vector3.Normalize(normal);
            var face = CadLookFaces.Match(look.Faces.Select(item => item.Frame).ToArray(), normal);
            var tileRect = face is { } hit && tiles.TryGetValue(hit.Name, out var found)
                ? found
                : new SKRectI(0, 0, tile, tile);
            for (var j = 0; j < 3; j++)
                uv[i + j] = Uv(vertices[indices[i + j]], face, tileRect, atlasWidth, atlasHeight);
        }

        for (var i = 0; i < uv.Length; i++)
            uv[i] ??= [0f, 0f];
        return true;
    }

    private static string ArtworkStamp(CadDocument document, string artwork)
    {
        try
        {
            var library = CadMaterialLibrary.For(document);
            var name = artwork;
            foreach (var item in library.Shapes.Decals)
            {
                if (string.Equals(item.Name, artwork, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(item.Artwork))
                {
                    name = item.Artwork;
                    break;
                }
            }

            if (CadLookArtwork.IsBuiltIn(name))
                return name;
            var path = Path.IsPathRooted(name)
                ? name
                : Path.Combine(library.DocumentDirectory ?? ".", name);
            if (!File.Exists(path))
                return name;
            var info = new FileInfo(path);
            return info.Length + ":" + info.LastWriteTimeUtc.Ticks;
        }
        catch (Exception)
        {
            return artwork;
        }
    }

    public static float[] CornerUv(float[][] uv, IReadOnlyList<int> indices, IReadOnlyList<Vector3> vertices, int corner)
    {
        if (uv.Length == indices.Count)
            return uv[corner];
        if (uv.Length == vertices.Count)
            return uv[indices[corner]];
        return [0f, 0f];
    }

    public static SKColor Sample(SKBitmap atlas, float u, float v)
    {
        var x = (int)System.Math.Clamp(MathF.Round(u * (atlas.Width - 1)), 0, atlas.Width - 1);
        var y = (int)System.Math.Clamp(MathF.Round(v * (atlas.Height - 1)), 0, atlas.Height - 1);
        return atlas.GetPixel(x, y);
    }

    private static void PaintFace(SKCanvas canvas, SKRectI dest, CadResolvedFaceLook face, CadDocument document)
    {
        var albedo = face.Shade.Albedo;
        using var fill = new SKPaint
        {
            Color = new SKColor(
                (byte)System.Math.Clamp(albedo[0] * 255f, 0, 255),
                (byte)System.Math.Clamp(albedo[1] * 255f, 0, 255),
                (byte)System.Math.Clamp(albedo[2] * 255f, 0, 255)),
        };
        canvas.DrawRect(dest, fill);
        canvas.Save();
        canvas.ClipRect(dest);
        foreach (var decal in face.Decals)
        {
            using var art = CadLookArtwork.Load(document, decal.Artwork);
            if (art.Width <= 1 && art.Height <= 1)
                continue;
            if (face.Frame.Width > 0f && decal.Width > face.Frame.Width * 1.25f)
                continue;
            if (face.Frame.Height > 0f && decal.Height > face.Frame.Height * 1.25f)
                continue;
            var u0 = face.Frame.Width <= 0f ? 0f : (decal.U + face.Frame.Width * 0.5f) / face.Frame.Width;
            var v0 = face.Frame.Height <= 0f ? 0f : (decal.V + face.Frame.Height * 0.5f) / face.Frame.Height;
            var uw = face.Frame.Width <= 0f ? 1f : decal.Width / face.Frame.Width;
            var vh = face.Frame.Height <= 0f ? 1f : decal.Height / face.Frame.Height;
            var rect = new SKRect(
                dest.Left + u0 * dest.Width,
                dest.Top + (1f - v0 - vh) * dest.Height,
                dest.Left + (u0 + uw) * dest.Width,
                dest.Top + (1f - v0) * dest.Height);
            canvas.Save();
            canvas.RotateDegrees(decal.RotationDeg, rect.MidX, rect.MidY);
            canvas.DrawBitmap(art, rect, new SKSamplingOptions(SKFilterMode.Linear));
            canvas.Restore();
        }
        canvas.Restore();
    }

    private static int TileSize(CadResolvedFaceLook face)
    {
        const int floor = 256;
        const int ceiling = 2048;
        const float metresPerPixel = 0.004f;
        if (face.Decals.Count == 0)
            return floor;
        var metres = System.Math.Max(face.Frame.Width, face.Frame.Height);
        var pixels = (int)System.Math.Ceiling(metres / metresPerPixel);
        return System.Math.Clamp(System.Math.Max(floor, pixels), floor, ceiling);
    }

    private static bool NeedsAtlas(CadEntity entity) =>
        entity.Faces?.Any(face =>
            !string.IsNullOrWhiteSpace(face.Coating) || face.Decals is { Count: > 0 }) == true;

    private static float[] Uv(Vector3 point, CadFaceInfo? face, SKRectI tile, int width, int height)
    {
        if (face is not { } frame)
            return [0f, 0f];
        var delta = point - frame.Origin;
        var u = frame.Width <= 0f ? 0.5f : Vector3.Dot(delta, frame.Right) / frame.Width + 0.5f;
        var v = frame.Height <= 0f ? 0.5f : Vector3.Dot(delta, frame.Up) / frame.Height + 0.5f;
        const float pad = 0.5f;
        var x = (tile.Left + pad + System.Math.Clamp(u, 0f, 1f) * (tile.Width - 2f * pad)) / width;
        var y = (tile.Top + pad + (1f - System.Math.Clamp(v, 0f, 1f)) * (tile.Height - 2f * pad)) / height;
        return [x, y];
    }
}
