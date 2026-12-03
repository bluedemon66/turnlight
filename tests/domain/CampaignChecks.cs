using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using OneBeam.Levels.Domain;

/// <summary>
/// The 10-day campaign (data/species.json, data/days.json; Feishu 关卡具体数值 1.1, 植物具体数值 1.2):
/// light tiers, root age, harvest, the lantern, fog, bamboo nodes and panes, buds, the vine, rewards,
/// the fixed lamp, the cleared field, and every day won once and lost once.
/// Set CAMPAIGN_REPORT=1 to only print the bot results against the planning values.
/// </summary>
internal static class CampaignChecks
{
    private static int N;
    private static GrowthRules R = null!;
    private static CampaignRules C = null!;
    private static LevelDefinition[] D = null!;

    public static void Run()
    {
        var loaded = StandardLevelChecks.Load();
        (N, R, C, D) = (loaded.GridSize, loaded.Rules, loaded.Campaign, loaded.Days);
        if (Environment.GetEnvironmentVariable("CAMPAIGN_REPORT") == "1") { Report(); return; }
        Data();
        OpeningRules();
        MarkerBlockers();
        RootAge();
        Harvest();
        Lantern();
        Fog();
        Bamboo();
        Panes();
        Buds();
        Vine();
        RewardsAndShop();
        FixedLamp();
        Days();
        Report();
        Console.WriteLine("PASS campaign checks");
    }

    private static LevelSimulation Start(LevelDefinition day)
    {
        var sim = new LevelSimulation(R, day, N, C);
        sim.StartDay(day);
        return sim;
    }

    private static LevelDefinition Quiet(LevelDefinition day, params StartPlant[] plants) => day with
    {
        Fog = Array.Empty<FogDefinition>(), Win = null, TargetVitality = 0, Fail = Array.Empty<ConditionDefinition>(),
        Rewards = null, Seeds = new(), PlantAt = Array.Empty<PlantAtDefinition>(),
        Opening = new DayOpening { Plants = plants, BrokenPanes = day.Opening?.BrokenPanes ?? Array.Empty<int>() },
    };

    private static void Data()
    {
        Check(D.Length == 10 && D.Select(d => d.Number).SequenceEqual(Enumerable.Range(1, 10)), "ten days numbered 1-10");
        Check(D.Select(d => d.LightRange).SequenceEqual(new[] { 2, 2, 3, 3, 4, 4, 4, 4, 4, 4 }), "light range 2/2/3/3/4/4 then fixed 4");
        Check(C.Species.Count == 14 && C.Species.Count(s => s.Core) == 5, "14 species, 5 of them core");
        Check(C.Species.Where(s => !s.Core).All(s => s.Traits.Count > 0), "every extension plant carries its traits as data");
        Check(R is { HarvestSeeds: 2, ShovelCost: 1, WeakDarkPerSecond: -1, DirectGrowthPerSecond: 5, DirectDarkPerSecond: -3, RootAgeVitality: .2, RootAgeDarkRelief: .1, MaxRootAge: 3 },
            "global rules: harvest 2, shovel 1 point, weak / direct light, root age");
        Check(D[1].ClearField && D[1].Seeds![SpeciesIds.Base] == 3 && D[1].TargetVitality == 105, "day 2 is the standard level on a cleared field");
        Check(D[3].Seeds![SpeciesIds.Lantern] == 1 && D[4].Seeds![SpeciesIds.Bamboo] == 1 && D[5].Seeds![SpeciesIds.Sun] == 1 && D[9].Seeds![SpeciesIds.Bodhi] == 1,
            "new species arrive on days 4, 5, 6 and 10");
    }

    private static void OpeningRules()
    {
        foreach (var day in D)
        {
            var sim = Start(day);
            Check(sim.Level.ReserveMarkers == (day.Number >= 6), "marker reservation schedule");
            Check(sim.Slots.Count(p => p != null) == (day.Opening?.Plants.Count ?? 0) + day.PlantAt.Count,
                "a fresh start installs every opening plant and scheduled seed");
            Check(Enumerable.Range(0, sim.SlotCount).Where(i => sim.InBeam(i, 0, 0, BeamDirection.SouthEast))
                .SequenceEqual(Enumerable.Range(0, day.LightRange).Select(i => i * (N + 1))), "full diagonal beam footprint");
        }
        var field = Start(Quiet(D[5]) with { Seeds = new() { [SpeciesIds.Sun] = 1 } });
        Check(field.IsReserved(9) && !field.IsReserved(3) && !field.TryPlant(3, SpeciesIds.Sun), "reservation includes the whole proposed footprint");
        foreach (var invalid in new[] {
            new[] { new StartPlant(SpeciesIds.Base, 4, 1) },
            new[] { new StartPlant(SpeciesIds.Base, 5, 0) },
            new[] { new StartPlant(SpeciesIds.Bamboo, 1, 0), new StartPlant(SpeciesIds.Base, 1, 1) } })
        {
            bool rejected = false;
            try { Start(Quiet(D[5], invalid)); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "invalid opening rejected");
        }
        var later = Start(D[7] with { Opening = D[7].Opening! with { Points = 10, Seeds = new() { [SpeciesIds.Base] = 1 } } });
        later.Advance(.1);
        Check(later.Status == LevelRunStatus.Playing && !later.IsPaneBroken(2), "day 8 starts with pane 2 whole");
        Check(!later.CanSow(SpeciesIds.Base) && !later.TryPlant(4, SpeciesIds.Base) && !later.TryBuySeed(SpeciesIds.Base) &&
            !later.CanHarvest(10) && !later.TryHarvest(10), "carried inventory and mothers cannot supply seeds after the experiment");
        var pressure = new FogPressure(D[8] with { Fog = D[8].Fog.Select(f => f with
            { Vents = f.Vents.Concat(new[] { "right" }).ToArray() }).ToArray() }, N);
        var events = new List<LevelEvent>();
        pressure.Advance(later, 0, D[8].DurationSeconds, events);
        Check(events.Where(e => e.Kind == LevelEventKind.FogStarted).Select(e => e.Text)
            .SequenceEqual(new[] { "top", "left" }), "each single fog uses its own first vent");
        var fogs = D[8].Fog;
        Check(fogs.Count == 2 && fogs[0].AtHour == 3 && fogs[0].Vents.Single() == "top" &&
            fogs[1].AtHour == 15 && fogs[1].Vents.Single() == "left", "day 9 fog schedule");
    }

    private static void MarkerBlockers()
    {
        LevelSimulation Carry(params StartPlant[] plants)
        {
            var sim = Start(Quiet(D[5], plants) with { ReserveMarkers = false, DurationSeconds = .1 });
            sim.Advance(.1);
            Check(sim.TryStartNext(D[6]), "carry blockers onto the reserved field");
            return sim;
        }
        var old = Start(Quiet(D[2], new StartPlant(SpeciesIds.Base, 4, 4)));
        old.Advance(old.Level.DurationSeconds);
        Check(old.Remains[24] != null, "darkness leaves remains before the day change");
        for (int index = 3; index <= 5; index++)
        {
            Check(old.TryStartNext(Quiet(D[index])), "advance until remains expire");
            if (index < 5) old.Advance(old.Level.DurationSeconds);
        }
        Check(old.TakeEvents().Any(e => e is { Kind: LevelEventKind.RemainsCleared, Slot: 24 }), "expired remains announce their removal at day start");
        var marker = new StartPlant(SpeciesIds.Bamboo, 4, 3);
        var beside = new StartPlant(SpeciesIds.Base, 3, 4);
        var sim = Carry(marker);
        Check(sim.Slots[18] is { Pane: 1 } && sim.Slots[19] is { Pane: 0 }, "use the free footprint beside an occupied marker");
        sim = Carry(marker, beside);
        Check(sim.Slots[19] is { Pane: 1 } && sim.Remains[19] == null &&
            sim.TakeEvents().Count(e => e.Kind == LevelEventKind.Displaced && e.Slot == 19 && e.Species == SpeciesIds.Bamboo) == 1,
            "displace a two-cell blocker once without leaving remains");
        foreach (var protectedPlant in new[] { marker with { Column = true }, new StartPlant(SpeciesIds.Sun, 3, 3) })
        {
            sim = protectedPlant.Column ? Carry(protectedPlant, beside) : Carry(protectedPlant);
            Check(sim.Slots[sim.AnchorOf(19)]?.Species == protectedPlant.Species &&
                sim.TakeEvents().Any(e => e is { Kind: LevelEventKind.Displaced, Slot: -1, Text: "blocked" }),
                "protected plants survive a blocked auto-plant");
        }
    }

    private static void RootAge()
    {
        var day = Quiet(D[2], D[2].Opening!.Plants.ToArray());
        var sim = Start(day);
        Check(Math.Abs(sim.Vitality - 4 * 30 * 1.2) < 1e-6, "four mothers of root age 1 are worth 30 × 1.2 each");
        sim.Advance(10);
        Check(Math.Abs(sim.Slots[6]!.Darkness - 10 * 4.5 * .9) < 1e-6, "root age 1 darkens at ×0.9 without light");
        sim.Advance(110);
        Check(sim.Status == LevelRunStatus.Won && sim.Slots[6] == null, "unlit old mothers still die (4.05/s)");
        Check(sim.TryStartNext(Quiet(D[3])), "on to day 4");
        Check(sim.Slots[0] is { RootAge: 2, Darkness: 0 } && sim.Slots[1] is { RootAge: 2 }, "survivors gain a year of root and lose their darkness");
        var fresh = Start(Quiet(D[3]) with { Seeds = new() { [SpeciesIds.Base] = 1 } });
        Check(fresh.TryPlant(3) && fresh.Slots[3] is { RootAge: 0 }, "a new plant starts at root age 0");
    }

    private static void Harvest()
    {
        var sim = Start(Quiet(D[3], new StartPlant(SpeciesIds.Lantern, 0, 0), new StartPlant(SpeciesIds.Bamboo, 2, 0) { Stage = GrowthStage.Normal }));
        Check(sim.TryHarvest(0) && sim.SeedCount(SpeciesIds.Lantern) == 2 && sim.IsPitEmpty(0) && sim.Remains[0] == null,
            "harvesting a lantern mother gives 2 lantern seeds, no remains");
        Check(!sim.TryHarvest(2), "a bamboo cannot be harvested");
    }

    private static void Lantern()
    {
        var sim = Start(Quiet(D[3],
            new StartPlant(SpeciesIds.Lantern, 0, 0) { Stage = GrowthStage.Normal },
            new StartPlant(SpeciesIds.Base, 1, 1),
            new StartPlant(SpeciesIds.Base, 4, 0)));
        sim.Advance(10);
        Check(Math.Abs(sim.Slots[0]!.Charge - 10) < 1e-6 && !sim.IsGlowing(0), "under the lamp it charges 1 a second and gives no light");
        Check(sim.TryMoveLamp(17), "move the lamp away");
        sim.Advance(2);
        double charge = sim.Slots[0]!.Charge, dark = sim.Slots[6]!.Darkness, far = sim.Slots[4]!.Darkness;
        Check(sim.IsGlowing(0) && sim.LightAt(6) == LightTier.Weak && sim.LightAt(1) == LightTier.Weak && sim.LightAt(0) == LightTier.None,
            "out of the lamp it gives weak light to the 8 cells around it, not its own");
        sim.Advance(5);
        Check(Math.Abs(sim.Slots[0]!.Charge - (charge - 5)) < 1e-6, "glowing costs 1 a second");
        Check(Math.Abs(sim.Slots[6]!.Darkness - Math.Max(0, dark - 5)) < 1e-6, "a neighbour in weak light loses 1 darkness a second and does not grow");
        Check(sim.Slots[4]!.Darkness > far, "a plant outside its light keeps darkening");
        sim.Advance(6);
        Check(sim.Slots[0]!.Charge == 0 && !sim.IsGlowing(0) && sim.LightAt(6) == LightTier.None, "an empty lantern goes dark");
    }

    private static void Fog()
    {
        var day = Quiet(D[2], new StartPlant(SpeciesIds.Base, 0, 2) { Stage = GrowthStage.Normal },
            new StartPlant(SpeciesIds.Lantern, 0, 1) { Stage = GrowthStage.Normal, Charge = 40 }) with
        {
            Fog = new[] { new FogDefinition { AtHour = 6, Vents = new[] { "left" } } },
        };
        var sim = Start(day);
        Check(sim.TryRotateLamp(1) && sim.TryRotateLamp(1) && sim.Direction == BeamDirection.South, "beam down column A");
        sim.Advance(14.9);
        Check(!sim.TakeEvents().Any(e => e.Kind == LevelEventKind.FogWarning), "no warning before 15 s");
        sim.Advance(.2);
        Check(sim.TakeEvents().Any(e => e.Kind == LevelEventKind.FogWarning) && sim.Pressures[0].Areas.Single().Warning,
            "warned 15 s before 06:00 (30 s)");
        sim.Advance(15);
        Check(sim.TakeEvents().Any(e => e.Kind == LevelEventKind.FogStarted), "the fog comes at 30 s");
        Check(sim.LightAt(10) == LightTier.Weak && sim.LightAt(5) == LightTier.Weak && sim.LightAt(0) == LightTier.Standard,
            "inside radius 2 of the left vent standard light turns weak; outside it stays");
        double growth = sim.Slots[10]!.Growth, charge = sim.Slots[5]!.Charge;
        sim.Advance(5);
        Check(sim.Slots[10]!.Growth == growth, "in fog the lamp no longer makes it grow");
        Check(sim.IsGlowing(5) && Math.Abs(sim.Slots[5]!.Charge - (charge - 10)) < 1e-6, "under the fogged lamp a lantern glows and drains 2 a second");
        sim.Advance(15);
        Check(sim.TakeEvents().Any(e => e.Kind == LevelEventKind.FogCleared) && sim.LightAt(10) == LightTier.Standard,
            "the fog clears after 20 s");
    }

    private static void Bamboo()
    {
        var sim = Start(Quiet(D[4]) with { Seeds = new() { [SpeciesIds.Bamboo] = 1 } });
        Check(sim.TryPlant(0, SpeciesIds.Bamboo) && !sim.IsPitEmpty(5) && sim.AnchorOf(5) == 0, "a bamboo covers two cells");
        sim.Advance(15.01);
        Check(sim.Slots[0]!.Stage == GrowthStage.Normal && sim.Slots[0]!.Nodes == 0, "normal after 15 s of light");
        sim.Advance(6.7);
        Check(sim.Slots[0]!.Nodes == 1, "a node every 20 growth (6.7 s)");
        sim.Advance(30);
        Check(sim.Slots[0]!.Nodes == 4 && sim.Slots[0]!.Stage == GrowthStage.Normal, "stops at 4 nodes in the experiment, never a mother");
        Check(Math.Abs(sim.Vitality - 25) < 1e-6, "worth 25 from normal");
        Check(sim.TryMoveLamp(20), "lamp away");
        sim.Advance(2);
        double dark = sim.Slots[0]!.Darkness;
        sim.Advance(10);
        Check(Math.Abs(sim.Slots[0]!.Darkness - dark - 18.75) < 1e-6, "normal bamboo darkens 1.875 a second");
    }

    private static void Panes()
    {
        var sim = Start(D[6]);
        int sun = sim.NewestOf(SpeciesIds.Sun);
        Check(sim.TryGiveBud(sun, 3) && sim.Slots[3]!.Nodes == 4 && !sim.IsPaneBroken(2), "old bamboo stays capped under pane 2");
        Check(sim.TakeEvents().Any(e => e.Kind == LevelEventKind.Planted && e.Slot == 19), "day-start planting is observable");
        sim.RestartCurrent();
        Check(!sim.TakeEvents().Any() && sim.Slots[19]!.Pane == 1, "restart restores the assigned pane and clears events");
        while (sim.Status == LevelRunStatus.Playing)
        {
            sim.TryGiveBud(sun, 19);
            sim.Advance(.5);
        }
        Check(sim.IsPaneBroken(1) && sim.Slots[19] is { Column: true, Nodes: 6 } && sim.Status == LevelRunStatus.Won,
            "6 nodes break pane 1: the bamboo becomes a column and day 7 is won");
        Check(new[] { 18, 19, 23, 24 }.All(c => sim.LightAt(c) == LightTier.Direct), "direct light on the 2×2 below the pane");

        var later = Start(Quiet(D[7], new StartPlant(SpeciesIds.Base, 3, 3)));
        double before = later.Slots[18]!.Growth;
        later.Advance(1);
        Check(Math.Abs(later.Slots[18]!.Growth - before - 5) < 1e-6, "direct light grows 5 a second");
    }

    private static void Buds()
    {
        var day = Quiet(D[6], new StartPlant(SpeciesIds.Sun, 2, 1), new StartPlant(SpeciesIds.Base, 1, 0) { RootAge = 3 }) with { LampOver = SpeciesIds.Sun };
        var sim = Start(day);
        Check(sim.LampPosition == new Vector2(2, 1) && sim.Direction == BeamDirection.South, "the fixed lamp stops over the sun flower");
        sim.Advance(10.01);
        Check(sim.Slots[7] is { Buds: 1 } && sim.BudsMadeToday == 1, "a bud every 30 growth");
        sim.Advance(11);
        var wilted = sim.Slots[1]!;
        Check(wilted.Wilted && sim.Slots[7]!.Buds == 2, "the far mother has wilted (3.15 a second at root age 3)");
        Check(sim.TryGiveBud(7, 1), "give it a bud from afar");
        var healed = sim.Slots[1]!;
        Check(!healed.Wilted && Math.Abs(healed.Darkness - (wilted.Darkness - 36)) < 1e-6 && healed.SeedsProduced == 0 && healed.Growth == Math.Min(R.FirstSeedGrowth, R.BudGrowth),
            "a bud takes 36 darkness away and adds 45 growth up to the next seed threshold");
        Check(!sim.TakeEvents().Any(e => e.Kind == LevelEventKind.SeedMade), "later mothers emit no seeds");
        sim.Advance(30);
        Check(sim.Slots[7]!.Buds == 3, "at most 3 buds held");
    }

    private static void Vine()
    {
        var sim = Start(D[9]);
        Check(!sim.TryPlant(2, SpeciesIds.Bodhi), "a vine only goes on a column");
        Check(sim.TryPlant(5, SpeciesIds.Bodhi) && sim.VineCap(0) == 13, "the A1 column supports a 13-node vine");
        var previous = Play(D[8], out _);
        Check(previous.TryStartNext(D[9]) && previous.TryPlant(0, SpeciesIds.Bodhi), "day 9 carries its A1 column into day 10");
        previous.Advance(60);
        Check(previous.Status == LevelRunStatus.Lost && previous.Vines[0] == null, "an unfed vine dies above direct light");
        previous.RestartCurrent();
        Check(previous.TryPlant(0, SpeciesIds.Bodhi), "sow again after restart");
        int buds = 0;
        while (previous.Status == LevelRunStatus.Playing && previous.ElapsedSeconds < 180)
        {
            if (previous.TryGiveBud(previous.NewestOf(SpeciesIds.Sun), 0)) buds++;
            previous.Advance(.25);
        }
        Check(previous.VineReachedLamp && previous.Status == LevelRunStatus.Won, "buds grow the vine to the lamp");
        Console.WriteLine($"Day 10 vine reached the lamp with {buds} buds.");
    }

    private static void RewardsAndShop()
    {
        var sim = new LevelSimulation(R, D[0], N, C);
        Check(sim.TryPlant(0) && sim.TryPlant(1) && !sim.TryPlant(2), "day 1: two seeds");
        sim.Advance(120);
        Check(sim.Status == LevelRunStatus.Won && sim.RewardPoints == 4 && sim.Earned.Count == 3, "pass +2, no wilted +1, no deaths +1");
        Check(sim.TryStartNext(D[1]) && sim.Slots.All(p => p == null) && sim.AvailableSeeds == 3 && sim.RewardPoints == 4,
            "day 2 starts on a cleared field with exactly 3 seeds; points stay");
        Check(sim.TryPlant(0) && sim.TryShovel(0) && sim.RewardPoints == 3, "the shovel costs 1 point");
        Check(sim.TryBuySeed(SpeciesIds.Base) && sim.RewardPoints == 1 && sim.AvailableSeeds == 3, "an alfalfa seed costs 2 points");
        Check(!sim.TryBuySeed(SpeciesIds.Base) && !sim.TryBuySeed(SpeciesIds.Bamboo), "not enough points; bamboo is not sold");
        Check(D.Skip(5).All(d => d.Rewards == null), "no rewards from day 6 on");
    }

    private static void FixedLamp()
    {
        var sim = Start(D[6]);
        Check(!sim.TryMoveLamp(0) && !sim.TryRotateLamp(1) && sim.TakeEvents().Count(e => e.Kind == LevelEventKind.LampStuck) == 2,
            "from day 7 the lamp does not move or turn, it only gets stuck");
        Check(sim.Slots[19] is { Species: SpeciesIds.Bamboo, Stage: GrowthStage.Seed, Day: 7 }, "day 7's bamboo seed is put on pane 1's marker");
        Check(!D[6].CanPause && !D[6].LampControl && D[9].Unlimited, "no pause from day 7; day 10 has no time limit");
    }

    // ---- Every day: won once, lost once --------------------------------------------------------

    private static void Days()
    {
        foreach (var day in D)
        {
            var won = Play(day, out _);
            Check(won.Status == LevelRunStatus.Won, $"day {day.Number} can be won (got {won.Status}, vitality {won.Vitality:0.#})");
            var lost = Lose(day);
            Check(lost.Status == LevelRunStatus.Lost, $"day {day.Number} can be lost");
        }
    }

    /// <summary>Doing nothing loses every day except day 10, which is lost when the vine dies in the dark.</summary>
    private static LevelSimulation Lose(LevelDefinition day)
    {
        if (day.Unlimited)
        {
            var sim = Start(day);
            sim.TryPlant(0, SpeciesIds.Bodhi);
            sim.Advance(60);
            return sim;
        }
        var idle = Start(day);
        idle.Advance(day.DurationSeconds);
        return idle;
    }

    private static readonly BeamDirection[] Ring =
    {
        BeamDirection.East, BeamDirection.SouthEast, BeamDirection.South, BeamDirection.SouthWest,
        BeamDirection.West, BeamDirection.NorthWest, BeamDirection.North, BeamDirection.NorthEast
    };

    /// <summary>
    /// A planning bot (like the standard level's): sow up to a cap near the others, every 0.5 s aim
    /// the lamp where it serves dark or growing plants best (the day's new plant counts double), give
    /// buds to the day's bamboo or vine, else to the plant closest to death.
    /// </summary>
    private static LevelSimulation Play(LevelDefinition day, out double firstBudAt, int cap = 0, double think = .5)
    {
        var sim = day.Number == 1 ? new LevelSimulation(R, day, N, C) : Start(day);
        if (cap == 0) cap = Cap(day.Number);
        firstBudAt = -1;
        double next = 0;
        for (double t = 0; sim.Status == LevelRunStatus.Playing && t < 400; t += .05)
        {
            Think(sim, cap, t, ref next, think);
            sim.Advance(.05);
            if (firstBudAt < 0 && sim.BudsMadeToday > 0) firstBudAt = sim.ElapsedSeconds;
        }
        return sim;
    }

    /// <summary>How many plants the bot keeps on each day (the planning's 「养得住的株数」).</summary>
    internal static int Cap(int day) => new[] { 0, 5, 4, 5, 6, 9, 10, 25, 25, 25, 25 }[Math.Clamp(day, 0, 10)];

    /// <summary>One moment of the bot: sow, aim the lamp every <paramref name="think"/> seconds, give buds.</summary>
    internal static void Think(LevelSimulation sim, int cap, double t, ref double next, double think = .5)
    {
        string? focus = sim.Level.Seeds?.Keys.FirstOrDefault(k => k != SpeciesIds.Base);
        Sow(sim, cap);
        if (sim.Level.LampControl && t >= next && !sim.IsLampMoving) { Aim(sim, focus); next = t + think; }
        GiveBuds(sim);
    }

    private static int Count(LevelSimulation sim) => sim.Slots.Count(p => p != null);

    private static void Sow(LevelSimulation sim, int cap)
    {
        foreach (var (species, count) in sim.Seeds.OrderBy(s => s.Key == SpeciesIds.Base ? 1 : 0).ToList())
            for (int k = 0; k < count && (species != SpeciesIds.Base || Count(sim) < cap); k++)
            {
                var def = sim.Campaign.Get(species);
                var spots = Enumerable.Range(0, sim.SlotCount)
                    .OrderBy(s => def.OnColumn ? (sim.LightAt(s) == LightTier.Direct ? 0 : 1) : Math.Abs(s % sim.GridSize - 1.5) + Math.Abs(s / sim.GridSize - 1.5));
                if (!spots.Any(s => sim.TryPlant(s, species))) break;
            }
    }

    private static double Need(LevelSimulation sim, LevelPlant p, string? focus)
    {
        double need = (p.Darkness > 35 ? 4 + p.Darkness / 20 : p.Darkness / 60) + (p.Wilted ? 3 : 0) + (p.Stage == GrowthStage.Mother ? .9 : 1);
        // The day's goal plant: until the goal is met it comes first (a skilled player knows the goal).
        if (p.Species == focus)
            need += p.Species == SpeciesIds.Sun ? (sim.BudsMadeToday == 0 ? 12 : 1)
                : p.Species == SpeciesIds.Bamboo ? (p.Nodes < 4 ? 8 : 0) : 2;
        if (p.Column) need = 0;
        return need;
    }

    private static void Aim(LevelSimulation sim, string? focus)
    {
        int here = Array.IndexOf(Ring, sim.Direction);
        var (lx, ly) = ((int)MathF.Round(sim.LampPosition.X), (int)MathF.Round(sim.LampPosition.Y));
        double Score(BeamDirection dir, int x, int y)
        {
            double total = 0;
            for (int i = 0; i < sim.SlotCount; i++)
                if (sim.Slots[i] is { } p && sim.CellsOf(i).Any(c => sim.InBeam(c, x, y, dir))) total += Need(sim, p, focus);
            return total;
        }
        double best = Score(sim.Direction, lx, ly) * 1.2 + .01;
        (int Turns, int Target)? pick = null;
        for (int k = 0; k < 8; k++)
            for (int target = 0; target < sim.SlotCount; target++)
            {
                var dir = Ring[k];
                int x = target % sim.GridSize, y = target / sim.GridSize;
                if (!sim.BeamFits(x, y, dir)) continue;
                double s = Score(dir, x, y) - (Math.Abs(x - lx) + Math.Abs(y - ly)) * .06;
                if (s > best) { best = s; int t = (k - here + 8) % 8; pick = (t > 4 ? t - 8 : t, target); }
            }
        if (pick is not { } chosen) return;
        bool turned = true;
        for (int i = 0; i < Math.Abs(chosen.Turns) && turned; i++) turned = sim.TryRotateLamp(Math.Sign(chosen.Turns));
        int aim = sim.ClampLampTarget(chosen.Target);
        if (aim >= 0) sim.TryMoveLamp(aim);
    }

    private static void GiveBuds(LevelSimulation sim)
    {
        int sun = Enumerable.Range(0, sim.SlotCount).FirstOrDefault(i => sim.Slots[i] is { Buds: > 0 }, -1);
        if (sun < 0 || sim.Level.Phase == LevelPhases.Experiment) return;
        int target = Enumerable.Range(0, sim.SlotCount).FirstOrDefault(i => sim.Vines[i] != null, -1);
        if (target < 0)
            target = Enumerable.Range(0, sim.SlotCount).FirstOrDefault(i => sim.Slots[i] is { Species: SpeciesIds.Bamboo, Column: false } p && p.Day == sim.Level.Number, -1);
        int dying = Enumerable.Range(0, sim.SlotCount).Where(i => sim.Slots[i] is { Column: false } p && p.Darkness > 70)
            .OrderByDescending(i => sim.Slots[i]!.Darkness).FirstOrDefault(-1);
        if (dying >= 0 && sim.Slots[sun]!.Buds > 1 && dying != sun) target = dying;
        if (target >= 0) sim.TryGiveBud(sun, target);
    }

    /// <summary>The bot against the planning values (关卡具体数值 4.1): printed, not asserted.</summary>
    private static void Report()
    {
        double[] plan = { 0, 135, 135, 186, 210, 342, 408 };
        Console.WriteLine("  推演对照（机器人，熟练每 0.5 秒想一次）：");
        for (int d = 1; d <= 10; d++)
        {
            var sim = Play(D[d - 1], out double bud);
            string extra = d == 6 ? $"，第一个花苞 {bud:0.#} 秒" : d >= 7 ? $"，用时 {sim.ElapsedSeconds:0.#} 秒" : "";
            string reference = d <= 6 ? $"（推演上限 {plan[d]}）" : "";
            Console.WriteLine($"  第 {d} 天：{sim.Status}，生机 {sim.Vitality:0.#}{reference}，存活 {Count(sim)} 株{extra}");
        }
        foreach (int d in new[] { 3, 4, 5, 6 })
            foreach (int cap in new[] { 4, 6, 8, 10, 25 })
            {
                var sim = Play(D[d - 1], out double bud, cap);
                Console.WriteLine($"    第 {d} 天 控制 {cap} 株：{sim.Status} 生机 {sim.Vitality:0.#} 存活 {Count(sim)}{(d == 6 ? $" 花苞 {bud:0.#} 秒" : "")}");
            }
    }

    private static void Check(bool condition, string step)
    {
        if (!condition) throw new InvalidOperationException(step);
    }
}
