using System.Numerics;
using Novolis.Math.Geometry;

namespace Novolis.Cad.SceneBridge;

/// <summary>Clips tessellated solids to a horizontal cutting plane and caps the cut.</summary>
public static class CadMeshSectionClip
{
    public static EditableMesh ClipBelow(EditableMesh mesh, float clipY)
    {
        var clipped = new EditableMesh();
        var cuts = new List<(Vector3 A, Vector3 B)>();
        for (var i = 0; i + 2 < mesh.Indices.Count; i += 3)
        {
            ClipTriangle(
                mesh.Vertices[mesh.Indices[i]],
                mesh.Vertices[mesh.Indices[i + 1]],
                mesh.Vertices[mesh.Indices[i + 2]],
                clipY,
                clipped,
                cuts);
        }

        var loops = Stitch(cuts);
        foreach (var loop in loops)
        {
            if (IsHole(loop, loops))
                continue;
            Cap(clipped, loop, loops.Where(other => IsHoleOf(other, loop)).ToList());
        }

        return clipped;
    }

    public static bool Crosses(EditableMesh mesh, float clipY)
    {
        var below = false;
        var above = false;
        foreach (var vertex in mesh.Vertices)
        {
            if (vertex.Y < clipY - 1e-5f)
                below = true;
            else if (vertex.Y > clipY + 1e-5f)
                above = true;
            if (below && above)
                return true;
        }

        return false;
    }

    private static void ClipTriangle(
        Vector3 a,
        Vector3 b,
        Vector3 c,
        float clipY,
        EditableMesh mesh,
        List<(Vector3 A, Vector3 B)> cuts)
    {
        var input = new[] { a, b, c };
        var output = new List<Vector3>(4);
        for (var i = 0; i < 3; i++)
        {
            var current = input[i];
            var next = input[(i + 1) % 3];
            var currentBelow = current.Y <= clipY + 1e-5f;
            var nextBelow = next.Y <= clipY + 1e-5f;
            if (currentBelow)
                output.Add(current);
            if (currentBelow != nextBelow)
                output.Add(Intersect(current, next, clipY));
        }

        if (output.Count < 3)
            return;

        AddCut(output, clipY, cuts);
        var origin = mesh.Vertices.Count;
        foreach (var point in output)
            mesh.AddVertex(point);
        for (var i = 1; i + 1 < output.Count; i++)
            mesh.AddTriangle(origin, origin + i, origin + i + 1);
    }

    private static Vector3 Intersect(Vector3 a, Vector3 b, float clipY)
    {
        var dy = b.Y - a.Y;
        var t = System.Math.Abs(dy) < 1e-8f ? 0f : (clipY - a.Y) / dy;
        return Vector3.Lerp(a, b, t);
    }

    private static void AddCut(List<Vector3> polygon, float clipY, List<(Vector3 A, Vector3 B)> cuts)
    {
        var onPlane = polygon.Where(point => System.Math.Abs(point.Y - clipY) <= 1e-4f).ToList();
        if (onPlane.Count < 2)
            return;
        cuts.Add((onPlane[0], onPlane[1]));
    }

    private static List<List<Vector3>> Stitch(List<(Vector3 A, Vector3 B)> cuts)
    {
        var unused = new List<(Vector3 A, Vector3 B)>(cuts);
        var loops = new List<List<Vector3>>();
        while (unused.Count > 0)
        {
            var edge = unused[0];
            unused.RemoveAt(0);
            var loop = new List<Vector3> { edge.A, edge.B };
            var grew = true;
            while (grew)
            {
                grew = Grow(loop, unused);
            }

            if (loop.Count >= 3 && Close(loop[0], loop[^1]))
                loop.RemoveAt(loop.Count - 1);
            if (loop.Count >= 3)
                loops.Add(loop);
        }

        return loops;
    }

    private static bool Grow(List<Vector3> loop, List<(Vector3 A, Vector3 B)> unused)
    {
        for (var i = 0; i < unused.Count; i++)
        {
            var edge = unused[i];
            if (Close(loop[^1], edge.A))
            {
                loop.Add(edge.B);
                unused.RemoveAt(i);
                return true;
            }

            if (Close(loop[^1], edge.B))
            {
                loop.Add(edge.A);
                unused.RemoveAt(i);
                return true;
            }

            if (Close(loop[0], edge.A))
            {
                loop.Insert(0, edge.B);
                unused.RemoveAt(i);
                return true;
            }

            if (Close(loop[0], edge.B))
            {
                loop.Insert(0, edge.A);
                unused.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    private static bool IsHole(List<Vector3> loop, List<List<Vector3>> loops) =>
        loops.Any(other => IsHoleOf(loop, other));

    private static bool IsHoleOf(List<Vector3> hole, List<Vector3> outer)
    {
        if (ReferenceEquals(hole, outer) || hole.Count < 3 || outer.Count < 3)
            return false;
        return ContainsXz(outer, Centroid(hole)) && AreaXz(outer) > AreaXz(hole);
    }

    private static Vector3 Centroid(List<Vector3> loop)
    {
        var centroid = Vector3.Zero;
        foreach (var point in loop)
            centroid += point;
        return centroid / loop.Count;
    }

    private static bool ContainsXz(List<Vector3> loop, Vector3 point)
    {
        var inside = false;
        for (int i = 0, j = loop.Count - 1; i < loop.Count; j = i++)
        {
            var a = loop[i];
            var b = loop[j];
            var crosses = a.Z > point.Z != b.Z > point.Z
                && point.X < (b.X - a.X) * (point.Z - a.Z) / ((b.Z - a.Z) + 1e-12f) + a.X;
            if (crosses)
                inside = !inside;
        }

        return inside;
    }

    private static float AreaXz(List<Vector3> loop)
    {
        var area = 0f;
        for (var i = 0; i < loop.Count; i++)
        {
            var a = loop[i];
            var b = loop[(i + 1) % loop.Count];
            area += a.X * b.Z - b.X * a.Z;
        }

        return System.Math.Abs(area) * 0.5f;
    }

    private static void Cap(EditableMesh mesh, List<Vector3> loop, List<List<Vector3>> holes)
    {
        if (holes.Count == 0)
        {
            Fan(mesh, loop);
            return;
        }

        var polygon = Oriented(loop, counterClockwise: true);
        foreach (var hole in holes)
            Bridge(polygon, Oriented(hole, counterClockwise: false));
        EarClip(mesh, polygon);
    }

    private static void Fan(EditableMesh mesh, List<Vector3> loop)
    {
        var origin = mesh.Vertices.Count;
        mesh.AddVertex(Centroid(loop));
        foreach (var point in loop)
            mesh.AddVertex(point);
        for (var i = 0; i < loop.Count; i++)
        {
            var next = (i + 1) % loop.Count;
            mesh.AddTriangle(origin, origin + 1 + next, origin + 1 + i);
        }
    }

    private static List<Vector3> Oriented(List<Vector3> loop, bool counterClockwise)
    {
        var copy = new List<Vector3>(loop);
        var area = 0f;
        for (var i = 0; i < copy.Count; i++)
        {
            var a = copy[i];
            var b = copy[(i + 1) % copy.Count];
            area += a.X * b.Z - b.X * a.Z;
        }

        if (counterClockwise == area < 0f)
            copy.Reverse();
        return copy;
    }

    private static void Bridge(List<Vector3> outer, List<Vector3> hole)
    {
        var bestOuter = 0;
        var bestHole = 0;
        var best = float.PositiveInfinity;
        for (var i = 0; i < outer.Count; i++)
        {
            for (var j = 0; j < hole.Count; j++)
            {
                var distance = Vector3.DistanceSquared(outer[i], hole[j]);
                if (distance >= best)
                    continue;
                best = distance;
                bestOuter = i;
                bestHole = j;
            }
        }

        var insert = new List<Vector3> { outer[bestOuter] };
        for (var i = 0; i <= hole.Count; i++)
            insert.Add(hole[(bestHole + i) % hole.Count]);
        outer.InsertRange(bestOuter + 1, insert);
    }

    private static void EarClip(EditableMesh mesh, List<Vector3> polygon)
    {
        var ring = new List<Vector3>(polygon);
        var guard = 0;
        while (ring.Count >= 3 && guard++ < 4096)
        {
            var clipped = false;
            for (var i = 0; i < ring.Count; i++)
            {
                if (!TryEar(mesh, ring, i))
                    continue;
                ring.RemoveAt(i);
                clipped = true;
                break;
            }

            if (!clipped)
                break;
        }
    }

    private static bool TryEar(EditableMesh mesh, List<Vector3> ring, int i)
    {
        var prev = ring[(i - 1 + ring.Count) % ring.Count];
        var current = ring[i];
        var next = ring[(i + 1) % ring.Count];
        if (CrossXz(prev, current, next) <= 1e-10f)
            return false;
        for (var j = 0; j < ring.Count; j++)
        {
            if (j == i || j == (i - 1 + ring.Count) % ring.Count || j == (i + 1) % ring.Count)
                continue;
            if (InsideTriangle(ring[j], prev, current, next))
                return false;
        }

        var origin = mesh.Vertices.Count;
        mesh.AddVertex(prev);
        mesh.AddVertex(current);
        mesh.AddVertex(next);
        mesh.AddTriangle(origin, origin + 1, origin + 2);
        return true;
    }

    private static float CrossXz(Vector3 a, Vector3 b, Vector3 c) =>
        (b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X);

    private static bool InsideTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var c1 = CrossXz(a, b, p);
        var c2 = CrossXz(b, c, p);
        var c3 = CrossXz(c, a, p);
        return c1 >= -1e-8f && c2 >= -1e-8f && c3 >= -1e-8f
            || c1 <= 1e-8f && c2 <= 1e-8f && c3 <= 1e-8f;
    }

    private static bool Close(Vector3 a, Vector3 b) =>
        Vector3.DistanceSquared(a, b) <= 1e-8f;
}
