using System;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 追加版 (12-07): the seam between the day-7 show and the plants' faces, so neither waits for the other. The show
/// raises these; PlantFaces listens. Asleep() when the show starts (no faces through its first parts), Awaken at
/// "the plants come alive" (eyes open ring by ring from originCell), Speak while a plant talks.
/// </summary>
public static class PlantAwakening
{
    static PlantAwakening() => PlantFaces.Subscribe();

    public static event Action<int, float>? Awakened;
    public static event Action<int, float>? Spoke;
    public static event Action? Slept;

    public static void Awaken(int originCell, float ringSeconds) => Awakened?.Invoke(originCell, ringSeconds);
    public static void Speak(int cell, float seconds) => Spoke?.Invoke(cell, seconds);
    public static void Asleep() => Slept?.Invoke();
}
