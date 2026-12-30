using System.Globalization;
using Island.Core.Tasks;

namespace Island.Core.Protocol;

/// <summary>Parsed form of "island report". A problem never repeats the supplied value.</summary>
public sealed record ReportArguments(TaskReport? Report, bool DryRun, string? Problem)
{
    public static ReportArguments Parse(IReadOnlyList<string> args, Guid eventId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(args);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        bool dryRun = false;
        for (int i = 0; i < args.Count; i++)
        {
            if (args[i] == "--dry-run")
            {
                dryRun = true;
            }
            else if (args[i] is not ("--run" or "--sequence" or "--project" or "--activity" or "--state"
                or "--exit-code" or "--progress"))
            {
                return Fail("unknown option");
            }
            else if (i + 1 >= args.Count)
            {
                return Fail($"{args[i]} needs a value");
            }
            else if (!values.TryAdd(args[i], args[++i]))
            {
                return Fail($"{args[i - 1]} was given twice");
            }
        }

        if (!Guid.TryParse(values.GetValueOrDefault("--run"), out Guid run))
        {
            return Fail("--run must be a UUID");
        }

        if (!long.TryParse(values.GetValueOrDefault("--sequence"), NumberStyles.None, CultureInfo.InvariantCulture, out long sequence))
        {
            return Fail("--sequence must be a positive integer");
        }

        TaskActivity? activity = values.GetValueOrDefault("--activity") switch
        {
            "build" => TaskActivity.Build,
            "test" => TaskActivity.Test,
            _ => null,
        };
        if (activity is null)
        {
            return Fail("--activity must be build or test");
        }

        TaskState? state = values.GetValueOrDefault("--state") switch
        {
            "running" => TaskState.Running,
            "waiting" => TaskState.Waiting,
            "succeeded" => TaskState.Succeeded,
            "failed" => TaskState.Failed,
            "cancelled" => TaskState.Cancelled,
            _ => null,
        };
        if (state is null)
        {
            return Fail("--state must be running, waiting, succeeded, failed or cancelled");
        }

        if (!TryOptional("--exit-code", out int? exitCode) || !TryOptional("--progress", out int? progress))
        {
            return Fail("--exit-code and --progress must be integers");
        }

        var report = new TaskReport(
            eventId, run, sequence, TaskSource.BuildCli, values.GetValueOrDefault("--project") ?? string.Empty,
            activity.Value, state.Value, now, exitCode, progress);
        return report.IsValid(now)
            ? new ReportArguments(report, dryRun, null)
            : Fail("the values do not fit together; see island --help");

        bool TryOptional(string key, out int? value)
        {
            value = null;
            if (!values.TryGetValue(key, out string? text))
            {
                return true;
            }

            bool valid = int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number);
            value = number;
            return valid;
        }

        static ReportArguments Fail(string problem) => new(null, false, problem);
    }
}
