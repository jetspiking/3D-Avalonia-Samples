using System;

namespace nbod3d.App.Core;

public sealed class BodyDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public String Name { get; set; } = "Body";

    public String ColorHex { get; set; } = "#67D6C3";

    public Double Mass { get; set; } = 120.0;

    public Double Radius { get; set; } = 14.0;

    public Vector3Ex Position { get; set; } = Vector3Ex.Zero;

    public Vector3Ex Velocity { get; set; } = Vector3Ex.Zero;

    public BodyDefinition Clone()
    {
        return new BodyDefinition
        {
            Id = Id,
            Name = Name,
            ColorHex = ColorHex,
            Mass = Mass,
            Radius = Radius,
            Position = Position,
            Velocity = Velocity
        };
    }
}
