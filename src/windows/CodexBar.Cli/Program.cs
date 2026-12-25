using System.Text;
using System.Text.Json;
using CodexBar.Cli;
using CodexBar.Core.Paths;
using CodexBar.Core.Providers;
using CodexBar.Core.Refresh;
using CodexBar.Core.Settings;
using CodexBar.Core.Updates;

Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

var options = CliOptions.Parse(args);
if (options.Error is not null)
{
    Console.Error.WriteLine($"codexbar: {options.Error} Run 'codexbar --help' for usage.");
    return 2;
}

if (options.Help)
{
    Console.WriteLine(CliOptions.HelpText);
    return 0;
}

if (options.Version)
{
    Console.WriteLine(AppVersionInfo.Current.DisplayVersion);
    return 0;
}

var paths = new WindowsAppPaths();
AppSettings settings;
try
{
    settings = await new JsonSettingsStore(paths.SettingsFile).LoadAsync(CancellationToken.None);
}
catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"codexbar: could not read settings, using defaults ({error.Message})");
    settings = AppSettings.Default;
}

using var factory = new UsageProviderFactory(paths);
var providers = options.Providers.Count > 0
    ? factory.Create(options.Providers, settings)
    : factory.CreateEnabled(settings);

// The scheduler already turns provider failures into snapshots that carry an error message.
// It refreshes its providers one by one, so give each its own to query them all at once.
var store = new SnapshotStore();
await Task.WhenAll(providers.Select(provider =>
    Task.Run(() => new RefreshScheduler([provider], store).RefreshAllAsync(CancellationToken.None))));

var snapshots = store.All();
Console.WriteLine(
    options.Json ? UsageReport.ToJson(snapshots)
    : options.Compact ? UsageReport.ToCompact(snapshots, DateTimeOffset.Now)
    : UsageReport.ToText(snapshots));
return snapshots.Any(UsageReport.IsOk) ? 0 : 1;
