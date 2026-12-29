using System.Security.Cryptography;
using System.Text.Json;

namespace Novolis.Cad.Query;

/// <summary>Content receipts and a recoverable directory swap. Only explicitly supplied outputs are certified.</summary>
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
    // never retry a failed prepare or swap operation.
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
        Directory.CreateDirectory(Path.GetDirectoryName(live)!);
        using var guard = AcquireWriter(live+".publish.lock");
        string stage = live+".stage-"+Guid.NewGuid().ToString("N"), backup = live+".previous";
        if (Directory.Exists(backup)) throw new IOException("Recover previous publication first: "+backup);
        Directory.CreateDirectory(stage);
        try
        {
            if (Directory.Exists(live))
            {
                foreach (var file in Directory.EnumerateFiles(live,"*",SearchOption.AllDirectories))
                {
                    string target = Path.Combine(stage,Path.GetRelativePath(live,file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file,target);
                }
            }
            prepareAndVerify(stage);
            if (Directory.Exists(live)) MoveDirectory(live,backup);
            try { MoveDirectory(stage,live); }
            catch
            {
                if (Directory.Exists(backup)) MoveDirectory(backup,live);
                throw;
            }
            if (Directory.Exists(backup)) DeleteDirectory(backup);
        }
        finally { if (Directory.Exists(stage)) DeleteDirectory(stage); }
    }

    // Windows indexers and virus scanners can hold a published tree briefly.
    private static void MoveDirectory(string from, string to)
    {
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (IOException ex) when (elapsed.Elapsed < TimeSpan.FromMinutes(2) &&
                (ex.HResult & 0xffff) is 5 or 32 or 33)
            {
                Thread.Sleep(200);
            }
        }
    }

    private static void DeleteDirectory(string path)
    {
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try
            {
                Directory.Delete(path, true);
                return;
            }
            catch (IOException ex) when (elapsed.Elapsed < TimeSpan.FromMinutes(2) &&
                (ex.HResult & 0xffff) is 5 or 32 or 33)
            {
                Thread.Sleep(200);
            }
        }
    }
}
