using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>Sound effect ids from 飞书《一束光线》音效 v1.2, 3.4.</summary>
public enum Sfx
{
    A1, A2, A3, A3b,                     // environment: hum loop, dome tick, plant-scale room loop, its drip
    B1, B2, B3, B3h, B4,                 // light: move a cell, turn, turn refused (B3h: the lamp itself is stuck), light hum loop
    C1, C2, C3, C4, C5, C6,              // plants: stage up, mother, wilt, recover, die, remains fade
    D1, D2, D3, D4, D5, D6, D7, D8, D9,  // seeds button, hover pit, sow, refused, mother seeds, seed lands,
                                         // shovel button, shovel a plant or remains, harvest
    E1, E2, E3, E4, E5, E6, E7, E7b,     // start, pause/resume, speed, late hour, won, lost, restart (tape; wind from day 7)
    F1, F2, F3, F4, F5,                  // card opens, journal, card closes, scientist line, plant line
    G1, G2, G3,                          // mist: warning, mist loop, mist clears
    H1, H2, H3,                          // story: experiment success, lamp stuck, signal lost
    J1, J2, J3, J4, J5,                  // sun flower: bud, pick, flies, lands, plant leans
    K1, K2, K3, K4,                      // dome: glass highlight, bamboo grows, glass breaks, sunlight
    L1, L2, L3, L4, L5,                  // ending: vine climbs, climbs towards the lamp, wraps it, pulls it, lab room
    // 最终版 (12-07, 12 天版): events added after 音效案 1.4, each on a file already in audio/sfx (see Aliases).
    M1, M2, M3, M4, M5,                  // pansy turns form, a task / pact lost, met at the result, seeds of the result show, phase shift
    // 追加版 (第 7 天演出): no new files either. A dead key, the camera going AUTO, the sun flower waking, one ring of its light.
    N1, N2, N3, N4,
    // 追加版 (结尾拉灯与环视): no new files. The vine tightening, one pull (three times), the lamp coming loose,
    // the lamp settling inside, the light spreading over the field.
    P1, P2, P3, P4, P5,
    // 12-08 过关解锁卡出现（UnlockCard）. No new file either.
    Q1,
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
    private const double DripMin = 15, DripMax = 30;   // A3b: a drop now and then inside the A3 room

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
    /// <summary>Operation sounds that never pile up: a new one stops the one still playing (B1 光斑移动).</summary>
    private static readonly HashSet<Sfx> NoStack = new() { Sfx.B1 };
    /// <summary>Sounds without a file of their own: another file, at a pitch and a volume (L2 = L1, tauter).</summary>
    private static readonly Dictionary<Sfx, (Sfx File, float Pitch, float Db)> Aliases = new()
    {
        [Sfx.L2] = (Sfx.L1, 1.1f, 2),
        // The lamp will not move at all (转折, from day 7): the light B3, lower and louder.
        [Sfx.B3h] = (Sfx.B3, .75f, 6),
        // 最终版 (12-07): the sounds of the 12-day events that came after 音效案 1.4. No new files.
        [Sfx.M1] = (Sfx.F5, 1.15f, -9),   // 三色堇换型: old petals falling (F5 Falling on tree leaves, unused since the plant lines went)
        [Sfx.M2] = (Sfx.F4, 1, -10),      // 任务 / 约定丢了: a pencil stroke, very light (F4 Short pencil writing)
        [Sfx.M3] = (Sfx.J1, 1.25f, -6),   // 任务 / 约定达成, on the result card: a small high bell (J1 Relaxing bell chime)
        [Sfx.M4] = (Sfx.D5, .85f, -3),    // 结籽演出 (变异种子、花苞变种子): a lower pod pop (D5 Hard pop click)
        [Sfx.M5] = (Sfx.A3b, .9f, -2),    // 阶段切换演出: one drop in the plant-sized room as the picture comes back (A3b)
        // 追加版 (第 7 天演出)。N1 is played quieter each time by the show itself (db), down to nothing.
        [Sfx.N1] = (Sfx.B3, .55f, -9),    // 操作失效: the refused light, much lower and muffled — a dull 「咔」
        [Sfx.N2] = (Sfx.E1, 1.35f, -14),  // REC → AUTO: the recording's beep, higher and very quiet
        [Sfx.N3] = (Sfx.J1, .8f, -5),     // 阳光花醒来: the bell, lower and soft
        [Sfx.N4] = (Sfx.C4, 1.1f, -13),
        // 追加版 (结尾拉灯与环视)
        [Sfx.P1] = (Sfx.L3, 1.3f, -5),    // 收紧: the wrap, higher and shorter
        [Sfx.P2] = (Sfx.L4, 1.2f, -4),    // 拉（三下）: the pull, tauter
        [Sfx.P3] = (Sfx.D5, .6f, -2),     // 松脱: a low hard pop
        [Sfx.P4] = (Sfx.B3, .5f, -4),     // 落定: a dull knock as the lamp comes to rest
        [Sfx.Q1] = (Sfx.J1, 1.1f, -7),    // 过关解锁卡: the bell, a little higher and soft — something new joins (12-08)
        [Sfx.P5] = (Sfx.J1, .7f, -6),     // 漫开: the bell, low and soft, as the light spreads   // 光一圈圈传开: the recover sound, very quiet, one per ring (the show plays at most six)
    };
    /// <summary>
    /// 最终版: at most this many one-shots start within BurstWindow; past it only sounds above operation priority get
    /// a voice (a swap, a field of pansies turning, seeds and buds at once never stack up into a burst).
    /// </summary>
    private const int BurstMax = 4;
    private const double BurstWindow = .05;
    private double _burstStart = -1;
    private int _burstCount;
    private static readonly Sfx[] Ambience = { Sfx.A1, Sfx.A3, Sfx.L5 };   // kept, quieter, while paused

    private readonly Dictionary<Sfx, AudioStream?> _sfx = new();
    private readonly Dictionary<int, AudioStream?> _music = new();
    private readonly Dictionary<Sfx, double> _lastPlayed = new();
    private readonly List<(AudioStreamPlayer Player, int Priority, Sfx Id)> _voices = new();
    private readonly Dictionary<Sfx, float> _loopDb = new();
    private readonly Dictionary<Sfx, AudioStreamPlayer> _loops = new();
    private readonly HashSet<Sfx> _loopsWanted = new();
    private readonly List<string> _log = new();
    private AudioStreamPlayer _musicA = null!, _musicB = null!;
    private AudioStreamPlayer? _musicNow;
    private int _stage;
    private float _seam = 1;                     // 1, or dipping towards SeamDip before the loop point
    private readonly Random _random = new();
    private bool _paused, _settled;
    private double _nextDomeTick, _nextDrip;
    private Tween? _musicTween;

    /// <summary>Every request in order, e.g. "C1", "loop+B4", "pause", "music 1"; kept short.</summary>
    public IReadOnlyList<string> Log => _log;
    public void ClearLog() => _log.Clear();
    public int Stage => _stage;
    /// <summary>The experiment days (阶段一): A2, the warm dome's tick, only plays then.</summary>
    public bool Experiment { get; set; } = true;
    /// <summary>For tests: how many voices are playing this sound right now.</summary>
    public int Playing(Sfx id) => _voices.Count(v => v.Id == id && v.Player.Playing);

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        ChamberAudio.EnsureBuses();   // 迭代 8: music and effects on their own buses (the settings' volumes)
        for (int i = 0; i < Voices; i++)
        {
            var p = new AudioStreamPlayer { Name = $"Voice{i}", Bus = ChamberAudio.Effects };
            AddChild(p);
            _voices.Add((p, 0, Sfx.A1));
        }
        foreach (var id in Loops)
        {
            var p = new AudioStreamPlayer { Name = $"Loop{id}", Bus = ChamberAudio.Effects };
            AddChild(p);
            _loops[id] = p;
        }
        // 12-08 CG: the music goes through Score (→ Music), so a CG can fade it out without touching the music's own fades.
        _musicA = new AudioStreamPlayer { Name = "MusicA", VolumeDb = -80, Bus = ChamberAudio.Score };
        _musicB = new AudioStreamPlayer { Name = "MusicB", VolumeDb = -80, Bus = ChamberAudio.Score };
        AddChild(_musicA);
        AddChild(_musicB);
        _musicA.Finished += () => LoopAgain(_musicA);
        _musicB.Finished += () => LoopAgain(_musicB);
        _nextDomeTick = Now + Range(DomeTickMin, DomeTickMax);
        _nextDrip = Now + Range(DripMin, DripMax);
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
    /// <summary>Music stage by the day's phase: 实验期 1, 破顶 2, 拉灯 3.</summary>
    public static int StageOf(OneBeam.Levels.Domain.LevelDefinition level) =>
        level.Phase == OneBeam.Levels.Domain.LevelPhases.Experiment ? 1 : level.Phase == OneBeam.Levels.Domain.LevelPhases.Pull ? 3 : 2;

    /// <summary>
    /// A one-shot sound effect. <paramref name="pitch"/> is for sounds that rise on purpose (L2); game
    /// speed never changes pitch. <paramref name="db"/> is added to the sound's volume.
    /// </summary>
    public void Play(Sfx id, float pitch = 1, float db = 0)
    {
        // 3.3: after the result only the result sounds (and the ambience) play.
        // K4 is the sunlight of a broken pane, 0.6 s after the glass, and may land after the day is won.
        // M3 (a task met) rings on the result card itself; Q1 (12-08) is the unlock card that comes after it.
        if (_settled && id is not (Sfx.E5 or Sfx.E6 or Sfx.K4 or Sfx.M3 or Sfx.Q1)) return;
        if (_cutscene) return;   // 12-08: a CG has the sound to itself
        double now = Now;
        if (_lastPlayed.TryGetValue(id, out double last) && now - last < SameSoundWindow) return;
        _lastPlayed[id] = now;
        Record(id.ToString());
        if (Aliases.TryGetValue(id, out var alias))
        {
            pitch *= alias.Pitch;
            db += alias.Db;
        }
        if (Stream(Aliases.TryGetValue(id, out var a) ? a.File : id) is not { } stream) return;
        if (NoStack.Contains(id))
            foreach (var v in _voices.Where(v => v.Id == id && v.Player.Playing)) v.Player.Stop();

        int priority = Priority(id);
        if (now - _burstStart > BurstWindow) { _burstStart = now; _burstCount = 0; }
        if (_burstCount >= BurstMax && priority < 2) return;
        _burstCount++;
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
        player.PitchScale = pitch;
        player.VolumeDb = db;
        player.Play();
        _voices[free] = (player, priority, id);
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

    /// <summary>Volume of a loop in dB (A3 is kept very quiet; set from camera-levels.json "interface").</summary>
    public void SetLoopVolume(Sfx id, float db)
    {
        _loopDb[id] = db;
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

    /// <summary>
    /// 转折 H4: the music fades out to silence over <paramref name="seconds"/> and stays quiet; the
    /// next SetStage comes in as a first track (fading in over 1.5 s).
    /// </summary>
    public void SilenceMusic(double seconds = 1)
    {
        Record("music off");
        _stage = 0;
        _musicTween?.Kill();
        _musicTween = CreateTween().SetParallel();
        foreach (var player in new[] { _musicA, _musicB })
            if (player.Playing) _musicTween.TweenProperty(player, "volume_db", -80f, seconds);
        _musicTween.Chain().TweenCallback(Callable.From(() => { _musicA.Stop(); _musicB.Stop(); _musicNow = null; }));
    }

    // ---- 12-08 CG ---------------------------------------------------------------------------------
    private bool _cutscene;
    private Tween? _scoreTween;
    private float _score = 1;
    private const double CutsceneFadeOut = .8, CutsceneFadeIn = 1.2;

    /// <summary>
    /// 12-08: a CG starts (on) or ends (off). On: the music fades out (the Score bus, so the stage, pause and result
    /// states underneath are kept as they are), the loops stop and one-shots are dropped. Off: everything comes back
    /// to what it was before — the day's music fades back in, the loops it wants start again.
    /// </summary>
    public void SetCutscene(bool on)
    {
        if (on == _cutscene) return;
        _cutscene = on;
        Record(on ? "cutscene" : "cutscene-end");
        ApplyLoops();
        _scoreTween?.Kill();
        _scoreTween = CreateTween();
        _scoreTween.TweenMethod(Callable.From<float>(SetScore), _score, on ? 0f : 1f, on ? CutsceneFadeOut : CutsceneFadeIn);
    }

    private void SetScore(float linear)
    {
        _score = linear;
        int bus = AudioServer.GetBusIndex(ChamberAudio.Score);
        if (bus >= 0) AudioServer.SetBusVolumeDb(bus, linear <= .001f ? -80 : Mathf.LinearToDb(linear));
    }

    private double _accentSeconds;
    public void Accent(double duration)
    {
        _accentSeconds = Math.Max(_accentSeconds, duration);
        FadeMusic(.12);
    }

    private float MusicDb()
    {
        float linear = StageVolume[Math.Clamp(_stage, 0, 3)] * _seam
                       * (_accentSeconds > 0 ? .65f : 1) * (_settled ? SettledMusic : _paused ? PausedMusic : 1);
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
            bool want = _loopsWanted.Contains(id) && (!_paused || ambience) && (!_settled || ambience) && !_cutscene;
            player.VolumeDb = _loopDb.GetValueOrDefault(id) + (ambience && _paused ? PausedAmbienceDropDb : 0);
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
        if (_accentSeconds > 0 && (_accentSeconds -= delta) <= 0) FadeMusic(.3);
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
        // A3b: inside the plant-scale room (A3, from day 7) a drop falls every 15-30 s.
        if (Now >= _nextDrip)
        {
            _nextDrip = Now + Range(DripMin, DripMax);
            if (!_paused && !_settled && _loopsWanted.Contains(Sfx.A3)) Play(Sfx.A3b);
        }
        // A2 only on the experiment days (阶段一).
        if (Now < _nextDomeTick) return;
        _nextDomeTick = Now + Range(DomeTickMin, DomeTickMax);
        if (!_paused && !_settled && _stage > 0 && Experiment) Play(Sfx.A2);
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
