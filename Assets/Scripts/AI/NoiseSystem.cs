using System;
using UnityEngine;

public static class NoiseSystem
{
    public static event Action<Vector2, float> OnNoise;

    public static Vector2 LastNoisePosition { get; private set; }
    public static float LastNoiseRadius { get; private set; }
    public static float LastNoiseTime { get; private set; } = -999f;

    public static void Emit(Vector2 position, float radius)
    {
        LastNoisePosition = position;
        LastNoiseRadius = radius;
        LastNoiseTime = Time.time;
        OnNoise?.Invoke(position, radius);
    }
}
