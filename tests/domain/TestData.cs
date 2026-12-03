using System;

/// <summary>Where the rule checks find data/*.json: next to the test program, or the project data folder when run inside Godot.</summary>
internal static class TestData
{
    public static string Dir = AppContext.BaseDirectory;
}
