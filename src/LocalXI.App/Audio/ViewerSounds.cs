using System.Collections.Concurrent;
using System.IO;
using LocalXI.Core.Audio;
using LocalXI.Core.Config;
using LocalXI.Core.Game;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace LocalXI.App.Audio;

/// <summary>
/// The PlayOnline Viewer's sound effects, played from the player's own PlayOnline install. Nothing is copied or
/// converted: the .spw files are read from the Viewer's folder and decoded in memory the first time each is needed.
/// When the Viewer isn't found, or the sounds are turned off on the Themes page, every call does nothing.
/// </summary>
public static class ViewerSounds
{
    public const string Startup = "se000011";
    public const string MenuHover = "se000002";
    public const string MenuClick = "se000003";
    public const string Play = "se000057";
    public const string ServerStarting = "se000067";
    public const string ServerReady = "se000065";
    public const string ServerStopped = "se000058";
    public const string CreditsClick = "se000034";
    public static readonly string[] Checkbox = ["se000097", "se000098", "se000099", "se000101", "se000102"];
    public static readonly string[] Key = ["se000097", "se000148", "se000149"];
    public const string Backspace = "se000114";

    private const int Rate = 48000;
    private const float Volume = 0.8f;

    private static readonly object Gate = new();
    private static readonly ConcurrentDictionary<string, Clip?> Clips = new();
    private static Func<LauncherConfig>? _config;
    private static string? _ffxiPath;
    private static string? _folder;
    private static WaveOutEvent? _output;
    private static MixingSampleProvider? _mixer;

    // The menu sounds cut their own last play short, as the Viewer's do, so quick hovering doesn't pile up.
    private static Voice? _hover;
    private static Voice? _click;
    private static Voice? _key;

    public static void Initialize(Func<LauncherConfig> config) => _config = config;

    /// <summary>The folder the sounds come from, or null when the PlayOnline Viewer isn't installed with the game.</summary>
    public static string? Folder
    {
        get
        {
            var path = _config?.Invoke().FfxiPath ?? "";
            lock (Gate)
            {
                if (path != _ffxiPath)
                {
                    _ffxiPath = path;
                    _folder = null;
                    Clips.Clear();
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        try
                        {
                            var viewer = FfxiInstallation.FindPlayOnlineViewer(path);
                            var folder = viewer is null ? null : Path.Combine(viewer, "viewer", "data", "system", "sound", "viewer.esd");
                            _folder = folder is not null && Directory.Exists(folder) ? folder : null;
                        }
                        catch (Exception)
                        {
                            _folder = null;
                        }
                    }
                }

                return _folder;
            }
        }
    }

    /// <summary>The Viewer's music folder (beside its sounds), or null when it isn't there.</summary>
    public static string? MusicFolder =>
        Folder is { } folder && Directory.GetParent(folder)?.Parent is { } system && Directory.Exists(Path.Combine(system.FullName, "bgm"))
            ? Path.Combine(system.FullName, "bgm")
            : null;

    private static bool Enabled => _config?.Invoke().Appearance.PlayOnlineSounds == true && Folder is not null;

    public static void PlayMenuHover() => Replace(ref _hover, MenuHover);

    public static void PlayMenuClick() => Replace(ref _click, MenuClick);

    /// <summary>The Credits menu item has a sound of its own.</summary>
    public static void PlayCreditsClick() => Replace(ref _click, CreditsClick);

    public static void PlayCheckbox() => PlayOnce(Checkbox[Random.Shared.Next(Checkbox.Length)]);

    /// <summary>A key typed into a text box; each cuts the last one short, so fast typing doesn't pile up.</summary>
    public static void PlayKey() => Replace(ref _key, Key[Random.Shared.Next(Key.Length)]);

    public static void PlayBackspace() => Replace(ref _key, Backspace);

    /// <summary>Plays a sound once. Returns it, so it can be stopped early, or null when nothing plays.</summary>
    public static Voice? PlayOnce(string name) => Start(name, loop: false);

    /// <summary>Plays a sound that repeats (from its own loop point, if it has one) until stopped.</summary>
    public static Voice? PlayLoop(string name) => Start(name, loop: true);

    private static void Replace(ref Voice? last, string name)
    {
        last?.Stop();
        last = PlayOnce(name);
    }

    private static Voice? Start(string name, bool loop)
    {
        try
        {
            if (!Enabled || Load(name) is not { } clip || Mixer() is not { } mixer)
            {
                return null;
            }

            var voice = new Voice(clip, loop);
            mixer.AddMixerInput(voice);
            return voice;
        }
        catch (Exception)
        {
            // No sound device, or a file that won't read: the launcher carries on silently.
            return null;
        }
    }

    private static Clip? Load(string name) => Clips.GetOrAdd(name, key =>
    {
        try
        {
            return Folder is { } folder && File.Exists(Path.Combine(folder, key + ".spw"))
                ? Clip.From(SeWave.Load(Path.Combine(folder, key + ".spw")))
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    });

    /// <summary>The mixer every sound and the music play through; it opens the sound device the first time.</summary>
    internal static MixingSampleProvider? Mixer()
    {
        lock (Gate)
        {
            if (_mixer is null)
            {
                var mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2)) { ReadFully = true };
                var output = new WaveOutEvent { DesiredLatency = 100 };
                output.Init(mixer);
                output.Play();
                _mixer = mixer;
                _output = output;
            }

            return _mixer;
        }
    }

    /// <summary>Closes the sound device, as the launcher exits or the sounds are turned off.</summary>
    public static void Close()
    {
        lock (Gate)
        {
            _output?.Dispose();
            _output = null;
            _mixer = null;
        }
    }

    /// <summary>A decoded sound: 48 kHz stereo floats, ready to mix.</summary>
    internal sealed record Clip(float[] Samples, int LoopStart)
    {
        public static Clip From(SeWave wave)
        {
            var frames = wave.Frames;
            var stereo = new float[frames * 2];
            for (var i = 0; i < frames; i++)
            {
                var left = wave.Samples[i * wave.Channels] / 32768f;
                var right = wave.Channels > 1 ? wave.Samples[i * wave.Channels + 1] / 32768f : left;
                stereo[i * 2] = left * Volume;
                stereo[i * 2 + 1] = right * Volume;
            }

            var loopStart = (wave.LoopStartFrame ?? 0) * 2;
            if (wave.SampleRate == Rate)
            {
                return new Clip(stereo, loopStart);
            }

            // Not one of the Viewer's own rates: stretch it to the mixer's, simply.
            var ratio = (double)wave.SampleRate / Rate;
            var outFrames = (int)(frames / ratio);
            var resampled = new float[outFrames * 2];
            for (var i = 0; i < outFrames; i++)
            {
                var source = Math.Min((int)(i * ratio), frames - 1);
                resampled[i * 2] = stereo[source * 2];
                resampled[i * 2 + 1] = stereo[source * 2 + 1];
            }

            return new Clip(resampled, (int)(loopStart / 2 / ratio) * 2);
        }
    }

    /// <summary>One sound playing. Stopping fades it out over a few milliseconds, so it ends without a click.</summary>
    public sealed class Voice : ISampleProvider
    {
        private const int FadeSamples = Rate / 50 * 2;

        private readonly Clip _clip;
        private readonly bool _loop;
        private int _position;
        private int _fade = -1;

        internal Voice(Clip clip, bool loop)
        {
            _clip = clip;
            _loop = loop;
        }

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);

        public bool IsFinished { get; private set; }

        public void Stop()
        {
            if (_fade < 0)
            {
                _fade = FadeSamples;
            }
        }

        public int Read(float[] buffer, int offset, int count)
        {
            var samples = _clip.Samples;
            var written = 0;
            while (written < count && !IsFinished)
            {
                if (_position >= samples.Length)
                {
                    if (!_loop || _clip.LoopStart >= samples.Length)
                    {
                        break;
                    }

                    _position = _clip.LoopStart;
                }

                var value = samples[_position++];
                if (_fade >= 0)
                {
                    value *= (float)_fade / FadeSamples;
                    if (--_fade <= 0)
                    {
                        IsFinished = true;
                    }
                }

                buffer[offset + written++] = value;
            }

            if (written < count)
            {
                IsFinished = true;
            }

            // Fewer samples than asked for takes the sound out of the mixer.
            return written;
        }
    }
}
