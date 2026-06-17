using UnityEngine;

namespace Multiplayer.Components.Networking.Train;

public class TrainSpeedQueue : TickedQueue<float>
{
    private TrainCar trainCar;
    private float targetSpeed;
    private float displayedSpeed;
    private float speedSmoothVelocity;
    private bool hasTarget;
    private bool hasDisplayedSpeed;

    protected override void OnEnable()
    {
        trainCar = GetComponent<TrainCar>();
        if (trainCar == null)
        {
            Multiplayer.LogError($"{gameObject.name}: {nameof(TrainSpeedQueue)} requires a {nameof(TrainCar)} component on the same GameObject!");
            return;
        }

        base.OnEnable();
    }

    protected override void Process(float snapshot, uint snapshotTick)
    {
        targetSpeed = snapshot;
        hasTarget = true;

        if (!hasDisplayedSpeed)
        {
            displayedSpeed = snapshot;
            hasDisplayedSpeed = true;
        }

        if (!TrainMovementSmoothing.Enabled)
            ApplySpeed(snapshot);
    }

    private void FixedUpdate()
    {
        if (!hasTarget || trainCar == null || !TrainMovementSmoothing.Enabled)
            return;

        displayedSpeed = Mathf.SmoothDamp(
            displayedSpeed,
            targetSpeed,
            ref speedSmoothVelocity,
            1f / TrainMovementSmoothing.Strength,
            Mathf.Infinity,
            Time.fixedDeltaTime);

        ApplySpeed(displayedSpeed);
    }

    public override void Clear()
    {
        base.Clear();
        hasTarget = false;
        hasDisplayedSpeed = false;
        displayedSpeed = 0f;
        speedSmoothVelocity = 0f;
    }

    private void ApplySpeed(float speed)
    {
        trainCar.rb.velocity = trainCar.transform.forward * speed;

        if (trainCar.Bogies == null)
            return;

        foreach (Bogie bogey in trainCar.Bogies)
        {
            if (bogey != null && !bogey.HasDerailed)
                bogey.rb.velocity = bogey.transform.forward * speed;
        }
    }
}
