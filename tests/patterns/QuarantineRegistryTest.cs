// TRAP: A flaky test is moved to a skip list to make the gate green, and nobody
//        ever comes back. The bucket grows, coverage silently drops, and a test that
//        was protecting a real behavior is gone — while CI stays green.
// GUARDRAIL: The quarantine registry is a committed file, and this test is its gate:
//        required fields, no expired review date, count ratchet, no silent deletion.
//
// Why a test and not a linting rule: the registry must be checked by the same run
// that the quarantine is supposed to unblock. A schema check in a script can be
// skipped; a test in the suite runs with the suite.
//
// Framework adaptation:
// - TUnit:  [Test] + await Assert.That(...)
// - xUnit:  [Fact] + Assert.Empty(violations)
// - NUnit:  [Test] + Assert.That(violations, Is.Empty)
// - MSTest: [TestMethod] + Assert.AreEqual(0, violations.Count)
//
// Registry contract: docs/solutions/quarantine-workoff.md §Registry

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using TUnit;

namespace Tests.Patterns;

public sealed class QuarantineRegistryTest
{
    // [ADAPT] Path to the committed registry, relative to the repository root.
    private const string RegistryRelativePath = "tests/quarantine.json";

    // [ADAPT] The test assembly that quarantined tests belong to.
    private static readonly Assembly TestsAssembly = typeof(QuarantineRegistryTest).Assembly;

    // TRAP: The agent enters a quarantine with no owner, no ticket, and no review
    //       date — "just flaky". Nothing can then be scheduled, and nothing expires.
    // GUARDRAIL: Every entry must carry the full record; a missing field is a failure.
    [Test]
    public async Task Entries_ShouldCarryTheFullRecord()
    {
        var registry = QuarantineRegistry.Load();

        var violations = registry.Entries
            .Select(e => (Entry: e, Missing: e.MissingFields()))
            .Where(x => x.Missing.Count > 0)
            .Select(x => $"{x.Entry.Test}: missing {string.Join(", ", x.Missing)}")
            .ToList();

        await Assert.That(violations).IsEmpty()
            .Because("A quarantine entry without owner, ticket, review date, or root-cause class cannot be scheduled, reviewed, or closed.");
    }

    // TRAP: An entry sits past its review date. The review date looks like metadata,
    //       so nobody treats the expiry as a failure — the entry becomes permanent.
    // GUARDRAIL: An expired entry fails the gate. Extension is a Decision Guard
    //           record with a reason, not a date edit.
    [Test]
    public async Task NoEntry_ShouldBePastItsReviewDate()
    {
        var registry = QuarantineRegistry.Load();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var expired = registry.Entries
            .Where(e => e.Review < today)
            .Select(e => $"{e.Test}: review {e.Review:yyyy-MM-dd} < today {today:yyyy-MM-dd} (ticket {e.Ticket})")
            .ToList();

        await Assert.That(expired).IsEmpty()
            .Because("Expired quarantine is a failure state, not a place to sit. Fix, delete with evidence, or record a Decision Guard extension.");
    }

    // TRAP: Quarantine is used as a pressure valve. Entries are added faster than
    //       they are closed, so the count creeps up and the suite quietly thins out.
    // GUARDRAIL: Ratchet on the count. baselineCount is lowered as entries close
    //           and is never raised silently.
    [Test]
    public async Task QuarantineCount_ShouldNotExceedBaseline()
    {
        var registry = QuarantineRegistry.Load();

        await Assert.That(registry.Entries.Count).IsLessThanOrEqualTo(registry.BaselineCount)
            .Because($"Quarantine grew to {registry.Entries.Count} against a baseline of {registry.BaselineCount}. Either close entries or raise the baseline with a Decision Guard record.");
    }

    // TRAP: The quarantined test was renamed or deleted. The entry keeps pointing at
    //       a test that no longer exists, so "restore it" is impossible — the coverage
    //       is gone and the registry hides it.
    // GUARDRAIL: Every quarantined test must still exist in the test assembly.
    [Test]
    public async Task QuarantinedTests_ShouldStillExist()
    {
        var registry = QuarantineRegistry.Load();

        var missing = registry.Entries
            .Where(e => !TestExists(e.Test))
            .Select(e => $"{e.Test} (ticket {e.Ticket})")
            .ToList();

        await Assert.That(missing).IsEmpty()
            .Because("Deleting a quarantined test is a coverage loss, not a cleanup. Remove the entry with a Decision Guard record or restore the test.");
    }

    // TRAP: The same test is listed twice with different tickets — two owners, two
    //       review dates, and the count ratchet is gamed.
    // GUARDRAIL: One entry per test.
    [Test]
    public async Task Entries_ShouldBeUnique()
    {
        var registry = QuarantineRegistry.Load();

        var duplicates = registry.Entries
            .GroupBy(e => e.Test, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key}: {g.Count()} entries")
            .ToList();

        await Assert.That(duplicates).IsEmpty()
            .Because("Duplicate entries hide the real count and split ownership.");
    }

    private static bool TestExists(string qualifiedTestName)
    {
        // "Namespace.Class.Method" → type "Namespace.Class", method "Method".
        var lastDot = qualifiedTestName.LastIndexOf('.');
        if (lastDot <= 0)
        {
            return false;
        }

        var typeName = qualifiedTestName[..lastDot];
        var methodName = qualifiedTestName[(lastDot + 1)..];

        var type = TestsAssembly
            .GetTypes()
            .FirstOrDefault(t => t.FullName == typeName);

        // A renamed test is as invisible as a deleted one.
        return type?.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance) is not null;
    }
}

public sealed class QuarantineRegistry
{
    // [ADAPT] Same path as QuarantineRegistryTest.RegistryRelativePath.
    private const string RegistryRelativePath = "tests/quarantine.json";

    [JsonPropertyName("baselineCount")]
    public int BaselineCount { get; init; }

    [JsonPropertyName("entries")]
    public List<QuarantineEntry> Entries { get; init; } = [];

    public static QuarantineRegistry Load()
    {
        var path = FindRegistryPath();

        // No registry file = no quarantine. That is a valid state, not an error.
        if (path is null)
        {
            return new QuarantineRegistry();
        }

        // Fail closed: a malformed registry must not read as an empty one.
        var json = File.ReadAllText(path);
        var registry = JsonSerializer.Deserialize<QuarantineRegistry>(json)
            ?? throw new InvalidOperationException($"Quarantine registry is empty or unreadable: {path}");

        return registry;
    }

    private static string? FindRegistryPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, RegistryRelativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }
}

public sealed class QuarantineEntry
{
    [JsonPropertyName("test")]
    public string Test { get; init; } = "";

    [JsonPropertyName("owner")]
    public string Owner { get; init; } = "";

    [JsonPropertyName("ticket")]
    public string Ticket { get; init; } = "";

    [JsonPropertyName("class")]
    public string Class { get; init; } = "";

    [JsonPropertyName("signature")]
    public string Signature { get; init; } = "";

    [JsonPropertyName("entered")]
    public DateOnly Entered { get; init; }

    [JsonPropertyName("review")]
    public DateOnly Review { get; init; }

    [JsonPropertyName("runs")]
    public List<string> Runs { get; init; } = [];

    [JsonPropertyName("coverageAtEntry")]
    public string CoverageAtEntry { get; init; } = "";

    public List<string> MissingFields()
    {
        var missing = new List<string>();

        if (string.IsNullOrWhiteSpace(Test)) missing.Add("test");
        if (string.IsNullOrWhiteSpace(Owner)) missing.Add("owner");
        if (string.IsNullOrWhiteSpace(Ticket)) missing.Add("ticket");
        if (string.IsNullOrWhiteSpace(Class)) missing.Add("class");
        if (string.IsNullOrWhiteSpace(Signature)) missing.Add("signature");
        if (string.IsNullOrWhiteSpace(CoverageAtEntry)) missing.Add("coverageAtEntry");
        if (Entered == default) missing.Add("entered");
        if (Review == default) missing.Add("review");

        // Entry evidence: at least three observed runs. A claim without runs is not evidence.
        if (Runs.Count < 3) missing.Add("runs (>= 3 observed runs)");

        return missing;
    }
}
