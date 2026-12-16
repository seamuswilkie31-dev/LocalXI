using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalXI.Core.Discord;

/// <summary>What Discord shows under "Playing LocalXI".</summary>
public sealed record PresenceActivity(string Details, string? State, DateTimeOffset? Since);

/// <summary>
/// Discord Rich Presence, spoken directly over the pipe the Discord app opens on this PC (discord-ipc-0 to 9), so
/// there's no extra library. Discord matches the activity to the LocalXI application on the Discord Developer Portal
/// by <see cref="ApplicationId"/>, which supplies the name and the icon ("localxi" art asset). Nothing leaves this PC
/// except through the user's own Discord app, and any failure (Discord closed, no Discord at all) is silent: the
/// presence is tried again a little later.
/// </summary>
public sealed class DiscordPresence : IDisposable
{
    /// <summary>
    /// The LocalXI application's ID from the Discord Developer Portal (General Information → Application ID).
    /// Empty turns Rich Presence off.
    /// </summary>
    public const string ApplicationId = "1582887179024334870";

    /// <summary>The Rich Presence art asset uploaded on the portal, the LocalXI icon.</summary>
    public const string IconAsset = "localxi";

    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    private readonly string _applicationId;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly CancellationTokenSource _closing = new();
    private NamedPipeClientStream? _pipe;
    private PresenceActivity? _activity;
    private bool _wanted;
    private Timer? _retry;

    public DiscordPresence(string applicationId = ApplicationId) => _applicationId = applicationId;

    public bool IsAvailable => _applicationId.Length > 0;

    /// <summary>Whether the last update reached Discord.</summary>
    public bool IsConnected => _pipe is { IsConnected: true };

    /// <summary>Shows this activity, or clears it with null. Safe to call often; only the latest one is sent.</summary>
    public void Set(PresenceActivity? activity)
    {
        _activity = activity;
        _wanted = activity is not null;
        _ = PushAsync();
    }

    private async Task PushAsync()
    {
        if (!IsAvailable || _closing.IsCancellationRequested)
        {
            return;
        }

        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!IsConnected)
            {
                if (!_wanted)
                {
                    return;
                }

                Disconnect();
                _pipe = await ConnectAsync(_closing.Token).ConfigureAwait(false);
                if (_pipe is null)
                {
                    ScheduleRetry();
                    return;
                }
            }

            await SendAsync(_pipe!, 1, ActivityCommand(_applicationId, _activity, Environment.ProcessId), _closing.Token).ConfigureAwait(false);
            await ReadAsync(_pipe!, _closing.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException or TimeoutException or JsonException)
        {
            Disconnect();
            ScheduleRetry();
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<NamedPipeClientStream?> ConnectAsync(CancellationToken cancel)
    {
        for (var i = 0; i < 10; i++)
        {
            var pipe = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(200, cancel).ConfigureAwait(false);
                var handshake = new JsonObject { ["v"] = 1, ["client_id"] = _applicationId };
                await SendAsync(pipe, 0, handshake.ToJsonString(), cancel).ConfigureAwait(false);
                var (opcode, _) = await ReadAsync(pipe, cancel).ConfigureAwait(false);
                if (opcode == 1)
                {
                    return pipe;
                }
            }
            catch (Exception e) when (e is IOException or TimeoutException or JsonException)
            {
            }

            await pipe.DisposeAsync().ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>The SET_ACTIVITY command Discord expects (opcode 1, "frame").</summary>
    public static string ActivityCommand(string applicationId, PresenceActivity? activity, int processId)
    {
        JsonNode? body = null;
        if (activity is not null)
        {
            var node = new JsonObject
            {
                ["details"] = Clip(activity.Details),
                ["assets"] = new JsonObject { ["large_image"] = IconAsset, ["large_text"] = "LocalXI - your own FINAL FANTASY XI server" },
            };
            if (!string.IsNullOrWhiteSpace(activity.State))
            {
                node["state"] = Clip(activity.State);
            }

            if (activity.Since is { } since)
            {
                node["timestamps"] = new JsonObject { ["start"] = since.ToUnixTimeSeconds() };
            }

            body = node;
        }

        return new JsonObject
        {
            ["cmd"] = "SET_ACTIVITY",
            ["args"] = new JsonObject { ["pid"] = processId, ["activity"] = body },
            ["nonce"] = Guid.NewGuid().ToString(),
        }.ToJsonString();
    }

    // Discord refuses fields over 128 characters.
    private static string Clip(string text) => text.Length <= 128 ? text : text[..127] + "…";

    private static async Task SendAsync(Stream pipe, int opcode, string json, CancellationToken cancel)
    {
        var payload = Encoding.UTF8.GetBytes(json);
        var frame = new byte[8 + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, opcode);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4), payload.Length);
        payload.CopyTo(frame, 8);
        await pipe.WriteAsync(frame, cancel).ConfigureAwait(false);
        await pipe.FlushAsync(cancel).ConfigureAwait(false);
    }

    private static async Task<(int Opcode, string Json)> ReadAsync(Stream pipe, CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var header = new byte[8];
        await pipe.ReadExactlyAsync(header, timeout.Token).ConfigureAwait(false);
        var opcode = BinaryPrimitives.ReadInt32LittleEndian(header);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
        if (length is < 0 or > 1 << 20)
        {
            throw new IOException("Unexpected reply from Discord.");
        }

        var payload = new byte[length];
        await pipe.ReadExactlyAsync(payload, timeout.Token).ConfigureAwait(false);
        if (opcode == 2)
        {
            // Discord closed the connection, e.g. for an unknown application ID.
            throw new IOException("Discord closed the connection: " + Encoding.UTF8.GetString(payload));
        }

        return (opcode, Encoding.UTF8.GetString(payload));
    }

    private void ScheduleRetry()
    {
        if (_closing.IsCancellationRequested)
        {
            return;
        }

        _retry?.Dispose();
        _retry = new Timer(_ => _ = PushAsync(), null, RetryAfter, Timeout.InfiniteTimeSpan);
    }

    private void Disconnect()
    {
        _pipe?.Dispose();
        _pipe = null;
    }

    public void Dispose()
    {
        _closing.Cancel();
        _retry?.Dispose();
        Disconnect();
    }
}
