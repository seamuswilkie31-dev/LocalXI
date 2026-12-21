using LocalXI.Core.Server;

namespace LocalXI.App.Audio;

/// <summary>
/// The sounds of the Play button starting the server, after the PlayOnline Viewer's own: the Play sound, then two
/// seconds in a waiting sound that repeats until every server process is running, and then a sound for done. If the
/// server stops before it's ready, the waiting sound just stops. The Viewer's music fades out as the server becomes
/// ready.
/// </summary>
public sealed class ServerStartSounds : IDisposable
{
    private static readonly TimeSpan WaitingDelay = TimeSpan.FromSeconds(2);

    private readonly LsbServer _server;
    private readonly CancellationTokenSource _cancel = new();
    private readonly object _gate = new();
    private ViewerSounds.Voice? _waiting;
    private bool _done;

    private ServerStartSounds(LsbServer server)
    {
        _server = server;
        _server.StatusChanged += OnStatusChanged;
        _ = StartWaitingAsync();
    }

    /// <summary>
    /// Plays the Play sound and, when the server is about to start, follows it with the waiting and done sounds.
    /// Dispose of the result once the Play button's work is over.
    /// </summary>
    public static ServerStartSounds? Begin(LsbServer? serverToStart)
    {
        ViewerSounds.PlayOnce(ViewerSounds.Play);
        return serverToStart is null || serverToStart.IsRunning ? null : new ServerStartSounds(serverToStart);
    }

    private static bool AllRunning(LsbServer server)
    {
        var status = server.Status;
        return status.Count > 0 && status.All(process => process.State == ServerProcessState.Running);
    }

    private async Task StartWaitingAsync()
    {
        try
        {
            await Task.Delay(WaitingDelay, _cancel.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        lock (_gate)
        {
            if (!_done)
            {
                _waiting = ViewerSounds.PlayLoop(ViewerSounds.ServerStarting);
            }
        }
    }

    private void OnStatusChanged()
    {
        if (AllRunning(_server))
        {
            Finish(ready: true);
        }
    }

    private void Finish(bool ready)
    {
        lock (_gate)
        {
            if (_done)
            {
                return;
            }

            _done = true;
            _cancel.Cancel();
            _waiting?.Stop();
            if (ready)
            {
                ViewerSounds.PlayOnce(ViewerSounds.ServerReady);
                ViewerMusic.FadeOut();
            }
        }
    }

    public void Dispose()
    {
        _server.StatusChanged -= OnStatusChanged;
        Finish(ready: AllRunning(_server));
        _cancel.Dispose();
    }
}
