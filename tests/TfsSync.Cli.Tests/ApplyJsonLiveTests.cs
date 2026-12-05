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
            writeBack: true
            tfs:
              project: P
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
            writeBack: true
            tfs:
              project: P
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
            tfs:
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

    [Fact]
    public async Task Apply_CreatedItemWithForwardLink_StaysCreatedAndIsWrittenBack()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            writeBack: true
            tfs:
              project: P
            items:
              - key: alpha
                type: Task
                title: "Links forward"
                links:
                  related: beta
              - key: beta
                type: Task
                title: "Forward target"
            """);

        int creates = 0;
        await using LoopbackHttpServer server = new LoopbackHttpServer(
            requestCount: 4,
            respond: (_, method) =>
            {
                if (method == "POST")
                {
                    creates++;
                    return $$"""{"fields":{},"id":{{500 + creates}},"rev":1}""";
                }

                return method == "PATCH"
                    ? """{"id":501,"rev":2,"fields":{}}"""
                    : """{"id":501,"rev":1,"fields":{}}""";
            });

        (int exitCode, string output) = CliRunner.Run(
            "apply",
            manifest,
            "--url",
            server.BaseUrl,
            "--auth",
            "none",
            "--json");

        exitCode.ShouldBe(0, output);
        using JsonDocument document = JsonDocument.Parse(output);
        JsonElement root = document.RootElement;
        root.GetProperty("writeBackApplied").GetBoolean().ShouldBeTrue();
        root.GetProperty("createdCount").GetInt32().ShouldBe(2);

        JsonElement alpha = root.GetProperty("items")[0];
        alpha.GetProperty("outcome").GetString().ShouldBe("created");
        alpha.GetProperty("id").GetInt32().ShouldBe(501);
        alpha.GetProperty("message").GetString().ShouldBe("Task (rev 1); 1 relation link added");

        string patched = await File.ReadAllTextAsync(manifest, TestContext.Current.CancellationToken);
        patched.ShouldContain("  - key: alpha");
        patched.ShouldContain("    id: 501");
        patched.ShouldContain("  - key: beta");
        patched.ShouldContain("    id: 502");
    }

    [Fact]
    public async Task Apply_DeferredLinkFails_StillWritesBackCreatedId()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            writeBack: true
            tfs:
              project: P
            items:
              - key: alpha
                type: Task
                title: "Links forward"
                links:
                  related: beta
              - key: beta
                type: Task
                title: "Fails"
            """);

        int creates = 0;
        await using LoopbackHttpServer server = new(
            requestCount: 2,
            respond: (_, method) => method == "POST"
                ? $$"""{"fields":{},"id":{{500 + ++creates}},"rev":1}"""
                : """{"id":501,"rev":1,"fields":{}}""",
            status: (index, _) => index == 1 ? HttpStatusCode.BadRequest : HttpStatusCode.OK);

        (int exitCode, string output) = CliRunner.Run(
            "apply",
            manifest,
            "--url",
            server.BaseUrl,
            "--auth",
            "none",
            "--json");

        exitCode.ShouldBe(1, output);
        using JsonDocument document = JsonDocument.Parse(output);
        JsonElement root = document.RootElement;
        root.GetProperty("writeBackApplied").GetBoolean().ShouldBeTrue();

        JsonElement alpha = root.GetProperty("items")[0];
        alpha.GetProperty("outcome").GetString().ShouldBe("failed");
        alpha.GetProperty("id").GetInt32().ShouldBe(501);

        string patched = await File.ReadAllTextAsync(manifest, TestContext.Current.CancellationToken);
        patched.ShouldContain("  - key: alpha");
        patched.ShouldContain("    id: 501");
    }

    private sealed class LoopbackHttpServer : IAsyncDisposable
    {
        private const string ResponseBody = """{"id":501,"rev":1,"fields":{}}""";

        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cancellation = new();
        private readonly Task _serverTask;
        private readonly int _requestCount;
        private readonly Func<int, string, string>? _respond;
        private readonly Func<int, string, HttpStatusCode>? _status;

        public LoopbackHttpServer(
            int requestCount = 1,
            Func<int, string, string>? respond = null,
            Func<int, string, HttpStatusCode>? status = null)
        {
            _requestCount = requestCount;
            _respond = respond;
            _status = status;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            BaseUrl = $"http://127.0.0.1:{port}/";
            _serverTask = ServeAsync(_cancellation.Token);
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

        private async Task ServeAsync(CancellationToken cancellationToken)
        {
            for (int index = 0; index < _requestCount; index++)
            {
                using TcpClient client = await _listener.AcceptTcpClientAsync(cancellationToken);
                await using NetworkStream stream = client.GetStream();

                byte[] requestBytes = await ReadRequestAsync(stream, cancellationToken);
                string method = ReadMethod(requestBytes);
                byte[] body = Encoding.UTF8.GetBytes(_respond?.Invoke(index, method) ?? ResponseBody);
                HttpStatusCode status = _status?.Invoke(index, method) ?? HttpStatusCode.OK;
                string header = $"HTTP/1.1 {(int)status} {status}\r\nContent-Type: application/json; charset=utf-8\r\n"
                    + $"Content-Length: {body.Length}\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(header), cancellationToken);
                await stream.WriteAsync(body, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }
        }

        private static async Task<byte[]> ReadRequestAsync(
            NetworkStream stream,
            CancellationToken cancellationToken)
        {
            using MemoryStream request = new MemoryStream();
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

            return request.ToArray();
        }

        private static string ReadMethod(ReadOnlySpan<byte> requestBytes)
        {
            int space = requestBytes.IndexOf((byte)' ');
            return space <= 0 ? string.Empty : Encoding.ASCII.GetString(requestBytes[..space]);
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
