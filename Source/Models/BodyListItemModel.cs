using System;
using System.Globalization;
using nbod3d.App.Core;

namespace nbod3d.App.Models;

public sealed class BodyListItemModel
{
    public BodyListItemModel(BodySnapshot snapshot)
    {
        Id = snapshot.Id;
        Name = snapshot.Name;
        ColorHex = snapshot.ColorHex;
        MassText = snapshot.Mass.ToString("0.#", CultureInfo.InvariantCulture);
        RadiusText = snapshot.Radius.ToString("0.#", CultureInfo.InvariantCulture);
        PositionText = snapshot.Position.ToString();
    }

    public Guid Id { get; }

    public String Name { get; }

    public String ColorHex { get; }

    public String MassText { get; }

    public String RadiusText { get; }

    public String PositionText { get; }
}
