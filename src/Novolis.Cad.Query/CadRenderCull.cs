using V = System.Numerics.Vector3;

namespace Novolis.Cad.Query;

/// <summary>
/// Conservative per-camera culling for Cycles stills. Directly visible solids stay,
/// then a short halo keeps nearby bounce surfaces and the lights that reach them.
/// </summary>
public static class CadRenderCull
{
    const float Near = .025f;
    const float FovPad = 1.28f;
    const float HaloMeters = 3.2f;
    const float DepthBias = .03f;
    const int BufferWidth = 384;
    const int BufferHeight = 216;

    public static CadRenderKeep ForView(
        IReadOnlyList<CadTourSolid> solids,
        IReadOnlyList<CadAreaLight> lights,
        CadRenderView view,
        int width,
        int height)
    {
        ArgumentNullException.ThrowIfNull(solids);
        ArgumentNullException.ThrowIfNull(lights);
        ArgumentNullException.ThrowIfNull(view);
        if (width < 4 || height < 4 || view.LensMm <= 0 || view.Eye == view.Target)
            throw new ArgumentException("Expected a valid camera and frame size.");

        Basis(view, out var forward, out var right, out var up);
        float tanH = 18f / (float)view.LensMm * FovPad;
        if (view.FovDeg > 1)
            tanH = MathF.Tan((float)view.FovDeg * MathF.PI / 360f) * FovPad;
        float tanV = tanH * height / width;
        var planes = Planes(forward, right, up, tanH, tanV);

        var inFrustum = new bool[solids.Count];
        Parallel.For(0, solids.Count, i =>
            inFrustum[i] = HitsFrustum(solids[i], view.Eye, planes) || Contains(solids[i], view.Eye));

        var depth = new float[BufferWidth * BufferHeight];
        var ids = new int[BufferWidth * BufferHeight];
        Array.Fill(ids, -1);
        Raster(solids, inFrustum, view.Eye, forward, right, up, tanH, tanV, depth, ids);

        var visible = new bool[solids.Count];
        for (int i = 0; i < ids.Length; i++)
            if (ids[i] >= 0) visible[ids[i]] = true;
        Parallel.For(0, solids.Count, i =>
        {
            if (inFrustum[i] && !visible[i])
                visible[i] = Survives(solids[i], view.Eye, forward, right, up, tanH, tanV, depth);
        });

        var hits = Hits(depth, ids, view.Eye, forward, right, up, tanH, tanV);
        var grid = Index(hits);
        var keep = new bool[solids.Count];
        Parallel.For(0, solids.Count, i =>
            keep[i] = visible[i] || Distance(solids[i], view.Eye) <= HaloMeters || NearHits(solids[i], grid));

        var lightKeep = new bool[lights.Count];
        for (int i = 0; i < lights.Count; i++)
        {
            var light = lights[i];
            if (V.Distance(light.Eye, view.Eye) <= HaloMeters * 2)
            {
                lightKeep[i] = true;
                continue;
            }

            for (int j = 0; j < solids.Count; j++)
            {
                if (!keep[j]) continue;
                if (Distance(solids[j], light.Eye) <= HaloMeters || Distance(solids[j], light.Target) <= HaloMeters)
                {
                    lightKeep[i] = true;
                    break;
                }
            }
        }

        return new(Indices(keep), Indices(lightKeep));
    }

    static void Basis(CadRenderView view, out V forward, out V right, out V up)
    {
        forward = V.Normalize(view.Target - view.Eye);
        var worldUp = view.Up is { } authored && authored.LengthSquared() > 1e-8f
            ? V.Normalize(authored)
            : MathF.Abs(forward.Y) > .98f ? V.UnitZ : V.UnitY;
        right = V.Normalize(V.Cross(worldUp, forward));
        up = V.Cross(forward, right);
    }

    static V[] Planes(V forward, V right, V up, float tanH, float tanV) =>
    [
        forward,
        forward * tanH + right,
        forward * tanH - right,
        forward * tanV + up,
        forward * tanV - up
    ];

    static bool HitsFrustum(CadTourSolid solid, V eye, V[] planes)
    {
        var delta = solid.Center - eye;
        foreach (var plane in planes)
            if (V.Dot(plane, delta) + V.Dot(V.Abs(plane), solid.Half) < -Near)
                return false;
        return V.Dot(delta, planes[0]) + V.Dot(V.Abs(planes[0]), solid.Half) >= Near;
    }

    static bool Contains(CadTourSolid solid, V point) =>
        V.Abs(point - solid.Center).X <= solid.Half.X &&
        V.Abs(point - solid.Center).Y <= solid.Half.Y &&
        V.Abs(point - solid.Center).Z <= solid.Half.Z;

    static void Raster(
        IReadOnlyList<CadTourSolid> solids, bool[] inFrustum, V eye, V forward, V right, V up,
        float tanH, float tanV, float[] depth, int[] ids)
    {
        var local = new V[3];
        for (int s = 0; s < solids.Count; s++)
        {
            if (!inFrustum[s]) continue;
            var solid = solids[s];
            for (int t = 0; t < solid.Indices.Length; t += 3)
            {
                for (int k = 0; k < 3; k++)
                    local[k] = Camera(solid.Vertices[solid.Indices[t + k]] - eye, forward, right, up);
                Fill(depth, ids, s, local[0], local[1], local[2], tanH, tanV);
            }
        }
    }

    static bool Survives(
        CadTourSolid solid, V eye, V forward, V right, V up, float tanH, float tanV, float[] depth)
    {
        if (Contains(solid, eye)) return true;
        var local = new V[3];
        for (int t = 0; t < solid.Indices.Length; t += 3)
        {
            for (int k = 0; k < 3; k++)
                local[k] = Camera(solid.Vertices[solid.Indices[t + k]] - eye, forward, right, up);
            if (Exposed(depth, local[0], local[1], local[2], tanH, tanV))
                return true;
        }

        return false;
    }

    static List<V> Hits(float[] depth, int[] ids, V eye, V forward, V right, V up, float tanH, float tanV)
    {
        var hits = new List<V>();
        for (int y = 0; y < BufferHeight; y += 2)
            for (int x = 0; x < BufferWidth; x += 2)
            {
                int k = y * BufferWidth + x;
                if (ids[k] < 0) continue;
                float z = depth[k];
                float camX = ((x + .5f) / BufferWidth - .5f) * 2 * tanH * z;
                float camY = (.5f - (y + .5f) / BufferHeight) * 2 * tanV * z;
                hits.Add(eye + right * camX + up * camY + forward * z);
            }

        return hits;
    }

    static Dictionary<(int X, int Y, int Z), List<V>> Index(List<V> hits)
    {
        var grid = new Dictionary<(int X, int Y, int Z), List<V>>();
        foreach (var hit in hits)
        {
            var key = Cell(hit);
            if (!grid.TryGetValue(key, out var bucket))
                grid[key] = bucket = [];
            bucket.Add(hit);
        }

        return grid;
    }

    static bool NearHits(CadTourSolid solid, Dictionary<(int X, int Y, int Z), List<V>> grid)
    {
        var lo = Cell(solid.Center - solid.Half - new V(HaloMeters));
        var hi = Cell(solid.Center + solid.Half + new V(HaloMeters));
        for (int z = lo.Z; z <= hi.Z; z++)
            for (int y = lo.Y; y <= hi.Y; y++)
                for (int x = lo.X; x <= hi.X; x++)
                {
                    if (!grid.TryGetValue((x, y, z), out var bucket)) continue;
                    foreach (var hit in bucket)
                        if (Distance(solid, hit) <= HaloMeters)
                            return true;
                }

        return false;
    }

    static (int X, int Y, int Z) Cell(V point) =>
        ((int)MathF.Floor(point.X / HaloMeters), (int)MathF.Floor(point.Y / HaloMeters), (int)MathF.Floor(point.Z / HaloMeters));

    static void Fill(float[] depth, int[] ids, int id, V a, V b, V c, float tanH, float tanV)
    {
        if (a.Z < Near || b.Z < Near || c.Z < Near)
        {
            ClipNear(depth, ids, id, a, b, c, tanH, tanV);
            return;
        }

        Paint(depth, ids, id, Project(a, tanH, tanV), Project(b, tanH, tanV), Project(c, tanH, tanV));
    }

    static bool Exposed(float[] depth, V a, V b, V c, float tanH, float tanV)
    {
        if (a.Z < Near || b.Z < Near || c.Z < Near) return true;
        return Probe(depth, Project(a, tanH, tanV), Project(b, tanH, tanV), Project(c, tanH, tanV));
    }

    static void ClipNear(float[] depth, int[] ids, int id, V a, V b, V c, float tanH, float tanV)
    {
        Span<V> src = [a, b, c];
        Span<V> clipped = stackalloc V[4];
        int count = 0;
        var prev = src[2];
        foreach (var point in src)
        {
            if ((prev.Z >= Near) != (point.Z >= Near))
                clipped[count++] = V.Lerp(prev, point, (Near - prev.Z) / (point.Z - prev.Z));
            if (point.Z >= Near) clipped[count++] = point;
            prev = point;
        }

        for (int i = 2; i < count; i++)
            Paint(depth, ids, id, Project(clipped[0], tanH, tanV), Project(clipped[i - 1], tanH, tanV), Project(clipped[i], tanH, tanV));
    }

    static V Camera(V delta, V forward, V right, V up) =>
        new(V.Dot(delta, right), V.Dot(delta, up), V.Dot(delta, forward));

    static V Project(V cam, float tanH, float tanV) =>
        new(BufferWidth * (.5f + cam.X / (cam.Z * tanH) * .5f),
            BufferHeight * (.5f - cam.Y / (cam.Z * tanV) * .5f),
            cam.Z);

    static void Paint(float[] depth, int[] ids, int id, V a, V b, V c)
    {
        if (!Bounds(a, b, c, out int x0, out int y0, out int x1, out int y1, out float area)) return;
        if (area < 0) { (b, c) = (c, b); area = -area; }
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                if (!Cover(a, b, c, area, x, y, out float z)) continue;
                int k = y * BufferWidth + x;
                if (depth[k] > 0 && z >= depth[k]) continue;
                depth[k] = z;
                ids[k] = id;
            }
    }

    static bool Probe(float[] depth, V a, V b, V c)
    {
        if (!Bounds(a, b, c, out int x0, out int y0, out int x1, out int y1, out float area)) return false;
        if (area < 0) { (b, c) = (c, b); area = -area; }
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                if (!Cover(a, b, c, area, x, y, out float z)) continue;
                float seen = depth[y * BufferWidth + x];
                if (seen <= 0 || z <= seen + DepthBias) return true;
            }

        return false;
    }

    static bool Bounds(V a, V b, V c, out int x0, out int y0, out int x1, out int y1, out float area)
    {
        x0 = System.Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X))));
        x1 = System.Math.Min(BufferWidth - 1, (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X))));
        y0 = System.Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))));
        y1 = System.Math.Min(BufferHeight - 1, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
        area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
        return x0 <= x1 && y0 <= y1 && MathF.Abs(area) >= 1e-5f;
    }

    static bool Cover(V a, V b, V c, float area, int x, int y, out float z)
    {
        float px = x + .5f, py = y + .5f;
        float w0 = ((b.X - px) * (c.Y - py) - (c.X - px) * (b.Y - py)) / area;
        float w1 = ((c.X - px) * (a.Y - py) - (a.X - px) * (c.Y - py)) / area;
        float w2 = 1 - w0 - w1;
        z = w0 * a.Z + w1 * b.Z + w2 * c.Z;
        return w0 >= 0 && w1 >= 0 && w2 >= 0;
    }

    static float Distance(CadTourSolid solid, V point) =>
        V.Max(V.Zero, V.Abs(point - solid.Center) - solid.Half).Length();

    static int[] Indices(bool[] keep)
    {
        var list = new List<int>(keep.Length);
        for (int i = 0; i < keep.Length; i++)
            if (keep[i]) list.Add(i);
        return [.. list];
    }
}
