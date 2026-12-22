using Novolis.Cad.Query;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Unit;

public sealed class MeshProbeTests
{
  private static MeshProbe Block(float x, float y = 0, float z = 0) =>
      MeshProbe.Box([x, y, z], [x + 1, y + 1, z + 1]);

  [Test]
  public async Task ContactDimensionControlsBearing()
  {
    var a = Block(0);
    var face = a.Compare(Block(1));
    var edge = a.Compare(Block(1, 1));
    await Assert.That(face.Relation).IsEqualTo(MeshRelation.Face);
    await Assert.That(edge.Relation).IsEqualTo(MeshRelation.Edge);
    await Assert.That(a.Compare(Block(1, 1, 1)).Relation).IsEqualTo(MeshRelation.Point);
    await Assert.That(MeshProbe.CheckJoint(face, JointRequirement.FaceBearing)).IsEqualTo(JointStatus.Met);
    await Assert.That(MeshProbe.CheckJoint(edge, JointRequirement.FaceBearing)).IsEqualTo(JointStatus.Violated);
    await Assert.That(MeshProbe.CheckJoint(edge, JointRequirement.EdgeSeam)).IsEqualTo(JointStatus.Met);
    await Assert.That(a.Compare(Block(1.000001f)).Relation).IsEqualTo(MeshRelation.Face);
    await Assert.That(a.Compare(Block(.999f)).Relation).IsEqualTo(MeshRelation.Penetration);
  }

  [Test]
  public async Task GapAndContainment()
  {
    var a = Block(0);
    var gap = a.Compare(Block(1.25f));
    await Assert.That(gap.Relation).IsEqualTo(MeshRelation.Clear);
    await Assert.That(MeshProbe.CheckJoint(gap, JointRequirement.Clearance, .2)).IsEqualTo(JointStatus.Met);
    await Assert.That(MeshProbe.CheckJoint(gap, JointRequirement.Clearance, .3)).IsEqualTo(JointStatus.Unverified);
    var inside = MeshProbe.Box([.25f, .25f, .25f], [.75f, .75f, .75f]);
    await Assert.That(a.Compare(inside).Depth!.Value).IsEqualTo(.75);
    await Assert.That(inside.Compare(a).Depth!.Value).IsEqualTo(.75);
    var hit = a.Compare(Block(.875f));
    await Assert.That(hit.Depth!.Value).IsEqualTo(.125);
    await Assert.That(hit.Axis![0]).IsEqualTo(1d);
    await Assert.That(hit.Location![0] >= .875 && hit.Location[0] <= 1).IsTrue();
  }

  [Test]
  public async Task ObliqueDepthAndContainmentWitness()
  {
    var tetra = new MeshProbe(Tetrahedron());
    var cut = tetra.Compare(Block(.25f, .25f, .25f));
    await Assert.That(cut.Depth!.Value).IsEqualTo(.25 / System.Math.Sqrt(3)).Within(1e-9);
    var corner = MeshProbe.Box([.01f, .01f, .01f], [.05f, .05f, .05f]);
    await Assert.That(tetra.Compare(corner).Relation).IsEqualTo(MeshRelation.Penetration);
    var invalid = Tetrahedron();
    invalid.Indices.AddRange([0, 1, 2]);
    await Assert.That(tetra.Compare(new MeshProbe(invalid)).Relation).IsEqualTo(MeshRelation.Unresolved);
  }

  private static CadMesh Tetrahedron() => new()
  {
    Vertices = [[0, 0, 0], [1, 0, 0], [0, 1, 0], [0, 0, 1]],
    Indices = [0, 1, 2, 0, 3, 1, 0, 2, 3, 1, 3, 2]
  };

  [Test]
  public async Task ObliqueSeparationDuplicateAndOpenBoundary()
  {
    var mesh = Tetrahedron();
    var a = new MeshProbe(mesh);
    await Assert.That(a.Compare(Block(.4f, .4f, .4f)).Relation).IsEqualTo(MeshRelation.Clear);
    mesh.Indices.Reverse();
    await Assert.That(a.Compare(new MeshProbe(mesh)).Relation).IsEqualTo(MeshRelation.Duplicate);
    mesh.Indices.RemoveRange(0, 3);
    var open = a.Compare(new MeshProbe(mesh));
    await Assert.That(open.Relation).IsEqualTo(MeshRelation.Unresolved);
    await Assert.That(MeshProbe.CheckJoint(open, JointRequirement.NoInterference)).IsEqualTo(JointStatus.Unverified);
  }

  [Test]
  public async Task DisconnectedComponentsDoNotFillTheirGap()
  {
    var mesh = Tetrahedron();
    mesh.Vertices.AddRange(Tetrahedron().Vertices.Select(p => new[] { p[0] + 3, p[1], p[2] }));
    mesh.Indices.AddRange(Tetrahedron().Indices.Select(i => i + 4));
    var pair = new MeshProbe(mesh);
    await Assert.That(pair.Compare(Block(1.5f)).Relation).IsEqualTo(MeshRelation.Clear);
    var seat = pair.Compare(Block(0, 0, -1));
    await Assert.That(seat.Relation).IsEqualTo(MeshRelation.Face);
    await Assert.That(seat.Evidence).IsEqualTo("Overlapping support triangles");
    var hit = pair.Compare(Block(3.125f));
    await Assert.That(hit.Relation).IsEqualTo(MeshRelation.Penetration);
    await Assert.That(hit.Chord > 0 && hit.Depth == null).IsTrue();
    await Assert.That(hit.Location![0] > 3).IsTrue();
  }
}
