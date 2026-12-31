namespace YARG.Core.Engine
{
    public class SoloSection
    {
        private int _noteCount;

        // note count can vary if a freestyle fill hides solo notes
        public int NoteCount => _noteCount - HiddenNoteCount;

        public int HiddenNoteCount { get; set; }

        public int NotesHit { get; set; }

        public int SoloBonus { get; set; }

        public uint StartTick { get; private set; }
        public uint EndTick { get; private set; }

        public SoloSection(uint start, uint end, int noteCount)
        {
            StartTick = start;
            EndTick = end;
            _noteCount = noteCount;
        }

        public void UpdateNoteCount(int noteCount)
        {
            _noteCount = noteCount;
        }
    }
}