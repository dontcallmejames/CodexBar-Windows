using CodexBar.Core.Models;
using CodexBar.Cli;

namespace CodexBar.Tests;

[TestClass]
public class UsageTrendTests
{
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
