namespace Novolis.Cad.Primitives;

/// <summary>Cheap geometry stamp used to reuse evaluated meshes until the document changes.</summary>
public static class CadDocumentStamp
{
    public static int Compute(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var hash = new HashCode();
        hash.Add(document.Entities.Count);
        hash.Add(document.ModifiedAt);
        hash.Add(document.Name);
        foreach (var instance in document.Instances ?? []) hash.Add(instance.Position);
        foreach (var entity in document.Entities)
            Add(ref hash, entity);
        return hash.ToHashCode();
    }

    private static void Add(ref HashCode hash, CadEntity entity)
    {
        hash.Add(entity.Id);
        hash.Add(entity.Kind);
        hash.Add(entity.Visible);
        AddPlacement(ref hash, entity);
        AddFeatures(ref hash, entity);
        AddLinks(ref hash, entity);
        AddProfiles(ref hash, entity);
    }

    private static void AddPlacement(ref HashCode hash, CadEntity entity)
    {
        Add(ref hash, entity.A);
        Add(ref hash, entity.B);
        Add(ref hash, entity.Center);
        Add(ref hash, entity.HalfExtents);
        Add(ref hash, entity.Min);
        Add(ref hash, entity.Max);
        Add(ref hash, entity.Normal);
        Add(ref hash, entity.Axis);
        Add(ref hash, entity.PlanePoint);
        Add(ref hash, entity.SolidOffset);
        hash.Add(entity.Radius);
        hash.Add(entity.RadiusTop);
        hash.Add(entity.Height);
        hash.Add(entity.Thickness);
        hash.Add(entity.RotationY);
    }

    private static void AddFeatures(ref HashCode hash, CadEntity entity)
    {
        hash.Add(entity.Value);
        hash.Add(entity.StartAngle);
        hash.Add(entity.EndAngle);
        hash.Add(entity.Closed);
        hash.Add(entity.MergeAtPlane);
        hash.Add(entity.MergeTolerance);
        hash.Add(entity.Operation);
        hash.Add(entity.Mode);
        hash.Add(entity.LinkMode);
        hash.Add(entity.Realization);
    }

    private static void AddLinks(ref HashCode hash, CadEntity entity)
    {
        hash.Add(entity.LeftId);
        hash.Add(entity.RightId);
        hash.Add(entity.TargetId);
        hash.Add(entity.CutterId);
        hash.Add(entity.SourceId);
        hash.Add(entity.InputId);
        hash.Add(entity.PrototypeId);
        hash.Add(entity.HostWallId);
        Add(ref hash, entity.MemberIds);
    }

    private static void AddProfiles(ref HashCode hash, CadEntity entity)
    {
        Add(ref hash, entity.Points);
        Add(ref hash, entity.FitPoints);
        Add(ref hash, entity.ControlPoints);
        Add(ref hash, entity.Footprint);
        Add(ref hash, entity.MeshVertices);
        Add(ref hash, entity.MeshIndices);
        Add(ref hash, entity.Knots);
        Add(ref hash, entity.Weights);
        Add(ref hash, entity.Counts);
        Add(ref hash, entity.Spacing);
    }

    private static void Add(ref HashCode hash, float[]? values)
    {
        if (values is null)
            return;
        hash.Add(values.Length);
        var mix = 2166136261u;
        foreach (var value in values)
            mix = Mix(mix, BitConverter.SingleToUInt32Bits(value));
        hash.Add(mix);
    }

    private static void Add(ref HashCode hash, int[]? values)
    {
        if (values is null)
            return;
        hash.Add(values.Length);
        var mix = 2166136261u;
        foreach (var value in values)
            mix = Mix(mix, (uint)value);
        hash.Add(mix);
    }

    private static void Add(ref HashCode hash, List<float[]>? values)
    {
        if (values is null)
            return;
        hash.Add(values.Count);
        var mix = 2166136261u;
        foreach (var value in values)
        {
            if (value is null)
            {
                mix = Mix(mix, 0);
                continue;
            }

            mix = Mix(mix, (uint)value.Length);
            foreach (var component in value)
                mix = Mix(mix, BitConverter.SingleToUInt32Bits(component));
        }

        hash.Add(mix);
    }

    private static void Add(ref HashCode hash, List<int>? values)
    {
        if (values is null)
            return;
        hash.Add(values.Count);
        var mix = 2166136261u;
        foreach (var value in values)
            mix = Mix(mix, (uint)value);
        hash.Add(mix);
    }

    private static uint Mix(uint hash, uint value) => (hash ^ value) * 16777619u;

    private static void Add(ref HashCode hash, List<Guid>? values)
    {
        if (values is null)
            return;
        foreach (var value in values)
            hash.Add(value);
    }
}
