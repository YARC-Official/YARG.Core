using System;
using System.Collections.Generic;
using System.Linq;
using YARG.Core.Chart;

namespace YARG.Core.Song
{
    /// <summary>
    /// Implements the Fretwork difficulty calculation.
    /// Based on Fretwork by Staycation44:
    /// https://github.com/Staycation44/fretwork
    ///
    /// Licensed under the MIT License.
    /// See the license text below.

    // Copyright (c) 2026 Staycation

    // Permission is hereby granted, free of charge, to any person obtaining a copy
    // of this software and associated documentation files (the "Software"), to deal
    // in the Software without restriction, including without limitation the rights
    // to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
    // copies of the Software, and to permit persons to whom the Software is
    // furnished to do so, subject to the following conditions:

    // The above copyright notice and this permission notice shall be included in all
    // copies or substantial portions of the Software.

    // THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
    // IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
    // FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
    // AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
    // LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
    // OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
    // SOFTWARE.
    /// </summary>
    public static class FretworkDifficulty
    {
        // Constants used by the original Fretwork
        private const double WINDOW_MS = 1000;
        private const double STEP_MS = 250;
        private const double EPSILON_RATIO = 0.05;
        private const double REFERENCE_SECONDS = 230;
        private const double STAMINA_EXPONENT = 0.2;
        private const double BASE_D = 7.101;
        private const double LN_INC = 0.1792;
        private const double DRUM_BASE_D = 10.115;
        private const double DRUM_LN_INC = 0.1516;
        private const double ROLL_CAP_HPS = 4;
        private const double DRUM_COV_SCALE = 2;

        private static readonly double[] GuitarBins = { 7.2, 8.6, 10.3, 12.0, 14.0, 17.1 };
        private static readonly double[] BassBins = { 5.1, 7.2, 8.6, 10.2, 11.9, 14.1 };
        private static readonly double[] KeysBins = { 3.5, 6.0, 7.8, 9.7, 11.8, 13.6 };
        private static readonly double[] DrumBins = { 9.8, 12.1, 13.6, 15.6, 18.5, 21.8 };

        public static double GetD(SongChart chart, Instrument instrument)
        {
            if (IsDrums(instrument))
            {
                if (!chart.GetDrumsTrack(instrument).TryGetDifficulty(Difficulty.Expert, out var drums) || drums.Notes.Count == 0)
                {
                    return -1;
                }

                return CalculateD(drums.Notes, drums.Phrases, instrument == Instrument.FiveLaneDrums);
            }

            if (!chart.TryGetFiveFretDifficulty(instrument, Difficulty.Expert, out var track) || track.Notes.Count == 0)
            {
                return -1;
            }

            return CalculateD(track.Notes);
        }

        public static int GetTier(double d, Instrument instrument)
        {
            var bins = instrument switch
            {
                Instrument.FiveFretBass => BassBins,
                Instrument.Keys => KeysBins,
                _ when IsDrums(instrument) => DrumBins,
                _ => GuitarBins
            };

            for (int tier = 0; tier < bins.Length; tier++)
            {
                if (d <= bins[tier])
                {
                    return tier;
                }
            }
            return bins.Length;
        }

        public static int GetCalcTier(double d, Instrument instrument)
        {
            double baseD = IsDrums(instrument) ? DRUM_BASE_D : BASE_D;
            double increment = IsDrums(instrument) ? DRUM_LN_INC : LN_INC;
            return d < baseD ? 0 : (int) Math.Floor(Math.Log(d / baseD) / increment) + 1;
        }

        public static double CalculateD(IReadOnlyList<GuitarNote> notes)
        {
            int count = notes.Count;
            if (count == 0 || notes[count - 1].Time <= 0)
            {
                return 0;
            }

            double duration = notes[count - 1].Time;
            var times = new double[count];
            var changePrefix = new double[count + 1];
            int previous = 0;
            for (int i = 0; i < count; i++)
            {
                int mask = notes[i].NoteMask;
                times[i] = notes[i].Time * 1000;
                changePrefix[i + 1] = changePrefix[i] + Math.Max(PopCount(previous & ~mask), PopCount(mask & ~previous));
                previous = mask;
            }

            var noteWindows = SumWindows(times, CountPrefix(count));
            var changeWindows = SumWindows(times, changePrefix);
            var active = GetActive(noteWindows);

            var (density, densityVariation) = Summarize(noteWindows, active, count, duration);
            var (movement, movementVariation) = Summarize(changeWindows, active, changePrefix[count], duration);
            return (density + movement) * (1 + Math.Sqrt(densityVariation * movementVariation)) * GetStamina(duration);
        }

        public static double CalculateD(IReadOnlyList<DrumNote> notes, IReadOnlyList<Phrase> phrases, bool fiveLane)
        {
            var handTimes = new List<double>();
            var handMasks = new List<int>();
            var kickTimes = new List<double>();
            foreach (var note in notes)
            {
                int mask = 0;
                bool kick = false;
                foreach (var part in note.AllNotes)
                {
                    if (part.Pad == (int) FourLaneDrumPad.Kick)
                    {
                        // Fretwork scores the 1x kick reading so double kicks are ignored
                        kick |= !part.IsDoubleKick;
                        continue;
                    }

                    int lane = fiveLane || part.Pad <= 4 ? part.Pad - 1 : part.Pad - 4;
                    if (lane < 5)
                    {
                        mask |= 1 << lane;
                    }
                }

                if (mask != 0)
                {
                    handTimes.Add(note.Time * 1000);
                    handMasks.Add(mask);
                }
                if (kick)
                {
                    kickTimes.Add(note.Time * 1000);
                }
            }

            int hits = handTimes.Count;
            if (hits == 0)
            {
                return 0;
            }

            double duration = Math.Max(handTimes[hits - 1], kickTimes.Count > 0 ? kickTimes[kickTimes.Count - 1] : 0) / 1000;
            if (duration <= 0)
            {
                return 0;
            }

            // Hits inside roll lanes are capped because of fretwork's 4 hits per second cap
            var rolls = phrases.Where(p => p.Type is PhraseType.TremoloLane or PhraseType.TrillLane).ToArray();
            var normalPrefix = new double[hits + 1];
            var rollPrefix = new double[hits + 1];
            var travelPrefix = new double[hits + 1];
            int previous = 0;
            for (int i = 0; i < hits; i++)
            {
                bool inRoll = rolls.Any(p => handTimes[i] >= p.Time * 1000 && handTimes[i] < p.TimeEnd * 1000);
                double count = PopCount(handMasks[i]);
                normalPrefix[i + 1] = normalPrefix[i] + (inRoll ? 0 : count);
                rollPrefix[i + 1] = rollPrefix[i] + (inRoll ? count : 0);
                travelPrefix[i + 1] = travelPrefix[i] + (inRoll ? 0 : PopCount(handMasks[i] & ~previous));
                previous = handMasks[i];
            }

            var times = handTimes.ToArray();
            var normalWindows = SumWindows(times, normalPrefix);
            var rollWindows = SumWindows(times, rollPrefix);
            var handWindows = normalWindows.Zip(rollWindows, (normal, roll) => normal + Math.Min(roll, ROLL_CAP_HPS)).ToArray();
            var travelWindows = SumWindows(times, travelPrefix);
            var active = GetActive(handWindows);

            double rollSeconds = rolls.Sum(p => p.TimeEnd - p.Time);
            double totalHits = normalPrefix[hits] + Math.Min(rollPrefix[hits], ROLL_CAP_HPS * rollSeconds);
            var (handScore, handVariation) = Summarize(handWindows, active, totalHits, duration);
            var (travelScore, _) = Summarize(travelWindows, active, travelPrefix[hits], duration);

            double kickScore = 0;
            double kickVariation = 0;
            if (kickTimes.Count > 0)
            {
                var kickWindows = SumWindows(kickTimes.ToArray(), CountPrefix(kickTimes.Count));
                (kickScore, kickVariation) = Summarize(kickWindows, GetActive(kickWindows), kickTimes.Count, duration);
            }

            double variability = 1 + DRUM_COV_SCALE * Math.Sqrt(handVariation * kickVariation);
            return (handScore + travelScore + kickScore) * variability * GetStamina(duration);
        }

        private static bool IsDrums(Instrument instrument)
        {
            return instrument is Instrument.FourLaneDrums or Instrument.ProDrums or Instrument.FiveLaneDrums;
        }

        private static double GetStamina(double duration)
        {
            return Math.Pow(duration / REFERENCE_SECONDS, STAMINA_EXPONENT);
        }

        private static double[] CountPrefix(int count)
        {
            return Enumerable.Range(0, count + 1).Select(i => (double) i).ToArray();
        }

        private static double[] SumWindows(double[] times, double[] prefix)
        {
            var sums = new double[(int) (times[times.Length - 1] / STEP_MS) + 1];
            int left = 0;
            int right = 0;
            for (int window = 0; window < sums.Length; window++)
            {
                double start = window * STEP_MS;
                while (times[left] < start)
                {
                    left++;
                }
                while (right < times.Length && times[right] < start + WINDOW_MS)
                {
                    right++;
                }
                sums[window] = prefix[right] - prefix[left];
            }
            return sums;
        }

        private static int[] GetActive(double[] windows)
        {
            return Enumerable.Range(0, windows.Length).Where(w => windows[w] > 0).ToArray();
        }

        private static (double Score, double Variation) Summarize(double[] windows, int[] active, double total, double duration)
        {
            double average = total / duration;
            double peak = windows.Max();

            var values = active.Select(w => windows[w]).ToArray();
            double mean = values.Average();
            double deviation = Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / values.Length);
            Array.Sort(values);
            int middle = values.Length / 2;
            double median = values.Length % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2;

            double score = Math.Pow((median + EPSILON_RATIO * average) * average * peak, 1.0 / 3.0);
            return (score, deviation / (median + average));
        }

        private static int PopCount(int value)
        {
            int count = 0;
            for (; value != 0; value &= value - 1)
            {
                count++;
            }
            return count;
        }
    }
}