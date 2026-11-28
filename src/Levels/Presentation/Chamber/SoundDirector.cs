using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>Sound effect ids from 飞书《一束光线》音效 v1.2, 3.4.</summary>
public enum Sfx
{
    A1, A2, A3,                          // environment: hum loop, dome tick, plant-scale room loop
    B1, B2, B3, B4,                      // light: move a cell, turn, turn refused, light hum loop
    C1, C2, C3, C4, C5, C6,              // plants: stage up, mother, wilt, recover, die, remains fade
    D1, D2, D3, D4, D5, D6, D7, D8, D9,  // seeds button, hover pit, sow, refused, mother seeds, seed lands,
                                         // shovel button, shovel a plant or remains, harvest
    E1, E2, E3, E4, E5, E6, E7,          // start, pause/resume, speed, late hour, won, lost, restart
    F1, F2, F3, F4, F5,                  // card opens, journal, card closes, scientist line, plant line
    G1, G2, G3,                          // mist: warning, mist loop, mist clears
    H1, H2, H3,                          // story: experiment success, lamp stuck, signal lost
    J1, J2, J3, J4, J5,                  // sun flower: bud, pick, flies, lands, plant leans
    K1, K2, K3, K4,                      // dome: glass highlight, bamboo grows, glass breaks, sunlight
    L1, L3, L4, L5,                      // ending: vine climbs (L1 and L2), wraps the lamp, pulls it, lab room
}

/// <summary>
/// One place for all sound effects and background music. Game code only says what happened
/// (<see cref="Play"/>, <see cref="SetLoop"/>, <see cref="SetPaused"/>, <see cref="Settle"/>,
/// <see cref="SetStage"/>); the rules of 音效案 3.2 and 3.3 live here.
/// Effects are res://audio/sfx/&lt;id&gt;.(ogg|wav|mp3); music is res://audio/music/stage&lt;n&gt;.(ogg|mp3).
/// A missing file plays nothing. Every request is still recorded in <see cref="Log"/> for tests.
/// Game speed never touches pitch_scale, so sounds and music keep their pitch at any speed.
/// </summary>
public partial class SoundDirector : Node
{
    private const double SameSoundWindow = .1;   // 3.3: one play per sound per 0.1 s
    private const int Voices = 8;
    private const float PausedAmbienceDropDb = -8;
    private const double DomeTickMin = 20, DomeTickMax = 40;

    // 3.2 music: one looping track per stage, its default volume, and the special states.
    private static readonly float[] StageVolume = { 0, .75f, .75f, .62f };
    private const float PausedMusic = .4f, SettledMusic = .5f;
    private const double FirstFadeIn = 1.5, StageCrossfade = 2, LoopSeam = 1, RestoreAfterResult = .6;
    private const float SeamDip = .5f;           // 「轻微淡出」 at the loop seam: to half volume

    // 3.3 priority, high to low: story > death > wilt > mist warning > seed, flower > stage up > operations.
    private static int Priority(Sfx id) => id switch
    {
        Sfx.H1 or Sfx.H2 or Sfx.H3 or Sfx.K3 or Sfx.K4 or Sfx.L4 => 6,
        Sfx.C5 => 5,
        Sfx.C3 => 4,
        Sfx.G1 => 3,
        Sfx.D5 or Sfx.J1 or Sfx.J2 or Sfx.J3 or Sfx.J4 => 2,
        Sfx.C1 or Sfx.C2 => 1,
        _ => 0
    };

    private static readonly Sfx[] Loops = { Sfx.A1, Sfx.A3, Sfx.B4, Sfx.G2, Sfx.L5 };
    private static readonly Sfx[] Ambience = { Sfx.A1, Sfx.A3, Sfx.L5 };   // kept, quieter, while paused

    private readonly Dictionary<Sfx, AudioStream?> _sfx = new();
    private readonly Dictionary<int, AudioStream?> _music = new();
    private readonly Dictionary<Sfx, double> _lastPlayed = new();
    private readonly List<(AudioStreamPlayer Player, int Priority)> _voices = new();
    private readonly Dictionary<Sfx, AudioStreamPlayer> _loops = new();
    private readonly HashSet<Sfx> _loopsWanted = new();
    private readonly List<string> _log = new();
    private AudioStreamPlayer _musicA = null!, _musicB = null!;
    private AudioStreamPlayer? _musicNow;
    private int _stage;
    private float _seam = 1;                     // 1, or dipping towards SeamDip before the loop point
    private readonly Random _random = new();
    private bool _paused, _settled;
    private double _nextDomeTick;
    private Tween? _musicTween;

    /// <summary>Every request in order, e.g. "C1", "loop+B4", "pause", "music 1"; kept short.</summary>
    public IReadOnlyList<string> Log => _log;
    public void ClearLog() => _log.Clear();
    public int Stage => _stage;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        for (int i = 0; i < Voices; i++)
        {
            var p = new AudioStreamPlayer { Name = $"Voice{i}" };
            AddChild(p);
            _voices.Add((p, 0));
        }
        foreach (var id in Loops)
        {
            var p = new AudioStreamPlayer { Name = $"Loop{id}" };
            AddChild(p);
            _loops[id] = p;
        }
        _musicA = new AudioStreamPlayer { Name = "MusicA", VolumeDb = -80 };
        _musicB = new AudioStreamPlayer { Name = "MusicB", VolumeDb = -80 };
        AddChild(_musicA);
        AddChild(_musicB);
        _musicA.Finished += () => LoopAgain(_musicA);
        _musicB.Finished += () => LoopAgain(_musicB);
        _nextDomeTick = Now + Range(DomeTickMin, DomeTickMax);
        // Load every effect now, so the first play of a sound never stalls a frame.
        foreach (var id in Enum.GetValues<Sfx>()) Stream(id);
    }

    private static double Now => Time.GetTicksMsec() / 1000.0;
    private double Range(double a, double b) => a + _random.NextDouble() * (b - a);

    private void Record(string entry)
    {
        _log.Add(entry);
        if (_log.Count > 400) _log.RemoveRange(0, 100);
    }

    /// <summary>The music stage of a level (3.2): days 1-6 stage 1, 7-9 stage 2, 10 on stage 3.</summary>
    public static int StageOf(int level) => level <= 6 ? 1 : level <= 9 ? 2 : 3;

    /// <summary>A one-shot sound effect.</summary>
    public void Play(Sfx id)
    {
        // 3.3: after the result only the result sounds (and the ambience) play.
        if (_settled && id is not (Sfx.E5 or Sfx.E6)) return;
        double now = Now;
        if (_lastPlayed.TryGetValue(id, out double last) && now - last < SameSoundWindow) return;
        _lastPlayed[id] = now;
        Record(id.ToString());
        if (Stream(id) is not { } stream) return;

        int priority = Priority(id);
        int free = _voices.FindIndex(v => !v.Player.Playing);
        if (free < 0)
        {
            // All voices busy: replace the lowest-priority one if this sound matters more.
            int low = Enumerable.Range(0, _voices.Count).MinBy(i => _voices[i].Priority);
            if (_voices[low].Priority >= priority) return;
            free = low;
        }
        var player = _voices[free].Player;
        player.Stream = stream;
        player.Play();
        _voices[free] = (player, priority);
    }

    /// <summary>Start or stop a looping sound. Loops stay silent while paused, except the ambience.</summary>
    public void SetLoop(Sfx id, bool on)
    {
        if (!_loops.ContainsKey(id)) throw new ArgumentException($"{id} is not a loop.", nameof(id));
        if (on == _loopsWanted.Contains(id)) return;
        if (on) _loopsWanted.Add(id); else _loopsWanted.Remove(id);
        Record((on ? "loop+" : "loop-") + id);
        ApplyLoops();
    }

    /// <summary>3.2 / 3.3: pausing stops the loops except the ambience (quieter); music drops to about 40%.</summary>
    public void SetPaused(bool paused)
    {
        if (paused == _paused) return;
        _paused = paused;
        Record(paused ? "pause" : "resume");
        ApplyLoops();
        FadeMusic(.4);
    }

    /// <summary>The day ended: music keeps playing at about half volume; only result sounds play.</summary>
    public void Settle()
    {
        if (_settled) return;
        _settled = true;
        Record("settle");
        _loopsWanted.Remove(Sfx.B4);
        _loopsWanted.Remove(Sfx.G2);
        ApplyLoops();
        FadeMusic(.4);
    }

    /// <summary>
    /// Back to play: the result card closed (restart or the next day), or a restart during play.
    /// The music comes back to full volume within a second; the track never restarts (3.2).
    /// </summary>
    public void Resume()
    {
        bool wasSettled = _settled;
        _paused = false;
        _settled = false;
        if (wasSettled) Record("resume-after-result");
        ApplyLoops();
        FadeMusic(RestoreAfterResult);
    }

    /// <summary>
    /// Play the track of a music stage. The same stage keeps looping untouched; the first track
    /// fades in over 1.5 s; a new stage crossfades over 2 s.
    /// </summary>
    public void SetStage(int stage)
    {
        if (stage == _stage) return;
        bool first = _stage == 0;
        _stage = stage;
        _seam = 1;
        Record($"music {stage}");
        if (MusicStream(stage) is not { } stream) return;
        var outgoing = _musicNow;
        var incoming = outgoing == _musicA ? _musicB : _musicA;
        incoming.Stream = stream;
        incoming.VolumeDb = -80;
        incoming.Play();
        _musicNow = incoming;
        _musicTween?.Kill();
        _musicTween = CreateTween().SetParallel();
        _musicTween.TweenProperty(incoming, "volume_db", MusicDb(), first ? FirstFadeIn : StageCrossfade);
        if (outgoing is { Playing: true })
        {
            _musicTween.TweenProperty(outgoing, "volume_db", -80f, StageCrossfade);
            _musicTween.Chain().TweenCallback(Callable.From(outgoing.Stop));
        }
    }

    private float MusicDb()
    {
        float linear = StageVolume[Math.Clamp(_stage, 0, 3)] * _seam
                       * (_settled ? SettledMusic : _paused ? PausedMusic : 1);
        return linear <= .001f ? -80 : Mathf.LinearToDb(linear);
    }

    private void FadeMusic(double seconds)
    {
        if (_musicNow is not { Playing: true } player) return;
        _musicTween?.Kill();
        _musicTween = CreateTween();
        _musicTween.TweenProperty(player, "volume_db", MusicDb(), seconds);
    }

    /// <summary>3.2 loop seam: the track ended after its 1 s dip; start again with a 1 s fade-in.</summary>
    private void LoopAgain(AudioStreamPlayer player)
    {
        if (player != _musicNow) return;
        _seam = 1;
        float target = MusicDb();
        player.VolumeDb = Mathf.Max(target - 6, -80);
        player.Play();
        _musicTween?.Kill();
        _musicTween = CreateTween();
        _musicTween.TweenProperty(player, "volume_db", target, LoopSeam);
    }

    private void ApplyLoops()
    {
        foreach (var (id, player) in _loops)
        {
            bool ambience = Ambience.Contains(id);
            bool want = _loopsWanted.Contains(id) && (!_paused || ambience) && (!_settled || ambience);
            player.VolumeDb = ambience && _paused ? PausedAmbienceDropDb : 0;
            if (want && !player.Playing && Stream(id) is { } stream)
            {
                if (stream is AudioStreamOggVorbis ogg) ogg.Loop = true;
                else if (stream is AudioStreamWav wav)
                {
                    wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                    wav.LoopEnd = (int)(wav.GetLength() * wav.MixRate);
                }
                else if (stream is AudioStreamMP3 mp3) mp3.Loop = true;
                player.Stream = stream;
                player.Play();
            }
            else if (!want && player.Playing) player.Stop();
        }
    }

    public override void _Process(double delta)
    {
        // 3.2 loop seam: dip slightly during the last second of the track.
        if (_musicNow is { Playing: true, Stream: { } track } now && _musicTween?.IsRunning() != true)
        {
            double left = track.GetLength() - now.GetPlaybackPosition();
            float seam = left < LoopSeam ? Mathf.Lerp(SeamDip, 1, (float)(left / LoopSeam)) : 1;
            if (!Mathf.IsEqualApprox(seam, _seam))
            {
                _seam = seam;
                now.VolumeDb = MusicDb();
            }
        }

        // A2: a small tick of the warm glass dome every 20-40 s while the day runs.
        // (The A1 room hum and B4 light hum were taken out on 11-28: too noisy. Their ids stay.)
        if (Now < _nextDomeTick) return;
        _nextDomeTick = Now + Range(DomeTickMin, DomeTickMax);
        if (!_paused && !_settled && _stage > 0) Play(Sfx.A2);
    }

    private AudioStream? Stream(Sfx id)
    {
        if (!_sfx.TryGetValue(id, out var stream))
            _sfx[id] = stream = Find($"res://audio/sfx/{id}", "ogg", "wav", "mp3");
        return stream;
    }

    private AudioStream? MusicStream(int stage)
    {
        if (!_music.TryGetValue(stage, out var stream))
        {
            _music[stage] = stream = Find($"res://audio/music/stage{stage}", "ogg", "mp3");
            if (stream is AudioStreamMP3 mp3) mp3.Loop = false;           // the seam is done here
            else if (stream is AudioStreamOggVorbis ogg) ogg.Loop = false;
        }
        return stream;
    }

    private static AudioStream? Find(string stem, params string[] extensions)
    {
        foreach (var ext in extensions)
            if (ResourceLoader.Exists($"{stem}.{ext}"))
                return GD.Load<AudioStream>($"{stem}.{ext}");
        return null;
    }
}
