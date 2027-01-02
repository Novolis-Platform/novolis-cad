using Novolis.Cad.Primitives;
using System.Numerics;
using V = System.Numerics.Vector3;

namespace Novolis.Cad.Query;

/// <summary>
/// One translation from a CAD document into meshes, finishes, lamps, and environment.
/// Raylib and Cycles both consume this model. Materials and lamp power come from the
/// document catalog and entity fields.
/// </summary>
public sealed class CadCyclesResources
{
    private readonly Dictionary<Guid, CadFinish> _finishes;

    private CadCyclesResources(
        CadTourSolid[] solids,
        CadAreaLight[] lights,
        Dictionary<Guid, CadFinish> finishes,
        CadEnvironment environment)
    {
        Solids = solids;
        Lights = lights;
        _finishes = finishes;
        Environment = environment;
    }

    public IReadOnlyList<CadTourSolid> Solids { get; }

    public IReadOnlyList<CadAreaLight> Lights { get; }

    public CadEnvironment Environment { get; }

    public CadFinish Finish(CadTourSolid solid) =>
        _finishes.TryGetValue(solid.EntityId, out var finish) ? finish : CadStillRig.DefaultFinish(solid);

    /// <summary>Resolves relative finish maps against the model folder so combined scenes can share one texture root.</summary>
    public CadCyclesResources ResolveTextures(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        var finishes = new Dictionary<Guid, CadFinish>(_finishes.Count);
        foreach (var (id, finish) in _finishes)
            finishes[id] = ResolveFinish(finish, folder);
        return new CadCyclesResources(Solids.ToArray(), Lights.ToArray(), finishes, Environment);
    }

    /// <summary>Places local CAD meshes and lamps into the stage world.</summary>
    public CadCyclesResources Transform(Matrix4x4 world)
    {
        var solids = new CadTourSolid[Solids.Count];
        for (var i = 0; i < Solids.Count; i++)
            solids[i] = TransformSolid(Solids[i], world);
        var lights = new CadAreaLight[Lights.Count];
        for (var i = 0; i < Lights.Count; i++)
        {
            var light = Lights[i];
            lights[i] = light with
            {
                Eye = V.Transform(light.Eye, world),
                Target = V.Transform(light.Target, world),
            };
        }

        return new CadCyclesResources(solids, lights, new Dictionary<Guid, CadFinish>(_finishes), Environment);
    }

    /// <summary>Merges prepared CAD models into one publication scene. Entity ids are remapped so finishes stay independent.</summary>
    public static CadCyclesResources Combine(IReadOnlyList<CadCyclesResources> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Count == 0)
            throw new ArgumentException("Combine needs at least one prepared model.", nameof(parts));
        if (parts.Count == 1)
            return parts[0];

        var solids = new List<CadTourSolid>();
        var lights = new List<CadAreaLight>();
        var finishes = new Dictionary<Guid, CadFinish>();
        foreach (var part in parts)
        {
            ArgumentNullException.ThrowIfNull(part);
            var remap = new Dictionary<Guid, Guid>();
            foreach (var solid in part.Solids)
            {
                if (!remap.TryGetValue(solid.EntityId, out var id))
                {
                    id = Guid.NewGuid();
                    remap[solid.EntityId] = id;
                    finishes[id] = part.Finish(solid);
                }

                solids.Add(solid with { EntityId = id });
            }

            lights.AddRange(part.Lights);
        }

        return new CadCyclesResources(solids.ToArray(), lights.ToArray(), finishes, parts[0].Environment);
    }

    /// <summary>
    /// Tessellates remaining solids when <paramref name="solids"/> is omitted.
    /// Pass posed walkthrough solids when the caller has already moved hatches or ramps.
    /// </summary>
    public static CadCyclesResources Translate(
        CadDocument document,
        IEnumerable<CadTourSolid>? solids = null,
        Func<CadTourSolid, CadFinish?>? overlay = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var library = CadMaterialLibrary.For(document);
        var entities = document.Entities.ToDictionary(entity => entity.Id);
        var source = solids as CadTourSolid[] ?? solids?.ToArray() ?? CadTourSolids.Remaining(document).ToArray();
        var painted = new CadTourSolid[source.Length];
        var finishes = new Dictionary<Guid, CadFinish>();
        for (int i = 0; i < source.Length; i++)
        {
            var solid = source[i];
            CadFinish finish;
            V color = solid.Color;
            if (entities.TryGetValue(solid.EntityId, out var entity))
            {
                var material = CadLook.Stock(document, entity);
                color = Rgb(material.Albedo);
                finish = FromMaterial(material);
                if (!string.IsNullOrWhiteSpace(entity.Coating)
                    || CadMaterialLibrary.For(document).IsCoating(entity.Material)
                    || entity.Faces is { Count: > 0 })
                {
                    var coated = CadLook.Shade(document, entity, V.UnitY);
                    color = Rgb(coated.Albedo);
                    finish = FromMaterial(coated);
                }
            }
            else
            {
                finish = CadStillRig.DefaultFinish(solid);
            }

            if (overlay?.Invoke(solid) is { } extra)
                finish = extra;
            if (finish.Texture is null
                && entities.TryGetValue(solid.EntityId, out var looked)
                && CadLookAtlas.TryBake(document, solid, looked, out var atlas, out var uv))
            {
                finish = finish with { Texture = atlas, UV = uv, Decal = true };
            }
            var tags = entities.TryGetValue(solid.EntityId, out var tagged) && tagged.Tags is { Count: > 0 }
                ? solid.Tags.Concat(tagged.Tags).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
                : solid.Tags;
            painted[i] = solid with { Color = color, Tags = tags };
            finishes[solid.EntityId] = finish;
        }

        return new CadCyclesResources(
            painted,
            Lamps(document, painted, entities, library, finishes),
            finishes,
            CadEnvironment.Resolve(document));
    }

    public static CadFinish FromMaterial(CadResolvedMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        return new CadFinish(material.Metalness, material.Roughness, material.Emission)
        {
            Surface = material.Surface ?? material.Name,
            Coat = material.Coat,
            Sheen = material.Sheen,
            GrainMm = material.GrainMm,
            ReliefMm = material.ReliefMm,
            Transmission = material.Transmission,
            Ior = material.Ior,
            Alpha = material.Alpha,
            Anisotropy = material.Anisotropy,
        };
    }

    /// <summary>Watts derived from emissive strength and the emitting face area.</summary>
    public static double WattsFromEmission(CadTourSolid solid, double emission)
    {
        var (width, height) = FaceSize(solid);
        return System.Math.Max(0, emission) * width * height * 80.0;
    }

    private static CadAreaLight[] Lamps(
        CadDocument document,
        IReadOnlyList<CadTourSolid> solids,
        Dictionary<Guid, CadEntity> entities,
        CadMaterialLibrary library,
        Dictionary<Guid, CadFinish> finishes)
    {
        var lights = new List<CadAreaLight>();
        var seen = new HashSet<Guid>();
        foreach (var solid in solids)
        {
            if (!entities.TryGetValue(solid.EntityId, out var entity))
                continue;
            var material = library.Resolve(entity);
            var emission = finishes.TryGetValue(solid.EntityId, out var finish)
                ? finish.Emission
                : material.Emission;
            double watts = entity.Intensity > 0f
                ? entity.Intensity
                : emission > 0
                    ? WattsFromEmission(solid, emission)
                    : 0;
            if (watts <= 0)
                continue;
            lights.Add(FromSolid(solid, entity, material, watts));
            seen.Add(entity.Id);
        }

        foreach (var entity in document.Entities)
        {
            if (seen.Contains(entity.Id) || entity.Intensity <= 0f)
                continue;
            if (!CadEntityKinds.Is(entity, CadEntityKind.Light))
                continue;
            var center = entity.Center is { Length: >= 3 }
                ? new V(entity.Center[0], entity.Center[1], entity.Center[2])
                : V.Zero;
            var half = entity.HalfExtents is { Length: >= 3 }
                ? new V(entity.HalfExtents[0], entity.HalfExtents[1], entity.HalfExtents[2])
                : new V(0.12f, 0.02f, 0.12f);
            var solid = new CadTourSolid([], [], center, half, Rgb(library.Resolve(entity).Albedo), entity.Name ?? "light", entity.Id);
            lights.Add(FromSolid(solid, entity, library.Resolve(entity), entity.Intensity));
        }

        return lights.ToArray();
    }

    private static CadAreaLight FromSolid(CadTourSolid solid, CadEntity entity, CadResolvedMaterial material, double watts)
    {
        var half = solid.Half;
        int axis = half.Y <= half.X && half.Y <= half.Z ? 1 : half.X <= half.Z ? 0 : 2;
        V emit;
        if (entity.Normal is { Length: >= 3 })
        {
            emit = new V(entity.Normal[0], entity.Normal[1], entity.Normal[2]);
            if (emit.LengthSquared() < 1e-8f)
                emit = DefaultEmit(solid, axis);
            else
                emit = V.Normalize(emit);
        }
        else
        {
            emit = DefaultEmit(solid, axis);
        }

        float drop = half[axis] + 0.02f;
        var eye = solid.Center + emit * drop;
        var target = eye + emit * 2f;
        var (width, height) = FaceSize(solid);
        var tint = Tint(entity, material);
        return new CadAreaLight(eye, target, watts, width, height, tint);
    }

    private static V DefaultEmit(CadTourSolid solid, int axis) => axis switch
    {
        1 => -V.UnitY,
        0 => solid.Center.X >= 0f ? -V.UnitX : V.UnitX,
        _ => solid.Center.Z >= 0f ? -V.UnitZ : V.UnitZ,
    };

    private static (double Width, double Height) FaceSize(CadTourSolid solid)
    {
        var half = solid.Half;
        int axis = half.Y <= half.X && half.Y <= half.Z ? 1 : half.X <= half.Z ? 0 : 2;
        double width = axis == 0 ? System.Math.Max(0.08, half.Z * 2) : System.Math.Max(0.08, half.X * 2);
        double height = axis == 1 ? System.Math.Max(0.08, half.Z * 2) : System.Math.Max(0.08, half.Y * 2);
        return (width, height);
    }

    private static V Tint(CadEntity entity, CadResolvedMaterial material)
    {
        if (entity.Color is { Length: >= 3 } color)
            return new V(CadColorChannels.Clamp(color[0]), CadColorChannels.Clamp(color[1]), CadColorChannels.Clamp(color[2]));
        var tint = new V(material.Albedo[0], material.Albedo[1], material.Albedo[2]);
        return tint.LengthSquared() < 1e-6f ? new V(1f, 0.94f, 0.86f) : tint;
    }

    private static V Rgb(float[] albedo) => new(
        Channel(albedo[0]),
        Channel(albedo[1]),
        Channel(albedo[2]));

    private static float Channel(float value) =>
        System.Math.Clamp(MathF.Round(value * 255f), 0f, 255f);

    static CadFinish ResolveFinish(CadFinish finish, string folder) => finish with
    {
        Texture = ResolveMap(finish.Texture, folder),
        RoughnessMap = ResolveMap(finish.RoughnessMap, folder),
        MetallicMap = ResolveMap(finish.MetallicMap, folder),
        NormalMap = ResolveMap(finish.NormalMap, folder),
        EmissionMap = ResolveMap(finish.EmissionMap, folder),
    };

    static string? ResolveMap(string? path, string folder)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path))
            return path;
        return Path.GetFullPath(Path.Combine(folder, path));
    }

    static CadTourSolid TransformSolid(CadTourSolid solid, Matrix4x4 world)
    {
        var vertices = new V[solid.Vertices.Length];
        for (var i = 0; i < solid.Vertices.Length; i++)
            vertices[i] = V.Transform(solid.Vertices[i], world);
        var (center, half) = TransformBounds(solid.Center, solid.Half, world);
        return solid with { Vertices = vertices, Center = center, Half = half };
    }

    static (V Center, V Half) TransformBounds(V center, V half, Matrix4x4 world)
    {
        var min = new V(float.PositiveInfinity);
        var max = new V(float.NegativeInfinity);
        for (var x = -1; x <= 1; x += 2)
        for (var y = -1; y <= 1; y += 2)
        for (var z = -1; z <= 1; z += 2)
        {
            var corner = V.Transform(center + new V(half.X * x, half.Y * y, half.Z * z), world);
            min = V.Min(min, corner);
            max = V.Max(max, corner);
        }

        return ((min + max) * 0.5f, (max - min) * 0.5f);
    }
}
