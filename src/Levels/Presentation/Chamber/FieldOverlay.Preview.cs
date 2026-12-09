using System;
using System.Collections.Generic;
using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 迭代 6: what a choice would do, shown before it is made (DecisionPreview draws the plates).
/// 搬家 / 交换: the light the plant would get there against what it gets now, fog over that pit, and the
/// cost (《Into the Breach》 shows where a unit ends up and what hits it before the move is confirmed).
/// 送花苞: each plant that can take the bud says what it would do; the rest are dimmed (《Slay the Spire》
/// shows a card's numbers on its target before it is played). 播种: the light of the pit under the seed.
/// Everything is read from the rules' public queries; nothing here changes the day.
/// </summary>
public partial class FieldOverlay
{
    private static readonly Color Good = new(.65f, .95f, .75f);
    private static readonly Color StrongLight = new(1f, .86f, .55f);

    /// <summary>Whether the plant (or vine) at this anchor can take the bud being given.</summary>
    private bool GiftTakes(LevelSimulation sim, int slot) =>
        GivingFrom >= 0 && sim.PreviewBud(GivingFrom, slot).Valid;

    private void BuildPreview(LevelSimulation sim)
    {
        _preview.Begin();
        if (Giving && GivingFrom >= 0) BudPlates(sim);
        else if (Moving && Shoveling && MovingFrom >= 0) MovePlates(sim);
        else if (Sowing && Hover >= 0) SowPlate(sim);
        _preview.End();
    }

    /// <summary>Where a plate over a pit stands: a little above the middle of the pit (over a plant: about its middle).</summary>
    private Vector2 PlateAt(int slot, float lift) =>
        _view.Screen(_view.CellCenter(slot, -ChamberView.PitDepth)) - new Vector2(0, _view.CellPixels(slot) * lift);

    public static string TierName(LightTier tier) => tier switch
    {
        LightTier.Strong => "强光", LightTier.Normal => "普通光", LightTier.Weak => "弱光", _ => "暗"
    };

    private static Color TierColor(LightTier tier) => tier switch
    {
        LightTier.Strong => StrongLight, LightTier.Normal => ChamberStyle.Cream, LightTier.Weak => ChamberStyle.Muted, _ => ChamberStyle.Warn
    };

    /// <summary>
    /// Fog over a pit for a plant arriving there: "在雾里" while it covers, "n 秒后起雾" while announced,
    /// "雾区，有黄形挡着" when a yellow pansy keeps it out (not the one leaving; the arriving one if it shields).
    /// </summary>
    private string? FogNote(LevelSimulation sim, int cell, int leaving, int leavingToo, bool selfShield)
    {
        int n = sim.GridSize;
        string? note = null;
        foreach (var pressure in sim.Pressures)
            foreach (var area in pressure.Areas)
            {
                double dx = cell % n - area.X, dy = cell / n - area.Y;
                if (dx * dx + dy * dy > area.Radius * area.Radius + 1e-6) continue;
                bool shielded = selfShield;
                foreach (int s in FogShields)
                    if (s != leaving && s != leavingToo)
                        foreach (int c in sim.ShieldCells(s)) shielded |= c == cell;
                if (shielded) return "雾区，有黄形挡着";
                if (!area.Warning) return "在雾里";
                note ??= $"{Math.Ceiling(area.SecondsLeft):0} 秒后起雾";
            }
        return note;
    }

    /// <summary>The light line for what stands at <paramref name="anchor"/> arriving in <paramref name="cell"/>: "弱光 → 强光", or "强光，不变".</summary>
    private static (string Text, Color Color) Arrive(LevelSimulation sim, int anchor, int cell)
    {
        var now = sim.TierOf(anchor, sim.Light);
        var there = sim.LightAt(cell);
        return (now == there ? $"{TierName(there)}，不变" : $"{TierName(now)} → {TierName(there)}", TierColor(there));
    }

    private void Warn(int slot, string text) =>
        _preview.Add(new DecisionPreview.Plate(PlateAt(slot, .6f), new[] { text }, new[] { ChamberStyle.Warn }, true, true));

    private void MovePlates(LevelSimulation sim)
    {
        int from = MovingFrom, to = Hover;
        if (to < 0 || sim.AnchorOf(to) == from) return;
        int other = sim.AnchorOf(to);
        bool swap = other >= 0;
        if (!swap)
        {
            if (!sim.CanRelocateTo(from, to)) { Warn(to, sim.IsReserved(to) ? "标记格只能种窜天竹" : "放不下"); return; }
        }
        else if (sim.Campaign.Relocation is not { Swap: true }) { Warn(to, "只能搬到空格"); return; }
        else if (!sim.CanRelocate(to)) { Warn(to, "搬不动"); return; }
        else if (!sim.CanSwap(from, to)) { Warn(to, sim.IsReserved(from) || sim.IsReserved(to) ? "标记格只能种窜天竹" : "换不了"); return; }

        int cost = swap ? sim.SwapCost : sim.RelocateCost;
        bool enough = sim.RewardPoints >= cost;
        string costText = enough ? $"{(swap ? "交换" : "搬家")} {cost} 点" : $"要 {cost} 点，点数不够";
        var costColor = enough ? ChamberStyle.Muted : ChamberStyle.Warn;

        // The one picked up, arriving at the pit under the mouse.
        _preview.Add(Arrival(sim, from, to, other, costText, costColor, lead: true, lift: swap ? .3f : .18f));
        // 交换: the other one, arriving where the first stood.
        if (swap) _preview.Add(Arrival(sim, other, from, other, null, default, lead: false, lift: .3f));
        _preview.Arrow(PlateAt(from, .05f), PlateAt(to, .05f), swap);
    }

    /// <summary>What stands at <paramref name="anchor"/> arriving in <paramref name="cell"/>; <paramref name="other"/> is the one it changes places with, or -1.</summary>
    private DecisionPreview.Plate Arrival(LevelSimulation sim, int anchor, int cell, int other, string? cost, Color costColor, bool lead, float lift)
    {
        var lines = new List<string>();
        var colors = new List<Color>();
        if (sim.Slots[anchor] == null)
        {
            lines.Add("残骸");
            colors.Add(ChamberStyle.Muted);
        }
        else
        {
            var (text, color) = Arrive(sim, anchor, cell);
            lines.Add(text);
            colors.Add(color);
            // The yellow pansy that leaves takes its shield with it; one arriving brings it.
            if (FogNote(sim, cell, MovingFrom, other, sim.ShieldActive(anchor)) is { } fog)
            {
                lines.Add(fog);
                colors.Add(fog.StartsWith("雾区") ? ChamberStyle.Muted : ChamberStyle.Warn);
            }
        }
        if (cost != null)
        {
            lines.Add(cost);
            colors.Add(costColor);
        }
        return new DecisionPreview.Plate(PlateAt(cell, lift), lines.ToArray(), colors.ToArray(), lead, false);
    }

    private void BudPlates(LevelSimulation sim)
    {
        int hovered = Hover >= 0 ? sim.AnchorOf(Hover) : -1;
        for (int i = 0; i < sim.SlotCount; i++)
        {
            if (sim.AnchorOf(i) != i) continue;
            var p = sim.PreviewBud(GivingFrom, i);
            if (!p.Valid) continue;
            var (effects, color) = BudEffects(p);
            bool lead = i == hovered;
            // Every plate names what the bud would do; the one under the mouse says all of it.
            string text = lead || effects.Count <= 2 ? string.Join("，", effects) : $"{effects[0]}，{effects[1]}";
            _preview.Add(new DecisionPreview.Plate(PlateAt(i, .34f), new[] { text }, new[] { color }, lead, p.StillWilted));
        }
    }

    private static readonly string[] FormNames = { "青", "黄", "绿" };

    /// <summary>The words for what a bud would do (植物设计 / 文案定稿: 救回来, 换一形, 拔一节, 灯笼草存光或长大).</summary>
    public static (List<string> Effects, Color Color) BudEffects(BudPreview p)
    {
        var effects = new List<string>();
        var color = ChamberStyle.Cream;
        if (p.Revives) { effects.Add("救回来"); color = Good; }
        else if (p.StillWilted) { effects.Add("还蔫着"); color = ChamberStyle.Warn; }
        if (p.FormTo is { } form) effects.Add($"换成{FormNames[(int)form]}形");
        if (p.StagesUp > 0) effects.Add(p.Stage == GrowthStage.Mother && !p.Lantern ? "长成母体" : "长一截");
        if (p.NodesUp > 0)
        {
            string count = p.NodesUp == 1 ? "一" : p.NodesUp.ToString();
            effects.Add(p.Vine ? $"爬{count}节" : $"拔{count}节");
        }
        else if (p.AtCap && p.Species == SpeciesIds.Bamboo) effects.Add("节数到顶");
        if (p.Lantern && p.StagesUp == 0)
            effects.Add(p.Charge > 0 ? (p.Full ? $"存光 +{p.Charge:0}，存满" : $"存光 +{p.Charge:0}") : "存光已满");
        if (effects.Count == 0) effects.Add("长一点");
        if (color == ChamberStyle.Cream && (p.FormTo != null || p.NodesUp > 0 || p.StagesUp > 0)) color = StrongLight;
        return (effects, color);
    }

    private void SowPlate(LevelSimulation sim)
    {
        var def = sim.Campaign.Get(SowSpecies);
        if (def.OnColumn || !sim.IsPitEmpty(Hover)) return;
        if (!sim.AllowsSeed(Hover, SowSpecies))
        {
            Warn(Hover, sim.IsReserved(Hover) ? "标记格只能种窜天竹" : "要种在标记格上");
            return;
        }
        var tier = sim.LightAt(Hover);
        var lines = new List<string> { TierName(tier) };
        // 灯笼草 may go into the dark (文案定稿): no warning colour for it there.
        var colors = new List<Color> { tier == LightTier.None && SowSpecies == SpeciesIds.Lantern ? ChamberStyle.Muted : TierColor(tier) };
        if (FogNote(sim, Hover, -1, -1, false) is { } fog)
        {
            lines.Add(fog);
            colors.Add(fog.StartsWith("雾区") ? ChamberStyle.Muted : ChamberStyle.Warn);
        }
        _preview.Add(new DecisionPreview.Plate(PlateAt(Hover, .55f), lines.ToArray(), colors.ToArray(), true, false));
    }
}
