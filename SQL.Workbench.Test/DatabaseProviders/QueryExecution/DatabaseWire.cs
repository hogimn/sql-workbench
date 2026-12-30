using System.Net;
using System.Net.Sockets;

namespace SqlWorkbench.DatabaseProvidersTests.QueryExecution;

internal sealed class DatabaseWire : IAsyncDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stopping = new();
    private readonly Task relay;
    private int suppressReplies;

    public DatabaseWire(int serverPort)
    {
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        relay = RelayAsync(serverPort);
    }

    public int Port { get; }

    public void SuppressReplies() => Interlocked.Exchange(ref suppressReplies, 1);

    public async ValueTask DisposeAsync()
    {
        await stopping.CancelAsync();
        listener.Stop();
        await relay;
        stopping.Dispose();
    }

    private async Task RelayAsync(int serverPort)
    {
        try
        {
            using var client = await listener.AcceptTcpClientAsync(stopping.Token);
            using var server = new TcpClient();
            await server.ConnectAsync(IPAddress.Loopback, serverPort, stopping.Token);
            using var clientStream = client.GetStream();
            using var serverStream = server.GetStream();

            var requests = clientStream.CopyToAsync(serverStream, stopping.Token);
            var replies = RelayRepliesAsync(serverStream, clientStream);
            await Task.WhenAny(requests, replies);
            await stopping.CancelAsync();
            await Task.WhenAll(requests, replies);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
        catch (IOException) when (stopping.IsCancellationRequested) { }
        catch (SocketException) when (stopping.IsCancellationRequested) { }
    }

    private async Task RelayRepliesAsync(NetworkStream server, NetworkStream client)
    {
        var buffer = new byte[8192];
        while (true)
        {
            int read = await server.ReadAsync(buffer, stopping.Token);
            if (read == 0 || Volatile.Read(ref suppressReplies) != 0)
            {
                return;
            }
            await client.WriteAsync(buffer.AsMemory(0, read), stopping.Token);
        }
    }
}
