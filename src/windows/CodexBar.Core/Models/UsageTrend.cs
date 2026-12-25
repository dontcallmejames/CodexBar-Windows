using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CodexBar.Core.Models;

public sealed record UsageTrend(string Period, double Used, double? Average, double? Forecast, int Samples, bool Partial)
{
    public string Display() => FormattableString.Invariant(
        $"{Period}{(Partial ? "*" : "")}  {Used:0.#}% used   avg {Pct(Average)}   est {Pct(Forecast)}");

    private static string Pct(double? n) => n.HasValue ? FormattableString.Invariant($"{n:0.#}%") : "-";

    private sealed record PeriodData(int Minutes, long End, long First, long Last, double Used, bool Partial);

    // Claude also reports model and product limits with the same duration.
    public static bool IsQuotaWindow(UsageProvider provider, RateWindow window) =>
        provider == UsageProvider.Codex ||
        (provider == UsageProvider.Claude && window.Id is "session" or "weekly");

    public static UsageSnapshot Record(UsageSnapshot snapshot, string directory, string identity)
    {
        if (string.IsNullOrWhiteSpace(directory) || snapshot.Provider is not (UsageProvider.Codex or UsageProvider.Claude) || snapshot.IsStale || snapshot.ErrorMessage != null)
            return snapshot;
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity + "|" + snapshot.Plan)));
        var path = Path.Combine(directory, $"{snapshot.Provider.ToString().ToLowerInvariant()}-trends-{key}.json");
        try
        {
            Directory.CreateDirectory(directory);
            using var guard = new Mutex(false, "CodexBarTrends" + key);
            try { if (!guard.WaitOne(500)) return snapshot; }
            catch (AbandonedMutexException) { }
            try
            {
                List<PeriodData> history = [];
                try
                {
                    if (File.Exists(path))
                        history = JsonSerializer.Deserialize<List<PeriodData>>(File.ReadAllText(path)) ?? [];
                }
                catch (JsonException) { }
                var now = snapshot.UpdatedAt.ToUnixTimeSeconds();
                history.RemoveAll(x => x is null || x.Last < now - 56 * 86400);
                if (history.Any(x => x.Last > now)) return snapshot;
                var rows = new List<UsageTrend>();
                var windows = snapshot.Windows.Where(w => IsQuotaWindow(snapshot.Provider, w));
                foreach (var minutes in new[] { 300, 1440, 10080 })
                {
                    var window = windows.FirstOrDefault(w => w.WindowMinutes == minutes);
                    bool derived = minutes == 1440 && window == null;
                    if (derived) window = windows.FirstOrDefault(w => w.WindowMinutes == 10080);
                    if (window?.ResetsAt is not {} reset || reset <= snapshot.UpdatedAt) continue;
                    var end = reset.ToUnixTimeSeconds();
                    double used = Math.Clamp(window.UsedPercent, 0, 100);
                    bool partial = false;
                    if (derived)
                    {
                        var midnight = new DateTimeOffset(snapshot.UpdatedAt.LocalDateTime.Date);
                        var week = history.LastOrDefault(x => x.Minutes == 10080);
                        var day = history.LastOrDefault(x => x.Minutes == 1440);
                        end = new DateTimeOffset(midnight.Date.AddDays(1)).ToUnixTimeSeconds();
                        var start = midnight.ToUnixTimeSeconds();
                        bool sameDay = day?.End == end;
                        partial = (sameDay && day!.Partial) || week == null || (!sameDay && week.Last < start - 900);
                        double delta = 0;
                        if (week != null && (sameDay || week.Last >= start - 900))
                        {
                            if (week.End == reset.ToUnixTimeSeconds())
                                delta = Math.Max(0, used - week.Used);
                            else if (week.End <= now && reset.ToUnixTimeSeconds() - 604800 >= start)
                                delta = used;
                            else partial = true;
                        }
                        used = (sameDay ? day!.Used : 0) + delta;
                    }
                    long duration = minutes * 60L;
                    var elapsed = now - (end - duration);
                    if (elapsed < 0) continue;
                    var old = history.LastOrDefault(x => x.Minutes == minutes && x.End == end);
                    if (old != null) history.Remove(old);
                    var current = new PeriodData(minutes, end, old?.First ?? now, now, used, partial);
                    history.Add(current);
                    var prior = history.Where(x => x.Minutes == minutes && x.End <= now &&
                        !x.Partial && (x.End - x.Last <= 1800 || x.Used >= 100)).ToArray();
                    var avg = prior.Select(x => (double?)x.Used).Average();
                    var observed = partial ? now - current.First : elapsed;
                    double? estimate = observed >= 300 ? used + used * (end - now) / observed : avg;
                    if (estimate.HasValue)
                        estimate = Math.Round(Math.Clamp(estimate.Value, used, Math.Max(100, used)), 1);
                    rows.Add(new(derived ? "Day (wk)" : minutes == 300 ? "5h" : minutes == 1440 ? "Day" : "Week",
                        Math.Round(used, 1), avg.HasValue ? Math.Round(avg.Value, 1) : null, estimate, prior.Length, partial));
                }
                File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(history));
                File.Move(path + ".tmp", path, true);
                return snapshot with { Trends = rows.Count > 0 ? rows : null };
            }
            finally { guard.ReleaseMutex(); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return snapshot; }
    }
}
