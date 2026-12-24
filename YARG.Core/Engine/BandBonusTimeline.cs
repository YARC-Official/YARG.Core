using System.Collections.Generic;

namespace YARG.Core.Engine
{
    /// <summary>
    /// Awards each player's band bonus from the number of players in Star Power at the moment of the hit.
    /// </summary>
    /// <remarks>
    /// Engines advance independently, sometimes by a whole frame or more, so a hit and a Star Power change can be
    /// recorded in either order. A hit ignores changes that happen after it, and a change corrects hits that were
    /// scored at or after it. The player who caused the change is not corrected, because their own input order is
    /// already right. All times are input times, which every player shares regardless of calibration.
    /// Events are only kept while an engine can still reach them, and are not stored in time order.
    /// </remarks>
    internal sealed class BandBonusTimeline
    {
        private interface ITimedEvent
        {
            double Time { get; }
        }

        private readonly struct PowerChange : ITimedEvent
        {
            public double Time             { get; }
            public int    PowerCountChange { get; }

            public PowerChange(double time, int powerCountChange)
            {
                Time = time;
                PowerCountChange = powerCountChange;
            }
        }

        private readonly struct ScoredHit : ITimedEvent
        {
            public double     Time       { get; }
            public BaseEngine Player     { get; }
            public int        Points     { get; }
            public int        PowerCount { get; }

            public ScoredHit(double time, BaseEngine player, int points, int powerCount)
            {
                Time = time;
                Player = player;
                Points = points;
                PowerCount = powerCount;
            }

            public ScoredHit WithPowerCount(int powerCount) => new(Time, Player, Points, powerCount);
        }

        private readonly List<PowerChange> _powerChanges = new();
        private readonly List<ScoredHit>   _scoredHits   = new();

        private double _discardedBefore = double.MinValue;

        public void ScoreHit(double time, BaseEngine player, int points, int latestPowerCount)
        {
            int powerCount = GetPowerCountAt(time, latestPowerCount);
            int bandMultiplier = EngineManager.GetBandMultiplier(powerCount);
            int personalMultiplier = player.BaseStats.IsStarPowerActive ? 2 : 1;

            player.BaseStats.BandBonusScore += points * (bandMultiplier - personalMultiplier);
            _scoredHits.Add(new ScoredHit(time, player, points, powerCount));
        }

        public void ChangePowerCount(double time, BaseEngine source, int powerCountChange)
        {
            _powerChanges.Add(new PowerChange(time, powerCountChange));

            for (int i = 0; i < _scoredHits.Count; i++)
            {
                var hit = _scoredHits[i];
                if (hit.Player == source || hit.Time < time)
                {
                    continue;
                }

                _scoredHits[i] = CorrectHit(hit, powerCountChange);
            }
        }

        public void DiscardBefore(double time)
        {
            if (time <= _discardedBefore)
            {
                return;
            }

            _discardedBefore = time;
            RemoveEventsBefore(_powerChanges, time);
            RemoveEventsBefore(_scoredHits, time);
        }

        public void Clear()
        {
            _discardedBefore = double.MinValue;
            _powerChanges.Clear();
            _scoredHits.Clear();
        }

        private int GetPowerCountAt(double time, int latestPowerCount)
        {
            int powerCount = latestPowerCount;
            foreach (var change in _powerChanges)
            {
                if (change.Time > time)
                {
                    powerCount -= change.PowerCountChange;
                }
            }

            return powerCount;
        }

        private static ScoredHit CorrectHit(ScoredHit hit, int powerCountChange)
        {
            int correctedCount = hit.PowerCount + powerCountChange;
            int scoredMultiplier = EngineManager.GetBandMultiplier(hit.PowerCount);
            int correctedMultiplier = EngineManager.GetBandMultiplier(correctedCount);

            hit.Player.BaseStats.BandBonusScore += hit.Points * (correctedMultiplier - scoredMultiplier);
            return hit.WithPowerCount(correctedCount);
        }

        private static void RemoveEventsBefore<TEvent>(List<TEvent> events, double time)
            where TEvent : struct, ITimedEvent
        {
            for (int i = events.Count - 1; i >= 0; i--)
            {
                if (events[i].Time < time)
                {
                    int last = events.Count - 1;
                    events[i] = events[last];
                    events.RemoveAt(last);
                }
            }
        }
    }
}
