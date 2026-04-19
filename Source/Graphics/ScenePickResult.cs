using System;
using nbod3d.App.Core;

namespace nbod3d.App.Graphics;

public enum ScenePickKind
{
    None,
    Body,
    Light
}

public readonly record struct ScenePickResult(ScenePickKind Kind, Guid? BodyId, Guid? LightId, Vector3Ex Position);
