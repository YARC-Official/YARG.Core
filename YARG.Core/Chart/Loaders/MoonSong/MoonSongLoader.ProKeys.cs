using System;
using System.Collections.Generic;
using MoonscraperChartEditor.Song;

namespace YARG.Core.Chart
{
    internal partial class MoonSongLoader : ISongLoader
    {
        public InstrumentTrack<ProKeysNote> LoadProKeysTrack(Instrument instrument)
        {
            return LoadProKeysTrack(instrument, CreateProKeysNote);
        }

        private InstrumentTrack<ProKeysNote> LoadProKeysTrack(Instrument instrument, CreateNoteDelegate<ProKeysNote> createNote)
        {
            if (instrument.ToNativeGameMode() != GameMode.ProKeys)
                throw new ArgumentException($"Instrument {instrument} is not a pro-keys instrument!", nameof(instrument));

            var difficulties = new Dictionary<Difficulty, InstrumentDifficulty<ProKeysNote>>
            {
                { Difficulty.Easy,   LoadDifficulty(instrument, Difficulty.Easy, createNote, finalPassDelegate: ProKeysFinalPass) },
                { Difficulty.Medium, LoadDifficulty(instrument, Difficulty.Medium, createNote, finalPassDelegate: ProKeysFinalPass) },
                { Difficulty.Hard,   LoadDifficulty(instrument, Difficulty.Hard, createNote, finalPassDelegate: ProKeysFinalPass) },
                { Difficulty.Expert, LoadDifficulty(instrument, Difficulty.Expert, createNote, finalPassDelegate: ProKeysFinalPass) },
            };
            return new(instrument, difficulties);
        }

        private ProKeysNote CreateProKeysNote(MoonNote moonNote, Dictionary<MoonPhrase.Type, MoonPhrase> currentPhrases,
            List<ProKeysNote> notes)
        {
            var key = moonNote.proKeysKey;
            var generalFlags = GetGeneralFlags(moonNote, currentPhrases);

            // Glissandos are flagged by SetGlissandoFlags, on the notes as they end up
            double time = _moonSong.TickToTime(moonNote.tick);
            return new ProKeysNote(key, ProKeysNoteFlags.None, generalFlags, time, GetLengthInTime(moonNote),
                moonNote.tick, moonNote.length);
        }

        /// <summary>
        /// Flags the notes in glissandos, and the notes that start and end them, and cuts their sustains. This runs on
        /// the notes as they end up, after chord snapping has moved notes into the chords before them, as
        /// SetPhraseFlags does for star power and solos. Flagging the notes as written would leave a glissando's end
        /// on a note that snaps into the chord before it, or lose it when that note's key is already in the chord, and
        /// its start on a note that snaps out of it, so the glissando would start or end on the wrong chord, or never
        /// end.
        /// </summary>
        private static void SetGlissandoFlags(List<ProKeysNote> notes, List<MoonPhrase> moonPhrases)
        {
            int moonPhraseIndex = 0;
            MoonPhrase? glissando = null;

            for (int i = 0; i < notes.Count; i++)
            {
                var note = notes[i];
                var previous = i > 0 ? notes[i - 1] : null;
                var next = i + 1 < notes.Count ? notes[i + 1] : null;

                // Keep track of the glissando that started last, as GetNotes does for each phrase type
                while (moonPhraseIndex < moonPhrases.Count)
                {
                    var moonPhrase = moonPhrases[moonPhraseIndex];
                    if (moonPhrase.tick > note.Tick)
                        break;

                    if (moonPhrase.type == MoonPhrase.Type.ProKeys_Glissando)
                        glissando = moonPhrase;
                    moonPhraseIndex++;
                }

                if (glissando is null || !IsTickInPhrase(note.Tick, glissando, inclusiveEnd: true))
                {
                    continue;
                }

                var flags = ProKeysNoteFlags.Glissando;

                if (previous is null || !IsTickInPhrase(previous.Tick, glissando, inclusiveEnd: true))
                {
                    flags |= ProKeysNoteFlags.GlissandoStart;
                }

                if (next is null || !IsTickInPhrase(next.Tick, glissando, inclusiveEnd: true))
                {
                    flags |= ProKeysNoteFlags.GlissandoEnd;
                }

                foreach (var chordNote in note.AllNotes)
                {
                    chordNote.ActivateFlag(flags);

                    // Sustains are not allowed in glissandos, so make sure the note has zero length
                    chordNote.TickLength = 0;
                    chordNote.TimeLength = 0;
                }
            }
        }

        private void ProKeysFinalPass(InstrumentDifficulty<ProKeysNote> chart)
        {
            SetGlissandoFlags(chart.Notes, GetMoonChart(chart.Instrument, chart.Difficulty).specialPhrases);

            var noteIndex = 0;

            // All we're here to do is assemble lane phrases, so if there aren't any notes or phrases, then we have nothing to do
            if (chart.Phrases.Count == 0 || chart.Notes.Count == 0)
            {
                return;
            }

            for (var phraseIndex = 0; phraseIndex < chart.Phrases.Count; phraseIndex++)
            {
                var phrase = chart.Phrases[phraseIndex];

                // Pro Keys does not support tremolos. Glissando phrases are handled by SetGlissandoFlags above, since they don't require complex adjacent-note validation logic
                if (phrase.Type is not PhraseType.TrillLane)
                {
                    continue;
                }

                var notesInPhrase = GetNotesInLanePhrase(chart.Phrases, phraseIndex, chart.Notes, noteIndex, out noteIndex, false);

                var laneNotes = GetProKeysTrillNotes(notesInPhrase);

                if (laneNotes.Count > 0)
                {
                    // Unlike for guitar, we don't need to iterate through all children here since we're only handling trills. If there were child notes to
                    // iterate through, then we wouldn't have validated these as trill notes in the first place because trills don't support chords

                    // Apply lane start flag
                    laneNotes[0].ActivateFlag(NoteFlags.LaneStart);

                    // Cut sustains for all but the last note
                    foreach (var laneNote in laneNotes.GetRange(0, laneNotes.Count - 1))
                    {
                        laneNote.TickLength = 0;
                        laneNote.TimeLength = 0;
                    }

                    // Apply lane end flag
                    laneNotes[^1].ActivateFlag(NoteFlags.LaneEnd);
                }
            }
        }

        // Takes all notes that are supposedly inside a Pro Keys trill phrase and validates them
        // Activates the Trill flag for all notes in the phrase that constitute a valid trill
        //   -For a well-formed chart, this will be all of them
        //   -If the chart is malformed, the trill might terminate earlier than the supposed end of the phrase or be invalidated altogether
        // Returns the list of all marked notes. ProKeysFinalPass will assign the LaneStart and LaneEnd flags (shared behavior with tremolos)
        //
        // A guitar trill must begin with two different single notes - if they match or either is a chord, the trill is invalid
        // The third note of the trill must match the first - if not, the trill is invalid
        // From there, the trill is valid as long as it continues alternating those two notes
        // If it repeats the same note twice, the trill terminates
        // If anything other than the two established notes occurs, the trill terminates
        private static List<ProKeysNote> GetProKeysTrillNotes(List<ProKeysNote> notesInPhrase)
        {
            List<ProKeysNote> trillNotes = new();

            if (notesInPhrase.Count < 3)
            {
                // Need at least three notes to constitute a trill; this is invalid. Return empty (no trill)
                return trillNotes;
            }

            if (notesInPhrase[0].IsChord || notesInPhrase[1].IsChord)
            {
                // Trills can't contain chords; this is invalid. Return empty (no trill)
                return trillNotes;
            }

            if (notesInPhrase[0].NoteMask == notesInPhrase[1].NoteMask)
            {
                // Trills must be two different notes; this is invalid. Return empty (no trill)
                return trillNotes;
            }

            if (notesInPhrase[0].NoteMask != notesInPhrase[2].NoteMask)
            {
                // The third note must match the first; this is invalid. Return empty (no trill)
                return trillNotes;
            }

            // We now know that we have a valid trill, and we've pre-approved the first three notes. Flag them and add them to the list
            notesInPhrase[0].ActivateFlag(NoteFlags.Trill);
            notesInPhrase[1].ActivateFlag(NoteFlags.Trill);
            notesInPhrase[2].ActivateFlag(NoteFlags.Trill);
            trillNotes.Add(notesInPhrase[0]);
            trillNotes.Add(notesInPhrase[1]);
            trillNotes.Add(notesInPhrase[2]);

            // The trill will continue for as long as it keeps alternating these two masks
            var mask = notesInPhrase[0].NoteMask;
            var otherMask = notesInPhrase[1].NoteMask;
            for (var i = 3; i < notesInPhrase.Count; i++)
            {
                var note = notesInPhrase[i];
                if (note.NoteMask == otherMask)
                {
                    note.ActivateFlag(NoteFlags.Trill);
                    trillNotes.Add(note);
                }
                else
                {
                    // We've stopped properly alternating; terminate the trill
                    break;
                }
                (mask, otherMask) = (otherMask, mask);
            }

            return trillNotes;
        }
    }
}