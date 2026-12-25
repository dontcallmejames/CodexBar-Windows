using System.Text.Json;
using CodexBar.Cli;
using CodexBar.Core.Models;
using CodexBar.Core.Paths;
using CodexBar.Core.Providers;
using CodexBar.Core.Settings;

namespace CodexBar.Tests;

[TestClass]
public sealed class CliTests
{
    private static readonly DateTimeOffset ResetsAt = new(2026, 1, 2, 3, 4, 0, TimeSpan.Zero);

    private static UsageSnapshot Codex() => new(
        UsageProvider.Codex, "Codex", ResetsAt.AddHours(-1),
        [new RateWindow("primary", "Session", 28.5, ResetsAt, 300)],
        "user@example.com", "plus", null, null, null, null, null, "oauth", null, false);

    [TestMethod]
    public void ParsesProvidersAndJson()
    {
        var options = CliOptions.Parse(["usage", "--provider", "codex, Claude", "-p", "codex", "--json"]);

        Assert.IsNull(options.Error);
        Assert.IsTrue(options.Json);
        CollectionAssert.AreEqual(
            new[] { UsageProvider.Codex, UsageProvider.Claude },
            options.Providers.ToArray());
    }

    [TestMethod]
    [DataRow("--provider")]
    [DataRow("--provider", "nope")]
    [DataRow("--provider", "0")]
    [DataRow("--provider", "")]
    [DataRow("--jsn")]
    [DataRow("--json", "--compact")]
    public void RejectsInvalidArguments(params string[] args) =>
        Assert.IsNotNull(CliOptions.Parse(args).Error);

    [TestMethod]
    public void JsonReportsWindowsAndErrorsPerProvider()
    {
        var json = UsageReport.ToJson(
            [Codex(), UsageSnapshot.RequiresAuthentication(UsageProvider.Claude, "Claude", "Sign in again.")]);

        using var document = JsonDocument.Parse(json);
        var providers = document.RootElement.GetProperty("providers");
        var codex = providers[0];
        Assert.AreEqual("codex", codex.GetProperty("provider").GetString());
        Assert.IsTrue(codex.GetProperty("ok").GetBoolean());
        var window = codex.GetProperty("windows")[0];
        Assert.AreEqual(71.5, window.GetProperty("percentLeft").GetDouble());
        Assert.AreEqual(ResetsAt, window.GetProperty("resetsAt").GetDateTimeOffset());

        var claude = providers[1];
        Assert.IsFalse(claude.GetProperty("ok").GetBoolean());
        Assert.IsTrue(claude.GetProperty("requiresAuthentication").GetBoolean());
        Assert.AreEqual("Sign in again.", claude.GetProperty("error").GetString());
    }

    [TestMethod]
    public void TextShowsRemainingPercentAndErrors()
    {
        var text = UsageReport.ToText(
            [Codex(), UsageSnapshot.MissingCredentials(UsageProvider.Cursor, "Cursor", "No cookie.")]);

        StringAssert.Contains(text, "Codex (plus)");
        StringAssert.Contains(text, "Session: 71.5% left, resets ");
        StringAssert.Contains(text, "No cookie.");
    }

    [TestMethod]
    public void CompactPrintsOneShortLinePerProvider()
    {
        var codex = Codex() with
        {
            Windows =
            [
                new RateWindow("primary", "5-hour", 28.5, ResetsAt, 300),
                new RateWindow("secondary", "Weekly", 10, ResetsAt.AddDays(3), 10080),
                new RateWindow("extra", "Extra", 0, null, null),
            ]
        };

        var lines = UsageReport.ToCompact(
            [
                codex,
                UsageSnapshot.RequiresAuthentication(UsageProvider.Claude, "Claude", "Sign in again."),
                UsageSnapshot.MissingCredentials(UsageProvider.Cursor, "Cursor", "No cookie."),
            ],
            ResetsAt.AddHours(-1)).Split(Environment.NewLine);

        CollectionAssert.AreEqual(
            new[]
            {
                "codex: 5-hour 71% until 03:04, Weekly 90% until 01-05 03:04",
                "claude: sign-in needed",
                "cursor: n/a",
            },
            lines);
    }

    [TestMethod]
    public void FactoryCoversEveryProvider()
    {
        using var factory = new UsageProviderFactory(WindowsAppPaths.ForTest("home", "appdata"));
        var all = Enum.GetValues<UsageProvider>();

        var created = factory.Create(all, AppSettings.Default);

        CollectionAssert.AreEqual(all, created.Select(provider => provider.Provider).ToArray());
    }
}
