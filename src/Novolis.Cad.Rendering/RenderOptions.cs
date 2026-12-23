namespace Novolis.Cad.Rendering;


/// <summary>Quality and scheduling settings for an independent batch of stills.</summary>
public sealed record RenderOptions(int Width, int Height, int Samples)
{
    public RenderDevice Device { get; init; } = RenderDevice.Auto;
    public int Workers { get; init; } = 1;
    public int Shard { get; init; }
    public int Shards { get; init; } = 1;
    public int Bounces { get; init; } = 5;
    public double NoiseThreshold { get; init; } = .04;
    public bool GpuDenoise { get; init; } = true;
    public bool Cull { get; init; } = true;
    public string? CacheDirectory { get; init; }

    public static RenderOptions For(RenderPreset preset) => preset switch
    {
        RenderPreset.Preview => new(768, 432, 6) { NoiseThreshold = .1 },
        RenderPreset.Interactive => new(1280, 720, 12) { NoiseThreshold = .075 },
        RenderPreset.Standard => new(1600, 900, 26),
        RenderPreset.Cinematic => new(1920, 1080, 64) { NoiseThreshold = .025, Bounces = 7 },
        RenderPreset.Hero => new(3840, 2160, 128) { NoiseThreshold = .015, Bounces = 8 },
        _ => throw new ArgumentOutOfRangeException(nameof(preset))
    };

    public int[][] Assign(int count)
    {
        if (Width < 4 || Height < 4 || Samples < 1 || Bounces < 1 ||
            !double.IsFinite(NoiseThreshold) || NoiseThreshold is < 0 or > 1 || !Enum.IsDefined(Device))
            throw new ArgumentException("Invalid render quality or device.");
        if (count < 1 || Workers < 1 || Shards < 1 || Shard < 0 || Shard >= Shards || Shards > count)
            throw new ArgumentException("Invalid worker or shard configuration.");
        return Enumerable.Range(0, count).Where(i => i % Shards == Shard)
            .GroupBy(i => i / Shards % Workers).Select(g => g.ToArray()).ToArray();
    }
}
