using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Tamp;
using Xunit;
using Xunit.Abstractions;

namespace Tamp.Yarn.V4.IntegrationTests;

/// <summary>
/// Exercises the wrapper against a real Yarn 4 install. Stages a tiny
/// throwaway project per test (or shared via the class fixture) and
/// runs the verb being tested.
/// </summary>
public sealed class YarnIntegrationTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly AbsolutePath _workdir;

    public YarnIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
        _workdir = AbsolutePath.Create(Path.Combine(Path.GetTempPath(), $"tamp-yarn-it-{Guid.NewGuid():N}"));
        Directory.CreateDirectory(_workdir.Value);

        // Minimum package.json that Yarn Berry will accept.
        var pkg = @"{ ""name"": ""tamp-yarn-smoke"", ""packageManager"": ""yarn@4.5.3"", ""private"": true, ""scripts"": { ""hello"": ""node -e \""console.log('hi from yarn run')\"""" } }";
        File.WriteAllText(Path.Combine(_workdir.Value, "package.json"), pkg);

        // Bootstrap yarn 4 (.yarnrc.yml with nodeLinker is what HoldFast uses).
        File.WriteAllText(Path.Combine(_workdir.Value, ".yarnrc.yml"), "nodeLinker: node-modules\n");
    }

    private static Tool ResolveTool()
    {
        // We want Yarn Berry 4.x (managed via corepack), NOT a Brew /
        // global Yarn 1 install — Berry's CLI surface is what we wrap.
        // Walk PATH and pick the first yarn whose --version reports 4.x.
        // On Windows, corepack creates yarn.cmd / yarn.ps1 / yarn.exe
        // rather than a bare `yarn` executable.
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        var candidateNames = OperatingSystem.IsWindows()
            ? new[] { "yarn.cmd", "yarn.exe", "yarn.bat", "yarn.ps1", "yarn" }
            : new[] { "yarn" };

        foreach (var dir in pathEnv.Split(Path.PathSeparator))
        {
            if (string.IsNullOrEmpty(dir)) continue;
            foreach (var name in candidateNames)
            {
                var candidate = Path.Combine(dir, name);
                if (!File.Exists(candidate)) continue;
                try
                {
                    var psi = new System.Diagnostics.ProcessStartInfo(candidate, "--version")
                    {
                        RedirectStandardOutput = true,
                        UseShellExecute = false,
                        // Windows .cmd / .bat must launch via cmd.exe.
                        // UseShellExecute=false + a .cmd file works on
                        // .NET 6+ which uses cmd.exe internally.
                    };
                    using var p = System.Diagnostics.Process.Start(psi);
                    if (p is null) continue;
                    var version = p.StandardOutput.ReadToEnd().Trim();
                    p.WaitForExit();
                    if (version.StartsWith("4.", StringComparison.Ordinal))
                        return new Tool(AbsolutePath.Create(candidate));
                }
                catch { /* skip and keep looking */ }
            }
        }
        throw new InvalidOperationException(
            "Yarn Berry 4.x not found on PATH. Install with: corepack enable && corepack prepare yarn@4 --activate");
    }

    private CaptureResult Run(CommandPlan plan)
    {
        _output.WriteLine($"$ {plan.Executable} {string.Join(' ', plan.Arguments)}");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var result = ProcessRunner.Capture(plan);
        foreach (var line in result.Lines)
            _output.WriteLine($"  [{line.Type}] {line.Text}");
        _output.WriteLine($"  → exit {result.ExitCode} after {clock.Elapsed}");
        return result;
    }

    [Fact]
    public void Install_Succeeds_On_Minimal_Project()
    {
        // Yarn auto-enables immutable mode under CI=true (defensive
        // default — block "implicit lockfile creation" in CI). Our
        // bare install test creates the lockfile from scratch, so
        // override that auto-immutable for this test specifically.
        var tool = ResolveTool();
        var plan = Yarn.Install(tool, s => s
            .SetWorkingDirectory(_workdir.Value)
            .SetEnvironmentVariable("YARN_ENABLE_IMMUTABLE_INSTALLS", "false"));
        var result = Run(plan);
        Assert.Equal(0, result.ExitCode);
        Assert.True(File.Exists(Path.Combine(_workdir.Value, "yarn.lock")),
            "Expected yarn.lock after install.");
    }

    [Fact]
    public void Install_Immutable_Without_Lockfile_Fails_Fast()
    {
        // CI gate: without a lockfile, --immutable should fail rather
        // than create one silently.
        var tool = ResolveTool();
        var plan = Yarn.Install(tool, s => s
            .SetWorkingDirectory(_workdir.Value)
            .SetImmutable());
        var result = Run(plan);
        Assert.NotEqual(0, result.ExitCode);
    }

    private void EnsureInstalled(Tool tool)
    {
        Run(Yarn.Install(tool, s => s
            .SetWorkingDirectory(_workdir.Value)
            .SetEnvironmentVariable("YARN_ENABLE_IMMUTABLE_INSTALLS", "false"))).ThrowOnFailure();
    }

    [Fact]
    public void Run_Script_Executes_Node_And_Prints_Hello()
    {
        var tool = ResolveTool();
        EnsureInstalled(tool);

        var plan = Yarn.Run(tool, s => s
            .SetScript("hello")
            .SetWorkingDirectory(_workdir.Value));
        var result = Run(plan);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains(result.StdoutLines, l => l.Contains("hi from yarn run"));
    }

    [Fact]
    public void WorkspacesList_On_Single_Package_Returns_The_Root()
    {
        var tool = ResolveTool();
        EnsureInstalled(tool);

        var plan = YarnWorkspaces.List(tool, s => s
            .SetWorkingDirectory(_workdir.Value)
            .SetJson());
        var result = Run(plan);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains(result.StdoutLines, l => l.Contains("tamp-yarn-smoke"));
    }

    [Fact]
    public void Raw_Config_Get_Returns_Configured_Value()
    {
        var tool = ResolveTool();
        EnsureInstalled(tool);

        var plan = Yarn.Raw(tool, "config", "get", "nodeLinker");
        plan = plan with { WorkingDirectory = _workdir.Value };
        var result = Run(plan);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains(result.StdoutLines, l => l.Contains("node-modules"));
    }

    [Fact]
    public void NpmAuthToken_Becomes_Yarns_npmAuthToken_Setting()
    {
        var tool = ResolveTool();
        var token = new Secret("npm auth", "made-up-token");
        var withToken = Yarn.Install(tool, s => s.SetWorkingDirectory(_workdir.Value).SetNpmAuthToken(token));

        var result = Run(Yarn.Raw(tool, "config", "get", "npmAuthToken", "--no-redacted") with
        {
            WorkingDirectory = _workdir.Value,
            Environment = withToken.Environment,
        });

        Assert.Equal(0, result.ExitCode);
        Assert.Contains(result.StdoutLines, l => l.Trim() == "made-up-token");
    }

    [Theory]
    [InlineData("")]
    // The workaround that builds needed before 0.2.1 must keep working.
    [InlineData("npmAuthToken: \"${NPM_CONFIG_TOKEN}\"\n")]
    [InlineData("npmRegistries:\n  \"REGISTRY\":\n    npmAuthToken: \"${NPM_CONFIG_TOKEN}\"\n")]
    public async Task NpmAuthToken_Reaches_The_Registry(string yarnrc)
    {
        var tool = ResolveTool();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var registry = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
        File.AppendAllText(Path.Combine(_workdir.Value, ".yarnrc.yml"),
            $"npmRegistryServer: \"{registry}\"\nunsafeHttpWhitelist: [\"127.0.0.1\"]\n" + yarnrc.Replace("REGISTRY", registry));
        var request = AnswerOneWhoami(listener);

        var result = Run(YarnNpm.Whoami(tool, s => s
            .SetWorkingDirectory(_workdir.Value)
            .SetNpmAuthToken(new Secret("npm auth", "made-up-token"))));

        Assert.Equal(0, result.ExitCode);
        var headers = await request.WaitAsync(TimeSpan.FromSeconds(180)); // hang guard
        Assert.Contains(headers, h => h.Equals("authorization: Bearer made-up-token", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Lines, l => l.Text.Contains("tamp-tester"));
    }

    /// <summary>A one-request npm registry. Returns the request line and headers it was sent.</summary>
    private static async Task<List<string>> AnswerOneWhoami(TcpListener listener)
    {
        using var client = await listener.AcceptTcpClientAsync();
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
        var lines = new List<string>();
        while (await reader.ReadLineAsync() is { Length: > 0 } line) lines.Add(line);

        const string body = "{\"username\":\"tamp-tester\"}";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"));
        return lines;
    }

    public void Dispose()
    {
        try { Directory.Delete(_workdir.Value, recursive: true); } catch { }
    }
}
