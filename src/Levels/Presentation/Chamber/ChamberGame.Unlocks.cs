using System;
using System.Linq;
using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 12-08 过关解锁卡（落雪 12-08：「在关卡结束的时候，弹一个植物卡片，介绍新加入的植物，类似植物大战僵尸的过关时解锁下一个
/// 植物」；首次迷雾也来一张）。
/// 只在过关后、点结算卡上「进入第 N 天」时出：这一天在 data/texts.json 的 unlocks 里配了卡、这张卡这份 guide.json 里没出过，
/// 就先出卡，点「继续」（或空格 / 回车）才进下一天。所以它排在当天所有演出之后（第 5 天的结籽演出、第 11 天「最后一块
/// 玻璃碎了」都在结算卡之前），在下一天的一切之前（第 6 天的 CG1、开局那行字）。没过、重来、跳天、读档都不经过这里。
/// 每张卡出一次就记 "unlock:&lt;id&gt;"（guide.json，和首次提示、图鉴同一份）。
/// 卡出过以后，图鉴里对应那一条（unlocks 的 codex）第一次解锁时不再弹「新记录」小卡（同一样东西只隆重介绍一次）；
/// 跳天跳过了卡的，小卡照旧弹。
/// 总开关 interface.unlockCards（camera-levels.json）。测试脚本（--script）默认不出，除非测试自己打开。
/// </summary>
public partial class ChamberGame
{
    private UnlockCard _unlockCard = null!;
    private bool? _unlocksForTest;
    private Action? _afterUnlock;

    private bool UnlocksOn => _unlocksForTest ?? (Ui.UnlockCards && _guided);

    public void SetUnlocksForTest(bool on) => _unlocksForTest = on;
    public string UnlockCardForTest() => _unlockCard.CurrentId;
    public string UnlockTextForTest() => _unlockCard.TextForTest;
    /// <summary>Tests (captures): put up the card of the day <paramref name="afterDay"/>, whether or not it was shown; 继续 only closes it.</summary>
    public bool ShowUnlockForTest(int afterDay)
    {
        if (_texts.Unlocks.FirstOrDefault(u => u.AfterDay == afterDay) is not { } unlock) return false;
        OpenUnlock(unlock, null);
        return true;
    }

    private void BuildUnlocks(Control root)
    {
        _unlockCard = new UnlockCard(_texts.UnlockButton);
        root.AddChild(_unlockCard);
        _unlockCard.Continued += () =>
        {
            var next = _afterUnlock;
            _afterUnlock = null;
            next?.Invoke();
        };
    }

    /// <summary>The result card's 「进入第 N 天」: the day's unlock card first, if it has one not shown yet.</summary>
    private void PressNext()
    {
        if (_unlockCard.Showing) return;
        _nextPressed = true;   // 12-10 收尾环节步骤 29
        if (UnlocksOn && _game.Status == LevelRunStatus.Won && !_ended && UnlockAfter(_game.Level.Number) is { } unlock
            && _progress.Mark("unlock:" + unlock.Id))
        {
            OpenUnlock(unlock, NextDay);
            return;
        }
        NextDay();
    }

    private UnlockText? UnlockAfter(int day) =>
        day < Days.Length ? _texts.Unlocks.FirstOrDefault(u => u.AfterDay == day && u.Id.Length > 0) : null;

    private void OpenUnlock(UnlockText unlock, Action? then)
    {
        _afterUnlock = then;
        _pinned.Clear();
        _unlockCard.Open(unlock);
        _sound.Play(Sfx.Q1);
    }

    /// <summary>Leaving the day some other way (ResetInterface: a restart from the menu, a jump, the title): no card, no next day.</summary>
    private void DropUnlock()
    {
        _afterUnlock = null;
        _unlockCard.Close();
    }

    /// <summary>An unlock card already introduced this codex entry: its 「新记录」 card does not pop up as well.</summary>
    private bool UnlockIntroduced(string codexId) =>
        _texts.Unlocks.Any(u => u.Codex == codexId && _progress.Has("unlock:" + u.Id));

    /// <summary>Space / Enter continue; every other key but Esc (the menu) is held while the card is up.</summary>
    private bool UnlockKey(Key key)
    {
        if (!_unlockCard.Showing || ShellOpen) return false;
        if (key is Key.Space or Key.Enter or Key.KpEnter) { _unlockCard.Continue(); return true; }
        return key != Key.Escape;
    }
}
