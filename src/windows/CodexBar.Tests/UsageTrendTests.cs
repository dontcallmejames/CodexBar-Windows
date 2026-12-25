using CodexBar.Core.Models;
using CodexBar.Cli;

namespace CodexBar.Tests;

[TestClass]
public class UsageTrendTests
{
    [TestMethod]
    public void ClaudeUsesOnlyAccountQuotasAndKeepsHistorySeparate()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var start = new DateTimeOffset(DateTime.Today.AddHours(6));
            UsageSnapshot Read(int minute, double percent, UsageProvider provider, bool weekly = true)
            {
                List<RateWindow> windows = [
                    new("session", "Session", 10, start.AddHours(5), 300),
                    new("sonnet", "Sonnet", 88, start.AddDays(7), 10080)];
                if (weekly) windows.Add(new("weekly", "Weekly", percent, start.AddDays(7), 10080));
                return UsageTrend.Record(new(provider, provider.ToString(), start.AddMinutes(minute),
                    windows, null, null, null, null, 123, null, null, "oauth", null, false), dir.FullName, "same");
            }

            Read(20, 12, UsageProvider.Claude);
            Read(30, 70, UsageProvider.Codex);
            var snapshot = Read(60, 15, UsageProvider.Claude);
            Assert.AreEqual(3, snapshot.Trends!.Count);
            Assert.AreEqual(50d, snapshot.Trends[0].Forecast);
            Assert.AreEqual(3d, snapshot.Trends[1].Used);
            Assert.AreEqual(15d, snapshot.Trends[2].Used);
            Assert.AreEqual(123L, snapshot.TodayTokens);
            StringAssert.Contains(UsageReport.ToText([snapshot]), "Day (wk)");
            StringAssert.Contains(UsageReport.ToCompact([snapshot], start), "est 50%");
            StringAssert.Contains(UsageReport.ToJson([snapshot]), "\"forecast\": 50");
            Assert.AreEqual(1, Read(90, 0, UsageProvider.Claude, false).Trends!.Count);
        }
        finally { dir.Delete(true); }
    }

    [TestMethod]
    public void SharedHistoryAndForecast()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var start = new DateTimeOffset(DateTime.Today.AddHours(6));
            UsageSnapshot Read(int minutes, int percent, string account = "a", bool daily = false)
            {
                List<RateWindow> windows = [
                    new("primary", "5-hour", percent, start.AddHours(minutes >= 300 ? 10 : 5), 300),
                    new("secondary", "Weekly", percent, start.AddDays(7), 10080)];
                if (daily) windows.Add(new("daily", "Daily", 7, start.AddDays(1), 1440));
                return UsageTrend.Record(new(UsageProvider.Codex, "Codex", start.AddMinutes(minutes),
                    windows, null, null, null, null, null, null, null, "oauth", null, false), dir.FullName, account);
            }
            Assert.IsNull(Read(30, 10).Trends![0].Average);
            var second = Read(60, 15);
            Assert.AreEqual(75d, second.Trends![0].Forecast);
            Assert.AreEqual(5d, second.Trends[1].Used);
            Assert.IsTrue(second.Trends[1].Partial);
            Assert.AreEqual(5d, Read(60, 15).Trends![1].Used);
            Read(295, 40);
            var next = Read(310, 42);
            Assert.AreEqual(40d, next.Trends![0].Average);
            Assert.AreEqual(100d, next.Trends[0].Forecast);
            Assert.IsNull(Read(310, 42, "b").Trends![0].Average);
            Assert.AreEqual(7d, Read(310, 42, "c", true).Trends![1].Used);
            StringAssert.Contains(UsageReport.ToText([next]), "avg 40%");
            StringAssert.Contains(UsageReport.ToCompact([next], start), "est 100%");
            StringAssert.Contains(UsageReport.ToJson([next]), "\"average\": 40");
        }
        finally { dir.Delete(true); }
    }
}
