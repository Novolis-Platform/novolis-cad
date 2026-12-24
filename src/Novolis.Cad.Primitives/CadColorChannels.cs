namespace Novolis.Cad.Primitives;

/// <summary>Schema tokens and entity color access for <see cref="CadColorChannel"/>.</summary>
public static class CadColorChannels
{
    public static string ToSchema(CadColorChannel channel) => channel switch
    {
        CadColorChannel.Red => "red",
        CadColorChannel.Green => "green",
        CadColorChannel.Blue => "blue",
        _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
    };

    public static int Index(CadColorChannel channel) => channel switch
    {
        CadColorChannel.Red => 0,
        CadColorChannel.Green => 1,
        CadColorChannel.Blue => 2,
        _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
    };

    public static float Get(CadEntity entity, CadColorChannel channel)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var index = Index(channel);
        if (entity.Color is { Length: >= 3 } color)
            return Clamp(color[index]);
        return 1f;
    }

    public static void Set(CadEntity entity, CadColorChannel channel, float value)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.Color ??= [1f, 1f, 1f];
        if (entity.Color.Length < 3)
            entity.Color = [1f, 1f, 1f];
        entity.Color[Index(channel)] = Clamp(value);
    }

    public static void SetRgb(CadEntity entity, float red, float green, float blue)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.Color = [Clamp(red), Clamp(green), Clamp(blue)];
    }

    public static float Clamp(float value) =>
        value < 0f ? 0f : value > 1f ? 1f : value;
}
