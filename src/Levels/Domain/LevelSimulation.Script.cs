using System;
using System.Linq;

namespace OneBeam.Levels.Domain;

/// <summary>
/// 12-10 引导脚本钩子（《关卡引导》三 3.2「第 1 天为引导做的调整」）：只给第 1 天的受控引导用，让红框、变黄、变绿在指定的一刻出现。
/// 普通游戏从不调用这里；<see cref="ScriptProtect"/> 默认关，规则层的结算、存档和机器人都不受影响。
/// </summary>
public sealed partial class LevelSimulation
{
    /// <summary>引导期间植物不会蔫、不会死：黑暗值停在蔫线之下。</summary>
    public bool ScriptProtect { get; set; }
    // 脚本自己调用 Grow / Turn 时放行；引导期间光照带来的自然转形、母体结籽都停着，形态和种子数只听脚本的。
    private bool _scriptCall;

    /// <summary>Total growth still needed to reach <paramref name="target"/> from where the plant at <paramref name="slot"/> is (0 if there or past).</summary>
    public double ScriptGrowthNeeded(int slot, GrowthStage target)
    {
        if (slot < 0 || slot >= SlotCount || _slots[slot] is not { } plant) return 0;
        var def = Campaign.Get(plant.Species);
        double need = -plant.Growth;
        for (var s = plant.Stage; s < target && s < def.TopStage; s++) need += def.Growth(Rules, s);
        return Math.Max(0, need);
    }

    /// <summary>Add growth the way the light does (stage-ups and their events included).</summary>
    public bool ScriptGrow(int slot, double amount)
    {
        if (slot < 0 || slot >= SlotCount || _slots[slot] is not { } plant || amount <= 0) return false;
        _scriptCall = true;
        try { _slots[slot] = Grow(plant, amount, slot, vine: false); }
        finally { _scriptCall = false; }
        Changed();
        return true;
    }

    /// <summary>Put the darkness of the plant at <paramref name="slot"/> at <paramref name="value"/> (kept under the wilt line while protected).</summary>
    public bool ScriptDarkness(int slot, double value)
    {
        if (slot < 0 || slot >= SlotCount || _slots[slot] is not { } plant) return false;
        var stage = Rules.Stages[(int)plant.Stage];
        if (ScriptProtect) value = Math.Min(value, stage.WiltAt - .5);
        _slots[slot] = plant with { Darkness = Math.Max(0, value), Wilted = ScriptProtect ? false : plant.Wilted };
        Changed();
        return true;
    }

    /// <summary>Put a pansy mother's turning bar at <paramref name="fraction"/> (0 to 1); at 1 it steps to the next form, with its event.</summary>
    public bool ScriptTurn(int slot, double fraction)
    {
        if (slot < 0 || slot >= SlotCount || FormsOf(_slots[slot]) is not { } trait) return false;
        var plant = _slots[slot]!;
        double every = trait["turnSeconds", 15];
        if (every <= 0) return false;
        _scriptCall = true;
        try
        {
            _slots[slot] = fraction >= 1
                ? Turn(plant with { Wilted = false }, LightTier.Strong, every - plant.Turn + 1e-6, slot)
                : plant with { Turn = Math.Clamp(fraction, 0, 1) * every };
        }
        finally { _scriptCall = false; }
        Changed();
        return true;
    }

    /// <summary>One fog from <paramref name="vent"/>: its warning starts now, it covers the field for <paramref name="seconds"/> after <paramref name="warning"/> seconds.</summary>
    public void ScriptFog(string vent, double warning, double seconds)
    {
        var def = new FogDefinition
        {
            AtHour = (ElapsedSeconds + warning) / Level.DurationSeconds * 24,
            Seconds = seconds, WarningSeconds = warning, Vents = new[] { vent }, Radius = 2, DarkMultiplier = 2,
        };
        _pressures.Add(new FogPressure(Level with { Fog = new[] { def } }, GridSize, unchecked(CampaignSeed * 53 + 17)));
        Changed();
    }

    /// <summary>The day now lasts <paramref name="duration"/> seconds and ends in <paramref name="remaining"/> from now.</summary>
    public void ScriptEndIn(double duration, double remaining)
    {
        Level = Level with { DurationSeconds = duration };
        ElapsedSeconds = Math.Max(0, duration - remaining);
        Changed();
    }

    /// <summary>Whether any fog covers (or warns of covering) part of the field right now.</summary>
    public bool ScriptFogActive => _pressures.Any(p => p.Areas.Count > 0);

    /// <summary>12-10 引导：商店演示里买一颗种子，花掉的点数补还给玩家。</summary>
    public void ScriptAddPoints(int points) { if (points > 0) RewardPoints += points; }
}
