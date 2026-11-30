using CollectionGame.Net;
using UnityEngine;

namespace CollectionGame.World
{
    /// <summary>
    /// Going through a door, from pressing E to seeing the other side (docs/protokol.md "Kapılar ve
    /// iç mekanlar"): the request goes out after our last MOVE, walking waits for DOOR_RESULT (at most
    /// 3 s), and an accepted one is shown behind a short blackout. The client never moves itself:
    /// it applies the server's result when the screen is black. Pure, times are passed in.
    /// </summary>
    public sealed class DoorFlow
    {
        public const float AnswerTimeout = 3f; // (Öneri, protocol)
        public const float FadeOutSeconds = 0.15f;
        public const float FadeInSeconds = 0.25f;

        enum State { Idle, Queued, Waiting, FadingOut, FadingIn }

        State state;
        Areas.DoorSide door;
        float sentAt;
        DoorResultMsg accepted;

        /// <summary>Black over the world, 0..1.</summary>
        public float Fade { get; private set; }
        /// <summary>No walking: from the request until the other side shows.</summary>
        public bool Frozen => state == State.Queued || state == State.Waiting || state == State.FadingOut;
        public bool Busy => state != State.Idle;

        /// <summary>E next to a door. False while another one is still under way.</summary>
        public bool Request(Areas.DoorSide side)
        {
            if (state == State.Queued || state == State.Waiting || state == State.FadingOut) return false;
            door = side;
            state = State.Queued;
            Fade = 0f;
            return true;
        }

        /// <summary>
        /// The message to send now, or false. It waits until the server has our last MOVE:
        /// one sent after the door request would arrive from the old side.
        /// </summary>
        public bool TrySend(bool moveSynced, float now, out long op, out DoorMsg message)
        {
            op = 0;
            message = null;
            if (state != State.Queued || !moveSynced) return false;
            state = State.Waiting;
            sentAt = now;
            op = door.Entering ? OpCode.EnterDoor : OpCode.ExitDoor;
            message = new DoorMsg { doorId = door.DoorId };
            return true;
        }

        /// <summary>DOOR_RESULT. A refusal ends the attempt and is returned for the caller to show.</summary>
        public string OnResult(DoorResultMsg result)
        {
            if (result.ok)
            {
                // Even a late answer is applied: the server has already moved us.
                accepted = result;
                state = State.FadingOut;
                return null;
            }
            if (state == State.Waiting) state = State.Idle;
            return result.reason;
        }

        /// <summary>Advances the blackout. Returns the result to apply once, when the screen is black.</summary>
        public DoorResultMsg Tick(float dt, float now)
        {
            switch (state)
            {
                case State.Waiting:
                    if (now - sentAt >= AnswerTimeout) state = State.Idle;
                    return null;
                case State.FadingOut:
                    Fade = Mathf.Min(1f, Fade + dt / FadeOutSeconds);
                    if (Fade < 1f) return null;
                    state = State.FadingIn;
                    var result = accepted;
                    accepted = null;
                    return result;
                case State.FadingIn:
                    Fade = Mathf.Max(0f, Fade - dt / FadeInSeconds);
                    if (Fade <= 0f) state = State.Idle;
                    return null;
                default:
                    return null;
            }
        }

        /// <summary>The server moved us another way (teleport, correction onto a new world): drop the attempt.</summary>
        public void Cancel()
        {
            if (state == State.Queued || state == State.Waiting) state = State.Idle;
        }
    }
}
