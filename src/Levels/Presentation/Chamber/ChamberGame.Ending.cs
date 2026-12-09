using System;
using System.Linq;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 追加版 (12-07) 结尾拉灯与环视. The vine holds the lamp → it tightens → the plants pull three times → the lamp comes
/// loose and down through the broken pane → its light spreads over every cell → the camera goes round the field
/// (about 200°) → it rests. Then the camera pulls away out of the dome (12-09: about 2 s, no words — 「这里是一间实验室。」 is gone,
/// Xingtong 12), CG4, the two black lines, the name.
/// About 34 seconds; a click goes to the next part, a double click straight to the resting picture.
/// Everything here is picture and sound: the rules are finished when this starts and are not touched.
/// One clock (<see cref="EndingAt"/>, seconds from the start) places the lamp, the light, the camera and the plants,
/// so skipping to any part lands in the right picture.
/// Switch: interface.endingPull (false = the earlier ending in ChamberGame.Ending()).
/// Sound hooks (SoundDirector, borrowed files): P1 收紧, P2 拉 ×3, P3 松脱, P4 落定, P5 漫开; L3 (缠住) and L4 (拉灯)
/// of 音效案 play as the wrapping and the pulling parts begin, L5 when the camera leaves the dome.
/// </summary>
public partial class ChamberGame
{
    // Parts, in seconds from the start.
    private const float EndTighten = 3.5f, EndPull = 5.5f, EndLoose = 10.5f, EndSpread = 13.5f, EndRound = 17, EndRest = 30, EndOver = 34;
    private static readonly float[] EndPulls = { 5.9f, 7.5f, 9.1f };
    private const float EndLanded = 13.1f, EndRoundDegrees = 200;
    /// <summary>The story step a double click jumps to (the resting picture).</summary>
    private const int EndRestStep = 7;
    public static readonly string[] EndingPullLines = { "藤蔓缠住了灯。", "一起拉。", "灯落下来了。", "温暖的光线照亮了每一格。", "这里再也没有黑暗。" };

    private bool? _endingPullForTest;
    private float _endingT = -1, _endingLast = -1;
    private Transform3D _endingFrom;
    private int _endingCell = -1;

    public void SetEndingPullForTest(bool on) => _endingPullForTest = on;
    public float EndingTimeForTest() => _endingT;
    public float EndingDropForTest() => _endingT < 0 ? -1 : EndingDrop(_endingT);
    public float EndingFloodForTest(int cell) => _overlay.FloodLight?.Invoke(cell) ?? 0;
    public int StoryStepForTest() => _story.StepIndex;
    public void DoubleClickStoryForTest() => _story.JumpTo(_story.DoubleClickTo);
    private bool EndingPullOn => _endingPullForTest ?? Ui.EndingPull;

    private void EndingWithPull()
    {
        _resultHeld = true;
        CloseAllCards();
        _sound.Resume();
        _endingFrom = _view.NormalCamera;
        _endingCell = _overlay.EndingSlot;
        _endingT = 0;
        _endingLast = -1;
        _overlay.FloodLight = EndingFlood;
        // 12-09（Xingtong 5）：蔫着的在光到的那一圈直起来（画面；残骸不算），整体暖光随光漫开（EndingAt）。
        _overlay.PretendUpright = _endingWarmOff ? null : EndingFlood;
        _overlay.HideBars = true;   // no gauges over the plants in the last picture
        PlantFaces.Wide(120);   // the dozing column opens its eyes for all of it

        var dusk = new Color(0, 0, 0, .10f);
        var warm = new Color(1, .93f, .78f, .13f);
        var pale = new Color(.9f, .92f, .95f, .95f);
        StoryScene.Step Part(float from, float to, string caption, Color cover, Color? fromCover = null, Action? enter = null) =>
            new(to - from, caption, cover, Enter: enter, Animate: t => EndingAt(from + (to - from) * t), FromCover: fromCover);
        _story.Play(new StoryScene.Step?[]
        {
            Part(0, EndTighten, EndingPullLines[0], dusk, enter: () => _sound.Play(Sfx.L3)),
            Part(EndTighten, EndPull, EndingPullLines[0], dusk),
            Part(EndPull, EndLoose, EndingPullLines[1], dusk, enter: () => _sound.Play(Sfx.L4)),   // 音效案 L4 拉灯; P2 on each pull
            Part(EndLoose, 13, "", dusk),
            Part(13, EndRound, EndingPullLines[2], warm, dusk),
            Part(EndRound, 21, "", warm),
            Part(21, EndRest, EndingPullLines[3], warm),
            Part(EndRest, EndOver, EndingPullLines[4], warm),
            // Out of the dome: the same room as before, now seen from outside.
            // 12-09（Xingtong 12）：no 「这里是一间实验室。」 any more; the camera still leaves the dome, about 2 s without words.
            new StoryScene.Step(2, "", pale, FromCover: warm, Animate: EndingLeave,
                Enter: () => { _sound.SetLoop(Sfx.A3, false); _sound.SetLoop(Sfx.L5, true); }),
            new StoryScene.Step(2.5, "", Colors.Black, FromCover: pale, Enter: () => { _ended = true; _sound.Settle(); RecordFinished(); }),
            EndingCutsceneStep(),   // 12-08 CG4 after leaving the dome, before the black lines (null when off)
            new StoryScene.Step(5.5, EndingLines[0], Colors.Black, Centered: true, Enter: EndingClear),
            new StoryScene.Step(4.5, EndingLines[1], Colors.Black, Centered: true),
            new StoryScene.Step(1e9, "一束光线", Colors.Black, Big: true, Spaced: true, Note: _guided ? "点一下回到标题" : "点一下从第 1 天重新开始", NoteAfter: 2.5),
        }.OfType<StoryScene.Step>(), () =>
        {
            EndingClear();
            _sound.SetLoop(Sfx.L5, false);
            if (_guided) ShowTitle(firstTime: false);
            else JumpToDay(1, fresh: true);
        });
        _story.DoubleClickTo = EndRestStep;
    }

    /// <summary>Gives the lamp, the light and the plants back to the rules' picture (the ending is over, or was left).</summary>
    private void EndingClear()
    {
        if (_endingT < 0) return;
        _endingT = -1;
        _overlay.FloodLight = null;
        _overlay.PretendUpright = null;
        _overlay.Warmth = 0;
        _view.SetEndingWarmth(0);
        _overlay.HideBars = false;
        _overlay.EndingRig?.EndingLamp(-1, 0);
    }

    /// <summary>The whole picture at <paramref name="time"/> seconds into the ending.</summary>
    private void EndingAt(float time)
    {
        if (_endingT < 0) return;
        var rig = _overlay.EndingRig;   // not there yet in the very first frames: the field has not drawn the caught lamp
        if (_endingCell < 0) _endingCell = _overlay.EndingSlot;
        // Sounds and one-off moves only when the clock ran up to them, not when a click jumped over them.
        bool ran = time >= _endingLast && time - _endingLast < 1;
        bool Passed(float at) => ran && _endingLast < at && time >= at;
        if (Passed(EndTighten + .1f)) _sound.Play(Sfx.P1);
        foreach (float pull in EndPulls)
            if (Passed(pull)) { _sound.Play(Sfx.P2); PlantFaces.Tug(); }
        if (Passed(EndLoose)) _sound.Play(Sfx.P3);
        if (Passed(EndLanded)) _sound.Play(Sfx.P4);
        if (Passed(EndSpread + .1f)) { _sound.Play(Sfx.P5); PlantFaces.UnfurlAll(); }
        // Going round: gladness runs over the field in rings from the column, again and again.
        if (ran && time > EndRound + 1 && _endingCell >= 0)
        {
            int n = _game.GridSize;
            const float period = 3.4f;
            for (int cell = 0; cell < n * n; cell++)
            {
                float lag = EndRound + 1 + EndingRing(cell) * .2f;
                if (time >= lag && Mathf.FloorToInt((time - lag) / period) != Mathf.FloorToInt((_endingLast - lag) / period) || Passed(lag))
                    PlantFaces.Cheer(cell, 1.3f);
            }
        }
        _endingLast = _endingT = time;

        rig?.EndingLamp(EndingDrop(time), EndingSwing(time));
        float warmth = _endingWarmOff ? 0 : EndingWarmth(time);
        _overlay.Warmth = warmth;
        _view.SetEndingWarmth(warmth);
        if (time < EndSpread) PlantFaces.LookUp(.3f);   // every face follows the lamp
        _view.StoryCamera(EndingCamera(time, rig));
    }

    /// <summary>
    /// 12-09: the whole picture turns warm as the light spreads from the column (EndSpread on, about as long as the rings
    /// take to reach the far corner), and stays so through the round and the resting picture.
    /// </summary>
    private static float EndingWarmth(float time) => Smooth01((time - EndSpread - .2f) / 3.4f);

    /// <summary>Captures only (tests/capture_1209.gd): the ending as it was before 12-09, without the warm light and the plants standing up.</summary>
    public void SetEndingWarmOffForTest(bool off) => _endingWarmOff = off;
    private bool _endingWarmOff;
    public float EndingWarmthForTest() => _overlay.WarmthForTest();

    private float EndingRing(int cell)
    {
        int n = _game.GridSize;
        return _endingCell < 0 ? 0 : new Vector2(cell % n - _endingCell % n, cell / n - _endingCell / n).Length();
    }

    /// <summary>The light of the lamp, now inside, on a cell: ring by ring outward from the column.</summary>
    private float EndingFlood(int cell) =>
        _endingT < EndSpread ? 0 : Smooth01((_endingT - EndSpread - EndingRing(cell) * .25f) / 1.3f);

    /// <summary>How far down the lamp is (BambooRig.EndingLamp): three pulls each bring it a little lower and let it
    /// spring back part of the way; then it comes loose and falls, and settles.</summary>
    private static float EndingDrop(float time)
    {
        float drop = 0;
        for (int i = 0; i < EndPulls.Length; i++)
        {
            float since = time - EndPulls[i];
            if (since < 0) break;
            float held = .1f * (i + 1);
            drop = held - .1f + .1f * Smooth01(since / .22f) + .035f * Mathf.Exp(-since * 5) * Mathf.Sin(Mathf.Min(since, 1.2f) * 9);
        }
        if (time <= EndLoose) return drop;
        float fall = Mathf.Clamp((time - EndLoose) / (EndLanded - EndLoose), 0, 1);
        float at = Mathf.Lerp(.3f, 1, fall * fall);   // falling: slow, then fast
        if (time > EndLanded) at -= .035f * Mathf.Exp(-(time - EndLanded) * 4) * Mathf.Abs(Mathf.Sin((time - EndLanded) * 9));
        return at;
    }

    private static float EndingSwing(float time)
    {
        float swing = 0;
        if (time > EndTighten && time < EndLoose) swing += .045f * Smooth01((time - EndTighten) / .6f) * Mathf.Sin(time * 9);
        foreach (float pull in EndPulls)
            if (time > pull) swing += .24f * Mathf.Exp(-(time - pull) * 3) * Mathf.Sin((time - pull) * 11);
        if (time > EndLoose && time < EndLanded) swing += .16f * Mathf.Sin((time - EndLoose) * 6);
        if (time >= EndLanded) swing += .13f * Mathf.Exp(-(time - EndLanded) * 1.3f) * Mathf.Sin((time - EndLanded) * 5);
        return swing;
    }

    private static float Smooth01(float t) { t = Mathf.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>Up to the spreading light the camera looks at the lamp and follows it down; then it eases into the
    /// round of the field, low enough to see the plants standing.</summary>
    private Transform3D EndingCamera(float time, BambooRig? rig)
    {
        Transform3D Follow(float at)
        {
            float back = Smooth01((at - EndLoose) / 3) * .25f;
            var from = _endingFrom.Translated(new Vector3(0, 3, 4) * back);
            if (rig == null) return from;
            return from.InterpolateWith(from.LookingAt(rig.LampWorld, Vector3.Up), Smooth01(at / 1.4f) * .92f);
        }
        if (time < EndSpread) return Follow(time);
        if (time < EndRound) return Follow(time).InterpolateWith(EndingRound(0), Smooth01((time - EndSpread) / (EndRound - EndSpread)));
        float turn = Smooth01((time - EndRound) / (EndRest - EndRound)) * EndRoundDegrees + Mathf.Max(0, time - EndRest) * .6f;
        return EndingRound(turn);
    }

    /// <summary>The camera on its round, <paramref name="degrees"/> from where the player was looking from: nearer and
    /// lower than the player's view, kept inside the glass, looking at the middle of the field.</summary>
    private Transform3D EndingRound(float degrees, float away = 0)
    {
        var start = _endingFrom.Origin;
        var flat = new Vector2(start.X, start.Z);
        float reach = Mathf.Max(flat.Length(), .5f) * .8f;
        var dir = (flat.LengthSquared() < .01f ? Vector2.Down : flat.Normalized()).Rotated(Mathf.DegToRad(degrees));
        float height = Mathf.Max(1.9f, start.Y * .5f);
        // Inside the dome (narrower across than deep): pull the camera in where the glass is near.
        float room = _view.DomeRoomRadius, wide = room * ChamberView.DomeWidth;
        float across = new Vector2(dir.X * reach / wide, dir.Y * reach / room).Length();
        float free = Mathf.Sqrt(Mathf.Max(.05f, .86f * .86f - height / room * (height / room)));
        if (across > free) reach *= free / across;
        var at = new Vector3(dir.X * reach, height, dir.Y * reach);
        at += new Vector3(dir.X, .9f, dir.Y) * away;
        return new Transform3D(Basis.Identity, at).LookingAt(new Vector3(0, .7f, 0), Vector3.Up);
    }

    /// <summary>Leaving the dome (12-09: without words): up and back, out through the glass.</summary>
    private void EndingLeave(float t)
    {
        if (_endingT < 0) return;
        _view.StoryCamera(EndingRound(EndRoundDegrees + (EndOver - EndRest) * .6f, Smooth01(t) * 9));
    }
}
