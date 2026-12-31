using YARG.Core.IO;

namespace YARG.Core.Song
{
    internal static class Midi_Vocal_Preparser
    {
        private const int VOCAL_MIN = 36;
        private const int VOCAL_MAX = 84;
        private const int PERCUSSION_NOTE = 96;

        private const int VOCAL_PHRASE_1 = 105;
        private const int VOCAL_PHRASE_2 = 106;

        /// <summary>
        /// Whether PART VOCALS has a vocal or percussion note that the chart loader puts in a phrase: one that starts
        /// in a phrase or on its end tick (MoonSongLoader.GetVocalsPhrases). Harmony parts use <see cref="Parse"/>.
        /// </summary>
        public static bool ParseSoloVocals(YARGMidiTrack track)
        {
            // One bit for each phrase note (105, 106) that is on
            int openPhrases = 0;
            long phraseEndPosition = -1;
            // The start of a note waiting for its note off, and whether that start is in a phrase
            long vocalPosition = -1;
            bool vocalInPhrase = false;
            long percussionPosition = -1;
            bool percussionInPhrase = false;

            var note = default(MidiNote);
            var stats = default(MidiStats);
            while (track.ParseEvent(ref stats))
            {
                if (stats.Type is not (MidiEventType.Note_On or MidiEventType.Note_Off))
                {
                    continue;
                }

                track.ExtractMidiNote(ref note);
                bool isVocal = VOCAL_MIN <= note.Value && note.Value <= VOCAL_MAX;
                bool isPhrase = note.Value == VOCAL_PHRASE_1 || note.Value == VOCAL_PHRASE_2;
                int phraseBit = isPhrase ? 1 << (note.Value - VOCAL_PHRASE_1) : 0;
                // Note Ons with no velocity equates to a note Off by spec
                if (stats.Type == MidiEventType.Note_On && note.Velocity > 0)
                {
                    // A phrase that ended on this tick earlier in the file still holds a note that starts here
                    bool inPhrase = openPhrases != 0 || stats.Position == phraseEndPosition;
                    if (isVocal)
                    {
                        vocalPosition = stats.Position;
                        vocalInPhrase = inPhrase;
                    }
                    else if (note.Value == PERCUSSION_NOTE)
                    {
                        percussionPosition = stats.Position;
                        percussionInPhrase = inPhrase;
                    }
                    else if (isPhrase)
                    {
                        openPhrases |= phraseBit;
                        // A note that started on this tick earlier in the file is in this phrase
                        vocalInPhrase |= vocalPosition == stats.Position;
                        percussionInPhrase |= percussionPosition == stats.Position;
                    }
                }
                // NoteOff from this point
                else if (isVocal)
                {
                    if (vocalPosition >= 0 && vocalInPhrase)
                    {
                        return true;
                    }
                    vocalPosition = -1;
                }
                else if (note.Value == PERCUSSION_NOTE)
                {
                    if (percussionPosition >= 0 && percussionInPhrase)
                    {
                        return true;
                    }
                    percussionPosition = -1;
                }
                else if ((openPhrases & phraseBit) != 0)
                {
                    openPhrases &= ~phraseBit;
                    phraseEndPosition = stats.Position;
                }
            }
            return false;
        }

        /// <summary>
        /// Harmony parts: whether HARM1 (<paramref name="isLeadVocals"/>) has a vocal or percussion note in a phrase,
        /// or HARM2 or HARM3 has a vocal note.
        /// </summary>
        public static bool Parse(YARGMidiTrack track, bool isLeadVocals, out bool hasVocalNotes)
        {
            hasVocalNotes = false;
            long vocalPosition = -1;
            long phrasePosition = -1;
            long percussionPosition = -1;

            var note = default(MidiNote);
            var stats = default(MidiStats);
            while (track.ParseEvent(ref stats))
            {
                if (stats.Type is MidiEventType.Note_On or MidiEventType.Note_Off)
                {
                    track.ExtractMidiNote(ref note);
                    // Note Ons with no velocity equates to a note Off by spec
                    if (stats.Type == MidiEventType.Note_On && note.Velocity > 0)
                    {
                        if (VOCAL_MIN <= note.Value && note.Value <= VOCAL_MAX)
                        {
                            vocalPosition = stats.Position;
                            hasVocalNotes = true;
                        }
                        else if (note.Value == VOCAL_PHRASE_1 || note.Value == VOCAL_PHRASE_2)
                        {
                            phrasePosition = int.MaxValue;
                        }
                        else if (note.Value == PERCUSSION_NOTE && isLeadVocals)
                        {
                            percussionPosition = stats.Position;
                            hasVocalNotes = true;
                        }
                    }
                    // NoteOff from this point
                    else if (VOCAL_MIN <= note.Value && note.Value <= VOCAL_MAX)
                    {
                        // HARM 2/3 do not use phrases defined in their own tracks to mark playable vocals
                        if (vocalPosition >= 0 && (stats.Position <= phrasePosition || !isLeadVocals))
                        {
                            return true;
                        }
                        vocalPosition = -1;
                    }
                    else if (note.Value == VOCAL_PHRASE_1 || note.Value == VOCAL_PHRASE_2)
                    {
                        // Accounts for when a phrase ends at the same time as a vocal/precussion note but is in-file first
                        phrasePosition = stats.Position;
                    }
                    else if (note.Value == PERCUSSION_NOTE)
                    {
                        if (percussionPosition >= 0 && stats.Position <= phrasePosition)
                        {
                            return true;
                        }
                        percussionPosition = -1;
                    }
                }
            }
            return false;
        }
    }
}
