using System.Numerics;
using System.Runtime.InteropServices;

namespace nbod3d.App.Graphics;

[StructLayout(LayoutKind.Sequential)]
internal struct SceneVertex
{
    public SceneVertex(Vector3 position, Vector4 color)
    {
        Position = position;
        Color = color;
    }

    public Vector3 Position;

    public Vector4 Color;
}
