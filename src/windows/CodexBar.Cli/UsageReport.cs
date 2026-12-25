using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using CodexBar.Core.Models;

namespace CodexBar.Cli;

public static class UsageReport
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static bool IsOk(UsageSnapshot snapshot) => snapshot.ErrorMessage is null && !snapshot.IsStale;

    public static string ToJson(IEnumerable<UsageSnapshot> snapshots) => JsonSerializer.Serialize(
        new
        {
            Providers = snapshots.Select(snapshot => new
            {
                Provider = snapshot.Provider.ToString().ToLowerInvariant(),
                Name = snapshot.DisplayName,
                Ok = IsOk(snapshot),
                Error = snapshot.ErrorMessage,
                RequiresAuthentication = snapshot.AuthState == AuthState.RequiresAuthentication,
                snapshot.UpdatedAt,
                snapshot.Trends,
                snapshot.AccountEmail,
                snapshot.Plan,
                snapshot.CreditsRemaining,
                Windows = snapshot.Windows.Select(window => new
                {
                    window.Id,
                    window.Title,
                    window.UsedPercent,
                    window.PercentLeft,
                    window.ResetsAt,
                    window.WindowMinutes,
                }),
            }),
        },
        JsonOptions);

    /// <summary>One line per provider, for scripts and AI agents that pay for every token they read.</summary>
    public static string ToCompact(IEnumerable<UsageSnapshot> snapshots, DateTimeOffset now) =>
        string.Join(Environment.NewLine, snapshots.Select(snapshot =>
        {
            var windows = snapshot.Windows
                .Where(window => window.UsedPercent > 0 || window.ResetsAt is not null)
                .Select(window => CompactWindow(window, now))
                .ToArray();
            var usage = snapshot.AuthState == AuthState.RequiresAuthentication ? "sign-in needed"
                : !IsOk(snapshot) || snapshot.Windows.Count == 0 ? "n/a"
                : windows.Length == 0 ? "100%"
                : string.Join(", ", windows);
            if (IsOk(snapshot) && snapshot.Trends is { } trends)
                usage += " | " + string.Join(" | ", trends.Select(t => t.Display()));
            return $"{snapshot.Provider.ToString().ToLowerInvariant()}: {usage}";
        }));

    private static string CompactWindow(RateWindow window, DateTimeOffset now)
    {
        // Rounded down so a nearly used-up limit never looks better than it is.
        var text = string.Create(CultureInfo.InvariantCulture, $"{window.Title} {Math.Floor(window.PercentLeft)}%");
        if (window.ResetsAt is not { } resetsAt)
        {
            return text;
        }

        var local = resetsAt.ToOffset(now.Offset);
        var format = local.Date == now.Date ? "HH:mm" : "MM-dd HH:mm";
        return $"{text} until {local.ToString(format, CultureInfo.InvariantCulture)}";
    }

    public static string ToText(IEnumerable<UsageSnapshot> snapshots)
    {
        var text = new StringBuilder();
        foreach (var snapshot in snapshots)
        {
            text.Append(snapshot.DisplayName);
            if (!string.IsNullOrWhiteSpace(snapshot.Plan))
            {
                text.Append(CultureInfo.InvariantCulture, $" ({snapshot.Plan})");
            }

            text.AppendLine();
            if (snapshot.ErrorMessage is not null)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  {snapshot.ErrorMessage}");
            }
            else if (snapshot.Windows.Count == 0)
            {
                text.AppendLine("  No usage yet.");
            }

            if (IsOk(snapshot) && snapshot.Trends is { } trends)
            {
                foreach (var trend in trends) text.AppendLine("  " + trend.Display());
                if (trends.Any(t => t.Partial)) text.AppendLine("  * Partial day, share of weekly quota");
            }

            foreach (var window in snapshot.Windows)
            {
                text.Append(CultureInfo.InvariantCulture, $"  {window.Title}: {window.PercentLeft:0.#}% left");
                if (window.ResetsAt is { } resetsAt)
                {
                    text.Append(CultureInfo.InvariantCulture, $", resets {resetsAt.ToLocalTime():yyyy-MM-dd HH:mm}");
                }

                text.AppendLine();
            }
        }

        return text.ToString().TrimEnd();
    }
}
