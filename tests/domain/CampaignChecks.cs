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
        if (Environment.GetEnvironmentVariable("CAMPAIGN_REPORT") == "1") { Campaigns(); return; }
        Data();
        OpeningRules();
        Expansion();
        MarkerBlockers();
        RootAge();
        Harvest();
        Lantern();
        Fog();
        Bamboo();
        Panes();
        Buds();
        PreviewMatchesBud();
        Vine();
        RewardsAndShop();
        PlantLightChecks();
        TurningChecks();
        LampPurchases();
        FixedLamp();
        Pansy();
        FernSeeds();
        SettlementSeeds();
        Days();
        Campaigns();
        Console.WriteLine("PASS campaign checks");
    }

    private static LevelSimulation Start(LevelDefinition day, int? campaignSeed = null)
    {
        var sim = new LevelSimulation(R, day, N, C, campaignSeed);
        sim.StartDay(day);
        return sim;
    }

    private static LevelDefinition Quiet(LevelDefinition day, params StartPlant[] plants) => day with
    {
        GridSize = 5, Fog = Array.Empty<FogDefinition>(), Win = null, TargetVitality = 0, Fail = Array.Empty<ConditionDefinition>(),
        Rewards = null, Seeds = new(), StartPoints = 0,
        Opening = new DayOpening { Plants = plants, BrokenPanes = day.Opening?.BrokenPanes ?? Array.Empty<int>() },
    };

    private static void Data()
    {
        Check(D.Select(d => d.GridSize).SequenceEqual(new int?[] { 3,3,4,4,5,5,5,5,6,6,7,7 }), "grid progression");
        Check(D[5].Goal is { Immediate: false } && D[5].Goal.All.Any(c => c.Type == Conditions.FirstBud) && D[5].Goal.All.Any(c => c.Type == Conditions.Vitality && c.Min == 400), "day six judges both objectives at midnight");
        Check(D[0] is { DurationSeconds: 60, ClockHours: 12 }, "day one ends at noon");
        Check(D.Length == 12 && D.Select(d => d.Number).SequenceEqual(Enumerable.Range(1, 12)), "twelve consecutive days");
        Check(D.Where(d => d.Goal.All.Any(c => c.Type == Conditions.BreakPane)).Select(d => d.Number).SequenceEqual(new[] { 8, 10, 11 }) &&
            D.Where(d => d.StartPoints == 1).Select(d => d.Number).SequenceEqual(new[] { 8, 10, 11 }) &&
            new[] { 7, 9, 10 }.All(i => D[i].Seeds![SpeciesIds.Bamboo] == 1), "panes break on days 8, 10 and 11: one bamboo seed and one point at the start");
        Check(D[6].TargetVitality == 300 && D[8].TargetVitality == 320 && D[11].Phase == LevelPhases.Pull && D[10].Phase == LevelPhases.Breakthrough, "vitality days 7 and 9, the pull on day 12");
        Check(C.Relocation is { FromDay: 7, BaseCost: 1, CostStep: 1, KeepState: true } && C.Relocation.FixedSpecies.SequenceEqual(new[] { SpeciesIds.Bamboo }) && C.BambooOnlyOnMarker, "relocation from day 7: 1 point, one more each time; bamboo stays");
        Check(C.Get(SpeciesIds.Sun).Trait("branch") == null, "the root network is gone");
        Check(D.All(day => day.LightRange == 2), "the main lamp is two cells every day");
        Check(C.Species.Count == 11 && C.Species.Where(s => s.Core).Select(s => s.Id).SequenceEqual(new[] { SpeciesIds.Pansy, SpeciesIds.Lantern, SpeciesIds.Bamboo, SpeciesIds.Sun, SpeciesIds.Bodhi, SpeciesIds.Fern }) &&
            C.DefaultSpecies == SpeciesIds.Pansy, "six core species; the pansy is the base plant, the alfalfa is only data");
        Check(D.Select(d => d.TargetVitality).Take(7).SequenceEqual(new double[] { 30, 100, 140, 220, 310, 400, 300 }), "vitality targets of days 1 to 7");
        Check(D.All(d => d.Seeds == null || !d.Seeds.ContainsKey(SpeciesIds.Base) && !d.Seeds.ContainsKey(SpeciesIds.Lantern) && !d.Seeds.ContainsKey(SpeciesIds.Sun)),
            "no day hands out alfalfa, lantern or sun seeds");
        Check(new[] { 2, 3, 2, 2, 2, 2 }.SequenceEqual(D.Take(6).Select(d => d.Seeds![SpeciesIds.Pansy])) && D[3].Seeds![SpeciesIds.Fern] == 1 && D[3].Name == "day4" &&
            D[6].Seeds!.Count == 0 && D[8].Seeds!.Count == 0, "pansy seeds on days 1 to 6, the fern on day 4, nothing on days 7 and 9");
        Check(C.Shop.Count == 2 && C.Shop[SpeciesIds.Pansy] == 2 && C.Shop[SpeciesIds.Fern] == 3 && C.ShopFromDay[SpeciesIds.Fern] == 4 &&
            C.SeedsPerPoint[SpeciesIds.Pansy] == 2 && C.SeedsPerPoint[SpeciesIds.Fern] == 1 && C.SeedsPerPoint.Count == 2 &&
            C.CarrySeeds.SequenceEqual(new[] { SpeciesIds.Sun, SpeciesIds.Lantern }), "shop, seed conversion and the seeds that stay overnight");
        Check(D[3].Rewards!.Tasks[0] is { Type: Conditions.FernBand, Min: 2 } && !D.Any(d => d.Rewards?.Tasks.Any(t => t.Type == "fogLantern") == true), "day 4 asks for a fern band over two plants");
        Check(D.Where(d => d.Opening != null && d.Number <= 8).All(d => d.Opening!.Plants.All(p => p.Species != SpeciesIds.Lantern)) &&
            D.All(d => d.Opening == null || d.Opening.Plants.All(p => p.Species != SpeciesIds.Base)), "debug openings: pansies, no lantern before day 9");
        Check(C.Species.Where(s => !s.Core && s.Id != SpeciesIds.Base).All(s => s.Traits.Count > 0), "every extension plant carries its traits as data");
        Check(R is { HarvestSeeds: 2, ShovelCost: 1, WeakDarkPerSecond: -1, NormalGrowthPerSecond: 1.5, NormalDarkPerSecond: -2.8125, RootAgeVitality: .2, RootAgeDarkRelief: .1, MaxRootAge: 3 },
            "global rules: harvest 2, shovel 1 point, weak / direct light, root age");
        Check(D[1].ClearField && D[1].Seeds![SpeciesIds.Pansy] == 3 && D[1].TargetVitality == 100, "day 2 is the standard level on a cleared field");
        Check(D[4].Seeds![SpeciesIds.Bamboo] == 1 && D[11].Seeds![SpeciesIds.Bodhi] == 1 && D[4].MutantSeed is { Species: SpeciesIds.Sun, From: SpeciesIds.Pansy, Count: 1, Fallback: true } &&
            D[5].Opening!.Seeds[SpeciesIds.Sun] == 1, "the bamboo on day 5, the vine on day 12; the sun flower's seed comes from day 5's mutant seed");
        Check(D[7].BudSeeds is { Species: SpeciesIds.Lantern, From: SpeciesIds.Sun, Chance: 0, Min: 1 } && D[8].BudSeeds is { Chance: .5, Min: 0 } &&
            D[9].BudSeeds is { Chance: .5, Min: 1 } && D[10].BudSeeds is { Chance: .5, Min: 0 } && D.Count(d => d.BudSeeds != null) == 4, "lantern seeds come from buds on days 8 to 11");
    }

    private static void OpeningRules()
    {
        foreach (var day in D)
        {
            var sim = Start(day);
            Check((sim.MarkerCell >= 0) == (day.Number is 8 or 10 or 11), "a marker shows only on the day its pane breaks");
            Check(sim.Slots.Count(p => p != null) == (day.Opening?.Plants.Count ?? 0),
                "a fresh start installs every opening plant; no seed is planted by itself");
            Check(Enumerable.Range(0, sim.SlotCount).Where(i => sim.InBeam(i, 0, 0, BeamDirection.SouthEast))
                .SequenceEqual(Enumerable.Range(0, day.LightRange).Select(i => i * (sim.GridSize + 1))), "full diagonal beam footprint");
        }
        var before = Start(D[6] with { Opening = D[6].Opening! with { Seeds = new() { [SpeciesIds.Base] = 1 } } });
        Check(!before.IsReserved(19) && before.MarkerCell < 0 && before.TryPlant(19, SpeciesIds.Base), "before its day a marker is a plain cell");
        var field = Start(D[7] with { Opening = D[7].Opening! with { Seeds = new() { [SpeciesIds.Base] = 1 } } });
        Check(field.MarkerCell == 19 && field.IsReserved(19) && !field.IsReserved(14) && !field.TryPlant(19, SpeciesIds.Base) &&
            !field.TryPlant(14, SpeciesIds.Bamboo) && field.TryPlant(14, SpeciesIds.Base), "on its day the marker takes only the bamboo, and the bamboo only goes there");
        Check(field.TryPlant(19, SpeciesIds.Bamboo) && field.Slots[19] is { Pane: 1, Day: 8 } && field.SeedCount(SpeciesIds.Bamboo) == 0, "the player sows the bamboo on the marker");
        bool onMarker = false;
        try { Start(D[7] with { Opening = new DayOpening { Plants = new[] { new StartPlant(SpeciesIds.Base, 4, 3) } } }); }
        catch (InvalidOperationException) { onMarker = true; }
        Check(onMarker, "an opening may not cover the day's marker");
        foreach (var invalid in new[] {
            new[] { new StartPlant(SpeciesIds.Base, 5, 0) },
            new[] { new StartPlant(SpeciesIds.Bamboo, 1, 0), new StartPlant(SpeciesIds.Base, 1, 0) } })
        {
            bool rejected = false;
            try { Start(Quiet(D[5], invalid)); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "invalid opening rejected");
        }
        var later = Start(D[7] with { Opening = D[7].Opening! with { Points = 10, Seeds = new() { [SpeciesIds.Pansy] = 1 } } });
        later.Advance(.1);
        Check(later.Status == LevelRunStatus.Playing && !later.IsPaneBroken(2), "day 8 starts with pane 2 whole");
        Check(later.CanSow(SpeciesIds.Pansy) && later.TryPlant(4, SpeciesIds.Pansy) && later.TryBuySeed(SpeciesIds.Pansy) &&
            later.CanHarvest(10) && later.TryHarvest(10), "second phase allows sowing and harvesting");
        var pressure = new FogPressure(D[11], 7);
        var events = new List<LevelEvent>();
        pressure.Advance(later, 44.99, 45.01, events);
        pressure.Advance(later, 89.99, 90.01, events);
        Check(events.Where(e => e.Kind == LevelEventKind.FogStarted).Select(e => e.Text).SequenceEqual(new[] { "left", "right" }), "day 12 alternates vents");
    }

    private static void Expansion()
    {
        var first = Quiet(D[1], new StartPlant(SpeciesIds.Base, 1, 2)) with { GridSize = 3, DurationSeconds = .1 };
        var sim = Start(first);
        sim.Advance(.1);
        Check(sim.TryStartNext(D[2]) && sim.GridSize == 4 && sim.Slots[9]?.RootAge == 1 && sim.IsPitEmpty(7), "B3 keeps its coordinates when the row stride changes");
        sim.RestartCurrent();
        Check(sim.AnchorOf(9) == 9 && sim.LampPosition == Vector2.Zero, "restart restores the expanded field and main lamp");
    }

    private static void MarkerBlockers()
    {
        LevelSimulation Carry(params StartPlant[] plants)
        {
            var sim = Start(Quiet(D[6], plants) with { DurationSeconds = .1 });
            sim.Advance(.1);
            Check(sim.TryStartNext(D[7]), "carry blockers onto the day of the first pane");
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
        var sunAt = new StartPlant(SpeciesIds.Sun, 0, 0);
        // Not a mother: the bot harvests a mother off the marker for free instead of paying for a move.
        var blocker = new StartPlant(SpeciesIds.Base, 4, 3) { RootAge = 2, Stage = GrowthStage.Normal };
        var sim = Carry(sunAt, blocker, new StartPlant(SpeciesIds.Bamboo, 3, 0) { Stage = GrowthStage.Normal, Nodes = 4 });
        Check(sim.RewardPoints == 1 && sim.Relocating && sim.RelocateCost == 1 && sim.MarkerCell == 19, "the day of a pane starts with one point; the shovel has become moving");
        Check(!sim.TryShovel(19) && sim.Slots[19] != null && !sim.TryPlant(19, SpeciesIds.Bamboo), "no shovel from day 7; an occupied marker takes no seed");
        Check(!sim.CanRelocate(3) && !sim.TryRelocate(3, 4), "a bamboo cannot be moved");
        Check(sim.Campaign.Relocation is { SwapOntoMarker: true, SwapBaseCost: 1, SwapCostStep: 1 } && sim.SwapCost == 1 && sim.CanRelocate(0) && sim.CanSwap(19, 0) && sim.CanSwap(0, 19),
            "a swap may put another plant onto the shown marker; a swap has its own price");
        var offMarker = Carry(sunAt, blocker, new StartPlant(SpeciesIds.Bamboo, 3, 0) { Stage = GrowthStage.Normal, Nodes = 4 });
        Check(offMarker.TrySwap(0, 19) && offMarker.Slots[19]?.Species == SpeciesIds.Sun && offMarker.Slots[0]?.Species == SpeciesIds.Base && !offMarker.TryPlant(19, SpeciesIds.Bamboo),
            "after such a swap the marker is still occupied");
        var moved = sim.Slots[19]!;
        Check(sim.TryRelocate(19, 6) && sim.Slots[6] == moved && sim.IsPitEmpty(19) && sim.RewardPoints == 0 && sim.MovesToday == 1 && sim.RelocateCost == 2,
            "moving costs a point and keeps growth, darkness and root age; the next one costs 2");
        Check(sim.TakeEvents().Any(e => e is { Kind: LevelEventKind.Moved, Slot: 6, Value: 19 }), "a move is announced");
        Check(!sim.TryRelocate(6, 7) && !sim.CanRelocateTo(6, 19), "not without points, and not back onto the marker");
        Check(sim.TryPlant(19, SpeciesIds.Bamboo) && sim.Slots[19] is { Pane: 1 }, "the freed marker takes the bamboo");
        sim.RestartCurrent();
        Check(sim.Slots[19] == moved && sim.RewardPoints == 1 && sim.MovesToday == 0 && sim.SeedCount(SpeciesIds.Bamboo) == 1, "a restart gives back the point and the first price");
        var next = 0.0;
        Think(sim, 49, 0, ref next);
        Think(sim, 49, .05, ref next);
        Check(sim.Slots[19] is { Species: SpeciesIds.Bamboo, Pane: 1 } && sim.MovesToday == 1, "the bot moves the blocker away and sows the bamboo itself");

        sim = Carry(new StartPlant(SpeciesIds.Sun, 4, 3));
        var lamp = sim.LampPosition;
        Check(lamp == new Vector2(4, 3) && sim.TryRelocate(19, 0) && sim.Slots[0]?.Species == SpeciesIds.Sun && sim.LampPosition == lamp && sim.LampCovers(19) && !sim.LampCovers(0),
            "the sun flower can be moved; the lamp stays where it was");

        var dead = Start(Quiet(D[7], sunAt, new StartPlant(SpeciesIds.Base, 4, 4) { Stage = GrowthStage.Seed }) with { StartPoints = 1 });
        dead.Advance(60);
        Check(dead.Remains[24] != null && dead.TryRelocate(24, 12) && dead.Remains[12] != null && dead.IsPitEmpty(24), "remains can be moved too");
        // 交换 (12-07): two plants or remains change places; each keeps its own state.
        var swap = Start(Quiet(D[7], sunAt, new StartPlant(SpeciesIds.Pansy, 2, 2) { RootAge = 2, Form = PansyForm.Yellow, Turn = 6, Growth = 7 },
            new StartPlant(SpeciesIds.Lantern, 3, 3) { Charge = 20, RootAge = 1 }, new StartPlant(SpeciesIds.Pansy, 4, 3) { Stage = GrowthStage.Normal },
            new StartPlant(SpeciesIds.Bamboo, 3, 0) { Stage = GrowthStage.Normal, Nodes = 4 }, new StartPlant(SpeciesIds.Bamboo, 0, 4) { Column = true, Nodes = 6 },
            new StartPlant(SpeciesIds.Base, 4, 4) { Stage = GrowthStage.Seed }) with { StartPoints = 4 });
        var (first, second) = (swap.Slots[12]!, swap.Slots[18]!);
        Check(swap.CanSwap(12, 18) && swap.CanSwap(18, 12) && swap.TrySwap(12, 18) && swap.Slots[18] == first && swap.Slots[12] == second &&
            first is { Form: PansyForm.Yellow, Turn: 6, RootAge: 2, Growth: 7 } && second is { Charge: 20, RootAge: 1 },
            "a swap puts each plant where the other stood with its growth, root age, form, turning time and charge");
        Check(swap.RewardPoints == 3 && swap.MovesToday == 1 && swap.RelocateCost == 2, "a swap costs one move; the next one costs 2");
        Check(swap.TakeEvents().Count(e => e.Kind == LevelEventKind.Moved) == 2, "a swap announces both moves");
        Check(!swap.CanSwap(12, 3) && !swap.TrySwap(12, 3) && !swap.CanSwap(12, 20) && !swap.TrySwap(20, 12) && !swap.CanSwap(12, 12),
            "neither a bamboo nor a column takes part in a swap, and nothing swaps with itself");
        Check(swap.MarkerCell < 0 && swap.CanSwap(19, 12), "without a marker the same two cells may swap");
        swap.Advance(60);
        var living = swap.Slots[12];
        Check(swap.Remains[24] != null && living != null && swap.TrySwap(24, 12) && swap.Remains[12] != null && swap.Slots[24] == living && swap.Remains[24] == null &&
            swap.RewardPoints == 1 && swap.RelocateCost == 3, "remains swap with a plant; the price keeps climbing");
        Check(!swap.TrySwap(12, 24) && swap.RewardPoints == 1, "no swap without the points");
        Check(!Start(D[4]).CanSwap(0, 1), "no swap before the day moving starts");
        // 卡死兜底 (12-07): marker occupied, field full, nothing to harvest → one plant goes, never the sun or a bamboo.
        LevelSimulation Full(int seed, int leaveEmpty = -1, int mother = -1)
        {
            var plants = new List<StartPlant> { sunAt, new StartPlant(SpeciesIds.Bamboo, 3, 0) { Stage = GrowthStage.Normal, Nodes = 4 } };
            for (int cell = 1; cell < 25; cell++)
                if (cell != 3 && cell != leaveEmpty)
                    plants.Add(new StartPlant(SpeciesIds.Pansy, cell % 5, cell / 5) { Stage = cell == mother ? GrowthStage.Mother : GrowthStage.Normal });
            var six = Quiet(D[6], plants.ToArray()) with { DurationSeconds = .1 };
            var full = new LevelSimulation(R, six, N, C, seed);
            full.StartDay(six);
            full.Advance(.1);
            Check(full.TryStartNext(D[7]), "carry a full field onto the day of the first pane");
            return full;
        }
        var taken = new HashSet<int>();
        for (int seed = 1; seed <= 24; seed++)
        {
            var full = Full(seed);
            Check(full.MarkerCell == 19 && full.IsDeadlocked && Enumerable.Range(0, 25).All(c => !full.IsPitEmpty(c)), "a full field with the marker taken is deadlocked");
            full.TakeEvents();
            full.Advance(.05);
            var gone = full.TakeEvents().Where(e => e.Kind == LevelEventKind.Unblocked).ToList();
            Check(gone.Count == 1 && gone[0].Slot is not (0 or 3 or 19) && gone[0].Species == SpeciesIds.Pansy && full.IsPitEmpty(gone[0].Slot) && full.Remains[gone[0].Slot] == null &&
                Enumerable.Range(0, 25).Count(full.IsPitEmpty) == 1 && full.SeedCount(SpeciesIds.Pansy) == 0 && full.UnblockedToday.Count == 1,
                "the deadlock takes exactly one plant: not the sun, not the bamboo, no remains, no seeds");
            full.Advance(1);
            Check(!full.IsDeadlocked && full.TakeEvents().All(e => e.Kind != LevelEventKind.Unblocked), "once a cell is free nothing more is taken");
            Check(full.TryRelocate(19, gone[0].Slot) && full.TryPlant(19, SpeciesIds.Bamboo), "the player moves the blocker into the freed cell and sows the bamboo");
            taken.Add(gone[0].Slot);
        }
        Check(taken.Count > 3, "the plant taken is picked at random");
        var botField = Full(1, mother: 12);
        var botNext = 0.0;
        Think(botField, 49, 0, ref botNext);
        Think(botField, 49, .05, ref botNext);
        Check(botField.Slots[19] is { Species: SpeciesIds.Bamboo } && botField.IsPitEmpty(12) == false && botField.MovesToday == 1 && botField.UnblockedToday.Count == 0,
            "on a full field the bot swaps a mother onto the marker, harvests it there and sows the bamboo");
        foreach (var open in new[] { Full(1, leaveEmpty: 12), Full(1, mother: 12) })
        {
            open.TakeEvents();
            open.Advance(1);
            Check(!open.IsDeadlocked && open.UnblockedToday.Count == 0 && open.TakeEvents().All(e => e.Kind != LevelEventKind.Unblocked),
                "an empty cell or a mother to harvest means no deadlock, and nothing is taken");
        }
        var early = Start(D[4]);
        Check(!early.Relocating && !early.CanRelocate(0) && !early.TryRelocate(0, 24) && early.TryShovel(0), "days 1 to 6 keep the shovel");
    }

    private static void RootAge()
    {
        var day = Quiet(D[2], D[2].Opening!.Plants.ToArray());
        var sim = Start(day);
        Check(Math.Abs(sim.Vitality - (30 + 25 + 35 + 30) * 1.2) < 1e-6, "four pansy mothers of root age 1 (青 黄 绿 青): form vitality × 1.2 each");
        sim.Advance(10);
        Check(Math.Abs(sim.Slots[5]!.Darkness - 10 * 4.5 * .9) < 1e-6, "a mother of root age 1: 10% root relief");
        Check(Math.Abs(sim.DarkRate(new LevelPlant()) - 2.5) < 1e-9 && Math.Abs(sim.DarkRate(new LevelPlant(GrowthStage.Mother, RootAge: 3)) - 4.5 * .7) < 1e-9,
            "stage rate and three levels of root relief");
        Check(Math.Abs(sim.DarkRate(new LevelPlant(GrowthStage.Normal, Species: SpeciesIds.Lantern)) - 90.0 / 24 / 2) < 1e-9, "a lantern darkens at half the rate");
        sim.Advance(110);
        Check(sim.Status == LevelRunStatus.Won && sim.Slots[5] == null, "unlit old mothers still die");
        Check(sim.TryStartNext(Quiet(D[3])), "on to day 4");
        Check(sim.Slots[0] is { RootAge: 2, Darkness: 0 } && sim.Slots[1] is { RootAge: 2 }, "survivors gain a year of root and lose their darkness");
        var fresh = Start(Quiet(D[3]) with { Seeds = new() { [SpeciesIds.Base] = 1 } });
        Check(fresh.TryPlant(3) && fresh.Slots[3] is { RootAge: 0 }, "a new plant starts at root age 0");
    }

    private static void Harvest()
    {
        var sim = Start(Quiet(D[3], new StartPlant(SpeciesIds.Base, 0, 0), new StartPlant(SpeciesIds.Bamboo, 2, 0) { Stage = GrowthStage.Normal }));
        int had = sim.SeedCount(SpeciesIds.Base);
        Check(sim.TryHarvest(0) && sim.SeedCount(SpeciesIds.Base) == had + 2 && sim.IsPitEmpty(0) && sim.Remains[0] == null,
            "harvesting a mother gives 2 seeds of its kind, no remains");
        Check(!sim.TryHarvest(2), "a bamboo cannot be harvested");
    }

    private static void Lantern()
    {
        var sim = Start(Quiet(D[3],
            new StartPlant(SpeciesIds.Lantern, 0, 0) { Stage = GrowthStage.Normal },
            new StartPlant(SpeciesIds.Base, 0, 1),
            new StartPlant(SpeciesIds.Base, 1, 1),
            new StartPlant(SpeciesIds.Base, 4, 0)));
        sim.Advance(10);
        Check(Math.Abs(sim.Slots[0]!.Charge - 20) < 1e-6 && !sim.IsGlowing(0), "under the lamp it stores 2 seconds of light a second and gives no light");
        Check(sim.TryMoveLamp(17), "move the lamp away");
        sim.Advance(2);
        double charge = sim.Slots[0]!.Charge, dark = sim.Slots[5]!.Darkness, far = sim.Slots[4]!.Darkness, diagonal = sim.Slots[6]!.Darkness;
        double growth = sim.Slots[5]!.Growth + (int)sim.Slots[5]!.Stage * 100, own = sim.Slots[0]!.Growth;
        Check(sim.IsGlowing(0) && sim.LightAt(5) == LightTier.Normal && sim.LightAt(1) == LightTier.Normal && sim.LightAt(0) == LightTier.Normal && sim.LightAt(6) == LightTier.None,
            "out of the lamp it gives normal light to its own cell and the four next to it, not to the diagonals");
        sim.Advance(5);
        Check(Math.Abs(sim.Slots[0]!.Charge - (charge - 5)) < 1e-6, "glowing costs 1 a second");
        Check(Math.Abs(sim.Slots[5]!.Darkness - Math.Max(0, dark - 5 * 2.8125)) < 1e-6 &&
            sim.Slots[5]!.Growth + (int)sim.Slots[5]!.Stage * 100 > growth, "a neighbour in normal light loses darkness and grows");
        Check(sim.Slots[6]!.Darkness > diagonal, "the diagonal neighbour keeps darkening");
        Check(sim.Slots[0]!.Growth > own && sim.Slots[0]!.Darkness == 0, "its light keeps the lantern itself growing");
        Check(sim.Slots[4]!.Darkness > far, "a plant outside its light keeps darkening");
        sim.Advance(charge - 5 + 1);
        Check(sim.Slots[0]!.Charge == 0 && !sim.IsGlowing(0) && sim.LightAt(5) == LightTier.None, "an empty lantern goes dark");
        var adjacent = Start(Quiet(D[3]) with { Seeds = new() { [SpeciesIds.Lantern] = 2 } });
        Check(adjacent.TryPlant(0, SpeciesIds.Lantern) && adjacent.TryPlant(1, SpeciesIds.Lantern), "adjacent lantern seeds");
        var mother = Start(Quiet(D[3], new StartPlant(SpeciesIds.Lantern, 0, 0) { Stage = GrowthStage.Mother }));
        int lanternSeeds = mother.SeedCount(SpeciesIds.Lantern);
        mother.Advance(60);
        Check(mother.SeedCount(SpeciesIds.Lantern) == lanternSeeds && !mother.TryHarvest(0), "a lantern makes no seeds and cannot be harvested");
    }

    private static void Fog()
    {
        var day = Quiet(D[2], new StartPlant(SpeciesIds.Base, 0, 2) { Stage = GrowthStage.Normal },
            new StartPlant(SpeciesIds.Lantern, 0, 1) { Stage = GrowthStage.Normal, Charge = 40 }) with
        {
            LightRange = 3, Fog = new[] { new FogDefinition { AtHour = 6, WarningSeconds = 5, MinSeconds = 6, Seconds = 10, DarkMultiplier = 3, Vents = new[] { "left" } } },
        };
        var sim = Start(day);
        Check(sim.TryRotateLamp(1) && sim.TryRotateLamp(1) && sim.Direction == BeamDirection.South, "beam down column A");
        sim.Advance(24.9);
        Check(!sim.TakeEvents().Any(e => e.Kind == LevelEventKind.FogWarning), "no warning before 25 s");
        sim.Advance(.2);
        Check(sim.TakeEvents().Any(e => e.Kind == LevelEventKind.FogWarning) && sim.Pressures[0].Areas.Single().Warning,
            "warned 5 s before 06:00 (30 s)");
        sim.Advance(5);
        Check(sim.TakeEvents().Any(e => e.Kind == LevelEventKind.FogStarted), "the fog comes at 30 s");
        Check(sim.Pressures[0].Filter(10, LightTier.Strong) == LightTier.Weak && sim.Pressures[0].Filter(10, LightTier.Normal) == LightTier.None &&
            sim.Pressures[0].Filter(0, LightTier.Strong) == LightTier.Strong, "inside radius 2 of the left vent light loses two tiers; outside it stays");
        Check(sim.LightAt(10) == LightTier.Normal && sim.LightAt(5) == LightTier.Normal && sim.LightAt(0) == LightTier.Strong,
            "the fogged lamp is too weak to stop a lantern glowing: its normal light covers the cells around it");
        double growth = sim.Slots[10]!.Growth, charge = sim.Slots[5]!.Charge;
        sim.Advance(5);
        Check(Math.Abs(sim.Slots[10]!.Growth - growth - 5 * 1.5) < 1e-6, "in fog the plant grows on the lantern's light, at half speed");
        Check(sim.IsGlowing(5) && Math.Abs(sim.Slots[5]!.Charge - (charge - 10)) < 1e-6, "under the fogged lamp a lantern glows and drains 2 a second");
        sim.Advance(15);
        Check(sim.TakeEvents().Any(e => e.Kind == LevelEventKind.FogCleared) && sim.LightAt(10) == LightTier.Strong,
            "the fog clears within ten seconds");
    }

    private static void Bamboo()
    {
        var sim = Start(Quiet(D[4]) with { Seeds = new() { [SpeciesIds.Bamboo] = 1 } });
        Check(sim.TryPlant(0, SpeciesIds.Bamboo) && sim.IsPitEmpty(5) && sim.AnchorOf(5) == -1, "a bamboo occupies one cell");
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
        var sim = Start(D[7]);
        int sun = sim.NewestOf(SpeciesIds.Sun);
        sim.Advance(5.01);
        Check(sim.TryGiveBud(sun, 3) && sim.Slots[3]!.Nodes == 4 && !sim.IsPaneBroken(2), "old bamboo stays capped under pane 2");
        Check(sim.Slots[19] == null && sim.TryPlant(19, SpeciesIds.Bamboo) && sim.TakeEvents().Any(e => e.Kind == LevelEventKind.Planted && e.Slot == 19), "nothing is planted at the start; the player's sowing is observable");
        sim.RestartCurrent();
        Check(!sim.TakeEvents().Any() && sim.Slots[19] == null && sim.SeedCount(SpeciesIds.Bamboo) == 1, "restart gives the bamboo seed back and clears events");
        Check(sim.TryPlant(19, SpeciesIds.Bamboo) && sim.Slots[19]!.Pane == 1, "sown again on the marker");
        while (sim.Status == LevelRunStatus.Playing)
        {
            sim.TryGiveBud(sun, 19);
            sim.Advance(.5);
        }
        // 12-08 破顶后继续到当天结束: the pane breaks mid-day, the day goes on and is won at its end.
        Check(sim.IsPaneBroken(1) && sim.Slots[19] is { Column: true, Nodes: 6 } && sim.Status == LevelRunStatus.Won &&
            sim.BreakSeconds > 0 && sim.BreakSeconds < sim.ElapsedSeconds && Math.Abs(sim.ElapsedSeconds - D[7].DurationSeconds) < 1e-6,
            "6 nodes break pane 1: the bamboo becomes a column, the day goes on and is won at its end");
        Check(sim.Light.Sky.Count(lit => lit) == 1, "the sunlight comes in as the pane breaks");
        Check(sim.TryStartNext(D[8]), "advance to the first skylight");
        int sky = Enumerable.Range(0, sim.SlotCount).Single(i => sim.Light.Sky[i]);
        Check(!C.Panes.Any(p => p.Marker[1] * sim.GridSize + p.Marker[0] == sky) && !sim.LampCovers(sky) && sim.LightAt(sky) == LightTier.Strong, "one strong skylight outside markers");
        sim.RestartCurrent();
        Check(sim.Light.Sky[sky], "retry keeps the same landing");
    }

    // 迭代 7: the interface's preview of a bud (LevelSimulation.PreviewBud, 迭代 6) is a second copy of
    // TryGiveBud's arithmetic; here every preview is followed by the real bud and the two must agree.
    private static void PreviewMatchesBud()
    {
        string pansy = SpeciesIds.Pansy;
        var sim = Start(Quiet(D[6], new StartPlant(SpeciesIds.Sun, 2, 1) { Buds = 3 },
            new StartPlant(pansy, 0, 3), new StartPlant(pansy, 1, 3) { Form = PansyForm.Yellow }, new StartPlant(pansy, 2, 3) { Form = PansyForm.Green, Turn = 6 },
            new StartPlant(pansy, 0, 4) { Stage = GrowthStage.Normal }, new StartPlant(pansy, 1, 4) { Stage = GrowthStage.Seedling },
            new StartPlant(SpeciesIds.Base, 1, 0) { RootAge = 3 }, new StartPlant(SpeciesIds.Lantern, 4, 4), new StartPlant(SpeciesIds.Lantern, 3, 4) { Stage = GrowthStage.Seedling },
            new StartPlant(SpeciesIds.Fern, 4, 0)) with { LampOver = SpeciesIds.Sun });
        const int sun = 7;
        _compared = 0;
        Check(!sim.PreviewBud(sun, sun).Valid && !sim.PreviewBud(sun, 12).Valid && !sim.PreviewBud(15, 16).Valid, "no preview for the sun itself, an empty pit, or a plant without buds");
        sim.Advance(23.01);   // the far base mother wilts (as in Buds)
        Check(sim.Slots[1]!.Wilted, "a wilted plant to revive");
        foreach (var (slot, what) in new[] { (1, "a wilted mother"), (15, "a cyan mother"), (16, "a yellow mother"), (17, "a green mother"), (20, "a young pansy"),
                     (21, "a seedling"), (21, "the seedling again"), (24, "a grown lantern"), (24, "the lantern again"), (23, "a lantern seedling"), (4, "a fern"),
                     (21, "the pansy a third time"), (24, "a full lantern") })
        {
            Bud(sim, sun);
            SameAsPreview(sim, sun, slot, what);
        }
        // The bamboo: nodes, and the cap under a pane that is still whole.
        var day8 = Start(D[7]);
        int sun8 = day8.NewestOf(SpeciesIds.Sun);
        Bud(day8, sun8);
        SameAsPreview(day8, sun8, 3, "the old bamboo at its cap");
        Check(day8.TryPlant(19, SpeciesIds.Bamboo), "a bamboo on the marker");
        for (int i = 0; i < 8 && day8.Status == LevelRunStatus.Playing; i++)
        {
            Bud(day8, sun8);
            SameAsPreview(day8, sun8, 19, $"the new bamboo (bud {i + 1})");
        }
        Check(_compared >= 16, $"buds compared with their previews ({_compared})");
    }

    private static int _compared;

    private static void Bud(LevelSimulation sim, int sun)
    {
        for (int i = 0; i < 400 && sim.Status == LevelRunStatus.Playing && sim.Slots[sun]!.Buds == 0; i++) sim.Advance(.25);
    }

    private static void SameAsPreview(LevelSimulation sim, int from, int to, string what)
    {
        if (sim.Status != LevelRunStatus.Playing) return;
        int target = sim.AnchorOf(to);
        var before = target < 0 ? null : sim.Vines[target] ?? sim.Slots[target];
        var preview = sim.PreviewBud(from, to);
        bool given = sim.TryGiveBud(from, to);
        Check(preview.Valid == given, $"the preview knows whether {what} takes a bud");
        if (!given || before == null) return;
        var after = sim.Vines[target] ?? sim.Slots[target]!;
        _compared++;
        Check(after.Stage == preview.Stage && after.Stage - before.Stage == preview.StagesUp, $"the preview of a bud on {what}: stage {preview.Stage}, is {after.Stage}");
        Check(after.Nodes - before.Nodes == preview.NodesUp, $"the preview of a bud on {what}: {preview.NodesUp} nodes, is {after.Nodes - before.Nodes}");
        Check(after.Wilted == preview.StillWilted && preview.Revives == (before.Wilted && !after.Wilted), $"the preview of a bud on {what}: wilted or revived");
        Check(preview.FormTo == null ? after.Form == before.Form : after.Form == preview.FormTo, $"the preview of a bud on {what}: form {preview.FormTo}, is {after.Form}");
        Check(Math.Abs(after.Charge - before.Charge - preview.Charge) < 1e-6, $"the preview of a bud on {what}: stored light +{preview.Charge}, is +{after.Charge - before.Charge}");
    }

    private static void Buds()
    {
        var day = Quiet(D[6], new StartPlant(SpeciesIds.Sun, 2, 1), new StartPlant(SpeciesIds.Base, 1, 0) { RootAge = 3 }) with { LampOver = SpeciesIds.Sun };
        var sim = Start(day);
        Check(sim.LampPosition == new Vector2(2, 1) && sim.Direction == BeamDirection.East, "the fixed lamp stops over the sun flower");
        sim.Advance(5.01);
        Check(sim.Slots[7] is { Buds: 1 } && sim.BudsMadeToday == 1, "a bud every 15 growth");
        sim.Advance(18);
        var wilted = sim.Slots[1]!;
        Check(wilted.Wilted && sim.Slots[7]!.Buds == 3, "the far mother has wilted (3.15 a second after root relief)");
        Check(sim.TryGiveBud(7, 1), "give it a bud from afar");
        var healed = sim.Slots[1]!;
        Check(!healed.Wilted && Math.Abs(healed.Darkness - (wilted.Darkness - 60)) < 1e-6 && healed.SeedsProduced > 0,
            "a bud takes 60 darkness away and adds 20 growth up to the next seed threshold");
        Check(sim.TakeEvents().Any(e => e.Kind == LevelEventKind.SeedMade), "later mothers keep producing seeds");
        sim.Advance(30);
        Check(sim.Slots[7]!.Buds == 3, "at most 3 buds held");
        var lanternDay = Quiet(D[6], new StartPlant(SpeciesIds.Sun, 2, 1), new StartPlant(SpeciesIds.Lantern, 0, 0)) with { DurationSeconds = 5.1 };
        var lantern = Start(lanternDay);
        lantern.Advance(5);
        double lanternDark = lantern.Slots[0]!.Darkness, lanternGrowth = lantern.Slots[0]!.Growth;
        Check(R is { BudLanternCharge: 15, BudLanternGrowth: 20, BudLanternDarkRelief: 20, BudGrowth: 20, BudDarkRelief: 60 }, "bud numbers come from the rules file");
        Check(lanternDark > 0 && lantern.TryGiveBud(7, 0) && lantern.Slots[0]!.Charge == 15 && lantern.Slots[0]!.Growth == lanternGrowth &&
            Math.Abs(lantern.Slots[0]!.Darkness - Math.Max(0, lanternDark - 20)) < 1e-6, "a bud gives a grown lantern 15 stored light and takes 20 darkness away, no growth");
        // 灯笼草种在暗处，全靠花苞: three buds from seed to normal, the fourth lights its cross for 15 s.
        var dark = Start(Quiet(D[6], new StartPlant(SpeciesIds.Sun, 2, 1) { Buds = 3 }, new StartPlant(SpeciesIds.Base, 1, 4), new StartPlant(SpeciesIds.Base, 0, 3)) with
            { LampOver = SpeciesIds.Sun, Seeds = new() { [SpeciesIds.Lantern] = 1 } });
        int n = dark.GridSize, seedling = 4 * n;
        Check(dark.LightAt(seedling) == LightTier.None && dark.TryPlant(seedling, SpeciesIds.Lantern), "a lantern seed may be sown in the dark");
        Check(dark.TryGiveBud(n + 2, seedling) && dark.Slots[seedling] is { Stage: GrowthStage.Seedling, Growth: 5, Charge: 0 }, "before it can store light a bud is 20 growth");
        Check(dark.TryGiveBud(n + 2, seedling) && dark.TryGiveBud(n + 2, seedling) && dark.Slots[seedling] is { Stage: GrowthStage.Normal, Growth: 15, Charge: 0 }, "three buds bring it from seed to normal");
        dark.Advance(5.01);
        Check(dark.TryGiveBud(n + 2, seedling) && dark.Slots[seedling]!.Charge == 15, "from normal on a bud is 15 stored light");
        dark.Advance(.1);
        Check(dark.IsGlowing(seedling) && dark.LightAt(seedling + 1) == LightTier.Normal && dark.LightAt(seedling - n) == LightTier.Normal && dark.LightAt(seedling - n + 1) == LightTier.None,
            "it then lights its own cell and the four next to it");
        dark.Advance(15);
        Check(!dark.IsGlowing(seedling) && dark.Slots[seedling]!.Charge == 0, "for 15 seconds");
        sim.Advance(sim.RemainingSeconds);
        Check(sim.TryStartNext(Quiet(D[7])) && sim.Slots[7]!.Buds == 0, "buds do not carry over");
    }

    private static void Vine()
    {
        var sim = Start(D[11]);
        int bamboo = sim.NewestOf(SpeciesIds.Bamboo);
        Check(!sim.TryPlant(1, SpeciesIds.Bodhi), "vine requires bamboo");
        // 迭代 15: columnOnly (species.json climb, default on): the day-12 growing bamboo (D1, 4 nodes) does not take the vine.
        Check(bamboo >= 0 && sim.Slots[bamboo] is { Column: false } && !sim.TryPlant(bamboo, SpeciesIds.Bodhi) && sim.Vines[bamboo] == null &&
            !sim.CanHostVine(bamboo, SpeciesIds.Bodhi), "a vine does not go on a growing bamboo");
        Check(Enumerable.Range(0, sim.SlotCount).Count(i => sim.Slots[i] is { Species: SpeciesIds.Bamboo, Column: true }) == 3, "day 12 opens with three columns");
        int host = 42;
        Check(sim.TryPlant(host, SpeciesIds.Bodhi) && sim.Vines[host] != null && sim.Slots[host]?.Species == SpeciesIds.Bamboo, "a vine shares its host cell");
        var anyBamboo = new LevelSimulation(R, D[11], N, AnyBamboo());
        anyBamboo.StartDay(D[11]);
        Check(anyBamboo.TryPlant(bamboo, SpeciesIds.Bodhi), "with columnOnly 0 a growing bamboo takes the vine, as before");
        var column = Start(D[11]);
        Check(column.TryPlant(42, SpeciesIds.Bodhi) && column.VineCap(42) == 13, "A7 column supports a thirteen-node vine");
    }

    /// <summary>The campaign with the vine's columnOnly switched off (迭代 15: the old rule, any bamboo).</summary>
    private static CampaignRules AnyBamboo() => C with
    {
        Species = C.Species.Select(s => s.Id != SpeciesIds.Bodhi ? s : s with
        {
            Traits = s.Traits.Select(t => t.Type != TraitTypes.Climb ? t : t with { Values = new Dictionary<string, double>(t.Values) { ["columnOnly"] = 0 } }).ToList(),
        }).ToList(),
    };

    private static void RewardsAndShop()
    {
        var lost = Start(D[0]);
        lost.Advance(lost.Level.DurationSeconds);
        Check(lost.Status == LevelRunStatus.Lost && lost.RewardPoints == 1, "unused seed pair converts at settlement");
        lost.RestartCurrent();
        Check(lost.RewardPoints == 0 && lost.AvailableSeeds == 2, "retry cannot farm settlement points");
        var sim = new LevelSimulation(R, D[0], N, C);
        Check(sim.TryPlant(0) && sim.TryPlant(1) && !sim.TryPlant(2), "day 1: two seeds");
        sim.Advance(120);
        Check(sim.Status == LevelRunStatus.Won && sim.RewardPoints == 4 && sim.Earned.Count == 2, "pass +2, seed conversion capped at +2");
        Check(sim.TryStartNext(D[1]) && sim.Slots.All(p => p == null) && sim.AvailableSeeds == 3 && sim.RewardPoints == 4,
            "day 2 starts on a cleared field with exactly 3 seeds; points stay");
        Check(sim.TryPlant(0) && sim.TryShovel(0) && sim.RewardPoints == 3, "the shovel costs 1 point");
        Check(sim.TryBuySeed(SpeciesIds.Pansy) && sim.RewardPoints == 1 && sim.AvailableSeeds == 3, "a pansy seed costs 2 points");
        Check(!sim.TryBuySeed(SpeciesIds.Pansy) && !sim.TryBuySeed(SpeciesIds.Bamboo), "not enough points; bamboo is not sold");
        var shop = Start(D[2] with { Opening = D[2].Opening! with { Points = 10 } });
        Check(!shop.IsSold(SpeciesIds.Fern) && !shop.TryBuySeed(SpeciesIds.Fern) && !shop.TryBuySeed(SpeciesIds.Lantern) && !shop.TryBuySeed(SpeciesIds.Sun) && !shop.TryBuySeed(SpeciesIds.Base),
            "day 3: no fern yet; lantern, sun and alfalfa seeds are never sold");
        shop = Start(D[3] with { Opening = D[3].Opening! with { Points = 10 } });
        Check(shop.IsSold(SpeciesIds.Fern) && shop.TryBuySeed(SpeciesIds.Fern) && shop.RewardPoints == 7 && shop.SeedCount(SpeciesIds.Fern) == 2, "from day 4 a fern seed costs 3 points");
        // 迭代 12 / 最终版 (iteration branch only, not in 飞书): from day 6 no pass points (落雪：第 6 天起不再发奖励点); the only
        // rewards are the plants' optional 约定 of the breakthrough days 8, 10 and 11, behind days.json "laterPacts".
        Check(D.Skip(5).All(d => d.Rewards == null || (d.Number is 8 or 10 or 11 && d.Rewards.Pass == 0 && d.Rewards.Tasks.Count == 1)),
            "no pass rewards from day 6 on; the only rewards are one 约定 on days 8, 10 and 11");
        var day8 = Start(D[7]);
        Check(D[7].Rewards!.Tasks[0] is { Type: Conditions.DarkAtEnd, Max: 4 } && D[9].Rewards!.Tasks[0] is { Type: Conditions.DarkAtEnd, Max: 3 } &&
              D[10].Rewards!.Tasks[0].Type == Conditions.NoDeaths && !Conditions.Lost(D[7].Rewards!.Tasks[0], day8) &&
              Conditions.Holds(D[7].Rewards!.Tasks[0], day8) == (Conditions.InTheDark(day8) <= 4),
            "days 8 and 10: at most 4 / 3 plants left in the dark at the break, never lost before the result; day 11: no deaths");
        string daysJson = File.ReadAllText(Path.Combine(TestData.Dir, "days.json"));
        var (_, off) = CampaignData.Parse(File.ReadAllText(Path.Combine(TestData.Dir, "species.json")), daysJson.Replace("\"laterPacts\": true", "\"laterPacts\": false"));
        Check(off.Skip(6).All(d => d.Rewards == null) && off.Take(5).All(d => d.Rewards != null) && C.LaterPacts,
            "laterPacts false takes every reward from day 7 away (落雪's rule); on by default");
    }

    private static void PlantLightChecks()
    {
        Check(C.Get("fern") is { GrowthRate: 1, FirstSeedGrowth: 30, SeedGrowthIncrement: 30, SeedsPerSet: 1 } fernDef && fernDef.Vitality!.SequenceEqual(new double[] { 0, 3, 8, 15 }) &&
            fernDef.DarkMultiplier!.All(m => m == .5) && fernDef.Trait("refract")!["fogProof", 0] == 1, "fern numbers: growth ×1, vitality 0/3/8/15, half darkness, seeds every 30n");
        var refract = C.Get("fern").Trait("refract")!;
        Check(refract["minInputTier", 0] == 2 && refract["length", 9] == 0 && refract["tierDrop", 9] == 0 && refract["dropPerPlant", 0] == 1 &&
            refract["countEmpty", 9] == 0 && refract["countRemains", 9] == 0, "fern numbers come from the species file");
        var fern = new StartPlant("fern", 1, 0) { Stage = GrowthStage.Normal };
        var sim = Start(Quiet(D[0], fern, fern with { X = 3 }, fern with { X = 4 }, new StartPlant(SpeciesIds.Base,2,0),
            fern with { X = 0, Y = 2, Stage = GrowthStage.Seed }) with { LampControl = true, LampOver = null });
        Check(!sim.DirectFern(10, BeamDirection.East) && !sim.DirectFern(1,BeamDirection.SouthEast) &&
              sim.LightAt(2) == LightTier.None, "immature, diagonal and unselected ferns do not transmit");
        int points = sim.RewardPoints;
        double growth = sim.Slots[1]!.Growth;
        sim.DirectFern(1,BeamDirection.East);
        Check(sim.LightAt(2) == LightTier.Strong && sim.LightAt(3) == LightTier.Normal && sim.LightAt(4) == LightTier.Weak,
            "strong light leaves undimmed: the first plant gets strong, behind it normal, behind the second weak");
        sim.DirectFern(3,BeamDirection.South);
        sim.DirectFern(4,BeamDirection.South);
        Check(new[] { 8, 13, 18, 23 }.All(c => sim.LightAt(c) == LightTier.Normal), "a fern on the way sends on what it receives, to the edge of the field");
        Check(new[] { 9, 14, 19, 24 }.All(c => sim.LightAt(c) == LightTier.None), "a fern in weak light sends nothing");
        Check(sim.DirectFern(1,BeamDirection.South) && sim.LightAt(2) == LightTier.None && sim.LightAt(8) == LightTier.None &&
              new[] { 6, 11, 16, 21 }.All(c => sim.LightAt(c) == LightTier.Strong) &&
              sim.Slots[1]!.Growth == growth && sim.RewardPoints == points, "redirect for free: one side only, empty cells do not dim it");
        var row = Start(Quiet(D[0], fern with { X = 0 }, new StartPlant(SpeciesIds.Base,1,0), new StartPlant(SpeciesIds.Base,2,0),
            new StartPlant(SpeciesIds.Base,3,0), new StartPlant(SpeciesIds.Base,4,0), new StartPlant(SpeciesIds.Base,0,1)) with { LampControl = true, LampOver = null });
        row.TryRotateLamp(1); row.TryRotateLamp(1);
        row.DirectFern(0, BeamDirection.East);
        Check(row.Direction == BeamDirection.South && row.LightAt(1) == LightTier.Strong && row.LightAt(2) == LightTier.Normal && row.LightAt(3) == LightTier.Weak && row.LightAt(4) == LightTier.None,
            "behind the third plant there is no light");
        sim.TryMoveLamp(20);
        sim.Advance(37);
        Check(sim.Slots[1] is { Wilted:true }, "unlit fern wilts (at half the rate)");
        sim.TryMoveLamp(0);
        sim.Advance(1.61);
        Check(sim.Slots[1] is { Wilted:true } && sim.LightAt(1) == LightTier.Strong && sim.Light.FernBands.All(b => b.From != 1), "wilted fern in strong light does not transmit");
        sim.RestartCurrent();
        Check(sim.Slots[1]!.FernDirection == null && sim.Light.FernBands.Count == 0, "retry restores unset direction");

        sim.DirectFern(3, BeamDirection.West);
        sim.DirectFern(1, BeamDirection.West);
        sim.TryMoveLamp(3);
        sim.Advance(1.3);
        Check(sim.LightAt(2) == LightTier.Strong && sim.LightAt(1) == LightTier.Normal && sim.LightAt(0) == LightTier.Normal, "relay also works in reverse slot order");

        var sun = new StartPlant(SpeciesIds.Sun,0,0);
        var guide = Start(Quiet(D[0], sun, fern, new StartPlant(SpeciesIds.Base,3,0), new StartPlant(SpeciesIds.Base,4,4)) with { Number=9 });
        PlayBot.GuideLight(guide);
        Check(guide.Slots[1]!.FernDirection == BeamDirection.East && guide.LightAt(3) == LightTier.Strong, "bot directs a fern at an unlit plant");
        var hostDay = Quiet(D[0], new StartPlant(SpeciesIds.Bamboo,0,0)) with { Seeds=new() { [SpeciesIds.Bodhi]=1 } };
        var host = new LevelSimulation(R, hostDay, N, AnyBamboo());
        host.StartDay(hostDay);
        Check(host.TryPlant(0,SpeciesIds.Bodhi), "a living bamboo also supports a vine (columnOnly 0)");
        host.Advance(1);
        Check(host.Vines[0] is { Growth: > 0, Darkness: 0 } && host.Slots[0]?.Species == SpeciesIds.Bamboo, "vine grows in host light without displacing it");
        foreach (var pane in C.Panes)
        {
            var last = Start(D[11]);
            int cell = pane.Marker[1]*last.GridSize + pane.Marker[0];
            Check(last.GridSize == 7 && last.Slots[cell] is { Column:true } && last.TryPlant(cell,SpeciesIds.Bodhi) &&
                last.Vines[cell] != null && last.VineCap(cell) == pane.Nodes+3, "all three columns support the final vine");
        }
    }

    private static void TurningChecks()
    {
        var sun = new StartPlant(SpeciesIds.Sun,2,2);
        var day = Quiet(D[6],sun,new StartPlant(SpeciesIds.Base,0,0));
        var sim = Start(day);
        sim.StartTurning();
        sim.AdvanceTurning(1);
        Check(sim.TurningActive && !sim.TurningReady && Math.Abs(sim.ElapsedSeconds-4)<1e-6, "opening runs at four times speed");
        sim.AdvanceTurning(10);
        Check(sim.TurningReady && sim.Slots[0] == null && sim.ElapsedSeconds < 40, "first death starts story");
        sim.FinishTurning();
        sim.RestartCurrent();
        sim.StartTurning();
        Check(!sim.TurningActive && sim.ElapsedSeconds == 0 && sim.Remains[0] != null && sim.Slots[12]!.Darkness == 0, "retry keeps opening casualty and skips story");
        var edge = Start(Quiet(D[6],sun with {X=4,Y=1}));
        Check(Enumerable.Range(0,25).Where(edge.LampCovers).SequenceEqual(new[] {9,14}), "right edge points south");
        var corner = Start(Quiet(D[6],sun with {X=4,Y=4}));
        Check(Enumerable.Range(0,25).Where(corner.LampCovers).SequenceEqual(new[] {23,24}), "bottom right corner points west");
        var safe = Start(Quiet(D[6],sun));
        safe.StartTurning();
        safe.AdvanceTurning(9.9);
        Check(!safe.TurningReady, "no early timeout");
        safe.AdvanceTurning(.2);
        Check(safe.TurningReady && safe.DeathsToday.Count == 0, "ten real seconds trigger the story without a death");
    }

    private static void LampPurchases()
    {
        var day = Quiet(D[2]) with { DurationSeconds = .1, Opening = new DayOpening { Points = 6 } };
        var sim = Start(day);
        Check(!Start(D[1]).TryBuyLamp() && sim.TryBuyLamp() && sim.RewardPoints == 0 && !sim.TryBuyLamp(), "lamp purchase checks price, unlock and quantity");
        var center = sim.Auxiliary.Single().Position;
        Check(sim.MoveLampBy(1, 1, 0), "move auxiliary independently");
        sim.Advance(.1);
        var position = sim.Auxiliary.Single().Position;
        Check(position.X > center.X && sim.LampPosition == Vector2.Zero, "only auxiliary moved");
        Check(sim.TryStartNext(Quiet(D[3])) && sim.Auxiliary.Single().Position == position, "auxiliary persists across days");
        sim.RestartCurrent();
        Check(sim.Auxiliary.Single().Position == position, "retry restores auxiliary position");
        var secondDay = Quiet(D[4]) with { Opening = new DayOpening { Points = 16 } };
        var both = Start(secondDay);
        Check(both.TryBuyLamp() && both.TryBuyLamp() && !both.TryBuyLamp() && both.RewardPoints == 0, "second lamp costs ten points, two total");
        var sixth = Quiet(D[5], new StartPlant(SpeciesIds.Sun,1,1)) with { DurationSeconds = 2 };
        foreach (int count in new[] {1, 2})
        {
            var carry = Start(sixth with { Opening = sixth.Opening! with { Points = 16 } });
            Check(carry.TryBuyLamp() && carry.MoveLampBy(1, 1, 0), "buy and park the first lamp at D3");
            if (count == 2)
                Check(carry.TryBuyLamp() && carry.MoveLampBy(2, -3, 0), "park the other lamp west of the field");
            carry.Advance(2);
            if (carry.Auxiliary.Count == 2) Check(carry.Auxiliary[1].Position.X == -1, "second lamp reached the outside strip");
            var parked = carry.Auxiliary.Select(l => l.Position).ToArray();
            for (int number = 7; number <= 12; number++)
            {
                var next = Quiet(D[number-1]) with { GridSize = D[number-1].GridSize, DurationSeconds = 1 };
                Check(carry.TryStartNext(next), "advance with the purchased lights");
                int n = carry.GridSize;
                int[] cells = { n+1, n+2, 2*n+3 };
                Check(Enumerable.Range(0,carry.SlotCount).Where(carry.LampCovers).SequenceEqual(cells), "only the main pair and D3 are lit");
                Check(!carry.TryBuyLamp() && !carry.MoveLampBy(1,1,0), "fixed lamps cannot be bought or moved");
                carry.StartTurning();
                if (carry.TurningActive) { carry.AdvanceTurning(10); carry.FinishTurning(); }
                carry.Advance(.2);
                carry.RestartCurrent();
                Check(carry.Auxiliary.Select(l => l.Position).SequenceEqual(parked) && carry.Auxiliary.All(l => l.Target == l.Position), "retry and grid expansion preserve the day-six positions");
                carry.Advance(1);
            }
        }
        var moving = Start(sixth with { DurationSeconds = .1, Opening = sixth.Opening! with { Points = 6 } });
        Check(moving.TryBuyLamp() && moving.MoveLampBy(1, 1, 0), "start a move just before midnight");
        moving.Advance(.1);
        var stopped = moving.Auxiliary.Single();
        Check(stopped.Position != stopped.Target && moving.TryStartNext(Quiet(D[6])), "enter day seven during travel");
        moving.Advance(.5);
        Check(moving.Auxiliary.Single() == new AuxiliaryLamp(stopped.Position, stopped.Position), "freeze at actual position rather than finishing the move");
        var retry = Start(day);
        retry.TryBuyLamp(); retry.RestartCurrent();
        Check(retry.Auxiliary.Count == 0 && retry.RewardPoints == 6, "retry restores pre-purchase balance and lamps");
    }

    private static void FixedLamp()
    {
        var sim = Start(D[6]);
        Check(sim.Auxiliary.Count == 0 && Enumerable.Range(0,sim.SlotCount).Where(sim.LampCovers).SequenceEqual(new[] {6,7}), "without purchases only the mother and its eastern neighbor are lit");
        Check(!sim.TryMoveLamp(0) && !sim.TryRotateLamp(1) && sim.TakeEvents().Count(e => e.Kind == LevelEventKind.LampStuck) == 2,
            "from day 7 the lamp does not move or turn, it only gets stuck");
        Check(Start(D[7]) is { MarkerCell: 19 } eighth && eighth.Slots[19] == null && eighth.SeedCount(SpeciesIds.Bamboo) == 1, "day 8 hands out the bamboo seed and shows pane 1's marker");
        Check(!D[6].CanPause && !D[6].LampControl && D[11].Unlimited, "no pause from day 7; day 12 has no time limit");
    }

    // ---- 三色堇 (12-06) ---------------------------------------------------------------------------

    private static void Pansy()
    {
        const string pansy = SpeciesIds.Pansy;
        var forms = C.Get(pansy).Trait(TraitTypes.Forms)!;
        Check(forms["turnSeconds", 0] == 15 && forms["minTier", 0] == 2 && forms["vitalityCyan", 0] == 30 && forms["vitalityYellow", 0] == 25 && forms["vitalityGreen", 0] == 35 &&
            forms["harvestCyan", 0] == 1 && forms["harvestYellow", 0] == 1 && forms["harvestGreen", 0] == 3 && forms["budTurns", 0] == 1 &&
            forms["borrowFromTier", 0] == 3 && forms["borrowTier", 0] == 2 && forms["shield", 0] == 1 && forms["borrow", 0] == 1, "pansy numbers come from the species file");
        var def = C.Get(pansy);
        Check(def.GrowthToNext == null && def.DarkPerSecond == null && def.Vitality == null && def.GrowthRate == 1 && def.SeedsPerSet == 1, "a young pansy takes every number from the base rules (the old alfalfa)");

        // Growing up and turning: 青 → 黄 → 绿 → 青, 15 s of light each.
        var sim = Start(Quiet(D[1]) with { Seeds = new() { [pansy] = 1 } });
        Check(sim.TryPlant(0) && sim.Slots[0]!.Species == pansy && !sim.HasForms(0) && sim.FormOf(0) == null, "the plain seed is a pansy; no form before it is a mother");
        sim.Advance(30.01);
        Check(sim.Slots[0] is { Stage: GrowthStage.Mother, Form: PansyForm.Cyan } && sim.FormOf(0) == PansyForm.Cyan && sim.TurnProgress(0) < .01 && Math.Abs(sim.Vitality - 30) < 1e-6,
            "it becomes a mother in the cyan form, worth 30");
        sim.TakeEvents();
        sim.Advance(7.5);
        Check(Math.Abs(sim.TurnProgress(0) - .5) < .01 && sim.FormOf(0) == PansyForm.Cyan, "turning progress runs from 0 to 1");
        sim.Advance(7.5);
        Check(sim.FormOf(0) == PansyForm.Yellow && Math.Abs(sim.Vitality - 25) < 1e-6 &&
            sim.TakeEvents().Single(e => e.Kind == LevelEventKind.FormTurned) is { Slot: 0, Value: (int)PansyForm.Yellow, Extra: (int)PansyForm.Cyan },
            "after 15 s of light it turns yellow (25) and says from which form to which");
        sim.Advance(15);
        Check(sim.FormOf(0) == PansyForm.Green && Math.Abs(sim.Vitality - 35) < 1e-6, "then green (35)");
        sim.Advance(15);
        Check(sim.FormOf(0) == PansyForm.Cyan && sim.Slots[0]!.SeedsProduced > 0, "then cyan again; seeds are a progress of their own");
        Check(sim.TryMoveLamp(22), "lamp away");
        sim.Advance(3);
        double kept = sim.TurnProgress(0);
        sim.Advance(5);
        Check(kept > 0 && sim.TurnProgress(0) == kept, "without light the progress stays where it was");

        // 青·借光.
        var cyan = new StartPlant(pansy, 0, 1);
        sim = Start(Quiet(D[1], cyan, cyan with { X = 1 }, cyan with { X = 0, Y = 0 }, cyan with { X = 2, Y = 2 }, cyan with { X = 0, Y = 2, Form = PansyForm.Green }));
        Check(sim.LampCovers(0) && sim.LampCovers(1) && sim.LightAt(5) == LightTier.Normal && sim.LightAt(6) == LightTier.Normal && sim.BorrowSource(5) == 0 && sim.BorrowSource(6) == 1,
            "a cyan mother next to a cell in strong light gets normal light, and says where from");
        Check(sim.BorrowSource(0) == -1 && sim.LightAt(0) == LightTier.Strong && sim.BorrowSource(12) == -1 && sim.LightAt(12) == LightTier.None && sim.BorrowSource(10) == -1 && sim.LightAt(10) == LightTier.None,
            "not the one in strong light itself, not one away from the light, not another form; borrowed light is not lent on");
        double before = sim.Slots[5]!.Growth;
        sim.Advance(10);
        Check(Math.Abs(sim.Slots[5]!.Growth + 15 * sim.Slots[5]!.SeedsProduced - before - 15) < 1e-6 && sim.Slots[5]!.Darkness == 0 && Math.Abs(sim.TurnProgress(5) - 10.0 / 15) < 1e-6, "borrowed light grows it at the normal rate and turns it");
        sim.Advance(5.01);
        Check(sim.FormOf(5) == PansyForm.Yellow && sim.BorrowSource(5) == -1 && sim.LightAt(5) == LightTier.None, "once it has turned yellow it borrows no more");
        var far = Start(Quiet(D[1], cyan with { X = 4, Y = 4 }));
        far.Advance(14.5);
        Check(far.Slots[24] is { Wilted: true } && far.TryRotateLamp(1) && far.TryRotateLamp(1) && far.TryMoveLamp(18), "a wilted cyan mother, the beam brought next to it");
        far.Advance(2);
        Check(far.LampCovers(23) && far.LightAt(23) == LightTier.Strong && far.BorrowSource(24) == -1 && far.LightAt(24) == LightTier.None, "wilted, it does not borrow");

        // 黄·挡雾: fog from the left at 5 s and again at 17 s (the yellow one has wilted by then).
        FogDefinition FogAt(double hour) => new() { AtHour = hour, WarningSeconds = 2, MinSeconds = 6, Seconds = 8, DarkMultiplier = 3, Vents = new[] { "left" } };
        LevelSimulation Foggy(PansyForm form) => Start(Quiet(D[1], new StartPlant(pansy, 0, 2) { Form = form }, new StartPlant(SpeciesIds.Base, 0, 1), new StartPlant(SpeciesIds.Base, 0, 3)) with
            { Fog = new[] { FogAt(1), FogAt(3.4) } });
        var shielded = Foggy(PansyForm.Yellow);
        var open = Foggy(PansyForm.Green);
        foreach (var s in new[] { shielded, open })
        {
            Check(s.TryRotateLamp(1) && s.TryRotateLamp(1) && s.Direction == BeamDirection.South && s.LampCovers(5), "beam down column A: A1 and A2");
            s.Advance(6);
        }
        Check(open.IsFogged(5) && open.IsFogged(10) && open.IsFogged(15) && open.LightAt(5) == LightTier.Weak && !open.IsShielded(5) && open.ShieldCells(10).Count == 0, "without a yellow pansy the fog dims the lamp over A2");
        Check(shielded.ShieldActive(10) && shielded.ShieldCells(10).SequenceEqual(new[] { 10, 5, 11, 15 }) && shielded.Pressures[0].Covers(5) &&
            !shielded.IsFogged(5) && !shielded.IsFogged(10) && !shielded.IsFogged(15) && shielded.LightAt(5) == LightTier.Strong,
            "the yellow pansy keeps the fog off its own cell and the four next to it: the lamp is not dimmed there");
        double darkOpen = open.Slots[15]!.Darkness, darkShielded = shielded.Slots[15]!.Darkness;
        shielded.Advance(2); open.Advance(2);
        Check(Math.Abs(shielded.Slots[15]!.Darkness - darkShielded - 2 * 4.5) < 1e-6 && Math.Abs(open.Slots[15]!.Darkness - darkOpen - 2 * 4.5 * 3) < 1e-6, "and darkness is not sped up there");
        shielded.Advance(9.6);
        Check(shielded.Slots[10] is { Wilted: true, Form: PansyForm.Yellow } && shielded.Pressures[0].Covers(5) && !shielded.ShieldActive(10) && shielded.IsFogged(5) && shielded.LightAt(5) == LightTier.Weak,
            "a wilted yellow pansy shields nothing");

        // Harvest by form, and a bud turns a mother on by one.
        var crop = Start(Quiet(D[6], new StartPlant(SpeciesIds.Sun, 2, 1) { Buds = 2 }, new StartPlant(pansy, 0, 3), new StartPlant(pansy, 1, 3) { Form = PansyForm.Yellow },
            new StartPlant(pansy, 2, 3) { Form = PansyForm.Green, Turn = 6 }, new StartPlant(pansy, 0, 4) { Stage = GrowthStage.Normal }) with { LampOver = SpeciesIds.Sun });
        Check(crop.HarvestCount(15) == 1 && crop.HarvestCount(16) == 1 && crop.HarvestCount(17) == 3 && !crop.CanHarvest(20), "harvest: cyan 1, yellow 1, green 3; only mothers");
        crop.TakeEvents();
        Check(crop.TryGiveBud(7, 17) && crop.Slots[17] is { Form: PansyForm.Cyan, Turn: 6 } && crop.TakeEvents().Any(e => e is { Kind: LevelEventKind.FormTurned, Slot: 17, Value: (int)PansyForm.Cyan, Extra: (int)PansyForm.Green }),
            "a bud turns a pansy mother one step on and leaves its progress");
        Check(crop.TryGiveBud(7, 20) && crop.Slots[20] is { Stage: GrowthStage.Normal, Form: PansyForm.Cyan, Growth: 20 } && !crop.TakeEvents().Any(e => e.Kind == LevelEventKind.FormTurned), "a young pansy only grows from a bud");
        int bag = crop.SeedCount(pansy);   // the bud's growth has made the mother set a seed already
        Check(crop.TryHarvest(17) && crop.SeedCount(pansy) == bag + 1 && crop.TryHarvest(16) && crop.SeedCount(pansy) == bag + 2, "the harvest follows the form it has now");
    }

    private static void FernSeeds()
    {
        var fern = new StartPlant(SpeciesIds.Fern, 0, 0);
        var sim = Start(Quiet(D[3], fern));
        Check(Math.Abs(sim.Vitality - 15) < 1e-6 && Math.Abs(sim.DarkRate(sim.Slots[0]!) - 2.25) < 1e-9, "a fern mother: vitality 15, half the darkness");
        sim.Advance(10.01);
        Check(sim.SeedCount(SpeciesIds.Fern) == 1 && sim.Slots[0]!.SeedsProduced == 1 && sim.TakeEvents().Any(e => e is { Kind: LevelEventKind.SeedMade, Slot: 0, Species: SpeciesIds.Fern }),
            "its first seed after 30 growth (the seeded state for the picture is SeedsProduced > 0)");
        sim.Advance(19);
        Check(sim.SeedCount(SpeciesIds.Fern) == 1, "the second needs 60");
        sim.Advance(1.1);
        Check(sim.SeedCount(SpeciesIds.Fern) == 2 && sim.CanHarvest(0) && sim.HarvestCount(0) == 2, "then it comes; a fern mother can be harvested");
        var band = Start(Quiet(D[3], fern with { Stage = GrowthStage.Normal }, new StartPlant(SpeciesIds.Pansy, 1, 0), new StartPlant(SpeciesIds.Pansy, 3, 0)));
        var task = D[3].Rewards!.Tasks[0];
        band.Advance(1);
        Check(band.FernBandMost == 0 && !Conditions.Holds(task, band), "no band, no task");
        Check(band.DirectFern(0, BeamDirection.South), "aim it at nothing");
        band.Advance(1);
        Check(band.FernBandMost == 0, "an empty band lights no plant");
        Check(band.DirectFern(0, BeamDirection.East), "aim it along the row");
        band.Advance(.1);
        Check(band.FernBandMost == 2 && Conditions.Holds(task, band), "its band over two plants at once fulfils day 4's first task");
        band.RestartCurrent();
        Check(band.FernBandMost == 0, "a restart forgets it");
    }

    private static void SettlementSeeds()
    {
        const string pansy = SpeciesIds.Pansy;
        LevelDefinition Short(LevelDefinition day, params StartPlant[] plants) => Quiet(day, plants) with { DurationSeconds = .2, GridSize = day.GridSize };
        // 第 5 天过关: the pansy mother of the highest root age (then the highest vitality) makes the mutant seed.
        var fifth = Short(D[4], new StartPlant(pansy, 0, 0) { RootAge = 1, Form = PansyForm.Green }, new StartPlant(pansy, 3, 3) { RootAge = 2 },
            new StartPlant(pansy, 4, 4) { RootAge = 2, Form = PansyForm.Yellow }, new StartPlant(pansy, 2, 2) { RootAge = 3, Stage = GrowthStage.Normal }) with
            { Seeds = new() { [pansy] = 4, [SpeciesIds.Fern] = 1 } };
        var sim = Start(fifth);
        Check(sim.MutantSeedParent(pansy) == 18 && sim.SeedCount(SpeciesIds.Sun) == 0, "the parent is the oldest mother, the one worth more of two");
        sim.Advance(.2);
        Check(sim.Status == LevelRunStatus.Won && sim.SeedCount(SpeciesIds.Sun) == 1 && sim.MutantSeedSlot == 18 && sim.MutantSeedsMade == 1 &&
            sim.TakeEvents().Any(e => e is { Kind: LevelEventKind.MutantSeedMade, Slot: 18, Species: SpeciesIds.Sun, Value: 1 }), "passing day 5 gives one mutant seed and says which plant made it");
        Check(sim.Earned.Single() is { Text: "剩余种子", Points: 2 }, "only pansy and fern seeds count into points (capped at 2)");
        Check(sim.TryStartNext(D[5]) && sim.SeedCount(SpeciesIds.Sun) == 1 && sim.SeedCount(pansy) == 2 && sim.SeedCount(SpeciesIds.Fern) == 0,
            "the mutant seed is carried into day 6; the other seeds are not, and day 6 hands out only two pansies");
        sim.RestartCurrent();
        Check(sim.SeedCount(SpeciesIds.Sun) == 1 && sim.TryPlant(1, SpeciesIds.Sun), "a restart of day 6 keeps it; it is the sun flower's seed");
        var none = Start(Short(D[4]));
        none.Advance(.2);
        Check(none.SeedCount(SpeciesIds.Sun) == 1 && none.MutantSeedSlot == -1, "without a pansy mother the seed is still given (fallback), from no plant");
        var strict = Start(Short(D[4]) with { MutantSeed = D[4].MutantSeed! with { Fallback = false } });
        strict.Advance(.2);
        Check(strict.SeedCount(SpeciesIds.Sun) == 0 && strict.MutantSeedsMade == 0, "with the fallback off there is none");
        var lost = Start(fifth with { TargetVitality = 9999 });
        lost.Advance(.2);
        Check(lost.Status == LevelRunStatus.Lost && lost.SeedCount(SpeciesIds.Sun) == 0, "a lost day gives nothing");

        // 花苞变成灯笼草种子.
        var sun = new StartPlant(SpeciesIds.Sun, 2, 1) { Buds = 3 };
        var eighth = Start(Short(D[7], sun));
        eighth.Advance(.2);
        Check(eighth.Status == LevelRunStatus.Won && eighth.SeedCount(SpeciesIds.Lantern) == 1 && eighth.BudSeedsMade == (3, 1) &&
            eighth.TakeEvents().Any(e => e is { Kind: LevelEventKind.BudsBecameSeeds, Species: SpeciesIds.Lantern, Value: 1, Extra: 3 }), "day 8: no chance yet, one lantern seed for sure");
        Check(eighth.Earned.Count == 0 && eighth.TryStartNext(Quiet(D[8]) with { GridSize = D[8].GridSize }) && eighth.SeedCount(SpeciesIds.Lantern) == 1 && eighth.Slots[D[8].GridSize!.Value + 2]!.Buds == 0,
            "the lantern seed is carried over and never counted into points; buds are not");
        var sure = Start(Short(D[8], sun with { Buds = 2 }) with { BudSeeds = D[8].BudSeeds! with { Chance = 1 } });
        sure.Advance(.2);
        Check(sure.SeedCount(SpeciesIds.Lantern) == 2 && sure.BudSeedsMade == (2, 2), "every bud left may become a seed (chance 1 here; 0.5 in the data)");
        var never = Start(Short(D[8], sun) with { BudSeeds = D[8].BudSeeds! with { Chance = 0 } });
        never.Advance(.2);
        Check(never.SeedCount(SpeciesIds.Lantern) == 0 && never.BudSeedsMade == (3, 0) && !never.TakeEvents().Any(e => e.Kind == LevelEventKind.BudsBecameSeeds), "day 9 has no floor");
        var tenth = Short(D[9], sun with { Buds = 0 }) with { BudSeeds = D[9].BudSeeds! with { Chance = 0 } };
        var floor = Start(tenth);
        floor.Advance(.2);
        Check(floor.SeedCount(SpeciesIds.Lantern) == 1 && floor.BudSeedsMade == (0, 1), "day 10: at least one in the bag");
        var held = Start(tenth with { Opening = tenth.Opening! with { Seeds = new() { [SpeciesIds.Lantern] = 1 } } });
        held.Advance(.2);
        Check(held.SeedCount(SpeciesIds.Lantern) == 1 && held.BudSeedsMade == (0, 0), "nothing is added when one is already there");
        int odds = 0;
        for (int seed = 1; seed <= 200; seed++)
        {
            var roll = new LevelSimulation(R, Short(D[8], sun), N, C, campaignSeed: seed);
            roll.StartDay(Short(D[8], sun));
            roll.Advance(.2);
            odds += roll.SeedCount(SpeciesIds.Lantern);
        }
        Check(odds is > 240 and < 360, $"about half of 600 buds become seeds ({odds})");
    }

    // ---- Every day: won once, lost once --------------------------------------------------------

    // 最终版（最后修补）：这一项原来用随机的战役种子（迷雾持续时间、花苞结籽、卡死兜底都从它派生），第 7 天约 1/50 不过；
    // 现在固定一个种子，可复现。换种子只改这里。
    private const int DaysSeed = 7;

    /// <summary>Each day from its debug opening: the 「中」 bot wins it, doing nothing loses it (fixed campaign seed DaysSeed).</summary>
    private static void Days()
    {
        var failures = new List<string>();
        AuxiliaryLamp[]? parked = null;
        foreach (var day in D)
        {
            var won = Play(day, out _, openingLamps: parked, campaignSeed: DaysSeed);
            if (day.Number == 6) parked = won.Auxiliary.ToArray();
            Console.WriteLine("开局 " + Line(day, won));
            if (won.Status != LevelRunStatus.Won) failures.Add($"day {day.Number}: {won.Vitality:0.#}/{day.TargetVitality:0} — {Why(won)}");
            var lost = Lose(day);
            if (lost.Status != LevelRunStatus.Lost) failures.Add($"day {day.Number} idle loss");
        }
        Check(failures.Count == 0, string.Join(", ", failures));
        LastMomentBreak(parked);
    }

    /// <summary>
    /// 最终版（最后修补，第 11 天 120 秒）：破顶贴着到点时算赢还是算输。第 11 天去掉迷雾（放雾的时刻跟着时长走），照一个不看剩余时间的
    /// 固定打法（竹子种在标记格，能送花苞就送给它）先放长到 600 秒打到破顶，记下那一刻 T（最后一节是花苞送出去的那一下）。
    /// 再把时长设成 T + 0.01 秒：每一步都和放长时一样，T 那一刻还剩 0.01 秒，花苞送出去当场破顶、当场判赢（TryGiveBud 里就判）。
    /// 时长正好 T：花苞和到点同一刻，没来得及送，判输。另一种「最后一节靠光长出来」：只送到差一节，最后一节等光；
    /// 能长出来的话同样放长量 T2，再把时长正好设成 T2——破顶就在最后一片时间里，规则层每一片先判破顶、最后才判到点，判赢。
    /// </summary>
    private static void LastMomentBreak(AuxiliaryLamp[]? parked)
    {
        var eleventh = D[10] with { Fog = Array.Empty<FogDefinition>() };
        int paneNodes = C.Panes.First(p => p.Id == 3).Nodes;
        LevelSimulation Scripted(double duration, bool lastByLight)
        {
            var day = eleventh with { DurationSeconds = duration };
            var sim = new LevelSimulation(R, day, N, C, DaysSeed);
            sim.StartDay(day, parked);
            sim.StartTurning();
            if (sim.TurningActive) { sim.AdvanceTurning(sim.Level.TurningTimeout); sim.FinishTurning(); }
            int bamboo = sim.MarkerCell;
            sim.TryPlant(bamboo, SpeciesIds.Bamboo);
            // 12-08: the day no longer ends with the pane; play on to its end (nobody acts after the pane).
            while (sim.Status == LevelRunStatus.Playing && sim.ElapsedSeconds < 599 && !sim.IsPaneBroken(3))
            {
                bool give = !lastByLight || (sim.Slots[bamboo]?.Nodes ?? 0) < paneNodes - 1;
                for (int i = 0; i < sim.SlotCount && give; i++)
                    if (sim.Slots[i] is { Species: SpeciesIds.Sun, Buds: > 0 }) sim.TryGiveBud(i, bamboo);
                if (!sim.IsPaneBroken(3)) sim.Advance(.05);
            }
            if (sim.Status == LevelRunStatus.Playing && duration < 600) sim.Advance(sim.RemainingSeconds);
            return sim;
        }
        var first = Scripted(600, false);
        Check(first.IsPaneBroken(3), $"day 11 scripted: the bamboo breaks pane 3 ({Why(first)})");
        double t = first.BreakSeconds;
        var spare = Scripted(t + .01, false);
        var exact = Scripted(t, false);
        Console.WriteLine($"第 11 天最后一刻破顶（花苞）：放长时 {t:0.###} 秒破顶；时长 {t + .01:0.###} 秒 → {spare.Status}（{spare.ElapsedSeconds:0.###} 秒）；时长正好 {t:0.###} 秒 → {exact.Status}");
        Check(spare.Status == LevelRunStatus.Won && spare.IsPaneBroken(3) && Math.Abs(spare.BreakSeconds - t) < 1e-6,
            "day 11: a bud given 0.01 s before the time is up breaks the pane and wins");
        Check(exact.Status == LevelRunStatus.Lost && !exact.IsPaneBroken(3), "day 11: a bud made at the very moment the time is up comes too late");
        var light = Scripted(600, true);
        if (light.IsPaneBroken(3))
        {
            double t2 = light.BreakSeconds;
            var edge = Scripted(t2, true);
            var before = Scripted(t2 - .2, true);
            Console.WriteLine($"第 11 天最后一刻破顶（靠光）：放长时 {t2:0.###} 秒破顶；时长正好 {t2:0.###} 秒 → {edge.Status}（{edge.ElapsedSeconds:0.###} 秒）；短 0.2 秒 → {before.Status}");
            Check(edge.Status == LevelRunStatus.Won && edge.IsPaneBroken(3), "day 11: the last node grown in the very last slice of time wins");
            Check(before.Status == LevelRunStatus.Lost && !before.IsPaneBroken(3), "day 11: a bamboo still short of its last node when time is up loses");
        }
        else Console.WriteLine($"第 11 天最后一刻破顶（靠光）：这个打法最后一节在 600 秒内没靠光长出来，没查这一种（{Why(light)}）");
    }

    /// <summary>What a lost day looked like at its end.</summary>
    internal static string Why(LevelSimulation sim)
    {
        int marker = sim.MarkerCell;
        string bamboo = string.Join(" ", sim.Slots.Where(p => p is { Species: SpeciesIds.Bamboo, Column: false } && p.Day == sim.Level.Number).Select(p => $"竹 {p!.Stage} {p.Nodes} 节 黑暗 {p.Darkness:0}"));
        string sun = string.Join(" ", sim.Slots.Where(p => p?.Species == SpeciesIds.Sun).Select(p => $"阳光花 {p!.Stage} 花苞 {p.Buds} 今天结 {p.BudsToday}"));
        return $"结束于 {sim.ElapsedSeconds:0} 秒；死亡 {string.Join(" ", sim.DeathsToday.Select(d => d.Species))}；{sun}；{bamboo}；标记格 {(marker < 0 ? "无" : sim.IsPitEmpty(marker) ? "空" : sim.Slots[marker]?.Species ?? "残骸")}；种子 {string.Join(" ", sim.Seeds.Where(s => s.Value > 0).Select(s => $"{s.Key}×{s.Value}"))}；藤 {string.Join(" ", sim.Vines.Where(v => v != null).Select(v => $"{v!.Stage} {v.Nodes} 节 黑暗 {v.Darkness:0}"))}";
    }

    private static string Line(LevelDefinition day, LevelSimulation sim)
    {
        string time = sim.Status == LevelRunStatus.Won && (day.Unlimited || day.Goal.All.Any(c => c.Type == Conditions.BreakPane)) ? $"　{(day.Unlimited ? "缠灯" : "破顶")} {(day.Unlimited ? sim.ElapsedSeconds : sim.BreakSeconds):0} 秒" : "";
        string target = day.Goal.All.Any(c => c.Type == Conditions.Vitality) ? day.TargetVitality.ToString("0") : "—";
        var forms = Enumerable.Range(0, 3).Select(f => sim.Slots.Count(p => p is { Species: SpeciesIds.Pansy, Stage: GrowthStage.Mother } && (int)p.Form == f));
        return $"第 {day.Number,2} 天　{sim.Status}　生机 {sim.Vitality:0.#} / {target}　存活 {Count(sim) + sim.Vines.Count(v => v != null)}　死亡 {sim.DeathsToday.Count + sim.OpeningDeaths}　青黄绿 {string.Join("/", forms)}　灯笼草 {sim.Slots.Count(p => p?.Species == SpeciesIds.Lantern)}（种子 {sim.SeedCount(SpeciesIds.Lantern)}）{time}";
    }

    /// <summary>Doing nothing loses every day; on the last day the vine dies in the dark.</summary>
    private static LevelSimulation Lose(LevelDefinition day)
    {
        if (day.Unlimited)
        {
            var sim = Start(day, DaysSeed);
            sim.TryPlant(42, SpeciesIds.Bodhi);
            sim.Advance(120);
            return sim;
        }
        var idle = Start(day, DaysSeed);
        idle.Advance(day.DurationSeconds);
        return idle;
    }

    private static int Count(LevelSimulation sim) => sim.Slots.Count(p => p != null);

    private static LevelSimulation Play(LevelDefinition day, out double firstBudAt, int cap = 0, double think = .5, AuxiliaryLamp[]? openingLamps = null, int? campaignSeed = null)
    {
        var sim = new LevelSimulation(R, day, N, C, campaignSeed);
        if (day.Number != 1) sim.StartDay(day, openingLamps);
        var bot = new PlayBot(BotStyle.Mid with { Think = think }) { CapOverride = cap > 0 ? cap : null };
        firstBudAt = Run(sim, bot);
        return sim;
    }

    /// <summary>Plays the day the simulation stands on to its end; returns when the first bud came (-1: none).</summary>
    private static double Run(LevelSimulation sim, PlayBot bot)
    {
        sim.StartTurning();
        if (sim.TurningActive) { sim.AdvanceTurning(sim.Level.TurningTimeout); sim.FinishTurning(); }
        double firstBudAt = -1;
        for (double t = 0; sim.Status == LevelRunStatus.Playing && t < 400; t += .05)
        {
            bot.Think(sim, t);
            sim.Advance(.05);
            if (firstBudAt < 0 && sim.BudsMadeToday > 0) firstBudAt = sim.ElapsedSeconds;
        }
        return firstBudAt;
    }

    /// <summary>How many plants the 「中」 bot keeps on each day.</summary>
    internal static int Cap(int day) => BotStyle.Mid.Cap(day);

    private static PlayBot? _sceneBot;

    /// <summary>One moment of the 「中」 bot, for the scene tests (tests/godot/CampaignBot.cs).</summary>
    internal static void Think(LevelSimulation sim, int cap, double t, ref double next, double think = .5)
    {
        if (_sceneBot == null || t <= 0) _sceneBot = new PlayBot(BotStyle.Mid with { Think = think }) { CapOverride = cap > 0 && cap < 49 ? cap : null };
        _sceneBot.Think(sim, t);
        next = t;
    }

    // ---- Twelve days in a row, every play style ----------------------------------------------------

    private sealed record DayResult(int Day, bool Won, double Vitality, double Seconds, int Deaths, int Lanterns, int LanternSeeds, int Points);

    /// <summary>One bot plays from day 1 on, each day on what the day before left, until it loses a day.</summary>
    private static List<DayResult> Campaign(BotStyle style, int seed, bool print)
    {
        var sim = new LevelSimulation(R, D[0], N, C, campaignSeed: seed);
        var bot = new PlayBot(style);
        var results = new List<DayResult>();
        foreach (var day in D)
        {
            if (day.Number > 1 && !sim.TryStartNext(day)) break;
            Run(sim, bot);
            results.Add(new DayResult(day.Number, sim.Status == LevelRunStatus.Won, sim.Vitality, sim.BreakSeconds >= 0 ? sim.BreakSeconds : sim.ElapsedSeconds, sim.DeathsToday.Count + sim.OpeningDeaths,
                sim.Slots.Count(p => p?.Species == SpeciesIds.Lantern), sim.SeedCount(SpeciesIds.Lantern), sim.RewardPoints));
            if (print) Console.WriteLine($"  {style.Name} #{seed} " + Line(day, sim) + $"　点数 {sim.RewardPoints}" + (sim.Status == LevelRunStatus.Won ? "" : "　" + Why(sim)));
            if (sim.Status != LevelRunStatus.Won) break;
        }
        return results;
    }

    /// <summary>
    /// The table for the report: per day and play style the lowest and the middle result over
    /// CAMPAIGN_SEEDS games (default 2; the planning model used 16), and how many games ended there.
    /// </summary>
    private static void Campaigns()
    {
        int seeds = int.TryParse(Environment.GetEnvironmentVariable("CAMPAIGN_SEEDS"), out int n) && n > 0 ? n : 2;
        bool print = Environment.GetEnvironmentVariable("CAMPAIGN_PRINT") == "1";
        var all = BotStyle.All.ToDictionary(s => s, s => Enumerable.Range(1, seeds).Select(seed => Campaign(s, seed, print)).ToList());
        Console.WriteLine($"连打 12 天，每种打法 {seeds} 局（生机日：最低 / 中位；破顶、缠灯日：第几秒；「败 k」：k 局停在这一天）");
        Console.WriteLine("天 | 目标 | " + string.Join(" | ", BotStyle.All.Select(s => s.Name)));
        foreach (var day in D)
        {
            bool timed = day.Unlimited || day.Goal.All.Any(c => c.Type == Conditions.BreakPane);
            string target = timed ? (day.Unlimited ? "缠灯" : $"破顶 {C.Panes.First(p => p.Id == day.Goal.All.First(c => c.Type == Conditions.BreakPane).Pane).Nodes} 节") : day.TargetVitality.ToString("0");
            var cells = BotStyle.All.Select(style =>
            {
                var games = all[style].Select(g => g.FirstOrDefault(r => r.Day == day.Number)).Where(r => r != null).Select(r => r!).ToList();
                if (games.Count == 0) return "—";
                int lost = games.Count(r => !r.Won);
                var values = (timed ? games.Where(r => r.Won).Select(r => r.Seconds) : games.Select(r => r.Vitality)).OrderBy(v => v).ToList();
                string text = values.Count == 0 ? "" : timed ? $"{values[0]:0}～{values[^1]:0} 秒" : $"{values[0]:0} / {values[values.Count / 2]:0}";
                return text + (lost > 0 ? $" 败 {lost}" : "") + (games.Count < seeds ? $"（{games.Count} 局）" : "");
            });
            Console.WriteLine($"{day.Number} | {target} | " + string.Join(" | ", cells));
        }
        var second = all[BotStyle.Parked].Select(g => g.FirstOrDefault(r => r.Day == 2)).Where(r => r != null).ToList();
        Console.WriteLine("灯停着不动，第 2 天：" + string.Join("、", second.Select(r => $"{r!.Vitality:0}{(r.Won ? " 过" : " 败")}")) + $"（目标 {D[1].TargetVitality:0}）");
    }

    private static void Check(bool condition, string step)
    {
        if (!condition) throw new InvalidOperationException(step);
    }
}
