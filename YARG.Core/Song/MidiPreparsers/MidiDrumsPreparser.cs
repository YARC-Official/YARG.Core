using System;
using YARG.Core.Chart;
using YARG.Core.IO;

namespace YARG.Core.Song
{
    internal static class Midi_Drums_Preparser
    {
        private static readonly int[] INDICES = new int[MidiPreparser_Constants.NUM_DIFFICULTIES * MidiPreparser_Constants.NOTES_PER_DIFFICULTY]
        {
            0, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12,
            0, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12,
            0, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12,
            0, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12,
        };

        // The yellow, blue and green notes of a difficulty, which the yellow, blue and green tom markers cover
        private const int HELD_COLORS = 3;
        private const int FIRST_HELD_COLOR_OFFSET = 2;
        private const int MAX_NOTE = 101;
        // A note that started fewer than this many ticks before a tom marker is covered if it is still held
        private const int HELD_LOOKBACK = 10;

        public static unsafe DifficultyMask Parse(YARGMidiTrack track, ref DrumsType drumsType)
        {
            const int MAX_NUMPADS = 7;
            const int DRUMNOTE_MAX = 101;
            const int DOUBLE_KICK_NOTE = 95;
            const int DOUBLE_KICK_MASK = 1 << (3 * MAX_NUMPADS + 1);
            const int FIVE_LANE_INDEX = 6;
            const int YELLOW_FLAG = 110;
            const int GREEN_FLAG = 112;

            var validations = DifficultyMask.None;
            int statusBitMask = 0;

            // A tom marker makes the drums pro only when it covers a note of any difficulty, kicks included:
            // one on the marker's first tick, or after it and before its end. It also covers a note of its own color
            // that started 1 to 9 ticks before it and is still held when it starts, as Rock Band reads it.
            // Which notes of a tick are covered is known once all of the tick's events are read.
            Span<int> openToms = stackalloc int[GREEN_FLAG - YELLOW_FLAG + 1];
            // The start tick of each difficulty's yellow, blue and green note that is held now, or -1
            Span<long> heldSince = stackalloc long[MidiPreparser_Constants.NUM_DIFFICULTIES * HELD_COLORS];
            heldSince.Fill(-1);
            long tick = -1;
            bool noteOnTick = false;
            int tomColorsOnTick = 0;

            var note = default(MidiNote);
            var stats = default(MidiStats);
            while (track.ParseEvent(ref stats))
            {
                if (stats.Type != MidiEventType.Note_On && stats.Type != MidiEventType.Note_Off)
                {
                    continue;
                }

                track.ExtractMidiNote(ref note);
                // Anything greater than DrumsType.FiveLane, in bits, is a type no song.ini key or marker has set yet
                if (drumsType > DrumsType.FiveLane)
                {
                    if (stats.Position > tick)
                    {
                        if (CoversNote(openToms, noteOnTick, tomColorsOnTick, heldSince, tick))
                        {
                            drumsType = DrumsType.ProDrums;
                        }
                        tick = stats.Position;
                        noteOnTick = false;
                        tomColorsOnTick = 0;
                    }

                    // Note Ons with no velocity equates to a note Off by spec
                    bool isNoteOn = stats.Type == MidiEventType.Note_On && note.Velocity > 0;
                    int heldIndex = HeldIndex(note.Value);
                    if (heldIndex >= 0)
                    {
                        heldSince[heldIndex] = isNoteOn ? stats.Position : -1;
                    }

                    if (YELLOW_FLAG <= note.Value && note.Value <= GREEN_FLAG)
                    {
                        ref int open = ref openToms[note.Value - YELLOW_FLAG];
                        if (isNoteOn)
                        {
                            ++open;
                            tomColorsOnTick |= 1 << (note.Value - YELLOW_FLAG);
                        }
                        else if (open > 0)
                        {
                            --open;
                        }
                    }
                    else if (isNoteOn && IsDrumNote(note.Value))
                    {
                        noteOnTick = true;
                    }
                }

                // Must be checked first as it still resides in the normal note range window
                if (note.Value == DOUBLE_KICK_NOTE)
                {
                    if ((validations & DifficultyMask.ExpertPlus) > 0)
                    {
                        continue;
                    }

                    // Note Ons with no velocity equates to a note Off by spec
                    if (stats.Type == MidiEventType.Note_On && note.Velocity > 0)
                    {
                        statusBitMask |= DOUBLE_KICK_MASK;
                    }
                    // NoteOff here
                    else if ((statusBitMask & DOUBLE_KICK_MASK) > 0)
                    {
                        validations |= DifficultyMask.Expert | DifficultyMask.ExpertPlus;
                    }
                }
                else if (MidiPreparser_Constants.DEFAULT_NOTE_MIN <= note.Value && note.Value <= DRUMNOTE_MAX)
                {
                    int noteOffset = note.Value - MidiPreparser_Constants.DEFAULT_NOTE_MIN;
                    int diffIndex = MidiPreparser_Constants.DIFF_INDICES[noteOffset];
                    var diffMask = (DifficultyMask) (1 << (diffIndex + 1));
                    // Necessary to account for undetermined five lane
                    // Anything greater than DrumsType.FiveLane, in bits, *contains* the DrumsType.FiveLane bit
                    if ((validations & diffMask) > DifficultyMask.None && drumsType <= DrumsType.FiveLane)
                    {
                        continue;
                    }

                    int laneIndex = INDICES[noteOffset];
                    if (laneIndex > FIVE_LANE_INDEX)
                    {
                        continue;
                    }

                    int statusMask = 1 << (diffIndex * MAX_NUMPADS + laneIndex);
                    // Note Ons with no velocity equates to a note Off by spec
                    if (stats.Type == MidiEventType.Note_On && note.Velocity > 0)
                    {
                        statusBitMask |= statusMask;
                        if (laneIndex == FIVE_LANE_INDEX)
                        {
                            // A green tom in pro, or green in five lane: the drums can't be four lane.
                            // A tom marker anywhere still makes them pro, so the type stays open.
                            drumsType &= ~DrumsType.FourLane;
                        }
                    }
                    // NoteOff here
                    else if ((statusBitMask & statusMask) > 0)
                    {
                        validations |= diffMask;
                    }
                }

                if (validations == MidiPreparser_Constants.ALL_DIFFICULTIES_PLUS && drumsType is DrumsType.ProDrums or DrumsType.FiveLane)
                {
                    break;
                }
            }

            if (drumsType > DrumsType.FiveLane && CoversNote(openToms, noteOnTick, tomColorsOnTick, heldSince, tick))
            {
                drumsType = DrumsType.ProDrums;
            }

            // Add beginner to the mask if easy is present (mask easy, shift right, or result with validations)
            validations |= (DifficultyMask)((int)(validations & DifficultyMask.Easy) >> 1);

            return validations;
        }

        // Once a tick's events are read: a note on it is covered by a marker that starts there, or by one still on.
        // A marker that starts there also covers a note of its color held into it from 1 to 9 ticks before, tick 0 included
        // (a note that ended on this tick is no longer held, and one that started on it is covered above).
        private static bool CoversNote(Span<int> openToms, bool noteOnTick, int tomColorsOnTick, Span<long> heldSince, long tick)
        {
            if (noteOnTick && (tomColorsOnTick != 0 || openToms[0] > 0 || openToms[1] > 0 || openToms[2] > 0))
            {
                return true;
            }

            for (int i = 0; i < heldSince.Length; ++i)
            {
                long start = heldSince[i];
                if ((tomColorsOnTick & (1 << (i % HELD_COLORS))) != 0 && start >= 0 && start < tick && tick - start < HELD_LOOKBACK)
                {
                    return true;
                }
            }
            return false;
        }

        // The slot of an Easy to Expert yellow, blue or green note in the held notes, or -1 for any other note
        private static int HeldIndex(int value)
        {
            int offset = value - MidiPreparser_Constants.DEFAULT_NOTE_MIN;
            int color = offset % MidiPreparser_Constants.NOTES_PER_DIFFICULTY - FIRST_HELD_COLOR_OFFSET;
            if (offset < 0 || value > MAX_NOTE || color < 0 || color >= HELD_COLORS)
            {
                return -1;
            }
            return offset / MidiPreparser_Constants.NOTES_PER_DIFFICULTY * HELD_COLORS + color;
        }

        // A double kick, kick, pad or 5-lane green note of any difficulty: 59 to 65 on Easy, up to 95 to 101 on Expert
        private static bool IsDrumNote(int value)
        {
            const int EASY_DOUBLE_KICK_NOTE = 59;
            const int EXPERT_FIVE_LANE_NOTE = 101;
            const int DRUM_NOTES_PER_DIFFICULTY = 7;
            int offset = value - EASY_DOUBLE_KICK_NOTE;
            return offset >= 0 && value <= EXPERT_FIVE_LANE_NOTE
                && offset % MidiPreparser_Constants.NOTES_PER_DIFFICULTY < DRUM_NOTES_PER_DIFFICULTY;
        }
    }
}