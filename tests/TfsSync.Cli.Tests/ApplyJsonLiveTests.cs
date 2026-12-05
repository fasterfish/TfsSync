using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace TfsSync.Cli.Tests;

public sealed class ApplyJsonLiveTests
{
    [Fact]
    public async Task Apply_Json_Live_WritesJsonAndPatchesManifest()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            # keep this comment
            defaults:
              project: P
              writeBack: true
            items:
              - key: alpha
                type: Task
                title: "Created"
            """);

        await using LoopbackHttpServer server = new LoopbackHttpServer();

        (int exitCode, string output) = CliRunner.Run(
            "apply",
            manifest,
            "--url",
            server.BaseUrl,
            "--auth",
            "none",
            "--json");

        exitCode.ShouldBe(0, output);
        output.TrimStart().StartsWith('{').ShouldBeTrue();
        output.ShouldNotContain("Created 1");

        using JsonDocument document = JsonDocument.Parse(output);
        JsonElement root = document.RootElement;
        root.GetProperty("dryRun").GetBoolean().ShouldBeFalse();
        root.GetProperty("writeBackApplied").GetBoolean().ShouldBeTrue();
        root.GetProperty("createdCount").GetInt32().ShouldBe(1);
        root.GetProperty("failedCount").GetInt32().ShouldBe(0);

        JsonElement item = root.GetProperty("items")[0];
        item.GetProperty("key").GetString().ShouldBe("alpha");
        item.GetProperty("outcome").GetString().ShouldBe("created");
        item.GetProperty("id").GetInt32().ShouldBe(501);

        string patched = await File.ReadAllTextAsync(manifest, TestContext.Current.CancellationToken);
        patched.ShouldContain("# keep this comment");
        patched.ShouldContain("  - key: alpha");
        patched.ShouldContain("    id: 501");
        patched.ShouldContain("    type: Task");
    }

    [Fact]
    public async Task Apply_NoWriteBack_DoesNotPatchManifest()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            defaults:
              project: P
              writeBack: true
            items:
              - key: alpha
                type: Task
                title: "Created"
            """);
        string original = await File.ReadAllTextAsync(manifest, TestContext.Current.CancellationToken);

        await using LoopbackHttpServer server = new LoopbackHttpServer();

        (int exitCode, string output) = CliRunner.Run(
            "apply",
            manifest,
            "--url",
            server.BaseUrl,
            "--auth",
            "none",
            "--no-write-back",
            "--json");

        exitCode.ShouldBe(0, output);
        (await File.ReadAllTextAsync(manifest, TestContext.Current.CancellationToken)).ShouldBe(original);

        using JsonDocument document = JsonDocument.Parse(output);
        document.RootElement.GetProperty("writeBackApplied").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public void Apply_BothWriteBackFlags_ReturnsInvalidInput()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            defaults:
              project: P
            items:
              - key: alpha
                type: Task
                title: "Created"
            """);

        (int exitCode, string output) = CliRunner.Run(
            "apply",
            manifest,
            "--write-back",
            "--no-write-back");

        exitCode.ShouldBe(2);
        output.ShouldContain("not both");
    }

    private sealed class LoopbackHttpServer : IAsyncDisposable
    {
        private const string ResponseBody = """{"id":501,"rev":1,"fields":{}}""";

        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cancellation = new();
        private readonly Task _serverTask;

        public LoopbackHttpServer()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            BaseUrl = $"http://127.0.0.1:{port}/";
            _serverTask = ServeOnceAsync(_cancellation.Token);
        }

        public string BaseUrl { get; }

        public async ValueTask DisposeAsync()
        {
            await _cancellation.CancelAsync();
            _listener.Stop();
            _listener.Dispose();
            try
            {
                await _serverTask;
            }
            catch (OperationCanceledException)
            {
                // Expected when the client closes before the request completes.
            }
            catch (SocketException)
            {
                // Expected when the listener closes while accepting a connection.
            }
            catch (IOException)
            {
                // Expected when the connection is torn down during shutdown.
            }

            _cancellation.Dispose();
        }

        private async Task ServeOnceAsync(CancellationToken cancellationToken)
        {
            using TcpClient client = await _listener.AcceptTcpClientAsync(cancellationToken);
            await using NetworkStream stream = client.GetStream();

            MemoryStream request = new MemoryStream();
            byte[] buffer = new byte[4096];
            int headerEnd = -1;
            int contentLength = 0;
            while (true)
            {
                int read = await stream.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                {
                    break;
                }

                await request.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                byte[] data = request.GetBuffer();

                if (headerEnd < 0)
                {
                    headerEnd = data.AsSpan(0, (int)request.Length).IndexOf("\r\n\r\n"u8);
                }

                if (headerEnd >= 0)
                {
                    contentLength = ReadContentLength(data.AsSpan(0, headerEnd));
                    int bodyBytes = (int)request.Length - (headerEnd + 4);
                    if (bodyBytes >= contentLength)
                    {
                        break;
                    }
                }
            }

            byte[] body = Encoding.UTF8.GetBytes(ResponseBody);
            string header = $"HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\n"
                + $"Content-Length: {body.Length}\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(header), cancellationToken);
            await stream.WriteAsync(body, cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }

        private static int ReadContentLength(ReadOnlySpan<byte> headerBytes)
        {
            string headers = Encoding.ASCII.GetString(headerBytes);
            foreach (string line in headers.Split("\r\n"))
            {
                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(
                        line["Content-Length:".Length..].Trim(),
                        System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out int length))
                {
                    return length;
                }
            }

            return 0;
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "tfssync-cli-tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public string WriteFile(string relativePath, string content)
        {
            string fullPath = System.IO.Path.Combine(Path, relativePath);
            File.WriteAllText(fullPath, content);
            return System.IO.Path.GetFullPath(fullPath);
        }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
