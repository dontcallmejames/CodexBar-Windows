using CodexBar.Core.Models;

namespace CodexBar.Cli;

/// <param name="Providers">Providers asked for by name; empty means the ones enabled in Settings.</param>
public sealed record CliOptions(
    IReadOnlyList<UsageProvider> Providers,
    bool Json = false,
    bool Compact = false,
    bool Help = false,
    bool Version = false,
    string? Error = null)
{
    public const string HelpText = """
        Usage: codexbar [usage] [options]

        Prints the current limits of the providers enabled in CodexBar Settings.

        Options:
          -p, --provider <names>  Only these providers, comma-separated (also works for disabled ones):
                                  codex, claude, cursor, gemini, copilot, antigravity
              --json              Print JSON instead of text
              --compact           Print one short line per provider: percent left and local reset time.
                                  Leaves out untouched limits that have no reset time.
              --version           Print the version
          -h, --help              Print this help

        Exit codes:
          0  at least one provider returned its limits
          1  no provider returned its limits
          2  invalid arguments
        """;

    public static CliOptions Parse(IReadOnlyList<string> args)
    {
        var options = new CliOptions([]);
        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "usage" when i == 0:
                    break;
                case "--json":
                    options = options with { Json = true };
                    break;
                case "--compact":
                    options = options with { Compact = true };
                    break;
                case "-h" or "--help":
                    options = options with { Help = true };
                    break;
                case "--version":
                    options = options with { Version = true };
                    break;
                case "-p" or "--provider":
                    if (i + 1 >= args.Count)
                    {
                        return options with { Error = $"{args[i]} needs a provider name." };
                    }

                    var providers = options.Providers.ToList();
                    foreach (var name in args[++i].Split(',', StringSplitOptions.TrimEntries))
                    {
                        // Matched by name because Enum.TryParse would also accept numbers.
                        var match = Enum.GetNames<UsageProvider>()
                            .FirstOrDefault(known => known.Equals(name, StringComparison.OrdinalIgnoreCase));
                        if (match is null)
                        {
                            return options with { Error = $"Unknown provider '{name}'." };
                        }

                        providers.Add(Enum.Parse<UsageProvider>(match));
                    }

                    options = options with { Providers = providers.Distinct().ToArray() };
                    break;
                default:
                    return options with { Error = $"Unknown argument '{args[i]}'." };
            }
        }

        return options is { Json: true, Compact: true }
            ? options with { Error = "--json and --compact can't be combined." }
            : options;
    }
}
