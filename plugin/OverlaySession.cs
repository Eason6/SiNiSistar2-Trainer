using System;
using System.Diagnostics;
using Sanctum.Status;

namespace Sanctum.Game
{
    // A stopped or disconnected desktop client must never leave a game paused.
    internal sealed class OverlaySession
    {
        internal const int LeaseMs = 5500;
        readonly Action close;
        readonly Stopwatch age = new Stopwatch();
        string owner = "";
        bool returning;
        string returnReason = "";
        int sequence;
        string action = "";
        internal bool Enabled
        {
            get
            {
                return owner.Length != 0 && !returning;
            }
        }

        internal bool AutoPause = true;
        internal int Flags { get; private set; }

        internal bool WaitingForAction
        {
            get
            {
                return action.Length != 0;
            }
        }

        internal OverlaySession(Action close)
        {
            this.close = close;
        }

        internal void Tick()
        {
            if (owner.Length != 0 && age.ElapsedMilliseconds >= LeaseMs)
                Stop();
        }

        internal void Stop()
        {
            owner = "";
            returning = false;
            returnReason = "";
            action = "";
            age.Reset();
            close();
        }

        internal void ReturnToDesktop(string reason = "")
        {
            returning = true;
            returnReason = reason;
            action = "";
            close();
        }

        internal void Queue(string value)
        {
            if (!Enabled || WaitingForAction)
                return;
            sequence++;
            action = value;
        }

        internal string Pulse(string[] p, bool expanded, bool paused)
        {
            Guid token;
            int flags, ack;
            if (p.Length != 7 || !Guid.TryParseExact(p[2], "N", out token) || (p[3] != "ON" && p[3] != "PING" && p[3] != "OFF") || (p[4] != "1" && p[4] != "0") || !int.TryParse(p[5], out flags) || flags < 0 || flags > 31 || !int.TryParse(p[6], out ack) || ack < 0)
                return Reply("INVALID", false, false);
            Tick();
            if (owner.Length != 0 && owner != p[2])
                return Reply("BUSY", false, false);
            if (p[3] == "OFF")
            {
                Stop();
                return Reply("OFF", false, false);
            }

            if (owner.Length == 0 || (returning && p[3] == "ON"))
            {
                if (p[3] != "ON")
                    return Reply("OFF", false, false);
                owner = p[2];
                returning = false;
                AutoPause = p[4] == "1";
                action = "";
            }

            age.Restart();
            Flags = flags;
            if (ack == sequence)
                action = "";
            return Reply(returning ? "RETURN" : "ON", expanded, paused);
        }

        string Reply(string code, bool expanded, bool paused)
        {
            return string.Join("\t", Protocol.Version, "ORB", code, AutoPause ? "1" : "0", expanded ? "1" : "0", paused ? "1" : "0", sequence.ToString(), code == "ON" ? action : code == "RETURN" ? Protocol.Enc(returnReason) : "");
        }
    }
}
