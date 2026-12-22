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
