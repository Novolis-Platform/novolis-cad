namespace Novolis.Cad.Query.Bodies;

/// <summary>Named corners of a planar rectangular face.</summary>
public readonly struct FaceCornerSet : IEnumerable<FacePoint>
{
    public FaceCornerSet(FacePoint tl, FacePoint tr, FacePoint bl, FacePoint br)
    {
        TL = tl;
        TR = tr;
        BL = bl;
        BR = br;
    }

    public FacePoint TL { get; }

    public FacePoint TR { get; }

    public FacePoint BL { get; }

    public FacePoint BR { get; }

    public IEnumerator<FacePoint> GetEnumerator()
    {
        yield return TL;
        yield return TR;
        yield return BL;
        yield return BR;
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
