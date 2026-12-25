using CodexBar.Core.Models;
using CodexBar.Core.Paths;
using CodexBar.Core.Providers.Antigravity;
using CodexBar.Core.Providers.Claude;
using CodexBar.Core.Providers.Codex;
using CodexBar.Core.Providers.Copilot;
using CodexBar.Core.Providers.Cursor;
using CodexBar.Core.Providers.Gemini;
using CodexBar.Core.Settings;

namespace CodexBar.Core.Providers;

/// <summary>
/// Creates the live usage providers. Shared by the tray app and the command line so both
/// read limits through the same code and settings.
/// </summary>
public sealed class UsageProviderFactory : IDisposable
{
    private readonly IAppPaths paths;
    private readonly HttpClient httpClient;
    private readonly HttpClient antigravityHttpClient;

    public UsageProviderFactory(IAppPaths paths)
    {
        this.paths = paths;
        httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        // Dedicated client that trusts the Antigravity language server's self-signed loopback cert.
        // Kept separate from httpClient so this bypass never applies to any other provider.
        antigravityHttpClient = new HttpClient(new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (request, _, _, _) =>
                // DnsSafeHost normalizes the IPv6 literal: Uri.Host returns "[::1]" (bracketed),
                // DnsSafeHost returns "::1", so the loopback bypass also covers IPv6 connections.
                request.RequestUri?.DnsSafeHost is "127.0.0.1" or "::1" or "localhost"
        })
        {
            Timeout = TimeSpan.FromSeconds(10)
        };
    }

    /// <summary>The general-purpose client, also used by the app for update checks.</summary>
    public HttpClient HttpClient => httpClient;

    public IReadOnlyList<IUsageProvider> CreateEnabled(AppSettings settings) =>
        Create(settings.EnabledProviders(), settings);

    public IReadOnlyList<IUsageProvider> Create(IEnumerable<UsageProvider> providers, AppSettings settings) =>
        providers.Select(provider => Create(provider, settings)).ToArray();

    private IUsageProvider Create(UsageProvider provider, AppSettings settings) => provider switch
    {
        UsageProvider.Codex => new CodexProvider(httpClient, paths),
        UsageProvider.Claude => new ClaudeProvider(httpClient, paths, manualCookieHeader: settings.ClaudeManualCookieHeader),
        UsageProvider.Cursor => new CursorProvider(httpClient, settings.CursorManualCookieHeader),
        UsageProvider.Gemini => new GeminiProvider(httpClient, paths),
        UsageProvider.Copilot => new CopilotProvider(httpClient),
        UsageProvider.Antigravity => new AntigravityProvider(antigravityHttpClient, new WindowsAntigravityProcessLocator()),
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, "Unknown provider."),
    };

    public void Dispose()
    {
        httpClient.Dispose();
        antigravityHttpClient.Dispose();
    }
}
