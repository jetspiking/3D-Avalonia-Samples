using System;

namespace nbod3d.App.Core;

internal sealed class SimulatedLight
{
    public SimulatedLight(LightDefinition definition)
    {
        ApplyDefinition(definition);
    }

    public Guid Id { get; private set; }

    public String Name { get; set; } = String.Empty;

    public String ColorHex { get; set; } = "#FFF0A6";

    public Double Radius { get; set; }

    public Vector3Ex Position { get; set; }

    public Int32 RayCount { get; set; }

    public void ApplyDefinition(LightDefinition definition)
    {
        Id = definition.Id == Guid.Empty ? Guid.NewGuid() : definition.Id;
        Name = String.IsNullOrWhiteSpace(definition.Name) ? "Light" : definition.Name.Trim();
        ColorHex = String.IsNullOrWhiteSpace(definition.ColorHex) ? "#FFF0A6" : definition.ColorHex.Trim();
        Radius = Math.Max(definition.Radius, 2.0);
        Position = definition.Position;
        RayCount = Math.Clamp(definition.RayCount, 12, 320);
    }
}
