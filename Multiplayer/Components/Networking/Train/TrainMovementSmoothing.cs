using UnityEngine;

namespace Multiplayer.Components.Networking.Train;

internal static class TrainMovementSmoothing
{
    public static bool Enabled => Multiplayer.Settings?.SmoothTrainMovement ?? true;

    public static float Strength => Mathf.Clamp(Multiplayer.Settings?.TrainSmoothingStrength ?? 14f, 1f, 40f);

    public static float SmoothingFactor(float deltaTime) =>
        1f - Mathf.Exp(-Strength * deltaTime);

    public static float SmoothFloat(float current, float target, float deltaTime) =>
        Enabled ? Mathf.Lerp(current, target, SmoothingFactor(deltaTime)) : target;

    public static double SmoothSpan(double current, double target, float deltaTime) =>
        Enabled ? Mathf.Lerp((float)current, (float)target, SmoothingFactor(deltaTime)) : target;
}
