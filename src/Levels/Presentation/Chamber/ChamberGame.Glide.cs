using System;
using System.Collections.Generic;
using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 12-09（蛋包饭 11：光线移动偏生硬）：光斑、光柱和灯在画面上「先慢、后快、再慢」地滑到新的一格，到位时极轻微地回弹一下。
/// 规则层不动：它照旧按 rules.moveSecondsPerSlot（每格 0.4 秒游戏时间）匀速把灯挪过去。画面跟着规则层的进度走，
/// 只是把这段路压缩到约 <see cref="GlideSeconds"/>（1× 时约 0.18 秒；倍速、暂停跟着游戏时间），再套上缓动——所以暂停、
/// 倍速、还没点「开始」时画面和规则层不会对不上。连按：新的一步从画面上现在的位置接着走，不排队。
/// 转向（Q / E）规则层是一下转过去的，画面用同一条缓动在约 0.18 秒里转过去。副光同样处理。
/// 第 7 天演出里的假灯、失效时的弹回、撞边时的顶一下（LampRefused）都还是原来的做法（指数回弹），这里不管它们。
/// </summary>
public partial class ChamberGame
{
    private const float GlideSeconds = .18f;

    // The main light: where the picture's lamp is, and the move it is on.
    private Vector2 _glideFrom, _glideTo, _glideShown;
    private float _glideRuleDistance, _glideDone = 1;
    private bool _glideEaseIn = true;
    // Turning: the footprint's offset from the lamp, its angle and size, eased from the old direction to the new.
    private BeamDirection _turnDirection;
    private float _turnT = 1;
    private bool _turnEaseIn = true;
    private (Vector2 Offset, float Angle, Vector2 Axes) _turnFrom, _turnTo, _turnShown;
    // 撞边 (LampRefused): a push that springs back, on top of the glide.
    private Vector2 _nudge;
    private float _nudgeAngle;
    private bool _glideLive;
    // Auxiliary lights.
    private readonly List<(Vector2 From, Vector2 To, Vector2 Shown, float Distance)> _auxGlide = new();
    private readonly List<AuxiliaryLamp> _auxShown = new();

    /// <summary>The ease: smoothstep (slow, fast, slow) with a small overshoot just before the end that settles at exactly 1
    /// with no speed left: about 1.8 % of the way past, held under 3.5 % of a cell however long the way
    /// (<paramref name="cells"/>; a step is 1, a diagonal 1.41, two quick presses about 2).</summary>
    /// <paramref name="easeIn"/> false: a step pressed while the last one is still on its way starts at speed (no slow start
    /// again, which would make quick presses feel sticky) and only slows into the end.
    public static float Glide(float t, float cells = 1, bool easeIn = true)
    {
        t = Mathf.Clamp(t, 0, 1);
        float s = easeIn ? t * t * (3 - 2 * t) : t * (2 - t);
        float bump = .5f * Mathf.Min(1, 1.9f / Mathf.Max(cells, .01f));
        return s + bump * Mathf.Sin(Mathf.Pi * s) * s * s * s;
    }

    private static float Distance(Vector2 v) => v.Length();   // straight-line: also right when the rules go along x first, then y
    private static Vector2 G(System.Numerics.Vector2 v) => new(v.X, v.Y);

    /// <summary>How much faster than the rules the picture covers a step.</summary>
    private float GlideSpeedUp => Mathf.Max(1, (float)(_game.Rules.MoveSecondsPerSlot / GlideSeconds));

    private (Vector2 Offset, float Angle, Vector2 Axes) TurnPose(BeamDirection direction)
    {
        var (dx, dy) = FieldOverlay.Step(direction);
        float reach = (_game.Level.LightRange - 1) * .5f;
        var (major, minor) = LevelSimulation.BeamAxes(direction, _game.Level.LightRange);
        return (new Vector2(dx, dy) * reach, Mathf.Atan2(dy, dx), new Vector2((float)major, (float)minor));
    }

    /// <summary>The picture snaps to the rules (a new day, a restart, the end of the day-7 show's own lamp).</summary>
    private void ResetGlide()
    {
        var rule = new Vector2(_game.LampPosition.X, _game.LampPosition.Y);
        _glideShown = _glideFrom = rule;
        _glideTo = G(_game.MainTarget);
        _glideRuleDistance = Distance(_glideTo - rule);
        _glideDone = 1;
        _glideEaseIn = true;
        _turnDirection = _game.Direction;
        _turnT = 1;
        _turnFrom = _turnTo = _turnShown = TurnPose(_turnDirection);
        _nudge = Vector2.Zero;
        _nudgeAngle = 0;
        _auxGlide.Clear();
    }

    /// <summary>The main light as the picture shows it this frame: footprint centre (field x, z), angle, half axes.</summary>
    private (Vector2 Center, float Angle, Vector2 Axes) GlidedAim(float delta)
    {
        var rule = new Vector2(_game.LampPosition.X, _game.LampPosition.Y);
        var dest = G(_game.MainTarget);
        if (dest != _glideTo)
        {
            // A new step (or another while one is still on its way): from where the picture is now.
            _glideEaseIn = _glideDone >= 1;
            _glideFrom = _glideShown;
            _glideTo = dest;
            _glideRuleDistance = Distance(dest - rule);
        }
        float progress = _glideRuleDistance <= 1e-4f ? 1 : 1 - Distance(dest - rule) / _glideRuleDistance;
        _glideDone = Mathf.Clamp(progress * GlideSpeedUp, 0, 1);
        _glideShown = _glideFrom + (_glideTo - _glideFrom) * Glide(_glideDone, Distance(_glideTo - _glideFrom), _glideEaseIn);

        if (_game.Direction != _turnDirection)
        {
            _turnEaseIn = _turnT >= 1;
            _turnFrom = _turnShown;
            _turnTo = TurnPose(_game.Direction);
            _turnDirection = _game.Direction;
            _turnT = 0;
        }
        _turnT = Mathf.Min(1, _turnT + delta / GlideSeconds);
        float e = Glide(_turnT, 1, _turnEaseIn);
        _turnShown = (_turnFrom.Offset.Lerp(_turnTo.Offset, e), Mathf.LerpAngle(_turnFrom.Angle, _turnTo.Angle, e),
            _turnFrom.Axes.Lerp(_turnTo.Axes, Mathf.Min(e, 1)));

        float half = (_game.GridSize - 1) * .5f;
        return (_glideShown + _turnShown.Offset - new Vector2(half, half), _turnShown.Angle, _turnShown.Axes);
    }

    /// <summary>The auxiliary lights with their pictures' positions (the same glide, on each light's own move).</summary>
    private IReadOnlyList<AuxiliaryLamp> GlidedAuxiliary()
    {
        var lamps = _game.Auxiliary;
        while (_auxGlide.Count > lamps.Count) _auxGlide.RemoveAt(_auxGlide.Count - 1);
        _auxShown.Clear();
        for (int i = 0; i < lamps.Count; i++)
        {
            var rule = G(lamps[i].Position);
            var dest = G(lamps[i].Target);
            if (i >= _auxGlide.Count) _auxGlide.Add((rule, dest, rule, Distance(dest - rule)));
            var (from, to, shown, distance) = _auxGlide[i];
            if (dest != to) { from = shown; to = dest; distance = Distance(dest - rule); }
            float progress = distance <= 1e-4f ? 1 : 1 - Distance(dest - rule) / distance;
            shown = from + (to - from) * Glide(progress * GlideSpeedUp, Distance(to - from));
            _auxGlide[i] = (from, to, shown, distance);
            _auxShown.Add(lamps[i] with { Position = new System.Numerics.Vector2(shown.X, shown.Y) });
        }
        return _auxShown;
    }

    /// <summary>Tests and captures: the main light's footprint centre as drawn now (field x, z).</summary>
    public Vector2 BeamShownForTest() => _beamCenter;
}
