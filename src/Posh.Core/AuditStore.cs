using System.Collections.Concurrent;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Posh.Core;

/// <summary>One finished quiz. Name is kept as it was when the quiz was taken; Answers are the options picked, from 0.</summary>
public sealed record Attempt(string Name, string Language, int Score, int Total, bool Passed, DateTimeOffset TakenAt, IReadOnlyList<int> Answers);

/// <summary>
/// Everything recorded about one person, and the exact shape of their file. SlidesDone counts finished slides; TrainedAt
/// is set when the last one is finished. Logins and Attempts are oldest first and only ever added to.
/// </summary>
public sealed record Person(string Phone, string Name, string Language, int SlidesDone, DateTimeOffset? TrainedAt,
    IReadOnlyList<DateTimeOffset> Logins, IReadOnlyList<Attempt> Attempts);

/// <summary>
/// The audit record: one JSON file per person, {phone}.json, in a folder outside wwwroot. See DATA_MODEL.md.
/// Changes to a person are made one at a time and written to a temporary file that then replaces the old one, so a crash
/// can't leave half a file. The locks are in memory: run one instance of the app per folder.
/// </summary>
public sealed class AuditStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // keeps names in Indian scripts readable; never written into HTML
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    private readonly string _folder;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();

    /// <summary>Creates the folder if needed, and fails straight away when it can't be written to.</summary>
    public AuditStore(string folder)
    {
        _folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(_folder);
        var probe = Path.Combine(_folder, $"{Guid.NewGuid():N}.tmp");
        File.WriteAllText(probe, "");
        File.Delete(probe);
    }

    public string Folder => _folder;

    /// <summary>The person's record, or an empty one for someone new.</summary>
    public async Task<Person> GetAsync(string phone, CancellationToken ct = default) =>
        await ReadAsync(PathOf(phone), ct) ?? new Person(phone, "", "en", 0, null, [], []);

    /// <summary>Applies the change to the latest record and saves it. Nothing is written when the change returns the same record.</summary>
    public async Task<Person> UpdateAsync(string phone, Func<Person, Person> change, CancellationToken ct = default)
    {
        var path = PathOf(phone);
        var gate = _locks.GetOrAdd(phone, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            var before = await GetAsync(phone, ct);
            var after = change(before);
            if (ReferenceEquals(before, after)) return before;
            var temp = path + ".tmp";
            await using (var s = File.Create(temp))
            {
                await JsonSerializer.SerializeAsync(s, after, Json, ct);
                s.Flush(flushToDisk: true);
            }
            await ReplaceAsync(temp, path);
            return after;
        }
        finally { gate.Release(); }
    }

    public async Task<List<Person>> GetAllAsync(CancellationToken ct = default)
    {
        var list = new List<Person>();
        foreach (var path in Directory.EnumerateFiles(_folder, "*.json"))
            if (await ReadAsync(path, ct) is { } p) list.Add(p);
        return list;
    }

    /// <summary>The phone becomes a file name, so only a normalized 10-digit number is accepted.</summary>
    private string PathOf(string phone) => Phone.Normalize(phone) == phone
        ? Path.Combine(_folder, $"{phone}.json")
        : throw new ArgumentException("Not a normalized mobile number.", nameof(phone));

    /// <summary>A virus scanner or backup can hold a file for a moment.</summary>
    private static bool Busy(Exception e) => e is IOException or UnauthorizedAccessException;

    private static async Task ReplaceAsync(string temp, string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { File.Move(temp, path, overwrite: true); return; }
            catch (Exception e) when (attempt < 5 && Busy(e)) { await Task.Delay(20 * attempt); }
        }
    }

    private static async Task<Person?> ReadAsync(string path, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                // Sharing Delete lets a save replace the file while the report is reading it.
                await using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, useAsync: true);
                return await JsonSerializer.DeserializeAsync<Person>(s, Json, ct);
            }
            catch (FileNotFoundException) { return null; }
            // Damaged by hand or disk: say which file, rather than leaving the person out of the record or starting them again.
            catch (JsonException e) { throw new InvalidDataException($"{Path.GetFileName(path)} in the audit folder can't be read.", e); }
            catch (Exception e) when (attempt < 5 && Busy(e)) { await Task.Delay(20 * attempt, ct); }
        }
    }
}
