using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace OneBeam.Levels.Domain;

public sealed record AuxiliaryLamp(Vector2 Position, Vector2 Target);

public sealed partial class LevelSimulation
{
    private readonly List<AuxiliaryLamp> _auxiliary = new();
    public IReadOnlyList<AuxiliaryLamp> Auxiliary => _auxiliary;
    public LampOffer? NextLampOffer => _auxiliary.Count < Campaign.AuxiliaryOffers.Length && Level.LampControl
        ? Campaign.AuxiliaryOffers[_auxiliary.Count] : null;
    public bool TryBuyLamp()
    {
        if (Status != LevelRunStatus.Playing || NextLampOffer is not { } offer || Level.Number < offer.Day || RewardPoints < offer.Price) return false;
        RewardPoints -= offer.Price;
        var center = new Vector2(GridSize / 2, GridSize / 2);
        _auxiliary.Add(new(center, center));
        Changed();
        return true;
    }

    public bool MoveLampBy(int lamp, int dx, int dy)
    {
        if (!Level.LampControl) { _events.Add(new(LevelEventKind.LampStuck)); return false; }
        if (Status != LevelRunStatus.Playing || lamp < 0 || lamp > _auxiliary.Count) return false;
        var origin = lamp == 0 ? _mainTarget : _auxiliary[lamp - 1].Target;
        var (x,y) = ((int)origin.X + dx, (int)origin.Y + dy);
        if (lamp == 0) (x,y) = ClampAnchor(x,y,Direction);
        else { int m = Campaign.LampMargin; x = Math.Clamp(x,-m,GridSize-1+m); y = Math.Clamp(y,-m,GridSize-1+m); }
        var target = new Vector2(x,y);
        if (origin == target) return false;
        if (lamp == 0) _mainTarget = target;
        else _auxiliary[lamp-1] = _auxiliary[lamp-1] with { Target = target };
        return true;
    }

    private void AdvanceAuxiliary(double seconds)
    {
        for (int i = 0; i < _auxiliary.Count; i++)
        {
            var lamp = _auxiliary[i];
            var delta = lamp.Target - lamp.Position;
            float distance = Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y));
            if (distance == 0) continue;
            float travel = (float)(seconds / Rules.MoveSecondsPerSlot);
            _auxiliary[i] = lamp with { Position = travel >= distance ? lamp.Target : lamp.Position + delta * (travel / distance) };
        }
    }

    public bool LampCovers(int cell) => InBeam(cell, _lampX, _lampY) || AuxiliaryCovers(cell);
    public bool AuxiliaryCovers(int cell) => _auxiliary.Any(lamp =>
        Vector2.DistanceSquared(lamp.Position, new Vector2(cell % GridSize, cell / GridSize)) <= .25f);

    private void ArrangeFixedLamps()
    {
        if (Level.LampControl || Level.LampOver == null) return;
        // Freeze at the actual end-of-day position, even during a move or outside the grid.
        for (int i = 0; i < _auxiliary.Count; i++)
            _auxiliary[i] = _auxiliary[i] with { Target = _auxiliary[i].Position };
        int sun = NewestOf(Level.LampOver);
        if (sun < 0) return;
        int x = sun % GridSize, y = sun / GridSize;
        _mainTarget = new Vector2(x, y);
        (_lampX, _lampY) = (x, y);
        Direction = CardinalDirections.FirstOrDefault(d => Ray(sun, d, 1).Any(), BeamDirection.East);
    }
}
