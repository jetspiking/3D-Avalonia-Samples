using System;
using System.Globalization;
using nbod3d.App.Core;
using nbod3d.App.ViewModels;

namespace nbod3d.App.Models;

public sealed class LightEditorModel : ViewModelBase
{
    private Guid _id = Guid.NewGuid();
    private String _name = "Light";
    private String _colorHex = "#FFF0A6";
    private String _radiusText = "6";
    private String _positionXText = "0";
    private String _positionYText = "0";
    private String _positionZText = "0";
    private String _rayCountText = "72";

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

    public String RayCountText
    {
        get
        {
            return _rayCountText;
        }
        set
        {
            SetProperty(ref _rayCountText, value);
        }
    }

    public LightDefinition ToDefinition()
    {
        LightDefinition definition = new LightDefinition();
        definition.Id = Id == Guid.Empty ? Guid.NewGuid() : Id;
        definition.Name = String.IsNullOrWhiteSpace(Name) ? "Light" : Name.Trim();
        definition.ColorHex = String.IsNullOrWhiteSpace(ColorHex) ? "#FFF0A6" : ColorHex.Trim();
        definition.Radius = Math.Max(ParseDouble(RadiusText, 6.0), 2.0);
        definition.Position = new Vector3Ex(
            ParseDouble(PositionXText, 0.0),
            ParseDouble(PositionYText, 0.0),
            ParseDouble(PositionZText, 0.0));
        definition.RayCount = Math.Clamp(ParseInt32(RayCountText, 72), 12, 320);
        return definition;
    }

    public LightEditorModel Clone()
    {
        LightEditorModel model = new LightEditorModel();
        model.Id = Id;
        model.Name = Name;
        model.ColorHex = ColorHex;
        model.RadiusText = RadiusText;
        model.PositionXText = PositionXText;
        model.PositionYText = PositionYText;
        model.PositionZText = PositionZText;
        model.RayCountText = RayCountText;
        return model;
    }

    public static LightEditorModel CreateDefault()
    {
        return FromDefinition(new LightDefinition());
    }

    public static LightEditorModel FromDefinition(LightDefinition definition)
    {
        LightEditorModel model = new LightEditorModel();
        model.Id = definition.Id;
        model.Name = definition.Name;
        model.ColorHex = definition.ColorHex;
        model.RadiusText = FormatDouble(definition.Radius);
        model.PositionXText = FormatDouble(definition.Position.X);
        model.PositionYText = FormatDouble(definition.Position.Y);
        model.PositionZText = FormatDouble(definition.Position.Z);
        model.RayCountText = definition.RayCount.ToString(CultureInfo.InvariantCulture);
        return model;
    }

    public static LightEditorModel FromSnapshot(LightSnapshot snapshot)
    {
        return FromDefinition(new LightDefinition
        {
            Id = snapshot.Id,
            Name = snapshot.Name,
            ColorHex = snapshot.ColorHex,
            Radius = snapshot.Radius,
            Position = snapshot.Position,
            RayCount = snapshot.RayCount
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

    private static Int32 ParseInt32(String value, Int32 fallback)
    {
        if (Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out Int32 parsed))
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
