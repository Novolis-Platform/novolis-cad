using Novolis.Cad.Primitives;
using M = System.Math;

namespace Novolis.Cad.Query;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<MeshRelation>))]
public enum MeshRelation { Clear, Point, Edge, Face, Penetration, Duplicate, Unresolved }

/// <summary>Coordinates and lengths use the caller's common Cartesian frame and units.
/// Depth is minimum translation for convex solids only. Chord is local shared material along Axis.</summary>
public sealed record MeshFinding(MeshRelation Relation, string Evidence, double? Depth = null,
    double[]? Location = null, double[]? Axis = null, double? Chord = null, double? GapLowerBound = null);

public enum JointRequirement { FaceBearing, EdgeSeam, Clearance, NoInterference }
public enum JointStatus { Met, Violated, Unverified }

/// <summary>Reusable snapshot of a triangle boundary. All meshes must already share a coordinate system.</summary>
public sealed class MeshProbe
{
  private readonly record struct V(double X, double Y, double Z)
  {
    public static V operator +(V a, V b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static V operator -(V a, V b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static V operator *(V a, double k) => new(a.X * k, a.Y * k, a.Z * k);
    public double Dot(V b) => X * b.X + Y * b.Y + Z * b.Z;
    public V Cross(V b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
    public double Length => M.Sqrt(Dot(this));
    public V Unit => this * (1 / Length);
    public double[] Array => [X, Y, Z];
  }
  private readonly record struct Triangle(V A, V B, V C, V N);
  private readonly V[] points;
  private readonly Triangle[] faces;
  private readonly (V A, V B)[] edges;
  private readonly V center;
  private readonly bool closed, convex;
  private readonly HashSet<(int, int, int)> signature = [];
  private static readonly V[] Basis = [new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)];

  public static MeshProbe Box(float[] lo, float[] hi)
  {
    if (lo.Length != 3 || hi.Length != 3 || Enumerable.Range(0, 3).Any(i => hi[i] <= lo[i]))
      throw new ArgumentException("Expected positive box dimensions");
    var mesh = new CadMesh
    {
      Indices = [0,2,3,0,3,1,4,5,7,4,7,6,0,1,5,0,5,4,
            2,6,7,2,7,3,0,4,6,0,6,2,1,3,7,1,7,5]
    };
    for (int i = 0; i < 8; i++)
      mesh.Vertices.Add([(i % 2 == 0 ? lo : hi)[0], ((i & 2) == 0 ? lo : hi)[1], (i < 4 ? lo : hi)[2]]);
    return new(mesh);
  }

  /// <summary>Test both end planes of each index-connected span against the supplied supports.
  /// The span axis must be a Cartesian axis. Shared bounds or a point contact are insufficient.</summary>
  public static IEnumerable<(int Vertex, bool Start, bool End)> EndBearings(
      CadMesh mesh, IEnumerable<MeshProbe> supports, int axis, double tolerance = 1e-5)
  {
    if ((uint)axis > 2) throw new ArgumentOutOfRangeException(nameof(axis));
    if (!double.IsFinite(tolerance) || tolerance <= 0) throw new ArgumentOutOfRangeException(nameof(tolerance));
    if (mesh.Indices.Count == 0 || mesh.Indices.Count % 3 != 0 ||
        mesh.Indices.Any(i => (uint)i >= mesh.Vertices.Count))
      throw new ArgumentException("Expected indexed triangles", nameof(mesh));

    var candidates = supports.ToArray();
    var roots = Enumerable.Range(0, mesh.Vertices.Count).ToArray();
    int Find(int i)
    {
      while (roots[i] != i)
      {
        roots[i] = roots[roots[i]];
        i = roots[i];
      }
      return i;
    }
    var triangles = mesh.Indices.Chunk(3).ToArray();
    foreach (var t in triangles)
    {
      roots[Find(t[1])] = Find(t[0]);
      roots[Find(t[2])] = Find(t[0]);
    }
    foreach (var group in triangles.GroupBy(t => Find(t[0])))
    {
      var indices = group.SelectMany(t => t).ToList();
      var span = new MeshProbe(new CadMesh { Vertices = mesh.Vertices, Indices = indices });
      var contacts = candidates.Select(p => span.Compare(p, tolerance))
          .Where(hit => hit.Relation == MeshRelation.Face && hit.Location != null)
          .Select(hit => hit.Location![axis]).ToArray();
      bool Bears(float end) => contacts.Any(x => M.Abs(x - end) <= tolerance);
      yield return (group.Key, Bears(indices.Min(i => mesh.Vertices[i][axis])),
          Bears(indices.Max(i => mesh.Vertices[i][axis])));
    }
  }

  public MeshProbe(CadMesh mesh)
  {
    if (mesh.Indices.Count == 0 || mesh.Indices.Count % 3 != 0)
      throw new ArgumentException("Expected indexed triangles");
    V Read(int i)
    {
      if ((uint)i >= mesh.Vertices.Count || mesh.Vertices[i] is not { Length: >= 3 } p ||
          !float.IsFinite(p[0]) || !float.IsFinite(p[1]) || !float.IsFinite(p[2]))
        throw new ArgumentException("Invalid mesh vertex");
      return new(p[0], p[1], p[2]);
    }
    var raw = mesh.Indices.Select(Read).ToArray();
    points = raw.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ThenBy(p => p.Z).ToArray();
    center = points.Aggregate((a, b) => a + b) * (1d / points.Length);
    var ids = points.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => x.i);
    var incidence = new Dictionary<(int, int), int>();
    var triangles = new List<Triangle>();
    bool valid = true;
    for (int i = 0; i < raw.Length; i += 3)
    {
      var a = raw[i]; var b = raw[i + 1]; var c = raw[i + 2];
      int[] f = [ids[a], ids[b], ids[c]];
      Array.Sort(f);
      var normal = (b - a).Cross(c - a);
      if (normal.Length <= 1e-14 || !signature.Add((f[0], f[1], f[2]))) { valid = false; continue; }
      if (normal.Dot(center - a) > 0) normal = normal * (-1);
      triangles.Add(new(a, b, c, normal.Unit));
      foreach (var edge in new[] { (f[0], f[1]), (f[0], f[2]), (f[1], f[2]) })
        incidence[edge] = incidence.GetValueOrDefault(edge) + 1;
    }
    edges = incidence.Keys.Select(e => (points[e.Item1], points[e.Item2])).ToArray();
    faces = triangles.ToArray();
    closed = valid && faces.Length >= 4 && incidence.Values.All(n => n == 2) &&
        faces.Any(f => M.Abs(f.N.Dot(center - f.A)) > 1e-10);
    convex = closed && faces.All(f => points.All(p => f.N.Dot(p - f.A) <= 1e-9));
  }

  public static JointStatus CheckJoint(MeshFinding finding, JointRequirement required, double minimumGap = 0)
  {
    if (!double.IsFinite(minimumGap) || minimumGap < 0) throw new ArgumentOutOfRangeException(nameof(minimumGap));
    if (finding.Relation == MeshRelation.Unresolved) return JointStatus.Unverified;
    if (finding.Relation is MeshRelation.Penetration or MeshRelation.Duplicate) return JointStatus.Violated;
    if (required == JointRequirement.Clearance && finding.Relation == MeshRelation.Clear)
      return finding.GapLowerBound >= minimumGap ? JointStatus.Met : JointStatus.Unverified;
    bool met = required switch
    {
      JointRequirement.FaceBearing => finding.Relation == MeshRelation.Face,
      JointRequirement.EdgeSeam => finding.Relation == MeshRelation.Edge,
      JointRequirement.NoInterference => true,
      _ => false
    };
    return met ? JointStatus.Met : JointStatus.Violated;
  }

  private (double Lo, double Hi) Project(V axis)
  {
    double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
    foreach (var p in points) { double d = p.Dot(axis); lo = M.Min(lo, d); hi = M.Max(hi, d); }
    return (lo, hi);
  }

  // Clip every edge against the other convex body's supporting half spaces.
  private IEnumerable<V> Witnesses(MeshProbe other, double tolerance)
  {
    foreach (var (a, b) in edges)
    {
      double lo = 0, hi = 1;
      foreach (var face in other.faces)
      {
        double x = face.N.Dot(a - face.A), y = face.N.Dot(b - face.A);
        if (x > tolerance && y > tolerance) { lo = 2; break; }
        if (x > tolerance) lo = M.Max(lo, M.Min(1, x / (x - y)));
        if (y > tolerance) hi = M.Min(hi, M.Max(0, x / (x - y)));
        if (lo > hi) break;
      }
      if (lo <= hi) { yield return a + (b - a) * lo; yield return a + (b - a) * hi; }
    }
  }

  public MeshFinding Compare(MeshProbe other, double tolerance = 1e-5)
  {
    if (!double.IsFinite(tolerance) || tolerance <= 0) throw new ArgumentOutOfRangeException(nameof(tolerance));
    if (!closed || !other.closed) return new(MeshRelation.Unresolved, "Open, degenerate or non-manifold boundary");
    if (points.SequenceEqual(other.points) && (signature.SetEquals(other.signature) || convex && other.convex))
      return new(MeshRelation.Duplicate, "Coincident solid", Location: points[0].Array);
    bool bothConvex = convex && other.convex;
    IEnumerable<V> Axes()
    {
      foreach (var v in Basis) yield return v;
      foreach (var f in faces) yield return f.N;
      foreach (var f in other.faces) yield return f.N;
      if (!bothConvex) yield break;
      foreach (var (a, b) in edges)
        foreach (var (c, d) in other.edges)
        {
          var axis = (b - a).Unit.Cross((d - c).Unit);
          if (axis.Length > 1e-12) yield return axis.Unit;
        }
    }
    double depth = double.PositiveInfinity;
    V direction = default;
    foreach (var axis in Axes().Distinct())
    {
      var a = Project(axis); var b = other.Project(axis);
      double plus = a.Hi - b.Lo, minus = b.Hi - a.Lo;
      if (M.Min(plus, minus) < depth)
      {
        depth = M.Min(plus, minus);
        direction = plus <= minus ? axis : axis * (-1);
      }
      if (depth < -tolerance)
        return new(MeshRelation.Clear, "Separating plane", Axis: direction.Array, GapLowerBound: -depth);
    }
    if (!bothConvex)
    {
      if (depth <= tolerance && SupportContact(other, direction, tolerance) is { } contact) return contact;
      return ProbeChords(other, tolerance);
    }
    var hits = Witnesses(other, tolerance).Concat(other.Witnesses(this, tolerance)).ToArray();
    if (hits.Length == 0) return new(MeshRelation.Unresolved, "No stable contact witness");
    var location = hits.Aggregate((a, b) => a + b) * (1d / hits.Length);
    if (depth > tolerance)
      return new(MeshRelation.Penetration, "Convex minimum translation of second solid", depth, location.Array, direction.Array);
    var span = hits.Select(p => p - hits[0]).MaxBy(v => v.Length);
    var kind = span.Length <= tolerance ? MeshRelation.Point :
        hits.Any(p => (p - hits[0]).Cross(span.Unit).Length > tolerance) ? MeshRelation.Face : MeshRelation.Edge;
    return new(kind, "Convex contact within tolerance", Location: location.Array, Axis: direction.Array);
  }
  // Only use this test after proving a common supporting plane. Intersect
  // individual patches so that disconnected points cannot imply a bearing.
  private MeshFinding? SupportContact(MeshProbe other, V axis, double tolerance)
  {
    double top = Project(axis).Hi, bottom = other.Project(axis).Lo;
    bool OnPlane(Triangle f, double h) => M.Abs(f.A.Dot(axis) - h) <= tolerance &&
        M.Abs(f.B.Dot(axis) - h) <= tolerance && M.Abs(f.C.Dot(axis) - h) <= tolerance &&
        M.Abs(f.N.Dot(axis)) > 1 - 1e-10;
    var right = other.faces.Where(t => OnPlane(t, bottom)).ToArray();
    foreach (var a in faces.Where(t => OnPlane(t, top)))
      foreach (var b in right)
      {
        List<V> polygon = [a.A, a.B, a.C];
        var n = (b.B - b.A).Cross(b.C - b.A).Unit;
        foreach (var (u, v) in new[] { (b.A, b.B), (b.B, b.C), (b.C, b.A) })
        {
          if (polygon.Count == 0) break;
          var inward = n.Cross(v - u).Unit;
          var previous = polygon[^1];
          List<V> clipped = [];
          foreach (var current in polygon)
          {
            double x = (previous - u).Dot(inward), y = (current - u).Dot(inward);
            if ((x < 0) != (y < 0)) clipped.Add(previous + (current - previous) * (x / (x - y)));
            if (y >= 0) clipped.Add(current);
            previous = current;
          }
          polygon = clipped;
        }
        if (polygon.Count < 3) continue;
        var span = polygon.Select(p => p - polygon[0]).MaxBy(v => v.Length);
        if (span.Length <= tolerance || !polygon.Any(p => (p - polygon[0]).Cross(span.Unit).Length > tolerance)) continue;
        var point = polygon.Aggregate((u, v) => u + v) * (1d / polygon.Count);
        return new(MeshRelation.Face, "Overlapping support triangles", Location: point.Array, Axis: axis.Array);
      }
    return null;
  }


  // Intersect a whole line with the closed boundary. Reject grazing and
  // edge hits rather than guessing parity at a vertex or a triangulation seam.
  private List<double>? Crossings(V origin, V axis)
  {
    List<double> hits = [];
    foreach (var t in faces)
    {
      double denom = t.N.Dot(axis), distance = t.N.Dot(t.A - origin);
      if (M.Abs(denom) < 1e-12)
      {
        if (M.Abs(distance) < 1e-9) return null;
        continue;
      }
      double parameter = distance / denom;
      var p = origin + axis * parameter;
      var normal = (t.B - t.A).Cross(t.C - t.A).Unit;
      double u = normal.Dot((t.B - t.A).Unit.Cross(p - t.A));
      double v = normal.Dot((t.C - t.B).Unit.Cross(p - t.B));
      double w = normal.Dot((t.A - t.C).Unit.Cross(p - t.C));
      double margin = M.Min(u, M.Min(v, w));
      if (margin < -1e-9) continue;
      if (margin <= 1e-9) return null;
      hits.Add(parameter);
    }
    if (hits.Count % 2 != 0) return null;
    hits.Sort();
    return hits;
  }

  // For disconnected solids check a representative of every edge-connected
  // component in both directions. A nested shell cannot be skipped.
  private IEnumerable<V> Representatives()
  {
    var parents = points.ToDictionary(p => p, p => p);
    V Root(V v)
    {
      while (parents[v] != v) v = parents[v];
      return v;
    }
    foreach (var (a, b) in edges) parents[Root(a)] = Root(b);
    return points.Where(v => parents[v] == v);
  }

  private bool Outside(V point, double tolerance)
  {
    foreach (var axis in Basis.Append(new V(1, .763, .259).Unit))
    {
      var hits = Crossings(point, axis);
      if (hits == null || hits.Any(x => M.Abs(x) <= tolerance)) continue;
      return hits.Count(x => x > 0) % 2 == 0;
    }
    return false;
  }

  private static bool Apart(Triangle a, Triangle b, double tolerance)
  {
    bool Separates(V n)
    {
      double x = n.Dot(a.A), y = n.Dot(a.B), z = n.Dot(a.C);
      double u = n.Dot(b.A), v = n.Dot(b.B), w = n.Dot(b.C);
      return M.Max(x, M.Max(y, z)) + tolerance < M.Min(u, M.Min(v, w)) ||
             M.Max(u, M.Max(v, w)) + tolerance < M.Min(x, M.Min(y, z));
    }
    if (Separates(Basis[0]) || Separates(Basis[1]) || Separates(Basis[2]) ||
       Separates(a.N) || Separates(b.N)) return true;
    V[] left = [a.B - a.A, a.C - a.B, a.A - a.C], right = [b.B - b.A, b.C - b.B, b.A - b.C];
    foreach (var x in left)
    {
      if (Separates(a.N.Cross(x).Unit)) return true;
      foreach (var y in right)
      {
        var axis = x.Cross(y);
        if (axis.Length > 1e-14 && Separates(axis.Unit)) return true;
      }
    }
    return right.Any(y => Separates(b.N.Cross(y).Unit));
  }

  private bool Disjoint(MeshProbe other, double tolerance) =>
      faces.All(a => other.faces.All(b => Apart(a, b, tolerance))) &&
      Representatives().All(p => other.Outside(p, tolerance)) &&
      other.Representatives().All(p => Outside(p, tolerance));

  // Shorten the witness along a transverse axis when possible. In particular,
  // a long joint may have only a very thin band of common material.
  private MeshFinding Measure(MeshProbe other, V p, V direction, double length)
  {
    V midpoint = p;
    foreach (var axis in Basis)
    {
      var a = Crossings(p, axis); var b = other.Crossings(p, axis);
      if (a == null || b == null) continue;
      int i = a.FindIndex(x => x > 0), j = b.FindIndex(x => x > 0);
      if (i < 1 || j < 1 || i % 2 == 0 || j % 2 == 0) continue;
      double lo = M.Max(a[i - 1], b[j - 1]), hi = M.Min(a[i], b[j]);
      if (hi - lo >= length) continue;
      length = hi - lo;
      direction = axis;
      midpoint = p + axis * ((lo + hi) / 2);
    }
    return new(MeshRelation.Penetration, "Shared interior chord", Location: midpoint.Array,
        Axis: direction.Array, Chord: length);
  }

  private MeshFinding ProbeChords(MeshProbe other, double tolerance)
  {
    var range = Basis.Select(axis =>
    {
      var a = Project(axis); var b = other.Project(axis);
      return (Lo: M.Max(a.Lo, b.Lo), Hi: M.Min(a.Hi, b.Hi));
    }).ToArray();
    if (Disjoint(other, tolerance)) return new(MeshRelation.Clear, "Separated triangles and outside components", GapLowerBound: tolerance);
    if (range.Any(r => r.Hi - r.Lo <= tolerance)) return new(MeshRelation.Unresolved, "Possible nonconvex contact");
    MeshFinding? best = null;
    foreach (var axis in Basis)
      foreach (double fraction in new[] { .49913, .1437, .8537, .0331, .9661 })
      {
        double Coordinate(int k) => range[k].Lo + (range[k].Hi - range[k].Lo) * fraction;
        V origin = new(Coordinate(0), Coordinate(1), Coordinate(2));
        var left = Crossings(origin, axis);
        if (left == null || left.Count == 0) continue;
        var right = other.Crossings(origin, axis);
        if (right == null) continue;
        for (int i = 0; i < left.Count; i += 2)
          for (int j = 0; j < right.Count; j += 2)
          {
            double lo = M.Max(left[i], right[j]), hi = M.Min(left[i + 1], right[j + 1]);
            if (hi - lo <= tolerance || hi - lo <= (best?.Chord ?? 0)) continue;
            var midpoint = origin + axis * ((lo + hi) / 2);
            var witness = Measure(other, midpoint, axis, hi - lo);
            if (witness.Chord > tolerance && witness.Chord > (best?.Chord ?? 0)) best = witness;
          }
      }
    return best ?? new(MeshRelation.Unresolved, "Nonconvex pair without a shared interior witness");
  }
}
