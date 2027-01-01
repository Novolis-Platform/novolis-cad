using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Novolis.Cad.Query;

/// <summary>Content receipts and a single live publication tree. Regeneration overwrites the tracked files.</summary>
public static class CadPublication
{
    public sealed record Receipt(string Model, string Digest, string Product, DateTimeOffset Generated,
        SortedDictionary<string,string> Inputs);
    public static string Hash(string file)
    {
        using var input = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(input));
    }

    public static string Fingerprint(IEnumerable<string> files)
    {
        var inputs = files.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(f => new { File = f, Digest = Hash(f) });
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(inputs)));
    }

    public static string State(Receipt? item, string model, string digest, bool historical, Func<string,string>? hashFile = null)
    {
        if (historical) return "historical";
        if (item is null) return "unverified";
        return item.Model.Equals(model, StringComparison.OrdinalIgnoreCase) &&
            item.Digest.Equals(digest, StringComparison.OrdinalIgnoreCase) &&
            item.Inputs.All(x => File.Exists(x.Key) && (hashFile ?? Hash)(x.Key) == x.Value) ? "current" : "stale";
    }

    /// <summary>Compare the entire declared input set, including added dependencies.
    /// The producer includes the source digest when source identity is printed in the product.</summary>
    public static string ResolvedState(Receipt? receipt, string digest,
        IReadOnlyDictionary<string,string> inputs) =>
        receipt is null ? "unverified" :
        receipt.Digest.Equals(digest, StringComparison.OrdinalIgnoreCase)
        && inputs.Count > 0 && CadFingerprints.Matches(receipt.Inputs, inputs) ? "current" : "stale";

    public static Dictionary<string,Receipt> Read(string file) => File.Exists(file)
        ? JsonSerializer.Deserialize<Dictionary<string,Receipt>>(File.ReadAllBytes(file)) ?? throw new InvalidDataException(file)
        : new();

    public static void Record(string root, string ledger, string model, string product,
        IEnumerable<string> outputs, SortedDictionary<string,string> inputs)
    {
        var receipts = Read(ledger);
        var now = DateTimeOffset.UtcNow;
        foreach (var key in receipts.Keys.Where(k => !File.Exists(Path.Combine(root,k))).ToArray())
            receipts.Remove(key);
        foreach (var file in outputs)
        {
            var key = Path.GetRelativePath(root,file).Replace('\\','/');
            if (key.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(key))
                throw new InvalidDataException(key);
            receipts[key] = new(model, Hash(file), product, now, inputs);
        }
        File.WriteAllBytes(ledger, JsonSerializer.SerializeToUtf8Bytes(receipts, new JsonSerializerOptions { WriteIndented=true }));
    }

    // Independent renderers can finish together. Wait only for the writer lock,
    // never retry a failed prepare operation.
    private static FileStream AcquireWriter(string path)
    {
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1,
                    FileOptions.DeleteOnClose);
            }
            catch (IOException ex) when (elapsed.Elapsed < TimeSpan.FromMinutes(2) &&
                (ex.HResult & 0xffff) is 32 or 33 or 11)
            {
                Thread.Sleep(200);
            }
        }
    }

    public static void Update(string directory, Action<string> prepareAndVerify)
    {
        var live = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        Directory.CreateDirectory(live);
        using var guard = AcquireWriter(LockPath(live));
        prepareAndVerify(live);
    }

    private static string LockPath(string live) =>
        Path.Combine(Path.GetTempPath(), "cad-publication-" +
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(live.ToLowerInvariant()))) + ".lock");
}
