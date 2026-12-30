using System.Diagnostics;
using System.IO;
using Island.Windows.Windowing;

namespace Island.Windows.Tests;

/// <summary>Runs the built command and wrapper as separate processes, with Island closed or not listening.</summary>
public class CommandLineTests
{
    private static readonly string Root = FindRoot();
    private static readonly string Cli = Path.Combine(
        Root, "src", "Island.Cli", "bin", new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name, "net10.0-windows", "island.exe");

    [Theory]
    [InlineData("hook claude", "{\"hook_event_name\":\"UserPromptSubmit\",\"session_id\":\"test\",\"prompt\":\"fake-secret\"}")]
    [InlineData("hook claude", "not json")]
    [InlineData("hook unknown", "")]
    [InlineData("hook", "")]
    public void Hook_is_silent_and_succeeds(string arguments, string input) =>
        Assert.Equal((0, "", ""), Run(Cli, arguments, input));

    [Fact]
    public void Command_validates_without_echoing_values()
    {
        (int code, _, string error) = Run(Cli, "report --run fake-secret");
        Assert.Equal(2, code);
        Assert.DoesNotContain("fake-secret", error);
        (code, string output, _) = Run(Cli,
            $"report --run {Guid.NewGuid()} --sequence 1 --project web --activity build --state running --dry-run");
        Assert.Equal(0, code);
        Assert.Contains("\"source\": \"buildCli\"", output);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void Wrapper_keeps_exit_code_and_output(int exitCode)
    {
        string script = Path.Combine(Root, "scripts", "island-run.ps1");
        (int code, string output, _) = Run("powershell.exe",
            $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Project web -Activity build cmd.exe /c \"echo built& exit {exitCode}\"",
            path: Path.GetDirectoryName(Cli));
        Assert.Equal(exitCode, code);
        Assert.Equal("built", output.Trim());
    }

    [Fact]
    public void Connect_command_edits_only_the_chosen_folder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "IslandTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "settings.json");
        try
        {
            File.WriteAllText(file, "{\"model\":\"opus\"}");
            Assert.Contains("Connected: no", Run(Cli, "claude", claudeFolder: folder).Output);
            Assert.Equal("{\"model\":\"opus\"}", File.ReadAllText(file));
            Assert.Equal(0, Run(Cli, "claude --connect", claudeFolder: folder).Code);
            Assert.Contains("island.exe", File.ReadAllText(file));
            Assert.Equal(0, Run(Cli, "claude --disconnect", claudeFolder: folder).Code);
            Assert.DoesNotContain("island", File.ReadAllText(file));
            Assert.Contains("opus", File.ReadAllText(file));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public unsafe void Process_entry_matches_the_x64_sdk() => Assert.Equal(568, sizeof(SourceWindow.ProcessEntry));

    private static (int Code, string Output, string Error) Run(
        string file, string arguments, string input = "", string? path = null, string? claudeFolder = null)
    {
        var start = new ProcessStartInfo(file, arguments)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true,
        };
        start.Environment["CLAUDE_CONFIG_DIR"] = claudeFolder ?? Path.Combine(Path.GetTempPath(), "IslandTests-none");
        if (path is not null)
        {
            start.Environment["PATH"] = path + ";" + start.Environment["PATH"];
        }

        using Process process = Process.Start(start)!;
        process.StandardInput.Write(input);
        process.StandardInput.Close();
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        Assert.True(process.WaitForExit(20_000));
        return (process.ExitCode, output, error.Result);
    }

    private static string FindRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Island.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new DirectoryNotFoundException("Island.slnx was not found.");
    }
}
