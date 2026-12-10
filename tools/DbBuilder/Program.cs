using DbBuilder;

return await RunAsync(args);

static async Task<int> RunAsync(string[] args)
{
    if (args.Length == 0)
    {
        PrintUsage();
        return 1;
    }

    string command = args[0].ToLowerInvariant();
    using CancellationTokenSource cancellationTokenSource = new(TimeSpan.FromMinutes(30));

    try
    {
        return command switch
        {
            "build" => await RunBuildAsync(args[1..], cancellationTokenSource.Token),
            "validate" => await RunValidateAsync(args[1..], cancellationTokenSource.Token),
            _ => Unknown(command),
        };
    }
    catch (OperationCanceledException ex)
    {
        if (cancellationTokenSource.IsCancellationRequested)
        {
            Console.Error.WriteLine("error: the run was cancelled (30 minute limit).");
        }
        else
        {
            Console.Error.WriteLine($"error: {ex.Message}");
        }

        return 1;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"error: {ex.Message}");
        return 1;
    }
}

static async Task<int> RunBuildAsync(string[] args, CancellationToken cancellationToken)
{
    var options = new BuildOptions { OutputDirectory = "" };
    string? previous = null;
    string? token = null;
    string entriesDirectory = "mods";

    for (int i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--entries":
                if (!TryTakeValue(args, ref i, out string? entriesValue))
                {
                    return MissingValue("--entries");
                }

                entriesDirectory = entriesValue;
                break;
            case "--out":
                if (!TryTakeValue(args, ref i, out string? outputDirectory))
                {
                    return MissingValue("--out");
                }

                options = options with { OutputDirectory = outputDirectory };
                break;
            case "--previous":
                if (!TryTakeValue(args, ref i, out previous))
                {
                    return MissingValue("--previous");
                }

                break;
            case "--token":
                if (!TryTakeValue(args, ref i, out token))
                {
                    return MissingValue("--token");
                }

                break;
            default:
                Console.Error.WriteLine($"error: unknown option '{args[i]}'.");
                return 1;
        }
    }

    if (string.IsNullOrEmpty(options.OutputDirectory))
    {
        Console.Error.WriteLine("error: --out is required for build.");
        return 1;
    }

    return await BuildCommand.RunAsync(
        options with
        {
            EntriesDirectory = entriesDirectory,
            Previous = previous,
            Token = token ?? Environment.GetEnvironmentVariable("GITHUB_TOKEN"),
        },
        cancellationToken);
}

static async Task<int> RunValidateAsync(string[] args, CancellationToken cancellationToken)
{
    var options = new ValidateOptions();
    string entriesDirectory = "mods";
    var files = new List<string>();
    string? summaryPath = null;
    string? token = null;

    for (int i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--entries":
                if (!TryTakeValue(args, ref i, out string? entriesValue))
                {
                    return MissingValue("--entries");
                }

                entriesDirectory = entriesValue;
                break;
            case "--files":
                i++;
                while (i < args.Length && !args[i].StartsWith("--", StringComparison.Ordinal))
                {
                    files.Add(args[i]);
                    i++;
                }

                i--;
                break;
            case "--summary":
                if (!TryTakeValue(args, ref i, out summaryPath))
                {
                    return MissingValue("--summary");
                }

                break;
            case "--token":
                if (!TryTakeValue(args, ref i, out token))
                {
                    return MissingValue("--token");
                }

                break;
            default:
                Console.Error.WriteLine($"error: unknown option '{args[i]}'.");
                return 1;
        }
    }

    return await ValidateCommand.RunAsync(
        options with
        {
            EntriesDirectory = entriesDirectory,
            Files = files,
            SummaryPath = summaryPath,
            Token = token ?? Environment.GetEnvironmentVariable("GITHUB_TOKEN"),
        },
        cancellationToken);
}

static bool TryTakeValue(string[] args, ref int index, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? value)
{
    index++;
    if (index < args.Length && !args[index].StartsWith("--", StringComparison.Ordinal))
    {
        value = args[index];
        return true;
    }

    value = null;
    return false;
}

static int MissingValue(string option)
{
    Console.Error.WriteLine($"error: {option} requires a value.");
    return 1;
}

static int Unknown(string command)
{
    Console.Error.WriteLine($"error: unknown command '{command}'.");
    PrintUsage();
    return 1;
}

static void PrintUsage()
{
    Console.WriteLine("""
        usage:
          DbBuilder build --entries <dir> --out <dir> [--previous <url-or-path>] [--token <value>]
          DbBuilder validate --entries <dir> [--files <changed files...>] [--summary <path>] [--token <value>]

        The GitHub token is read from --token or from the GITHUB_TOKEN environment variable.
        """);
}
