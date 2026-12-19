using System;

namespace LightWars.Net
{
    /// <summary>
    /// Exponential-backoff reconnection state machine for UDP drops,
    /// app background/foreground transitions, and Wi-Fi/cellular network switches.
    /// </summary>
    public sealed class NetworkReconnectionManager
    {
        public int MaxAttempts { get; set; } = 5;
        public double BaseDelaySec { get; set; } = 0.5;
        public double MaxDelaySec { get; set; } = 8.0;

        public int AttemptCount { get; private set; }
        public bool IsReconnecting { get; private set; }
        public double NextAttemptAtSec { get; private set; }

        public void Reset()
        {
            AttemptCount = 0;
            IsReconnecting = false;
            NextAttemptAtSec = 0;
        }

        public bool BeginReconnect(double nowSec)
        {
            if (AttemptCount >= MaxAttempts)
            {
                IsReconnecting = false;
                return false;
            }

            double delay = Math.Min(MaxDelaySec, BaseDelaySec * Math.Pow(2.0, AttemptCount));
            AttemptCount++;
            IsReconnecting = true;
            NextAttemptAtSec = nowSec + delay;
            return true;
        }

        public bool ShouldAttemptNow(double nowSec)
        {
            if (!IsReconnecting) return false;
            if (nowSec < NextAttemptAtSec) return false;
            IsReconnecting = false;
            return true;
        }
    }
}
