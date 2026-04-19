using System;

namespace nbod3d.App.Core;

public readonly struct Vector3Ex : IEquatable<Vector3Ex>
{
    public static readonly Vector3Ex Zero = new Vector3Ex(0.0, 0.0, 0.0);

    public Vector3Ex(Double x, Double y, Double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public Double X { get; }

    public Double Y { get; }

    public Double Z { get; }

    public Double LengthSquared
    {
        get
        {
            return (X * X) + (Y * Y) + (Z * Z);
        }
    }

    public Double Length
    {
        get
        {
            return Math.Sqrt(LengthSquared);
        }
    }

    public Vector3Ex Normalized()
    {
        Double length = Length;
        return length < 1e-9 ? Zero : this / length;
    }

    public static Double Dot(in Vector3Ex left, in Vector3Ex right)
    {
        return (left.X * right.X) + (left.Y * right.Y) + (left.Z * right.Z);
    }

    public static Vector3Ex Cross(in Vector3Ex left, in Vector3Ex right)
    {
        return new Vector3Ex(
            (left.Y * right.Z) - (left.Z * right.Y),
            (left.Z * right.X) - (left.X * right.Z),
            (left.X * right.Y) - (left.Y * right.X));
    }

    public static Vector3Ex Lerp(in Vector3Ex start, in Vector3Ex end, Double amount)
    {
        return start + ((end - start) * amount);
    }

    public static Vector3Ex operator +(Vector3Ex left, Vector3Ex right)
    {
        return new Vector3Ex(left.X + right.X, left.Y + right.Y, left.Z + right.Z);
    }

    public static Vector3Ex operator -(Vector3Ex left, Vector3Ex right)
    {
        return new Vector3Ex(left.X - right.X, left.Y - right.Y, left.Z - right.Z);
    }

    public static Vector3Ex operator -(Vector3Ex value)
    {
        return new Vector3Ex(-value.X, -value.Y, -value.Z);
    }

    public static Vector3Ex operator *(Vector3Ex value, Double scalar)
    {
        return new Vector3Ex(value.X * scalar, value.Y * scalar, value.Z * scalar);
    }

    public static Vector3Ex operator *(Double scalar, Vector3Ex value)
    {
        return value * scalar;
    }

    public static Vector3Ex operator /(Vector3Ex value, Double scalar)
    {
        if (Math.Abs(scalar) < 1e-12)
        {
            return Zero;
        }

        return new Vector3Ex(value.X / scalar, value.Y / scalar, value.Z / scalar);
    }

    public Boolean Equals(Vector3Ex other)
    {
        return X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
    }

    public override Boolean Equals(Object? obj)
    {
        if (obj is Vector3Ex other)
        {
            return Equals(other);
        }

        return false;
    }

    public override Int32 GetHashCode()
    {
        return HashCode.Combine(X, Y, Z);
    }

    public override String ToString()
    {
        return $"({X:F2}, {Y:F2}, {Z:F2})";
    }
}
