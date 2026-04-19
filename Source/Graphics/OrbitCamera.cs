using System;
using System.Numerics;

namespace nbod3d.App.Graphics;

public sealed class OrbitCamera
{
    private Double _yaw;
    private Double _pitch;
    private Vector3 _position;

    public OrbitCamera()
    {
        _yaw = 0.78;
        _pitch = -0.38;
        _position = new Vector3(-260.0f, 160.0f, -420.0f);
        FieldOfView = Math.PI / 4.0;
        NearPlane = 0.1;
        FarPlane = 50000.0;
    }

    public Double FieldOfView { get; set; }

    public Double NearPlane { get; set; }

    public Double FarPlane { get; set; }

    public Vector3 Target
    {
        get
        {
            return _position + (Forward * 100.0f);
        }
    }

    public Double Distance
    {
        get
        {
            return 0.0;
        }
    }

    public Vector3 Position
    {
        get
        {
            return _position;
        }
    }

    public Vector3 Forward
    {
        get
        {
            Single cosinePitch = (Single)Math.Cos(_pitch);
            return Vector3.Normalize(new Vector3(
                cosinePitch * (Single)Math.Sin(_yaw),
                (Single)Math.Sin(_pitch),
                cosinePitch * (Single)Math.Cos(_yaw)));
        }
    }

    public Vector3 Right
    {
        get
        {
            Vector3 right = Vector3.Cross(Vector3.UnitY, Forward);
            if (right.LengthSquared() < 0.0001f)
            {
                return Vector3.UnitX;
            }

            return Vector3.Normalize(right);
        }
    }

    public Vector3 Up
    {
        get
        {
            Vector3 up = Vector3.Cross(Forward, Right);
            if (up.LengthSquared() < 0.0001f)
            {
                return Vector3.UnitY;
            }

            return Vector3.Normalize(up);
        }
    }

    public void Orbit(Double yawDelta, Double pitchDelta)
    {
        _yaw += yawDelta;
        _pitch = Math.Clamp(_pitch + pitchDelta, -1.52, 1.52);
    }

    public void Pan(Double horizontalDelta, Double verticalDelta)
    {
        Double scale = 0.48;
        _position += (-Right * (Single)(horizontalDelta * scale)) + (Up * (Single)(verticalDelta * scale));
    }

    public void Zoom(Double delta)
    {
        Double scale = 22.0;
        _position += Forward * (Single)(delta * scale);
    }

    public void Focus(Vector3 target, Double distance)
    {
        Focus(target, distance, 0.78, -0.38);
    }

    public void Focus(Vector3 target, Double distance, Double yaw, Double pitch)
    {
        _yaw = yaw;
        _pitch = Math.Clamp(pitch, -1.52, 1.52);
        Double clampedDistance = Math.Clamp(distance, 8.0, 50000.0);
        _position = target - (Forward * (Single)clampedDistance);
    }

    public void MoveRelative(Double rightAmount, Double upAmount, Double forwardAmount)
    {
        Double scale = 6.0;
        _position += (Right * (Single)(rightAmount * scale))
            + (Up * (Single)(upAmount * scale))
            + (Forward * (Single)(forwardAmount * scale));
    }

    public Matrix4x4 CreateViewMatrix()
    {
        return Matrix4x4.CreateLookAt(_position, _position + Forward, Up);
    }

    public Matrix4x4 CreateProjectionMatrix(Single width, Single height)
    {
        Single aspectRatio = Math.Max(width / Math.Max(height, 1.0f), 0.1f);
        return Matrix4x4.CreatePerspectiveFieldOfView((Single)FieldOfView, aspectRatio, (Single)NearPlane, (Single)FarPlane);
    }

    public Ray3 CreateRay(Single width, Single height, Vector2 screenPoint)
    {
        Matrix4x4 view = CreateViewMatrix();
        Matrix4x4 projection = CreateProjectionMatrix(width, height);
        Matrix4x4 viewProjection = view * projection;
        Matrix4x4.Invert(viewProjection, out Matrix4x4 inverseViewProjection);
        Single normalizedX = ((screenPoint.X / Math.Max(width, 1.0f)) * 2.0f) - 1.0f;
        Single normalizedY = 1.0f - ((screenPoint.Y / Math.Max(height, 1.0f)) * 2.0f);
        Vector4 nearClip = new Vector4(normalizedX, normalizedY, 0.0f, 1.0f);
        Vector4 farClip = new Vector4(normalizedX, normalizedY, 1.0f, 1.0f);
        Vector4 nearWorld4 = Vector4.Transform(nearClip, inverseViewProjection);
        Vector4 farWorld4 = Vector4.Transform(farClip, inverseViewProjection);
        Vector3 nearWorld = new Vector3(nearWorld4.X, nearWorld4.Y, nearWorld4.Z) / nearWorld4.W;
        Vector3 farWorld = new Vector3(farWorld4.X, farWorld4.Y, farWorld4.Z) / farWorld4.W;
        Vector3 direction = Vector3.Normalize(farWorld - nearWorld);
        return new Ray3(nearWorld, direction);
    }
}

public readonly record struct Ray3(Vector3 Origin, Vector3 Direction);
