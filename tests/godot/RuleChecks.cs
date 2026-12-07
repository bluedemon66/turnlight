using System;
using Godot;

/// <summary>
/// Runs the rule checks of tests/domain inside Godot (tests/rule_checks.gd). The stand-alone test
/// program (dotnet run --project tests/domain) is the usual way; this one exists because Windows
/// Smart App Control blocks freshly built test programs on some machines, while Godot loads the
/// project assembly. Compiled into OneBeam only in the Debug configuration (OneBeam.csproj).
/// </summary>
public partial class RuleChecks : Node
{
    public int RunAll(string dataDir)
    {
        TestData.Dir = dataDir;
        try
        {
            LevelChecks.Run();
            StandardLevelChecks.Run();
            CampaignChecks.Run();
            Console.WriteLine("PASS rule checks (in Godot)");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    /// <summary>迭代 11：12 天的节奏和难度统计（tests/iterate11_stats.gd）。</summary>
    public int RunStats(string dataDir)
    {
        TestData.Dir = dataDir;
        var loaded = StandardLevelChecks.Load();
        CampaignStats.Run(loaded.Rules, loaded.Campaign, loaded.Days, loaded.GridSize);
        return 0;
    }
}
