using System.Text;
using Island.Cli;
using Island.Core.Protocol;
using Island.Windows.Ipc;

const string Help = """
    Reports the status of a build or test to Island on this PC. It never starts work.

    island report --run <uuid> --sequence <n> --project <alias> --activity build|test
                  --state running|waiting|succeeded|failed|cancelled
                  [--exit-code <n>] [--progress 0-100] [--dry-run]

      --run        One UUID for each build or test run.
      --sequence   1, 2, 3... Must increase within a run.
      --project    1 to 32 letters, digits, - or _. Avoid private names.
      --exit-code  Required for succeeded (0) and failed (not 0).
      --progress   Only while running.
      --dry-run    Show what would be sent, without sending it.

    Exit code 0 means the options were valid, even if Island is closed.
    Exit code 2 means the options were not valid.

    island claude                 Show what connecting Claude Code would change.
    island claude --connect       Add Island's hooks to your Claude Code settings.
    island claude --disconnect    Remove only the hooks that Island added.
    island claude --uninstall     Remove the hooks that start this copy, in every Claude settings folder.
    """;

if (args is ["hook", ..])
{
    return await HookCommand.RunAsync(args);
}

if (args is [] or ["--help" or "-h" or "help"] or ["report", "--help" or "-h"])
{
    Console.WriteLine(Help);
    return 0;
}

if (args[0] == "claude")
{
    return ConnectCommand.Run(args[1..]);
}

if (args[0] != "report")
{
    Console.Error.WriteLine("island: unknown command; see island --help");
    return 2;
}

ReportArguments parsed = ReportArguments.Parse(args[1..], Guid.NewGuid(), DateTimeOffset.UtcNow);
if (parsed.Report is not { } report)
{
    Console.Error.WriteLine($"island: {parsed.Problem}");
    return 2;
}

if (parsed.DryRun)
{
    Console.WriteLine(Encoding.UTF8.GetString(StatusProtocol.WriteRequest(report, indented: true)));
    return 0;
}

// Reporting is best effort: a closed or busy Island must never fail the caller's build.
byte[]? reply = await LocalSender.SendAsync("Status", StatusProtocol.WriteRequest(report));
if (reply is not null && StatusProtocol.ReadReply(reply) is { Result: not (StatusResult.Accepted or StatusResult.Duplicate) } result)
{
    Console.Error.WriteLine($"island: report was not used ({result.Result})");
}

return 0;
