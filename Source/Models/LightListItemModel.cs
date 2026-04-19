using System;
using System.Globalization;
using nbod3d.App.Core;

namespace nbod3d.App.Models;

public sealed class LightListItemModel
{
    public LightListItemModel(LightSnapshot snapshot)
    {
        Id = snapshot.Id;
        Name = snapshot.Name;
        ColorHex = snapshot.ColorHex;
        RadiusText = snapshot.Radius.ToString("0.#", CultureInfo.InvariantCulture);
        RayCountText = snapshot.RayCount.ToString(CultureInfo.InvariantCulture);
        PositionText = snapshot.Position.ToString();
    }

    public Guid Id { get; }

    public String Name { get; }

    public String ColorHex { get; }

    public String RadiusText { get; }

    public String RayCountText { get; }

    public String PositionText { get; }
}
