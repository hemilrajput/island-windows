using System.Text;
using Island.Core.Protocol;
using Island.Core.Tasks;

namespace Island.Core.Tests.Protocol;

public class StatusProtocolTests
{
    /// <summary>The request example in INTEGRATIONS.md.</summary>
    private const string Example = """
        {"version":1,"eventId":"cd01cf3f-46e2-4213-af07-535370bbf05a","runId":"a40b56a4-c69f-48ef-934d-2121b5e56784",
        "sequence":2,"source":"buildCli","project":"web","activity":"test","state":"failed",
        "occurredAt":"2026-12-30T09:00:09Z","exitCode":1}
        """;

    [Fact]
    public void Documented_request_round_trips()
    {
        TaskReport report = Read(Example).Report!;
        Assert.Equal((TaskSource.BuildCli, "web", TaskActivity.Test, TaskState.Failed, 1),
            (report.Source, report.Project, report.Activity, report.State, report.ExitCode));
        Assert.Equal(report, StatusProtocol.ReadRequest(StatusProtocol.WriteRequest(report)).Report);
        Assert.True(report.IsValid(new DateTimeOffset(2026, 12, 30, 9, 0, 10, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData("\"version\":1", "\"version\":2", StatusResult.UnsupportedVersion)]
    [InlineData("\"version\":1", "\"version\":\"1\"", StatusResult.Invalid)]
    [InlineData("\"exitCode\":1", "\"exitCode\":\"1\"", StatusResult.Invalid)]
    [InlineData("\"exitCode\":1", "\"exitCode\":null", StatusResult.Invalid)]
    [InlineData("\"exitCode\":1", "\"exitCode\":1.5", StatusResult.Invalid)]
    [InlineData("\"exitCode\":1", "\"exitCode\":9999999999", StatusResult.Invalid)]
    [InlineData("\"exitCode\":1", "\"exitCode\":1,\"command\":\"calc\"", StatusResult.Invalid)]
    [InlineData("\"exitCode\":1", "\"exitCode\":1,\"exitCode\":1", StatusResult.Invalid)]
    [InlineData("\"exitCode\":1", "\"exitCode\":[1]", StatusResult.Invalid)]
    [InlineData("\"buildCli\"", "\"synthetic\"", StatusResult.Invalid)]
    [InlineData("\"buildCli\"", "\"BuildCli\"", StatusResult.Invalid)]
    [InlineData("\"failed\"", "\"stale\"", StatusResult.Invalid)]
    [InlineData("\"web\"", "\"\\ud800\"", StatusResult.Invalid)]
    [InlineData("09Z", "09", StatusResult.Invalid)]
    [InlineData("09Z", "09+02:00", StatusResult.Invalid)]
    [InlineData("cd01cf3f-46e2-4213-af07-535370bbf05a", "{x}", StatusResult.Invalid)]
    public void Rejects_changed_field(string from, string to, StatusResult expected)
    {
        StatusRequest request = Read(Example.Replace(from, to));
        Assert.Null(request.Report);
        Assert.Equal(expected, request.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{")]
    public void Rejects_other_documents(string json) => Assert.Equal(StatusResult.Invalid, Read(json).Error);

    [Fact]
    public void Rejects_bad_encoding_and_random_bytes_without_throwing()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(Example);
        bytes[Example.IndexOf("web", StringComparison.Ordinal)] = 0xFF;
        Assert.Equal(StatusResult.Invalid, StatusProtocol.ReadRequest(bytes).Error);
        Assert.Equal(StatusResult.Invalid, StatusProtocol.ReadRequest(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'{', (byte)'}' }).Error);

        var random = new Random(5);
        for (int i = 0; i < 20_000; i++)
        {
            byte[] mutated = Encoding.UTF8.GetBytes(Example);
            for (int j = random.Next(1, 4); j > 0; j--)
            {
                mutated[random.Next(mutated.Length)] = (byte)random.Next(256);
            }

            StatusRequest request = StatusProtocol.ReadRequest(mutated);
            Assert.True(request.Report is null != request.Error is null);
        }
    }

    [Fact]
    public void Lengths_are_bounded()
    {
        Assert.Equal(5, StatusProtocol.ReadLength(StatusProtocol.Frame(new byte[5]), 8192));
        Assert.Equal(8192, StatusProtocol.ReadLength(new byte[] { 0, 0x20, 0, 0 }, 8192));
        Assert.Null(StatusProtocol.ReadLength(new byte[] { 1, 0x20, 0, 0 }, 8192));
        Assert.Null(StatusProtocol.ReadLength(new byte[4], 8192));
        Assert.Null(StatusProtocol.ReadLength(new byte[] { 255, 255, 255, 255 }, 8192));
    }

    [Fact]
    public void Replies_round_trip()
    {
        foreach (StatusResult result in Enum.GetValues<StatusResult>())
        {
            var reply = new StatusReply(Guid.NewGuid(), result);
            byte[] bytes = StatusProtocol.WriteReply(reply);
            Assert.InRange(bytes.Length, 1, StatusProtocol.MaximumReplyBytes);
            Assert.Equal(reply, StatusProtocol.ReadReply(bytes));
        }

        Assert.Equal(new StatusReply(null, StatusResult.Invalid),
            StatusProtocol.ReadReply(StatusProtocol.WriteReply(new StatusReply(null, StatusResult.Invalid))));
    }

    [Theory]
    [InlineData("--state running", true)]
    [InlineData("--state running --progress 40 --dry-run", true)]
    [InlineData("--state succeeded --exit-code 0", true)]
    [InlineData("--state failed --exit-code -1073741510", true)]
    [InlineData("--state failed", false)]
    [InlineData("--state succeeded --exit-code 1", false)]
    [InlineData("--state finished", false)]
    [InlineData("--state running --state running", false)]
    [InlineData("--state", false)]
    [InlineData("--state running --command calc", false)]
    [InlineData("--state running --progress 101", false)]
    public void Command_line_is_validated(string options, bool valid)
    {
        string[] args = [.. $"--run {Guid.NewGuid()} --sequence 1 --project web --activity build {options}".Split(' ')];
        ReportArguments parsed = ReportArguments.Parse(args, Guid.NewGuid(), DateTimeOffset.UtcNow);
        Assert.Equal(valid, parsed.Report is not null);
        Assert.Equal(!valid, parsed.Problem is not null);
    }

    private static StatusRequest Read(string json) => StatusProtocol.ReadRequest(Encoding.UTF8.GetBytes(json));
}
