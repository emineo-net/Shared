using System.Net;
using System.Net.Sockets;
using System.Text;
using NetAi.LlmCore.Strata;

namespace NetAi.LlmCore.Tests.Strata;

/// <summary>Two apps are two instances with the same folder.</summary>
public sealed class StrataSharingTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "strata-sharing-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeStrata _server = new();
    private readonly List<StrataSharing> _apps = [];
    private int _stops;

    public void Dispose()
    {
        _apps.ForEach(a => a.Release(() => { }));
        _server.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    [Fact]
    public async Task Release_OtherAppStillUsesTheServer_OnlyTheLastOneStopsIt()
    {
        var first = CreateApp();
        var second = CreateApp();
        await LaunchAsync(first);
        Assert.Equal(StrataShare.Shared, await second.TryShareAsync(false, () => false));

        first.Release(Stop);
        Assert.Equal(0, _stops);

        second.Release(Stop);
        Assert.Equal(1, _stops);
    }

    [Fact]
    public async Task Release_Twice_StopsOnce()
    {
        var app = CreateApp();
        await LaunchAsync(app);

        app.Release(Stop);
        app.Release(Stop);

        Assert.Equal(1, _stops);
    }

    [Fact]
    public async Task Release_ServerOfAnotherProgram_IsNotStopped()
    {
        var app = CreateApp();
        Assert.Equal(StrataShare.Shared, await app.TryShareAsync(false, () => false));

        app.Release(Stop);

        Assert.Equal(0, _stops);
    }

    [Fact]
    public async Task Release_ServerWasReplacedByAnotherProgram_IsNotStopped()
    {
        var app = CreateApp();
        await LaunchAsync(app);
        _server.Started++;

        app.Release(Stop);

        Assert.Equal(0, _stops);
    }

    [Fact]
    public async Task Release_StartWasStoppedBeforeTheServerWasUp_StopsIt()
    {
        var app = CreateApp();
        using (await app.EnterAsync(DateTime.UtcNow.AddSeconds(5), () => false))
        {
            app.Launching();
            app.Release(Stop);
        }

        Assert.Equal(1, _stops);
    }

    [Fact]
    public void Release_ServerLeftFromACrashedApp_StopsIt()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "started.txt"), _server.Started.ToString());
        File.WriteAllText(Path.Combine(_directory, "1-crashed.user"), "");

        CreateApp().Release(Stop);

        Assert.Equal(1, _stops);
        Assert.Empty(Directory.GetFiles(_directory, "*.user"));
    }

    [Theory]
    [InlineData("inkling-2-mini", 32768, false, false, true)]
    [InlineData("inkling-2-mini", 32768, false, true, false)] // photos are asked about, the server reads none
    [InlineData("inkling-2-mini", 32768, true, true, true)]
    [InlineData("inkling-2-mini", 8192, true, false, false)]
    [InlineData("other", 32768, true, false, false)]
    public async Task TryShare_OnlyAServerThatFits(string family, int context, bool images, bool needsImages, bool fits)
    {
        (_server.Family, _server.Context, _server.Images) = (family, context, images);

        Assert.Equal(fits ? StrataShare.Shared : StrataShare.NotUsable, await CreateApp().TryShareAsync(needsImages, () => false));

        var user = CreateApp();
        user.Launching();
        Assert.Equal(fits ? StrataShare.Shared : StrataShare.InUse, await CreateApp().TryShareAsync(needsImages, () => false));
        user.Release(Stop);
    }

    [Fact]
    public async Task Enter_OtherAppIsStarting_WaitsForIt()
    {
        var turn = await CreateApp().EnterAsync(DateTime.UtcNow.AddSeconds(5), () => false);
        var second = CreateApp();
        Assert.Null(await second.EnterAsync(DateTime.UtcNow, () => false));
        Assert.Null(await second.EnterAsync(DateTime.UtcNow.AddSeconds(5), () => true));

        var waiting = second.EnterAsync(DateTime.UtcNow.AddSeconds(10), () => false);
        turn!.Dispose();

        using var next = await waiting;
        Assert.NotNull(next);
    }

    private StrataSharing CreateApp()
    {
        var app = new StrataSharing(_server.Port, _directory);
        _apps.Add(app);
        return app;
    }

    private static async Task LaunchAsync(StrataSharing app)
    {
        using var turn = await app.EnterAsync(DateTime.UtcNow.AddSeconds(5), () => false);
        app.Launching();
        app.Launched();
    }

    private void Stop()
    {
        _stops++;
    }

    /// <summary>Answers /health and /v1/models like Strata.</summary>
    private sealed class FakeStrata : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        public FakeStrata()
        {
            _listener.Start();
            _ = Task.Run(ServeAsync);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public string Family { get; set; } = "inkling-2-mini";
        public int Context { get; set; } = 32768;
        public bool Images { get; set; }
        public long Started { get; set; } = 1_790_000_000;

        public void Dispose()
        {
            _listener.Stop();
        }

        private async Task ServeAsync()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync();
                    var stream = client.GetStream();
                    using var reader = new StreamReader(stream, leaveOpen: true);
                    var request = await reader.ReadLineAsync() ?? "";
                    while (await reader.ReadLineAsync() is { Length: > 0 })
                    {
                    }

                    var body = request.Contains("/health")
                        ? "{\"family\":\"" + Family + "\",\"max_context\":" + Context + ",\"images\":" + (Images ? "true" : "false") + "}"
                        : "{\"data\":[{\"id\":\"m\",\"created\":" + Started + "}]}";
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(
                        $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"));
                }
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or IOException or InvalidOperationException)
            {
                // test over
            }
        }
    }
}
