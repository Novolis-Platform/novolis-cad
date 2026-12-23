namespace Novolis.Cad.Query;

/// <summary>Objects and lights retained for one camera after frustum and occlusion tests.</summary>
public sealed record CadRenderKeep(int[] Objects, int[] Lights);
