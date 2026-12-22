using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Unit;

/// <summary>1988 Sierra sedan mesh used as a Cad.Query preview fixture.</summary>
internal static class SierraSedan1988
{
    const float Nose = 2.105f;
    const float Tail = -2.362f;
    const float FrontAxle = 1.304f;
    const float RearAxle = -1.304f;
    const float WheelRadius = 0.298f;
    const float TireWidth = 0.185f;
    const int Ring = 28;

    static readonly float[] Paint = [0.58f, 0.60f, 0.63f];
    static readonly float[] Glass = [0.22f, 0.28f, 0.32f];
    static readonly float[] Rubber = [0.05f, 0.05f, 0.055f];
    static readonly float[] Cover = [0.76f, 0.77f, 0.79f];
    static readonly float[] LampClear = [0.82f, 0.84f, 0.78f];
    static readonly float[] Amber = [0.82f, 0.48f, 0.08f];
    static readonly float[] LampRed = [0.62f, 0.08f, 0.08f];
    static readonly float[] Dark = [0.06f, 0.06f, 0.07f];
    static readonly float[] Chrome = [0.70f, 0.72f, 0.74f];
    static readonly float[] Trim = [0.09f, 0.09f, 0.10f];
    static readonly float[] Valance = [0.12f, 0.12f, 0.13f];

    public static CadDocument Build()
    {
        var doc = new CadDocument { Name = "Ford Sierra 1988 sedan" };
        var stations = Stations();
        var sections = stations.Select(Section).ToArray();
        doc.Entities.Add(Body(stations, sections));
        doc.Entities.Add(Boot(stations));
        AddGlass(doc, stations, sections);
        AddPillars(doc, stations, sections);
        AddWheel(doc, FrontAxle, 0.726f);
        AddWheel(doc, FrontAxle, -0.726f);
        AddWheel(doc, RearAxle, 0.734f);
        AddWheel(doc, RearAxle, -0.734f);
        AddFascia(doc, sections, stations);
        doc.Entities.Add(Mirror(0.86f));
        doc.Entities.Add(Mirror(-0.86f));
        doc.Entities.Add(Strip(0.838f));
        doc.Entities.Add(Strip(-0.838f));
        doc.Entities.Add(Disk("Fuel", new Vector3(0.842f, 0.78f, -1.18f), 0.055f, 1f, Paint, 20));
        return doc;
    }

    static float[] Stations()
    {
        var zs = new SortedSet<float>();
        for (var i = 0; i < 72; i++)
            zs.Add(Tail + (Nose - Tail) * (i / 71f));
        foreach (var axle in new[] { FrontAxle, RearAxle })
        {
            for (var k = -14; k <= 14; k++)
                zs.Add(axle + k * 0.026f);
        }

        foreach (var z in new[] { -1.48f, -1.22f, -0.92f, -0.78f, -0.08f, 0.02f, 0.28f, 0.52f, 0.92f, 1.12f })
            zs.Add(z);
        return zs.Where(z => z >= Tail - 1e-4f && z <= Nose + 1e-4f).ToArray();
    }

    static CadEntity Body(float[] stations, Vector3[][] sections)
    {
        var verts = new List<Vector3>();
        foreach (var section in sections)
            verts.AddRange(section);

        var center = new Vector3(0f, 0.62f, 0f);
        var inds = new List<int>();
        for (var s = 0; s < stations.Length - 1; s++)
        {
            for (var i = 0; i < Ring; i++)
            {
                var i0 = s * Ring + i;
                var i1 = s * Ring + (i + 1) % Ring;
                var j0 = (s + 1) * Ring + i;
                var j1 = (s + 1) * Ring + (i + 1) % Ring;
                AddTri(inds, verts, i0, j0, i1, center);
                AddTri(inds, verts, i1, j0, j1, center);
            }
        }

        Cap(inds, verts, sections[0], 0, new Vector3(0f, 0f, -1f));
        Cap(inds, verts, sections[^1], (stations.Length - 1) * Ring, new Vector3(0f, 0f, 1f));
        return Mesh("Body", verts, inds, Paint);
    }

    static Vector3[] Section(float z)
    {
        var bottom = Sample(z, BottomKeys);
        var belt = Sample(z, BeltKeys);
        var roof = Sample(z, RoofKeys);
        var halfSill = Sample(z, SillKeys);
        var halfMax = Sample(z, MaxWidthKeys);
        var halfBelt = Sample(z, BeltWidthKeys);
        var halfRoof = Sample(z, RoofWidthKeys);

        if (roof < belt)
            roof = belt;
        if (belt < bottom + 0.10f)
            belt = bottom + 0.10f;
        if (roof < belt)
            roof = belt;

        var nose = Smooth(z, Nose - 0.32f, Nose);
        var tail = Smooth(-z, -Tail - 0.28f, -Tail);
        var noseRoll = Smooth(z, Nose - 0.20f, Nose);
        var tailRoll = Smooth(-z, -Tail - 0.18f, -Tail);
        roof -= 0.035f * noseRoll + 0.030f * tailRoll;
        belt = MathF.Min(belt, roof);

        var rocker = bottom + 0.042f;
        var lower = bottom + (belt - bottom) * 0.28f;
        var door = bottom + (belt - bottom) * 0.52f;
        var cabin = roof > belt + 0.06f;
        var glassLo = cabin ? belt + 0.016f : belt;
        var glassHi = cabin ? belt + (roof - belt) * 0.80f : roof - 0.010f;
        var rail = cabin ? roof - 0.016f : roof - 0.008f;
        var hood = z > 0.92f || z < -1.42f;
        var fender = hood ? 0.014f : 0f;
        var crown = hood ? 0.034f : 0.008f;

        float ZAt(float x)
        {
            var across = MathF.Min(1f, MathF.Abs(x) / MathF.Max(halfMax, 0.2f));
            var round = across * across;
            var corner = noseRoll * round * round;
            return z + (1f - round) * (0.046f * nose - 0.024f * tail) - 0.110f * corner;
        }

        Vector3 P(float x, float y) => new(x, y, ZAt(x));
        var section = new Vector3[]
        {
            P(0f, bottom + 0.010f),
            P(halfSill * 0.38f, bottom),
            P(halfSill * 0.78f, bottom + 0.012f),
            P(halfSill, rocker),
            P(halfMax * 0.97f, lower),
            P(halfMax, door),
            P(halfMax * 0.998f, belt - 0.055f),
            P(halfBelt, belt - 0.018f + fender),
            P(halfBelt * 0.985f, belt + fender),
            P(halfBelt * 0.97f, glassLo),
            P(halfRoof * 1.02f, glassHi),
            P(halfRoof, rail),
            P(halfRoof * 0.62f, roof - 0.004f + crown * 0.35f),
            P(0f, roof + crown),
            P(-halfRoof * 0.62f, roof - 0.004f + crown * 0.35f),
            P(-halfRoof, rail),
            P(-halfRoof * 1.02f, glassHi),
            P(-halfBelt * 0.97f, glassLo),
            P(-halfBelt * 0.985f, belt + fender),
            P(-halfBelt, belt - 0.018f + fender),
            P(-halfMax * 0.998f, belt - 0.055f),
            P(-halfMax, door),
            P(-halfMax * 0.97f, lower),
            P(-halfSill, rocker),
            P(-halfSill * 0.78f, bottom + 0.012f),
            P(-halfSill * 0.38f, bottom),
            P(-halfSill * 0.16f, bottom + 0.004f),
            P(halfSill * 0.16f, bottom + 0.004f),
        };

        CutArch(section, z, FrontAxle);
        CutArch(section, z, RearAxle);
        return section;
    }

    static void CutArch(Vector3[] section, float z, float axle)
    {
        const float radius = 0.302f;
        var d = MathF.Abs(z - axle);
        if (d >= radius)
            return;
        var lip = WheelRadius + MathF.Sqrt(radius * radius - d * d);
        int[] outer = [3, 4, 5, 6, 20, 21, 22, 23];
        foreach (var i in outer)
        {
            if (section[i].Y >= lip)
                continue;
            section[i] = new Vector3(section[i].X, lip, section[i].Z);
        }

        foreach (var i in new[] { 0, 1, 2, 24, 25, 26, 27 })
        {
            if (section[i].Y < lip - 0.03f)
                section[i] = new Vector3(section[i].X, lip - 0.03f, section[i].Z);
        }
    }

    static CadEntity Boot(float[] stations)
    {
        var verts = new List<Vector3>();
        var rows = new List<int>();
        foreach (var z in stations)
        {
            if (z < Tail + 0.04f || z > -1.46f)
                continue;
            rows.Add(verts.Count);
            var half = Sample(z, RoofWidthKeys) * 0.92f;
            var edge = Sample(z, BeltKeys) + 0.008f;
            var crown = 0.012f;
            float[] xs = [-half, 0f, half];
            float[] ys = [edge, edge + crown, edge];
            for (var i = 0; i < xs.Length; i++)
                verts.Add(new Vector3(xs[i], ys[i], z));
        }

        return LoftStrip("Boot", verts, rows, 3, Paint, Vector3.UnitY);
    }

    static CadEntity LoftStrip(string name, List<Vector3> verts, List<int> rows, int cols, float[] color, Vector3 outward)
    {
        var inds = new List<int>();
        for (var r = 0; r < rows.Count - 1; r++)
        {
            for (var c = 0; c < cols - 1; c++)
            {
                var a = rows[r] + c;
                var b = rows[r] + c + 1;
                var d = rows[r + 1] + c;
                var e = rows[r + 1] + c + 1;
                AddTriOut(inds, verts, a, d, b, outward);
                AddTriOut(inds, verts, b, d, e, outward);
            }
        }

        return Mesh(name, verts, inds, color);
    }

    static void AddGlass(CadDocument doc, float[] stations, Vector3[][] sections)
    {
        doc.Entities.Add(SurfaceBand("Screen seal", stations, sections, 0.28f, 0.96f, [9, 10, 11, 12, 13, 14, 15, 16, 17], 0.004f, Trim, 0f));
        doc.Entities.Add(SurfaceBand("Windscreen", stations, sections, 0.32f, 0.92f, [10, 11, 12, 13, 14, 15, 16], 0.007f, Glass, 0f));
        doc.Entities.Add(SurfaceBand("Backlight seal", stations, sections, -1.42f, -0.86f, [9, 10, 11, 12, 13, 14, 15, 16, 17], 0.004f, Trim, 0f));
        doc.Entities.Add(SurfaceBand("Backlight", stations, sections, -1.38f, -0.90f, [10, 11, 12, 13, 14, 15, 16], 0.007f, Glass, 0f));
        SideGlass(doc, stations, sections, 1f);
        SideGlass(doc, stations, sections, -1f);
    }

    static void SideGlass(CadDocument doc, float[] stations, Vector3[][] sections, float side)
    {
        int[] band = side > 0 ? [8, 9, 10, 11] : [18, 17, 16, 15];
        var tag = side > 0 ? "L" : "R";
        doc.Entities.Add(SurfaceBand("Seal F" + tag, stations, sections, -0.04f, 0.44f, band, 0.006f, Trim, side));
        doc.Entities.Add(SurfaceBand("Glass F" + tag, stations, sections, -0.01f, 0.41f, band, 0.009f, Glass, side, 0.92f));
        doc.Entities.Add(SurfaceBand("Seal R" + tag, stations, sections, -0.80f, -0.16f, band, 0.006f, Trim, side));
        doc.Entities.Add(SurfaceBand("Glass R" + tag, stations, sections, -0.77f, -0.19f, band, 0.009f, Glass, side, 0.92f));
        doc.Entities.Add(SurfaceBand("Seal Q" + tag, stations, sections, -1.16f, -0.84f, band, 0.006f, Trim, side, 0.78f));
        doc.Entities.Add(SurfaceBand("Glass Q" + tag, stations, sections, -1.13f, -0.87f, band, 0.009f, Glass, side, 0.68f));
    }

    static void AddPillars(CadDocument doc, float[] stations, Vector3[][] sections)
    {
        foreach (var side in new[] { 1f, -1f })
        {
            int[] band = side > 0 ? [8, 9, 10, 11] : [18, 17, 16, 15];
            var tag = side > 0 ? "L" : "R";
            doc.Entities.Add(SurfaceBand("A " + tag, stations, sections, 0.42f, 0.58f, band, 0.010f, Paint, side));
            doc.Entities.Add(SurfaceBand("B " + tag, stations, sections, -0.18f, -0.02f, band, 0.010f, Paint, side));
            doc.Entities.Add(SurfaceBand("C " + tag, stations, sections, -0.86f, -0.72f, band, 0.010f, Paint, side));
        }
    }

    static CadEntity SurfaceBand(
        string name,
        float[] stations,
        Vector3[][] sections,
        float z0,
        float z1,
        int[] indices,
        float offset,
        float[] color,
        float side,
        float height = 1f)
    {
        var verts = new List<Vector3>();
        var rows = new List<int>();
        var cols = indices.Length;
        for (var s = 0; s < stations.Length; s++)
        {
            if (stations[s] < z0 - 1e-4f || stations[s] > z1 + 1e-4f)
                continue;
            rows.Add(verts.Count);
            for (var c = 0; c < cols; c++)
            {
                var p = sections[s][indices[c]];
                if (height < 0.999f && c > 0)
                    p = Vector3.Lerp(sections[s][indices[0]], p, height);
                verts.Add(Offset(p, offset, side));
            }
        }

        var inds = new List<int>();
        var outward = side == 0f
            ? new Vector3(0f, 0.55f, z1 > 0f ? 0.8f : -0.8f)
            : new Vector3(side, 0.12f, 0f);
        for (var r = 0; r < rows.Count - 1; r++)
        {
            for (var c = 0; c < cols - 1; c++)
            {
                var a = rows[r] + c;
                var b = rows[r] + c + 1;
                var d = rows[r + 1] + c;
                var e = rows[r + 1] + c + 1;
                AddTriOut(inds, verts, a, d, b, outward);
                AddTriOut(inds, verts, b, d, e, outward);
            }
        }

        return Mesh(name, verts, inds, color);
    }

    static Vector3 Offset(Vector3 p, float offset, float side)
    {
        if (side != 0f)
            return p + new Vector3(MathF.Sign(side) * MathF.Abs(offset), 0.002f, 0f);
        var n = Vector3.Normalize(new Vector3(p.X * 0.18f, 0.72f, p.Z >= 0f ? 0.58f : -0.58f));
        return p + n * MathF.Abs(offset);
    }

    static void AddFascia(CadDocument doc, Vector3[][] sections, float[] stations)
    {
        doc.Entities.Add(Lamp("Headlamp L", 0.20f, 0.54f, 0.500f, 0.612f, LampClear, 1f, false));
        doc.Entities.Add(Lamp("Headlamp R", -0.54f, -0.20f, 0.500f, 0.612f, LampClear, -1f, false));
        doc.Entities.Add(Lamp("Indicator L", 0.54f, 0.70f, 0.500f, 0.604f, Amber, 1f, false));
        doc.Entities.Add(Lamp("Indicator R", -0.70f, -0.54f, 0.500f, 0.604f, Amber, -1f, false));
        doc.Entities.Add(Grille());
        doc.Entities.Add(Lamp("Tail L", 0.22f, 0.74f, 0.68f, 0.86f, LampRed, 1f, true));
        doc.Entities.Add(Lamp("Tail R", -0.74f, -0.22f, 0.68f, 0.86f, LampRed, -1f, true));
        doc.Entities.Add(Lamp("Tail amber L", 0.22f, 0.40f, 0.68f, 0.86f, Amber, 1f, true));
        doc.Entities.Add(Lamp("Tail amber R", -0.40f, -0.22f, 0.68f, 0.86f, Amber, -1f, true));
        doc.Entities.Add(Bumper("Bumper F", stations, sections, 1.82f, Nose + 0.020f, 0.300f, 0.470f, Paint, 1f));
        doc.Entities.Add(Bumper("Valance F", stations, sections, 1.86f, Nose + 0.014f, 0.268f, 0.318f, Valance, 1f));
        doc.Entities.Add(Bumper("Bumper R", stations, sections, Tail - 0.020f, -2.12f, 0.300f, 0.470f, Paint, -1f));
        doc.Entities.Add(Bumper("Valance R", stations, sections, Tail - 0.014f, -2.16f, 0.268f, 0.318f, Valance, -1f));
        doc.Entities.Add(Box("Plate F", new Vector3(0f, 0.392f, Nose + 0.052f), new Vector3(0.16f, 0.048f, 0.004f), Chrome));
        doc.Entities.Add(Box("Plate R", new Vector3(0f, 0.58f, Tail - 0.052f), new Vector3(0.17f, 0.050f, 0.004f), Chrome));
        doc.Entities.Add(Box("Badge F", new Vector3(0f, 0.560f, Nose + 0.018f), new Vector3(0.028f, 0.016f, 0.003f), Chrome));
    }

    static CadEntity Lamp(string name, float x0, float x1, float y0, float y1, float[] color, float side, bool rear)
    {
        var proud = rear ? -0.006f : 0.006f;
        float Face(float x, float y) => SurfaceZ(x, y, rear) + proud;
        var half = Sample(rear ? Tail + 0.06f : Nose - 0.06f, MaxWidthKeys);
        var xWrap = MathF.Sign(side) * (half + 0.003f);
        var zSide = rear ? Tail + 0.16f : Nose - 0.16f;
        var verts = new List<Vector3>
        {
            new(x0, y0, Face(x0, y0)),
            new(x1, y0, Face(x1, y0)),
            new(x1, y1, Face(x1, y1)),
            new(x0, y1, Face(x0, y1)),
            new(xWrap, y0, zSide),
            new(xWrap, y1, zSide),
        };
        var inds = new List<int>();
        var front = rear ? -Vector3.UnitZ : Vector3.UnitZ;
        AddTriOut(inds, verts, 0, 1, 2, front);
        AddTriOut(inds, verts, 0, 2, 3, front);
        var outer = side >= 0f ? 1 : 0;
        var wrapOut = new Vector3(side, 0.05f, rear ? -0.25f : 0.25f);
        AddTriOut(inds, verts, outer, 4, 5, wrapOut);
        AddTriOut(inds, verts, outer, 5, outer + 3, wrapOut);
        return Mesh(name, verts, inds, color);
    }

    static CadEntity Grille()
    {
        var verts = new List<Vector3>();
        var inds = new List<int>();
        void Slat(float y0, float y1)
        {
            var z = SurfaceZ(0f, (y0 + y1) * 0.5f, false) + 0.008f;
            var baseIndex = verts.Count;
            verts.Add(new Vector3(-0.22f, y0, z));
            verts.Add(new Vector3(0.22f, y0, z));
            verts.Add(new Vector3(0.22f, y1, z));
            verts.Add(new Vector3(-0.22f, y1, z));
            AddTriOut(inds, verts, baseIndex, baseIndex + 1, baseIndex + 2, Vector3.UnitZ);
            AddTriOut(inds, verts, baseIndex, baseIndex + 2, baseIndex + 3, Vector3.UnitZ);
        }

        Slat(0.512f, 0.608f);
        var grille = Mesh("Grille", verts, inds, Dark);
        for (var i = 0; i < 4; i++)
        {
            var y = 0.526f + i * 0.018f;
            var z = SurfaceZ(0f, y, false) + 0.011f;
            var slat = Box("Slat", new Vector3(0f, y, z), new Vector3(0.20f, 0.003f, 0.002f), Dark);
            grille.MeshVertices!.AddRange(slat.MeshVertices!);
            var offset = grille.MeshVertices.Count - slat.MeshVertices!.Count;
            foreach (var idx in slat.MeshIndices!)
                grille.MeshIndices!.Add(idx + offset);
        }

        return grille;
    }

    static float SurfaceZ(float x, float y, bool rear)
    {
        var z = rear ? Tail : Nose;
        var half = Sample(z, MaxWidthKeys);
        var across = MathF.Min(1f, MathF.Abs(x) / MathF.Max(half, 0.2f));
        var bulge = (1f - across * across) * (rear ? 0.028f : 0.038f);
        return z + (rear ? -bulge : bulge);
    }

    static CadEntity Bumper(string name, float[] stations, Vector3[][] sections, float z0, float z1, float y0, float y1, float[] color, float sign)
    {
        var verts = new List<Vector3>();
        var rows = new List<int>();
        var lo = MathF.Min(z0, z1);
        var hi = MathF.Max(z0, z1);
        for (var s = 0; s < stations.Length; s++)
        {
            if (stations[s] < lo - 1e-4f || stations[s] > hi + 1e-4f)
                continue;
            var half = SectionHalfAt(sections[s], (y0 + y1) * 0.5f) * 0.978f;
            rows.Add(verts.Count);
            const int slices = 10;
            for (var i = 0; i <= slices; i++)
            {
                var t = i / (float)slices;
                var x = -half + 2f * half * t;
                var across = MathF.Abs(x) / MathF.Max(half, 0.2f);
                var corner = MathF.Max(0f, (across - 0.72f) / 0.28f);
                var z = stations[s] + sign * (0.046f + 0.036f * (1f - across * across) - 0.028f * corner * corner);
                verts.Add(new Vector3(x, y0, z));
                verts.Add(new Vector3(x, y1, z));
            }
        }

        var inds = new List<int>();
        const int cols = 11;
        for (var r = 0; r < rows.Count - 1; r++)
        {
            for (var c = 0; c < cols - 1; c++)
            {
                var a0 = rows[r] + c * 2;
                var b0 = rows[r] + (c + 1) * 2;
                var d0 = rows[r + 1] + c * 2;
                var e0 = rows[r + 1] + (c + 1) * 2;
                AddTriOut(inds, verts, a0 + 1, d0 + 1, b0 + 1, Vector3.UnitY);
                AddTriOut(inds, verts, b0 + 1, d0 + 1, e0 + 1, Vector3.UnitY);
                AddTriOut(inds, verts, a0, b0, d0, -Vector3.UnitY);
                AddTriOut(inds, verts, b0, e0, d0, -Vector3.UnitY);
            }
        }

        if (rows.Count >= 2)
        {
            var outer = sign > 0f ? rows[^1] : rows[0];
            var inner = sign > 0f ? rows[0] : rows[^1];
            AddBumperBand(inds, verts, outer, cols, new Vector3(0f, 0f, sign));
            AddBumperBand(inds, verts, inner, cols, new Vector3(0f, 0f, -sign));
            AddBumperCap(inds, verts, rows, 0, -Vector3.UnitX);
            AddBumperCap(inds, verts, rows, cols - 1, Vector3.UnitX);
        }

        return Mesh(name, verts, inds, color);
    }

    static float SectionHalfAt(Vector3[] section, float y)
    {
        var half = 0f;
        for (var i = 0; i < section.Length; i++)
        {
            var a = section[i];
            var b = section[(i + 1) % section.Length];
            if ((a.Y - y) * (b.Y - y) > 0f)
                continue;
            var dy = b.Y - a.Y;
            var t = MathF.Abs(dy) < 1e-6f ? 0f : (y - a.Y) / dy;
            half = MathF.Max(half, MathF.Abs(a.X + (b.X - a.X) * t));
        }

        return half;
    }

    static void AddBumperBand(List<int> inds, List<Vector3> verts, int row, int cols, Vector3 outward)
    {
        for (var c = 0; c < cols - 1; c++)
        {
            var a = row + c * 2;
            var b = row + (c + 1) * 2;
            AddTriOut(inds, verts, a, b, a + 1, outward);
            AddTriOut(inds, verts, a + 1, b, b + 1, outward);
        }
    }

    static void AddBumperCap(List<int> inds, List<Vector3> verts, List<int> rows, int col, Vector3 outward)
    {
        for (var r = 0; r < rows.Count - 1; r++)
        {
            var a = rows[r] + col * 2;
            var d = rows[r + 1] + col * 2;
            AddTriOut(inds, verts, a, d, a + 1, outward);
            AddTriOut(inds, verts, a + 1, d, d + 1, outward);
        }
    }

    static void AddWheel(CadDocument doc, float z, float x)
    {
        doc.Entities.Add(Tire(new Vector3(x, WheelRadius, z)));
        var outboard = x >= 0f ? 1f : -1f;
        var face = x + outboard * (TireWidth * 0.5f + 0.002f);
        doc.Entities.Add(Disk("Cover", new Vector3(face, WheelRadius, z), 0.168f, outboard, Cover, 28));
        doc.Entities.Add(Disk("Cover ring", new Vector3(face + outboard * 0.002f, WheelRadius, z), 0.142f, outboard, Chrome, 28));
        doc.Entities.Add(Disk("Hub", new Vector3(face + outboard * 0.004f, WheelRadius, z), 0.040f, outboard, Dark, 16));
    }

    static CadEntity Tire(Vector3 center)
    {
        const int slices = 32;
        var verts = new List<Vector3>();
        var inds = new List<int>();
        float[] radii = [0.162f, 0.245f, 0.290f, 0.298f, 0.298f, 0.290f, 0.245f, 0.162f];
        float[] xs = [-0.068f, -0.086f, -0.092f, -0.068f, 0.068f, 0.092f, 0.086f, 0.068f];
        for (var r = 0; r < radii.Length; r++)
        {
            for (var i = 0; i < slices; i++)
            {
                var a = i / (float)slices * MathF.PI * 2f;
                verts.Add(center + new Vector3(xs[r], MathF.Cos(a) * radii[r], MathF.Sin(a) * radii[r]));
            }
        }

        for (var r = 0; r < radii.Length - 1; r++)
        {
            for (var i = 0; i < slices; i++)
            {
                var i0 = r * slices + i;
                var i1 = r * slices + (i + 1) % slices;
                var j0 = (r + 1) * slices + i;
                var j1 = (r + 1) * slices + (i + 1) % slices;
                AddTri(inds, verts, i0, j0, i1, center);
                AddTri(inds, verts, i1, j0, j1, center);
            }
        }

        return Mesh("Tire", verts, inds, Rubber);
    }

    static CadEntity Disk(string name, Vector3 center, float radius, float outboard, float[] color, int slices)
    {
        var verts = new List<Vector3> { center };
        var inds = new List<int>();
        for (var i = 0; i < slices; i++)
        {
            var a = i / (float)slices * MathF.PI * 2f;
            verts.Add(center + new Vector3(0f, MathF.Cos(a) * radius, MathF.Sin(a) * radius));
        }

        for (var i = 0; i < slices; i++)
        {
            var a = 1 + i;
            var b = 1 + (i + 1) % slices;
            if (outboard >= 0f)
            {
                inds.Add(0);
                inds.Add(a);
                inds.Add(b);
            }
            else
            {
                inds.Add(0);
                inds.Add(b);
                inds.Add(a);
            }
        }

        return Mesh(name, verts, inds, color);
    }

    static CadEntity Mirror(float x) =>
        Box("Mirror", new Vector3(x, 0.98f, 0.46f), new Vector3(0.055f, 0.032f, 0.070f), Trim);

    static CadEntity Strip(float x) =>
        Box("Rubbing strip", new Vector3(x, 0.56f, -0.10f), new Vector3(0.006f, 0.009f, 1.22f), Chrome);

    static CadEntity Box(string name, Vector3 center, Vector3 half, float[] color)
    {
        Vector3[] corners =
        [
            center + new Vector3(-half.X, -half.Y, -half.Z),
            center + new Vector3(half.X, -half.Y, -half.Z),
            center + new Vector3(half.X, half.Y, -half.Z),
            center + new Vector3(-half.X, half.Y, -half.Z),
            center + new Vector3(-half.X, -half.Y, half.Z),
            center + new Vector3(half.X, -half.Y, half.Z),
            center + new Vector3(half.X, half.Y, half.Z),
            center + new Vector3(-half.X, half.Y, half.Z),
        ];
        return BoxFromCorners(name, corners, color);
    }

    static CadEntity BoxFromCorners(string name, Vector3[] corners, float[] color)
    {
        int[] inds =
        [
            0, 2, 1, 0, 3, 2,
            4, 5, 6, 4, 6, 7,
            0, 5, 4, 0, 1, 5,
            2, 7, 6, 2, 3, 7,
            0, 7, 3, 0, 4, 7,
            1, 6, 5, 1, 2, 6,
        ];
        return Mesh(name, corners.ToList(), inds.ToList(), color);
    }

    static void Cap(List<int> inds, List<Vector3> verts, Vector3[] section, int offset, Vector3 outward)
    {
        var hub = verts.Count;
        var hubPoint = Vector3.Zero;
        foreach (var p in section)
            hubPoint += p;
        hubPoint /= section.Length;
        verts.Add(hubPoint);
        for (var i = 0; i < section.Length; i++)
        {
            var a = offset + i;
            var b = offset + (i + 1) % section.Length;
            var n = Vector3.Cross(verts[b] - verts[a], hubPoint - verts[a]);
            if (Vector3.Dot(n, outward) >= 0f)
            {
                inds.Add(a);
                inds.Add(b);
                inds.Add(hub);
            }
            else
            {
                inds.Add(a);
                inds.Add(hub);
                inds.Add(b);
            }
        }
    }

    static void AddTri(List<int> inds, List<Vector3> verts, int a, int b, int c, Vector3 center)
    {
        var normal = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
        var mid = (verts[a] + verts[b] + verts[c]) / 3f;
        if (Vector3.Dot(normal, mid - center) < 0f)
            (b, c) = (c, b);
        inds.Add(a);
        inds.Add(b);
        inds.Add(c);
    }

    static void AddTriOut(List<int> inds, List<Vector3> verts, int a, int b, int c, Vector3 outward)
    {
        var normal = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
        if (Vector3.Dot(normal, outward) < 0f)
            (b, c) = (c, b);
        inds.Add(a);
        inds.Add(b);
        inds.Add(c);
    }

    static CadEntity Mesh(string name, List<Vector3> verts, List<int> inds, float[] color) => new()
    {
        Name = name,
        Kind = "mesh",
        Color = color,
        MeshVertices = verts.Select(v => new[] { v.X, v.Y, v.Z }).ToList(),
        MeshIndices = inds,
    };

    static float Smooth(float z, float start, float end)
    {
        if (z <= start)
            return 0f;
        if (z >= end)
            return 1f;
        var t = (z - start) / (end - start);
        return t * t * (3f - 2f * t);
    }

    static float Sample(float z, (float Z, float V)[] keys)
    {
        if (z <= keys[0].Z)
            return keys[0].V;
        if (z >= keys[^1].Z)
            return keys[^1].V;
        for (var i = 0; i < keys.Length - 1; i++)
        {
            if (z > keys[i + 1].Z)
                continue;
            var span = keys[i + 1].Z - keys[i].Z;
            var t = span <= 1e-5f ? 0f : (z - keys[i].Z) / span;
            t = t * t * (3f - 2f * t);
            return keys[i].V + (keys[i + 1].V - keys[i].V) * t;
        }

        return keys[^1].V;
    }

    static readonly (float Z, float V)[] BottomKeys =
    [
        (Tail, 0.318f), (-2.22f, 0.205f), (-1.72f, 0.162f), (-0.20f, 0.152f),
        (0.80f, 0.154f), (1.70f, 0.168f), (1.98f, 0.210f), (Nose, 0.305f),
    ];

    static readonly (float Z, float V)[] BeltKeys =
    [
        (Tail, 0.888f), (-2.22f, 0.918f), (-1.78f, 0.948f), (-1.42f, 0.952f),
        (-1.05f, 0.948f), (-0.10f, 0.952f), (0.55f, 0.938f), (0.92f, 0.908f),
        (1.22f, 0.848f), (1.58f, 0.792f), (1.88f, 0.718f), (Nose, 0.628f),
    ];

    static readonly (float Z, float V)[] RoofKeys =
    [
        (Tail, 0.888f), (-2.22f, 0.918f), (-1.78f, 0.948f), (-1.48f, 0.958f),
        (-1.28f, 1.08f), (-1.08f, 1.26f), (-0.90f, 1.372f), (-0.48f, 1.405f),
        (0.02f, 1.407f), (0.28f, 1.358f), (0.52f, 1.205f), (0.74f, 1.045f),
        (0.92f, 0.908f), (1.22f, 0.848f), (1.58f, 0.792f), (1.88f, 0.718f),
        (Nose, 0.628f),
    ];

    static readonly (float Z, float V)[] SillKeys =
    [
        (Tail, 0.70f), (-2.16f, 0.80f), (-1.20f, 0.812f), (0.40f, 0.812f),
        (1.42f, 0.800f), (1.92f, 0.74f), (Nose, 0.68f),
    ];

    static readonly (float Z, float V)[] MaxWidthKeys =
    [
        (Tail, 0.78f), (-2.18f, 0.832f), (-1.40f, 0.849f), (0.30f, 0.849f),
        (1.28f, 0.842f), (1.82f, 0.82f), (Nose, 0.78f),
    ];

    static readonly (float Z, float V)[] BeltWidthKeys =
    [
        (Tail, 0.76f), (-2.16f, 0.818f), (-1.40f, 0.832f), (0.30f, 0.834f),
        (1.22f, 0.826f), (1.86f, 0.79f), (Nose, 0.745f),
    ];

    static readonly (float Z, float V)[] RoofWidthKeys =
    [
        (Tail, 0.70f), (-1.78f, 0.78f), (-1.42f, 0.76f), (-1.10f, 0.648f),
        (-0.40f, 0.658f), (0.22f, 0.648f), (0.70f, 0.62f), (0.92f, 0.78f),
        (1.40f, 0.80f), (1.86f, 0.76f), (Nose, 0.72f),
    ];
}
