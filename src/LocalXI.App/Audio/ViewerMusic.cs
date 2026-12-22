using System.IO;
using LocalXI.Core.Audio;
using LocalXI.Core.Config;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace LocalXI.App.Audio;

/// <summary>
/// The PlayOnline Viewer's background music, played in a shuffled order from the player's own PlayOnline install, as
/// its sounds are. It fades out once the game server is running, so it doesn't play over the game, and back in when
/// the game closes. Silent when the Viewer isn't found or the music is turned off on the Themes page.
/// </summary>
public static class ViewerMusic
{
    /// <summary>The Viewer tracks LocalXI plays, by the start of their file names.</summary>
    public static readonly string[] Tracks =
        ["Dolphin", "Space", "Jazz_1", "Jungle", "Dance", "Filter_branch", "Technorider", "Tsuioku", "Payload_Pasific"];

    // The music sits under the sound effects at full volume.
    private const float Headroom = 0.6f;

    private static readonly object Gate = new();
    private static Func<LauncherConfig>? _config;
    private static MusicChannel? _channel;
    private static bool _faded;

    public static void Initialize(Func<LauncherConfig> config) => _config = config;

    private static AppearanceSettings? Settings => _config?.Invoke().Appearance;

    /// <summary>Starts the music, when it is on and the Viewer's tracks are there. Does nothing if it is playing.</summary>
    public static void Start()
    {
        lock (Gate)
        {
            if (_channel is not null || Settings is not { PlayOnlineMusic: true } settings || ViewerSounds.MusicFolder is not { } folder)
            {
                return;
            }

            try
            {
                if (ViewerSounds.Mixer() is not { } mixer)
                {
                    return;
                }

                _channel = new MusicChannel(folder) { Volume = settings.MusicVolume / 100f * Headroom };
                _channel.FadeTo(_faded ? 0 : 1);
                mixer.AddMixerInput(_channel);
            }
            catch (Exception)
            {
                // No sound device: the launcher carries on silently.
                _channel = null;
            }
        }
    }

    /// <summary>Fades the music out for good, as it is turned off.</summary>
    public static void Stop()
    {
        lock (Gate)
        {
            _channel?.Stop();
            _channel = null;
        }
    }

    /// <summary>Takes the music volume from the Themes page.</summary>
    public static void ApplyVolume()
    {
        if (_channel is { } channel && Settings is { } settings)
        {
            channel.Volume = settings.MusicVolume / 100f * Headroom;
        }
    }

    /// <summary>Fades the music out (pausing it) while the game server runs.</summary>
    public static void FadeOut()
    {
        lock (Gate)
        {
            _faded = true;
            _channel?.FadeTo(0);
        }
    }

    /// <summary>Fades the music back in, from where it paused, once the game has closed.</summary>
    public static void FadeIn()
    {
        lock (Gate)
        {
            _faded = false;
            _channel?.FadeTo(1);
        }
    }

    /// <summary>
    /// The music as one never-ending input to the mixer: the tracks one after another, each played through and its
    /// looping part once more, with the next one read from disk ahead of time. While faded out it pauses rather than
    /// playing on silently.
    /// </summary>
    private sealed class MusicChannel : ISampleProvider
    {
        private const int Rate = 48000;
        private const float FadeSeconds = 2.5f;

        private readonly string _folder;
        private readonly Queue<string> _order = new();
        private ISampleProvider? _current;
        private Task<ISampleProvider?>? _next;
        private string? _lastTrack;
        private float _gain;
        private volatile float _target;
        private volatile bool _stopping;

        public MusicChannel(string folder)
        {
            _folder = folder;
            _next = Task.Run(LoadNext);
        }

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);

        public volatile float Volume;

        public void FadeTo(float target) => _target = target;

        public void Stop()
        {
            _stopping = true;
            _target = 0;
        }

        public int Read(float[] buffer, int offset, int count)
        {
            if (_gain <= 0 && _target <= 0)
            {
                // Faded out: hold the music where it is, or leave the mixer if it has been turned off.
                if (_stopping)
                {
                    return 0;
                }

                Array.Clear(buffer, offset, count);
                return count;
            }

            var filled = 0;
            while (filled < count)
            {
                if (_current is null)
                {
                    if (_next is not { IsCompleted: true } next)
                    {
                        break;
                    }

                    // No track could be read: stay silent rather than trying the disk again and again.
                    _current = next.Result;
                    _next = _current is null ? null : Task.Run(LoadNext);
                    if (_current is null)
                    {
                        break;
                    }
                }

                var read = _current.Read(buffer, offset + filled, count - filled);
                filled += read;
                if (read == 0)
                {
                    _current = null;
                }
            }

            // Silence while the next track is still being read.
            Array.Clear(buffer, offset + filled, count - filled);

            var step = 1f / (Rate * FadeSeconds);
            var volume = Volume;
            for (var i = 0; i < count; i += 2)
            {
                var target = _target;
                _gain = _gain < target ? Math.Min(target, _gain + step) : Math.Max(target, _gain - step);
                var level = _gain * _gain * volume;
                buffer[offset + i] *= level;
                buffer[offset + i + 1] *= level;
            }

            return count;
        }

        /// <summary>The next track in the shuffle, ready to play, or null when none can be read.</summary>
        private ISampleProvider? LoadNext()
        {
            for (var attempt = 0; attempt < Tracks.Length; attempt++)
            {
                if (_order.Count == 0)
                {
                    // A fresh shuffle, which doesn't start with the track that just played.
                    var shuffled = Tracks.OrderBy(_ => Random.Shared.Next()).ToList();
                    if (shuffled.Count > 1 && shuffled[0] == _lastTrack)
                    {
                        (shuffled[0], shuffled[^1]) = (shuffled[^1], shuffled[0]);
                    }

                    shuffled.ForEach(_order.Enqueue);
                }

                var name = _order.Dequeue();
                _lastTrack = name;
                try
                {
                    var path = Directory.GetFiles(_folder, name + "_(*.bgw").FirstOrDefault()
                               ?? Directory.GetFiles(_folder, name + ".*.bgw").FirstOrDefault();
                    if (path is null)
                    {
                        continue;
                    }

                    ISampleProvider track = new TrackProvider(BgmStream.Load(path));
                    return track.WaveFormat.SampleRate == Rate ? track : new WdlResamplingSampleProvider(track, Rate);
                }
                catch (Exception)
                {
                    // A track that won't read is skipped.
                }
            }

            return null;
        }
    }

    /// <summary>
    /// One track as stereo floats at its own rate: played through, then its looping part once more. It fades in over its
    /// first two seconds and out over its last two, so one song gives way to the next smoothly; this rides on top of the
    /// music's own fades (for the game and the on/off switch), which multiply with it.
    /// </summary>
    private sealed class TrackProvider(BgmStream stream) : ISampleProvider
    {
        private const double FadeSeconds = 2;

        // Frames in the whole play: once through, then from the loop point to the end again.
        private readonly long _totalFrames = ((long)stream.Blocks + stream.Blocks - stream.LoopBlock) * stream.BlockSize;
        private readonly double _fadeFrames = Math.Max(1, stream.SampleRate * FadeSeconds);
        private long _frame;
        private readonly short[] _block = new short[stream.BlockSize * stream.Channels];
        private int _position = int.MaxValue;
        private int _length;
        private int _loopsLeft = 1;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(stream.SampleRate, 2);

        public int Read(float[] buffer, int offset, int count)
        {
            var written = 0;
            while (written < count)
            {
                if (_position >= _length)
                {
                    if (!stream.ReadBlock(_block))
                    {
                        if (_loopsLeft-- <= 0)
                        {
                            break;
                        }

                        stream.Loop();
                        continue;
                    }

                    _position = 0;
                    _length = stream.BlockSize;
                }

                // Frame by frame, so a mono track plays on both sides.
                var left = _block[_position * stream.Channels] / 32768f;
                var right = stream.Channels > 1 ? _block[_position * stream.Channels + 1] / 32768f : left;
                var gain = (float)Math.Clamp(Math.Min(_frame, _totalFrames - _frame) / _fadeFrames, 0, 1);
                buffer[offset + written++] = left * gain;
                buffer[offset + written++] = right * gain;
                _position++;
                _frame++;
            }

            return written;
        }
    }
}
