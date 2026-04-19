using System;
using System.Collections.Generic;

namespace nbod3d.App.Core;

internal sealed class SimulatedBody
{
    private readonly List<Vector3Ex> _trail = new List<Vector3Ex>();

    public SimulatedBody(BodyDefinition definition)
    {
        ApplyDefinition(definition, true);
    }

    public Guid Id { get; private set; }

    public String Name { get; set; } = String.Empty;

    public String ColorHex { get; set; } = "#67D6C3";

    public Double Mass { get; set; }

    public Double Radius { get; set; }

    public Vector3Ex Position { get; set; }

    public Vector3Ex Velocity { get; set; }

    public IReadOnlyList<Vector3Ex> Trail
    {
        get
        {
            return _trail;
        }
    }

    public void ApplyDefinition(BodyDefinition definition, Boolean resetTrail)
    {
        Id = definition.Id == Guid.Empty ? Guid.NewGuid() : definition.Id;
        Name = String.IsNullOrWhiteSpace(definition.Name) ? "Body" : definition.Name.Trim();
        ColorHex = String.IsNullOrWhiteSpace(definition.ColorHex) ? "#67D6C3" : definition.ColorHex.Trim();
        Mass = Math.Max(definition.Mass, 0.000001);
        Radius = Math.Max(definition.Radius, 0.25);
        Position = definition.Position;
        Velocity = definition.Velocity;

        if (resetTrail || _trail.Count == 0)
        {
            _trail.Clear();
        }

        _trail.Add(Position);
    }

    public void AppendTrail(Int32 maxTrailPoints)
    {
        _trail.Add(Position);
        Int32 overflow = _trail.Count - maxTrailPoints;
        if (overflow > 0)
        {
            _trail.RemoveRange(0, overflow);
        }
    }

    public void MergeTrail(IEnumerable<Vector3Ex> otherTrail, Int32 maxTrailPoints)
    {
        _trail.AddRange(otherTrail);
        _trail.Add(Position);
        Int32 overflow = _trail.Count - maxTrailPoints;
        if (overflow > 0)
        {
            _trail.RemoveRange(0, overflow);
        }
    }

    public Vector3Ex[] SnapshotTrail()
    {
        return _trail.ToArray();
    }
}
