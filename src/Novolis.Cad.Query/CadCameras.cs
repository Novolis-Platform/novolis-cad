using Novolis.Cad.Primitives;
using V = System.Numerics.Vector3;

namespace Novolis.Cad.Query;

/// <summary>Maps sibling still cameras onto <see cref="CadRenderView"/>.</summary>
public static class CadCameras
{
    public static CadRenderView[] Load(string path) =>
        ToViews(CadCamerasFile.Load(path).Cameras);

    public static CadRenderView[] ForDocument(
        CadDocument document,
        IReadOnlyList<string>? names = null,
        string? group = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var sibling = CadCamerasFile.TryLoadSibling(document);
        if (sibling is null || sibling.Cameras.Count == 0)
            return [];
        return ToViews(CadCamerasFile.Select(sibling, names, group));
    }

    public static bool EmptySibling(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var sibling = CadCamerasFile.TryLoadSibling(document);
        return sibling is not null && sibling.Cameras.Count == 0;
    }

    public static CadRenderView[] Resolve(
        CadDocument document,
        IReadOnlyList<CadTourSolid> solids,
        IReadOnlyList<CadRenderView>? cameras,
        IReadOnlyList<string>? views,
        string? group = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(solids);
        if (CadCamerasFile.IsAll(views))
            views = null;
        if (cameras is { Count: > 0 })
            return Filter(cameras, views, group);

        if (EmptySibling(document) && cameras is not { Count: > 0 })
        {
            if (!string.IsNullOrWhiteSpace(group) || (views is { Count: > 0 } && !CadCamerasFile.IsAll(views)))
                throw new InvalidDataException("Sibling camera list is empty.");
            return [];
        }

        var sibling = ForDocument(document, views, group);
        if (sibling.Length > 0)
            return sibling;

        if (!string.IsNullOrWhiteSpace(group))
            throw new InvalidDataException("No sibling cameras matched group '" + group + "'.");

        return CadStillRig.DefaultViews(solids, views);
    }

    public static CadRenderView[] Resolve(
        string cadPath,
        CadDocument document,
        IReadOnlyList<CadTourSolid> solids,
        IReadOnlyList<CadRenderView>? cameras,
        IReadOnlyList<string>? views,
        string? camerasPath = null,
        string? group = null)
    {
        if (CadCamerasFile.IsAll(views))
            views = null;
        if (!string.IsNullOrWhiteSpace(camerasPath))
        {
            var loaded = CadCamerasFile.Select(CadCamerasFile.Load(camerasPath), views, group);
            if (loaded.Count == 0)
                throw new InvalidDataException("Camera JSON contained no views.");
            return ToViews(loaded);
        }

        if (cameras is { Count: > 0 })
            return Filter(cameras, views, group);

        var siblingPath = CadCamerasFile.SiblingPath(cadPath);
        if (File.Exists(siblingPath))
        {
            var sibling = CadCamerasFile.Load(siblingPath);
            if (sibling.Cameras.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(group) || (views is { Count: > 0 } && !CadCamerasFile.IsAll(views)))
                    throw new InvalidDataException("Sibling camera list is empty.");
                return [];
            }

            return ToViews(CadCamerasFile.Select(sibling, views, group));
        }

        return Resolve(document, solids, cameras: null, views, group);
    }

    public static CadRenderView ToView(CadNamedCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        if (string.IsNullOrWhiteSpace(camera.Name))
            throw new InvalidDataException("Each camera needs a name.");
        var eye = Vec(camera.Eye, "eye");
        var target = Vec(camera.Target, "target");
        if (eye == target)
            throw new InvalidDataException($"Camera '{camera.Name}' eye collapsed onto the target.");
        var lens = camera.ResolveLensMm();
        V? up = camera.Up is { Length: >= 3 } ? Vec(camera.Up, "up") : null;
        return new CadRenderView(camera.Name.Trim(), eye, target, lens, camera.FillWatts)
        {
            Up = up,
            FovDeg = camera.ResolveFovDeg(),
            Aspect = camera.Aspect is > 0 ? camera.Aspect : null,
            Near = camera.Near is > 0 ? camera.Near : null,
            Far = camera.Far is > 0 ? camera.Far : null,
        };
    }

    public static CadRenderView[] ToViews(IEnumerable<CadNamedCamera> cameras)
    {
        var list = cameras.ToArray();
        var duplicates = list
            .GroupBy(camera => camera.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var views = list.Select(camera =>
        {
            var view = ToView(camera);
            if (!duplicates.Contains(camera.Name.Trim()) || string.IsNullOrWhiteSpace(camera.Group))
                return view;
            return view with { Name = camera.Group.Trim() + "-" + view.Name };
        }).ToArray();
        var leftover = views
            .GroupBy(view => view.Name, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToArray();
        if (leftover.Length > 0)
        {
            throw new InvalidDataException(
                "Camera capture names must be unique. Duplicates: " + string.Join(", ", leftover) + ".");
        }

        return views;
    }

    public static (int Width, int Height) FrameSize(CadRenderView view, int width, int height)
    {
        if (view.Aspect is not > 0)
            return (width, height);
        var frameHeight = System.Math.Max(4, (int)System.Math.Round(width / view.Aspect.Value));
        if ((frameHeight & 1) != 0)
            frameHeight++;
        return (width, frameHeight);
    }

    static CadRenderView[] Filter(IReadOnlyList<CadRenderView> cameras, IReadOnlyList<string>? views, string? group)
    {
        IEnumerable<CadRenderView> selected = cameras;
        if (views is { Count: > 0 } && !CadCamerasFile.IsAll(views))
        {
            selected = selected.Where(camera =>
                views.Any(name =>
                    string.Equals(camera.Name, name.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    camera.Name.EndsWith("-" + name.Trim(), StringComparison.OrdinalIgnoreCase)));
        }

        var list = selected.ToArray();
        if (list.Length == 0)
            throw new InvalidDataException("No cameras matched the requested views.");
        return list;
    }

    static V Vec(float[]? values, string field)
    {
        if (values is not { Length: >= 3 })
            throw new InvalidDataException($"Expected {field} as [x, y, z].");
        return new V(values[0], values[1], values[2]);
    }
}
