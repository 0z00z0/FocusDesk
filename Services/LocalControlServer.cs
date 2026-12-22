using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace FocusDesk.Services;

/// <summary>The local control pipe: one connection at a time, one request line in, one reply line
/// out, then the connection closes. Open to the signed-in user only, never across the network.</summary>
internal sealed class LocalControlServer : IDisposable
{
    public const string PipeName = "FocusDesk.Control";

    private const int RequestCap = 256;
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(2);

    private readonly LocalControlRequests _requests;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _listening;

    private LocalControlServer(LocalControlRequests requests)
    {
        _requests = requests;
        _listening = Task.Run(ListenAsync);
    }

    /// <summary>Listens over the same seam and snapshot as MQTT, with its starts naming the pipe.</summary>
    public static LocalControlServer Start() => new(new LocalControlRequests(
        new MqttCommandActions(_ => ActionCause.LocalPipe()),
        () => SurfaceReader.Read(),
        () => SettingsService.Read(s => new NamedSessionList([.. s.NamedSessions], NamedSessions.InUse(s).Key))));

    private async Task ListenAsync()
    {
        var token = _stop.Token;
        while (!token.IsCancellationRequested)
        {
            NamedPipeServerStream pipe;
            try { pipe = Create(); }
            catch (Exception ex)
            {
                AppLog.Error("LocalControlServer.Create", ex);
                return;
            }

            await using (pipe)
            {
                try
                {
                    await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
                    await ServeAsync(pipe, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception ex) { AppLog.Error("LocalControlServer.Connection", ex); }
            }
        }
    }

    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken token)
    {
        string reply;
        using (var reading = Within(token))
        {
            try
            {
                reply = await ReadLineAsync(pipe, reading.Token).ConfigureAwait(false) is { } request
                    ? _requests.Handle(request)
                    : LocalControlRequests.Refused("The request is longer than 256 bytes.");
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                reply = LocalControlRequests.Refused("No request line arrived in time.");
            }
        }

        using var writing = Within(token);
        await pipe.WriteAsync(Encoding.UTF8.GetBytes(reply + "\n"), writing.Token).ConfigureAwait(false);
        await pipe.FlushAsync(writing.Token).ConfigureAwait(false);

        // Held until the client closes, so the reply is read before the handle goes.
        try { await pipe.ReadAsync(new byte[1], writing.Token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is IOException
                                   || (ex is OperationCanceledException && !token.IsCancellationRequested)) { }
    }

    private static CancellationTokenSource Within(CancellationToken token)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(token);
        source.CancelAfter(ReadTimeout);
        return source;
    }

    /// <summary>The line up to its newline, or null where the cap is reached first.</summary>
    private static async Task<string?> ReadLineAsync(PipeStream pipe, CancellationToken token)
    {
        var buffer = new byte[RequestCap + 1];
        int length = 0;
        while (length < buffer.Length)
        {
            int read = await pipe.ReadAsync(buffer.AsMemory(length), token).ConfigureAwait(false);
            if (read == 0) break;
            int newline = Array.IndexOf(buffer, (byte)'\n', length, read);
            length += read;
            if (newline >= 0) return Encoding.UTF8.GetString(buffer, 0, newline).TrimEnd('\r');
        }
        return length <= RequestCap ? Encoding.UTF8.GetString(buffer, 0, length) : null;
    }

    // The signed-in user's SID, not the elevated token's owner, so a program without administrator
    // rights reaches it; a network logon is denied first, so no remote client connects.
    private static NamedPipeServerStream Create()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(
            WindowsIdentity.GetCurrent().User!, PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous, 0, 0, security);
    }

    public void Dispose()
    {
        _stop.Cancel();
        try { _listening.Wait(TimeSpan.FromSeconds(2)); }
        catch (AggregateException ex) { AppLog.Error("LocalControlServer.Stop", ex); }
        _stop.Dispose();
    }
}
