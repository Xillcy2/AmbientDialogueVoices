using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;

namespace AmbientDialogueVoices;

public sealed class AmbientDialogueVoicesMod : IMod
{
    private readonly VoiceSettings _settings = new();
    private readonly FirstGreeting _greeting = new();
    private readonly Dictionary<string, VoiceLine> _lines = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _phraseLastPlayed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<CharacterId, double> _speakerLastPlayed = new();
    private Dictionary<CharacterId, string> _visible = new();
    private Dictionary<CharacterId, string> _next = new();
    private readonly Dictionary<CharacterId, VoiceLine> _newMatches = new();
    private IReadOnlyList<SpeechBubble>? _speech;
    private SoundHandle _playing = SoundHandle.None;
    private SoundHandle _preview = SoundHandle.None;
    private long _tick = -1;
    private double _availableAt;
    private int _matched, _played;
    private double _longestScanMicroseconds;
    private string _lastPlayed = "none";

    public void Initialize(ModContext context)
    {
        var manifest = Path.Combine(context.Folder, "voices.json");
        LoadPack(context, manifest);
        var packs = Path.Combine(context.Folder, "packs");
        if (Directory.Exists(packs))
            foreach (var pack in Directory.EnumerateFiles(packs, "*.json").Order(StringComparer.Ordinal))
                LoadPack(context, pack);

        context.AddSettings(_settings);
        context.AddSystem("first ambient greeting", build => new FirstGreeting.Simulation(_greeting, build.Find<DialogueSystem>(), context.Log), SystemAnchor.End);
        context.AddFrame(frame => OnFrame(context, frame));
        context.AddDebugCommand("Ambient voices: status", _ =>
            $"{_lines.Count} phrases · {_matched} matched · {_played} played · last: {_lastPlayed} · peak scan {_longestScanMicroseconds:F0} µs");
        context.AddDebugCommand("Ambient voices: audition", command =>
        {
            var line = command.Field.Trim();
            var choice = line.Length == 0 ? "Good day" : line;
            if (!_lines.TryGetValue(Normalize(choice), out var entry))
                entry = _lines.Values.FirstOrDefault(item => item.Id.Equals(choice, StringComparison.OrdinalIgnoreCase));
            if (entry is null) return "No clip for that phrase. Try Good day or welcome-browse.";

            Stop();
            _preview.Stop(0.05f);
            var speaker = command.Selected.Count > 0 ? command.Selected[0] : CharacterId.None;
            var clip = entry.Choose(female: false);
            if (speaker.IsNone)
                context.PostInterfaceSound(clip.File, out _preview);
            else
                context.PostSound(clip.File, EffectAnchor.Bone(speaker, "head"), out _preview, Math.Max(0.5f, _settings.Volume));
            _availableAt = Now + clip.Seconds + 2;
            return _preview == SoundHandle.None ? "No audio queued." : $"Playing: {entry.Text}";
        }, hasField: true);
        context.Log($"Ready with {_lines.Count} exact phrases. Select a character for F10 > Ambient voices: audition.");
    }

    private void OnFrame(ModContext context, ModFrame frame)
    {
        var snapshot = frame.Snapshot;
        if (snapshot.Tick < _tick)
        {
            _visible.Clear();
            _phraseLastPlayed.Clear();
            _speakerLastPlayed.Clear();
            _speech = null;
            _availableAt = 0;
            Stop();
        }
        _tick = snapshot.Tick;
        bool muted = !_settings.Enabled || frame.Paused || snapshot.Conversation is not null;
        if (muted && _playing != SoundHandle.None)
            Stop();
        if (ReferenceEquals(_speech, snapshot.Speech))
        {
            ObserveGreeting(frame, muted);
            return;
        }
        _speech = snapshot.Speech;

        long start = Stopwatch.GetTimestamp();
        double now = Now;
        bool canPlay = !muted && now >= _availableAt;
        _next.Clear();
        _newMatches.Clear();
        foreach (var bubble in snapshot.Speech)
        {
            _next[bubble.Speaker] = bubble.Text;
            if (_visible.TryGetValue(bubble.Speaker, out var previous) && previous == bubble.Text)
                continue;
            if (bubble.Interrupting || !_lines.TryGetValue(Normalize(bubble.Text), out var line))
                continue;
            _matched++;
            if (canPlay && !Recent(_phraseLastPlayed, line.Id, now, 28)
                && !Recent(_speakerLastPlayed, bubble.Speaker, now, 12))
                _newMatches[bubble.Speaker] = line;
        }
        (_visible, _next) = (_next, _visible);

        if (_newMatches.Count > 0)
            PlayNearest(context, snapshot, frame.CameraTarget, now);
        _longestScanMicroseconds = Math.Max(_longestScanMicroseconds, Stopwatch.GetElapsedTime(start).TotalMicroseconds);
        ObserveGreeting(frame, muted);
    }

    private void ObserveGreeting(ModFrame frame, bool muted)
    {
        bool quiet = _settings.FirstGreeting && _settings.Volume > 0 && !muted && Now >= _availableAt;
        _greeting.Observe(frame.Snapshot, frame.CameraTarget, frame.Seconds, quiet,
            _played > 0, 10f * Math.Clamp(_settings.Range, 5, 35));
    }

    private void PlayNearest(ModContext context, WorldSnapshot snapshot, Vector3 focus, double now)
    {
        float range = 10f * Math.Clamp(_settings.Range, 5, 35);
        float nearestSquared = range * range;
        CharacterSnapshot? nearest = null;
        VoiceLine? voice = null;
        foreach (var actor in snapshot.Characters)
        {
            if (!_newMatches.TryGetValue(actor.Id, out var line) || actor.Appearance?.Animal is not null)
                continue;
            float distance = Vector3.DistanceSquared(actor.Position, focus);
            if (distance >= nearestSquared)
                continue;
            nearestSquared = distance;
            nearest = actor;
            voice = line;
        }
        if (nearest is null || voice is null)
            return;

        var clip = voice.Choose(nearest.Appearance?.Female == true);
        float proximity = 1f - MathF.Sqrt(nearestSquared) / range;
        float gain = Math.Clamp(_settings.Volume, 0, 1) * (0.22f + 0.78f * proximity);
        if (gain <= 0 || !context.PostSound(clip.File, EffectAnchor.Bone(nearest.Id, "head"), out _playing, gain)
            || _playing == SoundHandle.None)
            return;

        _played++;
        if (_played == 1) context.Log($"First ambient voice queued: {voice.Text}");
        _lastPlayed = voice.Text;
        _availableAt = now + Math.Max(4.5, clip.Seconds + 2.0);
        _phraseLastPlayed[voice.Id] = now;
        if (_speakerLastPlayed.Count >= 128)
            foreach (var stale in _speakerLastPlayed.Where(pair => now - pair.Value >= 12).Select(pair => pair.Key).ToArray())
                _speakerLastPlayed.Remove(stale);
        _speakerLastPlayed[nearest.Id] = now;
    }

    private void LoadPack(ModContext context, string file)
    {
        try
        {
            var entries = JsonSerializer.Deserialize<VoiceLine[]>(File.ReadAllText(file),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
            foreach (var line in entries)
            {
                if (string.IsNullOrWhiteSpace(line.Id) || string.IsNullOrWhiteSpace(line.Text) || line.Clips is null)
                    continue;
                var clips = line.Clips.Where(clip => IsUsableClip(context.Folder, clip)).ToArray();
                if (clips.Length > 0)
                    _lines[Normalize(line.Text)] = line with { Clips = clips };
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            context.Log($"Skipped voice pack {Path.GetFileName(file)}: {error.Message}");
        }
    }

    private static bool IsUsableClip(string folder, VoiceClip? clip)
    {
        if (clip is null || string.IsNullOrWhiteSpace(clip.File) || !clip.File.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
            || Path.IsPathRooted(clip.File) || !double.IsFinite(clip.Seconds) || clip.Seconds is <= 0 or > 10)
            return false;
        if (clip.File.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part is ".." or "."))
            return false;
        return File.Exists(Path.Combine(folder, clip.File));
    }

    private void Stop()
    {
        _playing.Stop(0.09f);
        _playing = SoundHandle.None;
    }

    private static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    internal static string Normalize(string text) => text.Trim().TrimEnd('.', '!', '?', '…').TrimEnd();
    private static bool Recent<TKey>(Dictionary<TKey, double> seen, TKey key, double now, double seconds) where TKey : notnull
        => seen.TryGetValue(key, out double at) && now - at < seconds;
}

public sealed record VoiceLine(string Id, string Text, VoiceClip[] Clips)
{
    internal VoiceClip Choose(bool female)
    {
        string preferred = female ? "ljspeech" : "norman";
        return Clips.FirstOrDefault(clip => clip.Voice == preferred) ?? Clips[0];
    }
}

public sealed record VoiceClip(string File, string Voice, double Seconds);

public sealed class VoiceSettings
{
    [Setting("Voice nearby speech bubbles")]
    public bool Enabled { get; set; } = true;

    [Setting("Automatic first greeting")]
    public bool FirstGreeting { get; set; } = true;

    [Setting("Ambient voice volume", Min = 0, Max = 1, Step = 0.05)]
    public float Volume { get; set; } = 0.4f;

    [Setting("Voice range from camera focus (metres)", Min = 5, Max = 35, Step = 1)]
    public float Range { get; set; } = 18;
}
