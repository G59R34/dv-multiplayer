using Multiplayer.Components.Networking.World;
using Multiplayer.Networking.Data.Train;
using System.Collections;
using UnityEngine;

namespace Multiplayer.Components.Networking.Train;

public class NetworkedBogie : TickedQueue<BogieData>
{
    private const int MAX_FRAMES = 60;
    public Bogie Bogie { get; private set; }
    private Rigidbody rb;

    private BogieData targetSnapshot;
    private bool hasTarget;
    private double displayedSpan;
    private ushort displayedTrackNetId;
    private bool hasDisplayedSpan;

    protected override void OnEnable()
    {
        StartCoroutine(WaitForBogie());
    }

    protected IEnumerator WaitForBogie()
    {
        int counter = 0;

        while (Bogie == null || rb == null && counter < MAX_FRAMES)
        {
            if (Bogie == null)
                Bogie = GetComponent<Bogie>();

            if (rb == null)
                rb = GetComponent<Rigidbody>();

            if (rb == null || Bogie == null)
            {
                counter++;
                yield return new WaitForEndOfFrame();
            }
        }

        base.OnEnable();

        if (Bogie == null)
        {
            Multiplayer.LogError($"{gameObject.name} ({Bogie?.Car?.ID}): {nameof(NetworkedBogie)} requires a {nameof(Bogie)} component on the same GameObject! Waited {counter} iterations");
        }

        if (rb == null)
        {
            Multiplayer.LogError($"{gameObject.name} ({Bogie?.Car?.ID}): {nameof(NetworkedBogie)} requires a {nameof(rb)} component on the same GameObject! Waited {counter} iterations");
        }
    }

    protected override void Process(BogieData snapshot, uint snapshotTick)
    {
        targetSnapshot = snapshot;
        hasTarget = true;

        bool trackChanged = snapshot.IncludesTrackData && snapshot.TrackNetId != displayedTrackNetId;
        if (!TrainMovementSmoothing.Enabled || trackChanged || snapshot.HasDerailed)
        {
            if (!hasDisplayedSpan)
            {
                displayedSpan = snapshot.PositionAlongTrack;
                displayedTrackNetId = snapshot.TrackNetId;
                hasDisplayedSpan = true;
            }

            ApplySnapshot(snapshot, snapshot.PositionAlongTrack, snapshotTick);
        }
    }

    private void FixedUpdate()
    {
        if (!hasTarget || Bogie == null || rb == null || !TrainMovementSmoothing.Enabled)
            return;

        if (targetSnapshot.HasDerailed)
            return;

        double span = TrainMovementSmoothing.SmoothSpan(displayedSpan, targetSnapshot.PositionAlongTrack, Time.fixedDeltaTime);
        ApplySnapshot(targetSnapshot, span, 0);
    }

    public override void Clear()
    {
        base.Clear();
        hasTarget = false;
        hasDisplayedSpan = false;
    }

    private void ApplySnapshot(BogieData snapshot, double span, uint snapshotTick)
    {
        if (Bogie == null || rb == null || Bogie.HasDerailed)
            return;

        if (snapshot.HasDerailed)
        {
            Bogie.Derail();
            return;
        }

        if (snapshot.IncludesTrackData)
        {
            if (!NetworkedRailTrack.TryGet(snapshot.TrackNetId, out NetworkedRailTrack track))
            {
                Multiplayer.LogWarning($"NetworkedBogie.Process({identifier}) Failed to find track {snapshot.TrackNetId} for bogie: {Bogie.Car.ID}");
                return;
            }

            if (Bogie.track != track.RailTrack)
                Bogie.SetTrack(track.RailTrack, span, snapshot.TrackDirection);
            else
                Bogie.traveller.MoveToSpan(span);
        }
        else if (Bogie.track)
        {
            Bogie.traveller.MoveToSpan(span);
        }
        else
        {
            Multiplayer.LogWarning($"NetworkedBogie.Process({identifier}) No track for current bogie for bogie: {Bogie?.Car?.ID}, unable to move position!");
            return;
        }

        displayedSpan = span;
        displayedTrackNetId = snapshot.TrackNetId;
        hasDisplayedSpan = true;

        if (snapshotTick > 0)
        {
            int physicsSteps = Mathf.FloorToInt((NetworkLifecycle.Instance.Tick - (float)snapshotTick) / NetworkLifecycle.TICK_RATE / Time.fixedDeltaTime) + 1;
            for (int i = 0; i < physicsSteps; i++)
            {
                float localSpeed = transform.InverseTransformDirection(rb.velocity).z;
                Bogie.UpdatePointSetTraveller(localSpeed);
            }
        }
        else
        {
            float localSpeed = transform.InverseTransformDirection(rb.velocity).z;
            Bogie.UpdatePointSetTraveller(localSpeed);
        }
    }
}
