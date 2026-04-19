using System;
using System.Globalization;
using nbod3d.App.Core;
using nbod3d.App.ViewModels;

namespace nbod3d.App.Models;

public sealed class BodyEditorModel : ViewModelBase
{
    private Guid _id = Guid.NewGuid();
    private String _name = "Body";
    private String _colorHex = "#67D6C3";
    private String _massText = "120";
    private String _radiusText = "14";
    private String _positionXText = "0";
    private String _positionYText = "0";
    private String _positionZText = "0";
    private String _velocityXText = "0";
    private String _velocityYText = "0";
    private String _velocityZText = "0";

    public Guid Id
    {
        get
        {
            return _id;
        }
        set
        {
            SetProperty(ref _id, value);
        }
    }

    public String Name
    {
        get
        {
            return _name;
        }
        set
        {
            SetProperty(ref _name, value);
        }
    }

    public String ColorHex
    {
        get
        {
            return _colorHex;
        }
        set
        {
            SetProperty(ref _colorHex, value);
        }
    }

    public String MassText
    {
        get
        {
            return _massText;
        }
        set
        {
            SetProperty(ref _massText, value);
        }
    }

    public String RadiusText
    {
        get
        {
            return _radiusText;
        }
        set
        {
            SetProperty(ref _radiusText, value);
        }
    }

    public String PositionXText
    {
        get
        {
            return _positionXText;
        }
        set
        {
            SetProperty(ref _positionXText, value);
        }
    }

    public String PositionYText
    {
        get
        {
            return _positionYText;
        }
        set
        {
            SetProperty(ref _positionYText, value);
        }
    }

    public String PositionZText
    {
        get
        {
            return _positionZText;
        }
        set
        {
            SetProperty(ref _positionZText, value);
        }
    }

    public String VelocityXText
    {
        get
        {
            return _velocityXText;
        }
        set
        {
            SetProperty(ref _velocityXText, value);
        }
    }

    public String VelocityYText
    {
        get
        {
            return _velocityYText;
        }
        set
        {
            SetProperty(ref _velocityYText, value);
        }
    }

    public String VelocityZText
    {
        get
        {
            return _velocityZText;
        }
        set
        {
            SetProperty(ref _velocityZText, value);
        }
    }

    public BodyDefinition ToDefinition()
    {
        BodyDefinition definition = new BodyDefinition();
        definition.Id = Id == Guid.Empty ? Guid.NewGuid() : Id;
        definition.Name = String.IsNullOrWhiteSpace(Name) ? "Body" : Name.Trim();
        definition.ColorHex = String.IsNullOrWhiteSpace(ColorHex) ? "#67D6C3" : ColorHex.Trim();
        definition.Mass = Math.Max(ParseDouble(MassText, 120.0), 0.001);
        definition.Radius = Math.Max(ParseDouble(RadiusText, 14.0), 0.25);
        definition.Position = new Vector3Ex(
            ParseDouble(PositionXText, 0.0),
            ParseDouble(PositionYText, 0.0),
            ParseDouble(PositionZText, 0.0));
        definition.Velocity = new Vector3Ex(
            ParseDouble(VelocityXText, 0.0),
            ParseDouble(VelocityYText, 0.0),
            ParseDouble(VelocityZText, 0.0));
        return definition;
    }

    public BodyEditorModel Clone()
    {
        BodyEditorModel model = new BodyEditorModel();
        model.Id = Id;
        model.Name = Name;
        model.ColorHex = ColorHex;
        model.MassText = MassText;
        model.RadiusText = RadiusText;
        model.PositionXText = PositionXText;
        model.PositionYText = PositionYText;
        model.PositionZText = PositionZText;
        model.VelocityXText = VelocityXText;
        model.VelocityYText = VelocityYText;
        model.VelocityZText = VelocityZText;
        return model;
    }

    public static BodyEditorModel CreateDefault()
    {
        return FromDefinition(new BodyDefinition());
    }

    public static BodyEditorModel FromDefinition(BodyDefinition definition)
    {
        BodyEditorModel model = new BodyEditorModel();
        model.Id = definition.Id;
        model.Name = definition.Name;
        model.ColorHex = definition.ColorHex;
        model.MassText = FormatDouble(definition.Mass);
        model.RadiusText = FormatDouble(definition.Radius);
        model.PositionXText = FormatDouble(definition.Position.X);
        model.PositionYText = FormatDouble(definition.Position.Y);
        model.PositionZText = FormatDouble(definition.Position.Z);
        model.VelocityXText = FormatDouble(definition.Velocity.X);
        model.VelocityYText = FormatDouble(definition.Velocity.Y);
        model.VelocityZText = FormatDouble(definition.Velocity.Z);
        return model;
    }

    public static BodyEditorModel FromSnapshot(BodySnapshot snapshot)
    {
        return FromDefinition(new BodyDefinition
        {
            Id = snapshot.Id,
            Name = snapshot.Name,
            ColorHex = snapshot.ColorHex,
            Mass = snapshot.Mass,
            Radius = snapshot.Radius,
            Position = snapshot.Position,
            Velocity = snapshot.Velocity
        });
    }

    private static Double ParseDouble(String value, Double fallback)
    {
        if (Double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out Double parsed))
        {
            return parsed;
        }

        return fallback;
    }

    private static String FormatDouble(Double value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
