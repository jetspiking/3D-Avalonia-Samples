using System;

namespace nbod3d.App.Core;

public sealed class LightDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public String Name { get; set; } = "Light";

    public String ColorHex { get; set; } = "#FFF0A6";

    public Double Radius { get; set; } = 6.0;

    public Vector3Ex Position { get; set; } = Vector3Ex.Zero;

    public Int32 RayCount { get; set; } = 72;

    public LightDefinition Clone()
    {
        return new LightDefinition
        {
            Id = Id,
            Name = Name,
            ColorHex = ColorHex,
            Radius = Radius,
            Position = Position,
            RayCount = RayCount
        };
    }
}
