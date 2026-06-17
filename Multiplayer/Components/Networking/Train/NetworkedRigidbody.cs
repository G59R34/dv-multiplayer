using Multiplayer.Networking.Data.Train;
using System;
using System.Collections;
using UnityEngine;

namespace Multiplayer.Components.Networking.Train;

public class NetworkedRigidbody : TickedQueue<RigidbodySnapshot>
{
    private const int MAX_FRAMES = 60;
    private Rigidbody rigidbody;

    private RigidbodySnapshot targetSnapshot;
    private bool hasTarget;
    private Vector3 displayedPosition;
    private Vector3 displayedVelocity;
    private bool hasDisplayedState;

    protected override void OnEnable()
    {
        StartCoroutine(WaitForRB());
    }

    protected IEnumerator WaitForRB()
    {
        int counter = 0;

        while (rigidbody == null && counter < MAX_FRAMES)
        {
            rigidbody = GetComponent<Rigidbody>();
            if (rigidbody == null)
            {
                counter++;
                yield return new WaitForEndOfFrame();
            }
        }

        base.OnEnable();

        if (rigidbody == null)
        {
            gameObject.TryGetComponent(out TrainCar car);

            Multiplayer.LogError($"{gameObject.name} ({car?.ID}): {nameof(NetworkedRigidbody)} requires a {nameof(Rigidbody)} component on the same GameObject! Waited {counter} iterations");
        }
    }

    protected override void Process(RigidbodySnapshot snapshot, uint snapshotTick)
    {
        if (snapshot == null)
        {
            Multiplayer.LogError($"NetworkedRigidBody.Process() Snapshot NULL!");
            return;
        }

        targetSnapshot = snapshot;
        hasTarget = true;

        if (!TrainMovementSmoothing.Enabled)
            ApplySnapshot(snapshot, 1f);
    }

    private void FixedUpdate()
    {
        if (!hasTarget || rigidbody == null || !TrainMovementSmoothing.Enabled)
            return;

        float factor = TrainMovementSmoothing.SmoothingFactor(Time.fixedDeltaTime);
        ApplySnapshot(targetSnapshot, factor);
    }

    public override void Clear()
    {
        base.Clear();
        hasTarget = false;
        hasDisplayedState = false;
    }

    private void ApplySnapshot(RigidbodySnapshot snapshot, float factor)
    {
        if (rigidbody == null)
            return;

        try
        {
            RigidbodySnapshot.IncludedData flags = (RigidbodySnapshot.IncludedData)snapshot.IncludedDataFlags;
            Vector3 worldPosition = snapshot.Position + WorldMover.currentMove;

            if (flags.HasFlag(RigidbodySnapshot.IncludedData.Position))
            {
                if (!hasDisplayedState)
                    displayedPosition = worldPosition;
                else
                    displayedPosition = Vector3.Lerp(displayedPosition, worldPosition, factor);

                rigidbody.MovePosition(displayedPosition);
            }

            if (flags.HasFlag(RigidbodySnapshot.IncludedData.Rotation))
                rigidbody.MoveRotation(snapshot.Rotation);

            if (flags.HasFlag(RigidbodySnapshot.IncludedData.Velocity))
            {
                if (!hasDisplayedState)
                    displayedVelocity = snapshot.Velocity;
                else
                    displayedVelocity = Vector3.Lerp(displayedVelocity, snapshot.Velocity, factor);

                rigidbody.velocity = displayedVelocity;
            }

            if (flags.HasFlag(RigidbodySnapshot.IncludedData.AngularVelocity))
                rigidbody.angularVelocity = snapshot.AngularVelocity;

            hasDisplayedState = true;
        }
        catch (Exception ex)
        {
            Multiplayer.LogError($"NetworkedRigidBody.ApplySnapshot() {ex.Message}\r\n {ex.StackTrace}");
        }
    }
}
