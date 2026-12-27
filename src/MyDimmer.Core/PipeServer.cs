using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace MyDimmer.Core;

public sealed class PipeServer : IDisposable
{
    private readonly Func<CliRequest, CliResponse> _handler;
    private readonly object _sync = new();
    private CancellationTokenSource? _cts;
    private Thread? _thread;
    private NamedPipeServerStream? _current;
    private bool _disposed;

    public PipeServer(Func<CliRequest, CliResponse> handler)
    {
        _handler = handler;
    }

    public void Start()
    {
        lock (_sync)
        {
            if (_thread != null) return;
            _cts = new CancellationTokenSource();
            _thread = new Thread(Run) { IsBackground = true, Name = "MyDimmer Pipe Server" };
            _thread.Start();
        }
    }

    public void Stop()
    {
        NamedPipeServerStream? current;
        lock (_sync)
        {
            if (_thread == null) return;
            _cts?.Cancel();
            current = _current;
        }
        try
        {
            current?.Dispose();
        }
        catch
        {
        }
        try
        {
            _thread.Join(1500);
        }
        catch
        {
        }
        lock (_sync)
        {
            _thread = null;
            _current = null;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void Run()
    {
        var token = _cts?.Token ?? CancellationToken.None;
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(AppInfo.PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly);
                lock (_sync) _current = server;
                server.WaitForConnection();
                using var reader = new StreamReader(server, Encoding.UTF8, false, 4096, leaveOpen: true);
                using var writer = new StreamWriter(server, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true };
                string? line = reader.ReadLine();
                if (!string.IsNullOrWhiteSpace(line))
                {
                    CliResponse response;
                    try
                    {
                        var request = JsonSerializer.Deserialize<CliRequest>(line, CliProtocol.JsonOptions);
                        response = request == null ? CliResponse.Fail(3, "Invalid request.") : _handler(request);
                    }
                    catch (Exception ex)
                    {
                        response = CliResponse.Fail(3, "Invalid request: " + ex.Message);
                    }
                    writer.WriteLine(JsonSerializer.Serialize(response, CliProtocol.JsonOptions));
                }
                lock (_sync) _current = null;
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception)
            {
                lock (_sync) _current = null;
                if (token.IsCancellationRequested) break;
                Thread.Sleep(120);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }
}

public static class CliClient
{
    public static CliResponse Send(CliRequest request, int timeoutMs = 5000)
    {
        using var client = new NamedPipeClientStream(".", AppInfo.PipeName, PipeDirection.InOut, PipeOptions.None);
        client.Connect(timeoutMs);
        using var writer = new StreamWriter(client, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(client, Encoding.UTF8, false, 4096, leaveOpen: true);
        writer.WriteLine(JsonSerializer.Serialize(request, CliProtocol.JsonOptions));
        string? line = reader.ReadLine();
        if (string.IsNullOrWhiteSpace(line)) throw new IOException("MyDimmer returned an empty response.");
        return JsonSerializer.Deserialize<CliResponse>(line, CliProtocol.JsonOptions) ?? throw new IOException("MyDimmer returned an invalid response.");
    }
}
