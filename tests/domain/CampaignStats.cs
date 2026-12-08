using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using OneBeam.Levels.Domain;

/// <summary>
/// 迭代 11：12 天的节奏和难度统计（只跑规则层）。每种打法 STATS_GAMES 局（默认 12）连打 12 天，
/// 每天记：输赢、生机、完成时刻、死亡、奖励点（开局 / 得 / 花 / 剩）、花苞（结 / 送给谁 / 变种子）、
/// 搬家和交换、有效操作（播种、收割、送花苞、搬家、买、移灯转灯、副光、折光蕨转向）。
/// 运行：STATS=1 dotnet run（可加 STATS_GAMES、STATS_OUT=输出文件）。
/// </summary>
internal static class CampaignStats
{
    internal sealed class DayStat
    {
        public int Day; public bool Won; public double Vitality, Seconds;
        public int Deaths, PointsStart, PointsEarned, PointsEnd, SeedsBought, LampsBought;
        public int BudsMade, BudsToSeeds, BudsLeft, Moves, Swaps;
        public int Sow, Harvest, BudGiven, LampActs, AuxActs, FernActs;
        public Dictionary<string, int> BudTo = new();
        public string Why = "";
        // 迭代 12: the breakthrough days' second pressure — field at the break, task points.
        public double VitalityStart; public int DeathsIn, WiltedAtEnd, DarkAtEnd, TaskPoints;
        public List<string> Tasks = new();
        public int Effective => Sow + Harvest + BudGiven + Moves + SeedsBought + LampsBought + LampActs + AuxActs + FernActs;
        public int Hands => Sow + Harvest + BudGiven + Moves + SeedsBought + LampsBought + FernActs;   // without lamp aiming
    }

    public static void Run(GrowthRules rules, CampaignRules campaign, LevelDefinition[] days, int grid)
    {
        int games = int.TryParse(Environment.GetEnvironmentVariable("STATS_GAMES"), out int g) && g > 0 ? g : 12;
        if (Environment.GetEnvironmentVariable("STATS_DAY12") == "1") { DayTwelve(rules, campaign, days, grid, games); return; }
        if (Environment.GetEnvironmentVariable("STATS_SCENE12") == "1") { SceneTwelve(rules, campaign, days, grid, games); return; }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var all = new Dictionary<BotStyle, List<List<DayStat>>>();
        string only = Environment.GetEnvironmentVariable("STATS_STYLES") ?? "";
        foreach (var style in BotStyle.All)
            all[style] = only.Length > 0 && !only.Contains(style.Name) ? new List<List<DayStat>>() : Enumerable.Range(1, games).Select(seed => Campaign(rules, campaign, days, grid, style, seed)).ToList();
        var report = Report(all, days, campaign, games, watch.Elapsed.TotalSeconds);
        string? path = Environment.GetEnvironmentVariable("STATS_OUT");
        if (!string.IsNullOrEmpty(path)) System.IO.File.WriteAllText(path, report, new UTF8Encoding(false));
        Console.WriteLine(report);
    }

    private static List<DayStat> Campaign(GrowthRules rules, CampaignRules campaign, LevelDefinition[] days, int grid, BotStyle style, int seed)
    {
        var sim = new LevelSimulation(rules, days[0], grid, campaign, campaignSeed: seed);
        var bot = new PlayBot(style) { Relocations = Environment.GetEnvironmentVariable("STATS_MOVES") != "0", Rush = Environment.GetEnvironmentVariable("STATS_RUSH") == "1", Keep = Environment.GetEnvironmentVariable("STATS_KEEP") == "1", Grow = Environment.GetEnvironmentVariable("STATS_GROW") == "1" };
        var list = new List<DayStat>();
        int maxDay = int.TryParse(Environment.GetEnvironmentVariable("STATS_MAXDAY"), out int m) && m > 0 ? m : 12;
        foreach (var day in days.Where(d => d.Number <= maxDay))
        {
            if (day.Number > 1 && !sim.TryStartNext(day)) break;
            sim.TakeEvents();
            var s = new DayStat { Day = day.Number, PointsStart = sim.RewardPoints };
            sim.StartTurning();
            if (sim.TurningActive) { sim.AdvanceTurning(sim.Level.TurningTimeout); sim.FinishTurning(); }
            s.VitalityStart = sim.Vitality;
            int lampTarget = sim.LampTarget; var dir = sim.Direction;
            var aux = sim.Auxiliary.Select(a => a.Target).ToList();
            int auxStart = aux.Count;
            var ferns = Enumerable.Range(0, sim.SlotCount).Select(i => sim.Slots[i]?.FernDirection).ToArray();
            for (double t = 0; sim.Status == LevelRunStatus.Playing && t < 400; t += .05)
            {
                bot.Think(sim, t);
                if (sim.LampTarget != lampTarget || sim.Direction != dir) { s.LampActs++; lampTarget = sim.LampTarget; dir = sim.Direction; }
                for (int j = 0; j < sim.Auxiliary.Count; j++)
                {
                    if (j >= aux.Count) { aux.Add(sim.Auxiliary[j].Target); continue; }
                    if (sim.Auxiliary[j].Target != aux[j]) { s.AuxActs++; aux[j] = sim.Auxiliary[j].Target; }
                }
                for (int i = 0; i < sim.SlotCount; i++)
                {
                    var f = sim.Slots[i]?.FernDirection;
                    if (f != ferns[i]) { if (f != null && sim.Slots[i]!.Species == SpeciesIds.Fern && ferns[i] != null) s.FernActs++; ferns[i] = f; }
                }
                sim.Advance(.05);
                Count(sim, s);
            }
            Count(sim, s);
            s.Won = sim.Status == LevelRunStatus.Won;
            s.Vitality = sim.Vitality; s.Seconds = sim.BreakSeconds >= 0 ? sim.BreakSeconds : sim.ElapsedSeconds;   // 12-08: 破顶的那一秒（当天照常走到底）
            s.Deaths = sim.DeathsToday.Count + sim.OpeningDeaths;
            s.DeathsIn = sim.DeathsToday.Count;
            s.WiltedAtEnd = sim.Slots.Count(p => p is { Wilted: true });
            s.DarkAtEnd = Enumerable.Range(0, sim.SlotCount).Count(i => sim.Slots[i] is { Column: false } p && p.Species != SpeciesIds.Sun && sim.LightAt(i) == LightTier.None);
            s.PointsEnd = sim.RewardPoints;
            s.LampsBought = sim.Auxiliary.Count - auxStart;
            s.Moves = sim.MovesToday - s.Swaps;
            if (!s.Won)
            {
                int col = Enumerable.Range(0, sim.SlotCount).FirstOrDefault(i => sim.Vines[i] != null, -1);
                s.Why = CampaignChecks.Why(sim) + (col < 0 ? "" : $"；藤在 {col}（上限 {sim.VineCap(col)} 节，光 {sim.LightAt(col)}）") + "；花苞送 " + string.Join(" ", s.BudTo.Select(p => $"{Name(p.Key)} {p.Value}"));
            }
            list.Add(s);
            // 最终版: one line per game and day for working out the breakthrough days' 约定 offline (STATS_DUMP=file).
            if (Environment.GetEnvironmentVariable("STATS_DUMP") is { Length: > 0 } dump)
                System.IO.File.AppendAllText(dump, $"{(bot.Rush ? "rush" : bot.Keep ? "keep" : bot.Grow ? "grow" : "base")}\t{style.Name}\t{seed}\t{day.Number}\t{(s.Won ? 1 : 0)}\t{s.Seconds:0.0}\t{s.VitalityStart:0.0}\t{s.Vitality:0.0}\t{s.DeathsIn}\t{s.WiltedAtEnd}\t{s.DarkAtEnd}\t{s.Harvest}\t{s.TaskPoints}\n");
            if (!s.Won) break;
        }
        return list;
    }

    private static void Count(LevelSimulation sim, DayStat s)
    {
        int moved = 0;
        foreach (var e in sim.TakeEvents())
            switch (e.Kind)
            {
                case LevelEventKind.Planted: s.Sow++; break;
                case LevelEventKind.Harvested: s.Harvest++; break;
                case LevelEventKind.BudGiven:
                    s.BudGiven++;
                    string to = e.Species ?? "?";
                    s.BudTo[to] = s.BudTo.GetValueOrDefault(to) + 1;
                    break;
                case LevelEventKind.BudMade: s.BudsMade++; break;
                case LevelEventKind.BudsBecameSeeds: s.BudsToSeeds += e.Value; s.BudsLeft += e.Extra; break;
                case LevelEventKind.SeedBought: s.SeedsBought++; break;
                case LevelEventKind.RewardEarned:
                    s.PointsEarned += e.Value;
                    if (e.Text is not ("通关" or "剩余种子")) { s.TaskPoints += e.Value; s.Tasks.Add(e.Text ?? "?"); }
                    break;
                case LevelEventKind.Moved: moved++; break;
            }
        // A swap is two Moved events in one call; a relocation one.
        if (moved >= 2) s.Swaps += moved / 2;
    }

    /// <summary>第 12 天从它自己的开局（campaign_days 的做法）打 games 局，每种打法：多久缠上灯、藤什么时候种下、花苞去向。</summary>
    private static void DayTwelve(GrowthRules rules, CampaignRules campaign, LevelDefinition[] days, int grid, int games)
    {
        var day = days[11];
        foreach (var style in BotStyle.All.Where(s => !s.Park))
            for (int seed = 1; seed <= games; seed++)
            {
                var sim = new LevelSimulation(rules, day, grid, campaign, campaignSeed: seed);
                sim.StartDay(day);
                var bot = new PlayBot(style) { Relocations = Environment.GetEnvironmentVariable("STATS_MOVES") != "0", Rush = Environment.GetEnvironmentVariable("STATS_RUSH") == "1" };
                sim.StartTurning();
                if (sim.TurningActive) { sim.AdvanceTurning(sim.Level.TurningTimeout); sim.FinishTurning(); }
                double planted = -1; var to = new Dictionary<string, int>(); int made = 0;
                double t = 0;
                for (; sim.Status == LevelRunStatus.Playing && t < 400; t += .05)
                {
                    bot.Think(sim, t);
                    sim.Advance(.05);
                    foreach (var e in sim.TakeEvents())
                    {
                        if (e.Kind == LevelEventKind.Planted && e.Species == SpeciesIds.Bodhi && planted < 0) planted = sim.ElapsedSeconds;
                        if (e.Kind == LevelEventKind.BudGiven) to[e.Species ?? "?"] = to.GetValueOrDefault(e.Species ?? "?") + 1;
                        if (e.Kind == LevelEventKind.BudMade) made++;
                    }
                }
                int col = Enumerable.Range(0, sim.SlotCount).FirstOrDefault(i => sim.Vines[i] != null, -1);
                string vine = col < 0 ? "没有藤" : $"藤 {sim.Vines[col]!.Stage} {sim.Vines[col]!.Nodes}/{sim.VineCap(col)} 节 黑暗 {sim.Vines[col]!.Darkness:0} 在 {col}";
                Console.WriteLine($"{style.Name} #{seed}: {sim.Status} {sim.ElapsedSeconds:0} 秒；种藤 {planted:0.0} 秒；{vine}；结 {made}；送 " + string.Join(" ", to.Select(p => $"{Name(p.Key)} {p.Value}")) + (sim.Status == LevelRunStatus.Won ? "" : "；" + CampaignChecks.Why(sim)));
            }
    }

    /// <summary>
    /// 迭代 14（STATS_SCENE12=1）：照 tests/campaign_days.gd 的路子打第 12 天——同一个模拟先从第 6 天开局打完（带出副光），
    /// 再从第 12 天开局打（CampaignChecks.Think 的「中」机器人，不搬家），中间照 campaign_days 停 0.6 秒不想；
    /// 战役种子 1～STATS_GAMES。输的那几局把藤的经过逐行打出来。
    /// </summary>
    private static void SceneTwelve(GrowthRules rules, CampaignRules campaign, LevelDefinition[] days, int grid, int games)
    {
        int lost = 0;
        var reasons = new Dictionary<string, int>();
        for (int seed = 1; seed <= games; seed++)
        {
            var sim = new LevelSimulation(rules, days[0], grid, campaign, campaignSeed: seed);
            sim.StartDay(days[5]);
            double next = 0;
            for (double t = 0; t < 400 && sim.Status == LevelRunStatus.Playing; t += .05) { CampaignChecks.Think(sim, CampaignChecks.Cap(6), t, ref next); sim.Advance(.05); }
            var lamps = sim.Status == LevelRunStatus.Won ? sim.Auxiliary.ToArray() : null;
            sim.StartDay(days[11], lamps);
            sim.TakeEvents();
            var trace = new List<string>();
            double time = 0; int lastVine = -1; double peak = 0; bool sown = false;
            void Step(bool think)
            {
                if (think) CampaignChecks.Think(sim, CampaignChecks.Cap(12), time, ref next);
                sim.Advance(.05);
                time += .05;
                foreach (var e in sim.TakeEvents())
                {
                    if (e.Species == SpeciesIds.Bodhi && e.Kind is LevelEventKind.Planted or LevelEventKind.Died or LevelEventKind.Wilted or LevelEventKind.Recovered)
                        trace.Add($"{sim.ElapsedSeconds,6:0.0} 秒 藤 {e.Kind} 在 {e.Slot}（{sim.LightAt(e.Slot)}，雾 {sim.IsFogged(e.Slot)}）");
                    if (e.Kind == LevelEventKind.Planted && e.Species == SpeciesIds.Bodhi) sown = true;
                    if (e.Kind == LevelEventKind.BudGiven && e.Species == SpeciesIds.Bodhi) trace.Add($"{sim.ElapsedSeconds,6:0.0} 秒 花苞给藤");
                    if (e.Kind == LevelEventKind.Died && e.Species != SpeciesIds.Bodhi) trace.Add($"{sim.ElapsedSeconds,6:0.0} 秒 死 {e.Species} 在 {e.Slot}");
                }
                int col = Enumerable.Range(0, sim.SlotCount).FirstOrDefault(i => sim.Vines[i] != null, -1);
                if (col >= 0) { peak = Math.Max(peak, sim.Vines[col]!.Darkness); if (col != lastVine) lastVine = col; }
            }
            while (time < 10 && sim.Status == LevelRunStatus.Playing) Step(true);
            for (int k = 0; k < 12 && sim.Status == LevelRunStatus.Playing; k++) Step(false);   // campaign_days 的 _wait(0.6)
            while (time < 410 && sim.Status == LevelRunStatus.Playing) Step(true);
            int at = Enumerable.Range(0, sim.SlotCount).FirstOrDefault(i => sim.Vines[i] != null, -1);
            string vine = at < 0 ? (sown ? "藤种过、已不在" : "藤没种") : $"藤 {sim.Vines[at]!.Nodes}/{sim.VineCap(at)} 节 在 {at}（{(sim.Slots[at]!.Column ? "竹柱" : "活竹子")}）黑暗 {sim.Vines[at]!.Darkness:0}";
            string head = $"#{seed}: {sim.Status} {sim.ElapsedSeconds:0} 秒；副光 {(lamps == null ? "第 6 天没赢、没带" : string.Join(",", lamps.Select(l => l.Target)))}；{vine}；藤最暗 {peak:0}";
            if (sim.Status == LevelRunStatus.Won) { Console.WriteLine(head); continue; }
            lost++;
            string why = CampaignChecks.Why(sim);
            reasons[why] = reasons.GetValueOrDefault(why) + 1;
            Console.WriteLine(head + "；" + why);
            foreach (var line in trace) Console.WriteLine("    " + line);
        }
        Console.WriteLine($"SCENE12 输 {lost} / {games}：" + string.Join("；", reasons.Select(r => $"{r.Key} ×{r.Value}")));
    }

    // ---- The report -----------------------------------------------------------------------------

    private static string Report(Dictionary<BotStyle, List<List<DayStat>>> all, LevelDefinition[] days, CampaignRules campaign, int games, double seconds)
    {
        var o = new StringBuilder();
        o.AppendLine($"每种打法 {games} 局连打 12 天（战役种子 1～{games}），规则层，{seconds:0} 秒跑完。");
        o.AppendLine();
        o.AppendLine("## 1. 通过率和成绩");
        o.AppendLine();
        o.AppendLine("生机日：最低 / 中位 / 最高（目标）；破顶、缠灯日：赢的那几局完成时刻 最早 / 中位 / 最晚（秒，上限）。「过 a/b」：到了这一天的 b 局里过了 a 局。");
        o.AppendLine();
        o.AppendLine("| 天 | 目标 | " + string.Join(" | ", BotStyle.All.Select(s => s.Name)) + " |");
        o.AppendLine("| --- | --- |" + string.Concat(BotStyle.All.Select(_ => " --- |")));
        foreach (var day in days)
        {
            bool timed = Timed(day);
            string target = timed ? (day.Unlimited ? "缠灯" : $"破顶 {campaign.Panes.First(p => p.Id == day.Goal.All.First(c => c.Type == Conditions.BreakPane).Pane).Nodes} 节（{day.DurationSeconds:0} 秒）") : day.TargetVitality.ToString("0");
            var cells = BotStyle.All.Select(style =>
            {
                var r = Of(all[style], day.Number);
                if (r.Count == 0) return "—";
                int won = r.Count(x => x.Won);
                var v = (timed ? r.Where(x => x.Won).Select(x => x.Seconds) : r.Select(x => x.Vitality)).OrderBy(x => x).ToList();
                string text = v.Count == 0 ? "" : $"{v[0]:0} / {v[v.Count / 2]:0} / {v[^1]:0}";
                return $"{text}　过 {won}/{r.Count}";
            });
            o.AppendLine($"| {day.Number} | {target} | " + string.Join(" | ", cells) + " |");
        }
        o.AppendLine();
        o.AppendLine("余量（生机日，最低值 ÷ 目标 − 1，四种会转灯的打法合起来）：");
        o.AppendLine();
        foreach (var day in days.Where(d => !Timed(d)))
        {
            var r = BotStyle.All.Where(s => !s.Park).SelectMany(s => Of(all[s], day.Number)).ToList();
            if (r.Count == 0) continue;
            var v = r.Select(x => x.Vitality).OrderBy(x => x).ToList();
            o.AppendLine($"- 第 {day.Number} 天：最低 {v[0]:0}（{v[0] / day.TargetVitality - 1:+0%;-0%}），下四分位 {v[v.Count / 4]:0}，中位 {v[v.Count / 2]:0}（{v[v.Count / 2] / day.TargetVitality - 1:+0%;-0%}）");
        }
        o.AppendLine();

        o.AppendLine("## 2. 每天平均（四种会转灯的打法合起来，只算到了这一天的局）");
        o.AppendLine();
        o.AppendLine("| 天 | 局数 | 死亡 | 点：开局 | 得 | 花 | 剩 | 买种子 | 买副光 | 花苞：结 | 送出 | 变种子 | 搬家 | 交换 | 有效操作/分 | 不含移灯/分 |");
        o.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |");
        foreach (var day in days)
        {
            var r = BotStyle.All.Where(s => !s.Park).SelectMany(s => Of(all[s], day.Number)).ToList();
            if (r.Count == 0) continue;
            double A(Func<DayStat, double> f) => r.Average(f);
            double minutes = r.Average(x => x.Seconds) / 60;
            o.AppendLine($"| {day.Number} | {r.Count} | {A(x => x.Deaths):0.0} | {A(x => x.PointsStart):0.0} | {A(x => x.PointsEarned):0.0} | {A(x => x.PointsStart + x.PointsEarned - x.PointsEnd):0.0} | {A(x => x.PointsEnd):0.0} | {A(x => x.SeedsBought):0.0} | {A(x => x.LampsBought):0.0} | {A(x => x.BudsMade):0.0} | {A(x => x.BudGiven):0.0} | {A(x => x.BudsToSeeds):0.0} | {A(x => x.Moves):0.0} | {A(x => x.Swaps):0.0} | {r.Average(x => x.Effective / (x.Seconds / 60)):0.0} | {r.Average(x => x.Hands / (x.Seconds / 60)):0.0} |");
        }
        o.AppendLine();
        o.AppendLine("花苞送给了谁（第 6 天起，四种打法合计次数）：");
        o.AppendLine();
        foreach (var day in days.Where(d => d.Number >= 6))
        {
            var r = BotStyle.All.Where(s => !s.Park).SelectMany(s => Of(all[s], day.Number)).ToList();
            var to = new Dictionary<string, int>();
            foreach (var x in r) foreach (var (k, v) in x.BudTo) to[k] = to.GetValueOrDefault(k) + v;
            if (to.Count > 0) o.AppendLine($"- 第 {day.Number} 天：" + string.Join("，", to.OrderByDescending(p => p.Value).Select(p => $"{Name(p.Key)} {p.Value}")));
        }
        o.AppendLine();

        o.AppendLine("## 3. 破顶 / 缠灯日的场上（迭代 12）");
        o.AppendLine();
        o.AppendLine("每种打法：完成时刻中位；当天死亡 0 株的局占比；当天死亡 平均 / 最多；结束时蔫着的、在暗处的株数（平均）；生机 开局 → 结束（中位）；任务点（平均，拿到的局 / 局数）。");
        o.AppendLine();
        foreach (var day in days.Where(Timed))
        {
            o.AppendLine($"- 第 {day.Number} 天：");
            foreach (var style in BotStyle.All.Where(s => !s.Park))
            {
                var r = Of(all[style], day.Number).Where(x => x.Won).ToList();
                if (r.Count == 0) continue;
                double Med(Func<DayStat, double> f) { var v = r.Select(f).OrderBy(x => x).ToList(); return v[v.Count / 2]; }
                o.AppendLine($"  - {style.Name}：{Med(x => x.Seconds):0} 秒；0 死 {r.Count(x => x.DeathsIn == 0)}/{r.Count}；死 {r.Average(x => x.DeathsIn):0.0} / {r.Max(x => x.DeathsIn)}；蔫 {r.Average(x => x.WiltedAtEnd):0.0}，暗处 {r.Average(x => x.DarkAtEnd):0.0}；生机 {Med(x => x.VitalityStart):0} → {Med(x => x.Vitality):0}；任务点 {r.Average(x => x.TaskPoints):0.0}（{r.Count(x => x.TaskPoints > 0)}/{r.Count}）");
            }
            // 最终版: the field's vitality at the break (won games, four styles together), lowest first — to set 「破顶时生机不低于 X」.
            var all4 = BotStyle.All.Where(s => !s.Park).SelectMany(s => Of(all[s], day.Number)).Where(x => x.Won).ToList();
            if (all4.Count > 0)
            {
                o.AppendLine($"  - 四种合起来 {all4.Count} 局，结束时生机从低到高：" + string.Join(" ", all4.Select(x => x.Vitality).OrderBy(x => x).Select(v => v.ToString("0"))));
                o.AppendLine($"  - 同上，0 死的局 {all4.Count(x => x.DeathsIn == 0)}/{all4.Count}；任务点 > 0 的局 {all4.Count(x => x.TaskPoints > 0)}/{all4.Count}");
            }
        }
        o.AppendLine();
        o.AppendLine("## 4. 输掉的局");
        o.AppendLine();
        foreach (var style in BotStyle.All)
            for (int k = 0; k < all[style].Count; k++)
            {
                var last = all[style][k].LastOrDefault();
                if (last == null || last.Won) continue;
                if (style.Park && last.Day == 2) continue;
                o.AppendLine($"- {style.Name} #{k + 1} 第 {last.Day} 天：生机 {last.Vitality:0}；{last.Why}");
            }
        var parked = all[BotStyle.Parked].Select(g => g.FirstOrDefault(r => r.Day == 2)).Where(r => r != null).ToList();
        o.AppendLine($"- 停灯第 2 天：{parked.Count(r => !r!.Won)}/{parked.Count} 局输（生机 {string.Join("、", parked.Select(r => r!.Vitality.ToString("0")).Distinct())}，目标 {days[1].TargetVitality:0}）");
        return o.ToString();
    }

    private static string Name(string id) => id switch
    {
        SpeciesIds.Pansy => "三色堇", SpeciesIds.Bamboo => "窜天竹", SpeciesIds.Lantern => "灯笼草", SpeciesIds.Fern => "折光蕨",
        SpeciesIds.Bodhi => "菩提藤", SpeciesIds.Sun => "阳光花", _ => id
    };

    private static bool Timed(LevelDefinition day) => day.Unlimited || day.Goal.All.Any(c => c.Type == Conditions.BreakPane);

    private static List<DayStat> Of(List<List<DayStat>> games, int day) =>
        games.Select(g => g.FirstOrDefault(r => r.Day == day)).Where(r => r != null).Select(r => r!).ToList();
}
