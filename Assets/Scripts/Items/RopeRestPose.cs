using UnityEngine;

/// <summary>绳段在场景里的初始姿态，松手时用来复位。</summary>
public readonly struct RopeRestPose
{
    public readonly Vector3 Position;
    public readonly Quaternion Rotation;
    public readonly Vector3 Scale;

    public RopeRestPose(Transform rope)
    {
        Position = rope.localPosition;
        Rotation = rope.localRotation;
        Scale = rope.localScale;
    }

    public void Restore(Transform rope)
    {
        rope.SetLocalPositionAndRotation(Position, Rotation);
        rope.localScale = Scale;
    }
}
