using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PhotoLiker.Shared;

namespace PhotoLiker.VoiceOver
{
    /// <summary>The two ends of a conversation with an MCP server: a line goes out, a line comes in (the messages of MCP over a standard input and output are JSON, one to a line).</summary>
    public interface IMcpChannel : IDisposable
    {
        Task SendAsync(string line, CancellationToken cancellationToken);

        /// <summary>The next line the server writes; null when it has gone.</summary>
        Task<string?> ReceiveAsync(CancellationToken cancellationToken);
    }

    /// <summary>An MCP server that is a program: started with its arguments, its standard input and output are the channel, its messages to the error output are collected.</summary>
    public sealed class McpProcess : IMcpChannel
    {
        private readonly Process _process;
        private readonly StringBuilder _errors = new();

        private McpProcess(Process process) => _process = process;

        /// <summary>What the program wrote to its error output so far (what it says when it cannot start or stops).</summary>
        public string Errors
        {
            get
            {
                lock (_errors)
                    return _errors.ToString();
            }
        }

        /// <exception cref="VoiceOverException">The program could not be started (<see cref="VoiceOverFailure.FilmCraftMissing"/>).</exception>
        public static McpProcess Start(string executable, IEnumerable<string> arguments)
        {
            var start = new ProcessStartInfo(executable)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var argument in arguments)
                start.ArgumentList.Add(argument);

            Process process;
            try
            {
                process = Process.Start(start) ?? throw new VoiceOverException($"{executable} did not start.", VoiceOverFailure.FilmCraftMissing);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                throw new VoiceOverException($"{executable} could not be started: {ex.Message}", VoiceOverFailure.FilmCraftMissing, ex);
            }

            var result = new McpProcess(process);
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is null)
                    return;
                lock (result._errors)
                {
                    if (result._errors.Length < 4000)
                        result._errors.AppendLine(e.Data);
                }
            };
            process.BeginErrorReadLine();
            return result;
        }

        public async Task SendAsync(string line, CancellationToken cancellationToken)
        {
            await _process.StandardInput.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
            await _process.StandardInput.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        public Task<string?> ReceiveAsync(CancellationToken cancellationToken) => _process.StandardOutput.ReadLineAsync(cancellationToken).AsTask();

        public void Dispose()
        {
            try
            {
                _process.StandardInput.Close();
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException)
            {
                // it has gone already
            }

            // A server that does not end when its input is closed is stopped; a message it was in the middle of is lost, which is what the caller wants when it disposes early
            if (!_process.WaitForExit(1500))
                FfmpegProcess.Kill(_process);
            _process.Dispose();
        }
    }

    /// <summary>What a tool of the server said: its text (MCP tools answer in text, here JSON) and whether it is an error.</summary>
    public sealed record McpToolResult(bool IsError, string Text)
    {
        /// <summary>The text as JSON, null when it is not.</summary>
        public JsonNode? Json
        {
            get
            {
                try
                {
                    return JsonNode.Parse(Text);
                }
                catch (JsonException)
                {
                    return null;
                }
            }
        }
    }

    /// <summary>
    /// The side of an MCP client that is needed here: the handshake, and calling a tool and waiting for its answer (one call at a time). Messages that are not the answer (the progress of a long call, a ping)
    /// are dealt with on the way. It speaks the revision 2025-06-18 of the protocol, which the server may answer with its own.
    /// </summary>
    public sealed class McpClient(IMcpChannel channel) : IDisposable
    {
        public const string ProtocolVersion = "2025-06-18";

        private int _id;

        public string? ServerName { get; private set; }

        public async Task InitializeAsync(CancellationToken cancellationToken)
        {
            var reply = await RequestAsync(
                "initialize",
                new JsonObject
                {
                    ["protocolVersion"] = ProtocolVersion,
                    ["capabilities"] = new JsonObject(),
                    ["clientInfo"] = new JsonObject { ["name"] = "PhotoLiker", ["version"] = "1" },
                },
                null,
                cancellationToken).ConfigureAwait(false);
            ServerName = reply?["serverInfo"]?["name"]?.GetValue<string>();
            await channel.SendAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" }.ToJsonString(), cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Calls a tool; <paramref name="progress"/> (0 to 1) hears how far a long call is, when the server tells.</summary>
        /// <exception cref="VoiceOverException">The server answered with a protocol error (the tool's own errors are in the result), or stopped.</exception>
        public async Task<McpToolResult> CallToolAsync(string tool, JsonObject arguments, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            var reply = await RequestAsync("tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments }, progress, cancellationToken).ConfigureAwait(false);
            var text = new StringBuilder();
            if (reply?["content"] is JsonArray content)
            {
                foreach (var part in content)
                {
                    if (part?["text"]?.GetValue<string>() is { } t)
                        text.Append(t);
                }
            }

            return new McpToolResult(reply?["isError"]?.GetValue<bool>() == true, text.ToString());
        }

        /// <summary>Runs a command of the program the server is the front of, and gives its answer; an error of the command is an exception with its message.</summary>
        public async Task<JsonNode?> CommandAsync(string id, JsonObject? parameters, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            var result = await CallToolAsync("command_run", new JsonObject { ["id"] = id, ["params"] = parameters ?? new JsonObject() }, progress, cancellationToken).ConfigureAwait(false);
            if (result.IsError)
                throw new VoiceOverException($"FilmCraft refused {id}: {result.Text}", VoiceOverFailure.FilmCraftFailed);
            return result.Json;
        }

        private async Task<JsonNode?> RequestAsync(string method, JsonObject parameters, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            var id = ++_id;
            if (progress is not null)
                parameters["_meta"] = new JsonObject { ["progressToken"] = "p" + id };

            await channel.SendAsync(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters }.ToJsonString(), cancellationToken).ConfigureAwait(false);
            try
            {
                while (true)
                {
                    var line = await channel.ReceiveAsync(cancellationToken).ConfigureAwait(false)
                        ?? throw new VoiceOverException("FilmCraft stopped before it answered." + ErrorsOf(channel), VoiceOverFailure.FilmCraftFailed);
                    if (string.IsNullOrWhiteSpace(line) || !line.TrimStart().StartsWith('{'))
                        continue;

                    JsonNode? message;
                    try
                    {
                        message = JsonNode.Parse(line);
                    }
                    catch (JsonException)
                    {
                        continue; // a line of the server's own log
                    }

                    if (message?["id"] is { } messageId && message["method"] is null && messageId.ToString() == id.ToString())
                    {
                        if (message["error"] is { } error)
                            throw new VoiceOverException($"FilmCraft answered {method} with an error: {error["message"]?.GetValue<string>() ?? error.ToJsonString()}", VoiceOverFailure.FilmCraftFailed);
                        return message["result"];
                    }

                    var incoming = message?["method"]?.GetValue<string>();
                    if (incoming == "notifications/progress" && progress is not null && message?["params"] is { } p
                        && p["progress"] is { } done && p["total"] is { } total && total.GetValue<double>() > 0)
                    {
                        progress.Report(Math.Clamp(done.GetValue<double>() / total.GetValue<double>(), 0, 1));
                    }
                    else if (incoming == "ping" && message?["id"] is { } pingId)
                    {
                        await channel.SendAsync(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = pingId.DeepClone(), ["result"] = new JsonObject() }.ToJsonString(), cancellationToken).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // The server stops what it was doing for the call (an export that is cancelled deletes its partial file)
                try
                {
                    await channel.SendAsync(
                        new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/cancelled", ["params"] = new JsonObject { ["requestId"] = id, ["reason"] = "cancelled" } }.ToJsonString(),
                        CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
                {
                    // the server has gone
                }

                throw;
            }
        }

        private static string ErrorsOf(IMcpChannel channel) => channel is McpProcess { Errors.Length: > 0 } process ? " " + process.Errors.Trim() : "";

        public void Dispose() => channel.Dispose();
    }
}
