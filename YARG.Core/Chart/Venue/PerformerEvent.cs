using System;

namespace YARG.Core.Chart
{
    /// <summary>
    /// A performer on the venue's stage.
    /// </summary>
    public enum Performer
    {
        None,

        Guitar,
        Bass,
        Drums,
        Vocals,
        Keyboard,
    }

    /// <summary>
    /// A venue event involving a single performer on-stage.
    /// </summary>
    public class PerformerEvent : VenueEvent, ICloneable<PerformerEvent>
    {
        public PerformerEventType Type { get; }
        public Performer Performer { get; }

        public PerformerEvent(PerformerEventType type, Performer performer,
            double time, double timeLength, uint tick, uint tickLength)
            : base(time, timeLength, tick, tickLength)
        {
            Type = type;
            Performer = performer;
        }

        public PerformerEvent(PerformerEvent other) : base(other)
        {
            Type = other.Type;
            Performer = other.Performer;
        }

        public PerformerEvent Clone()
        {
            return new PerformerEvent(this);
        }
    }

    /// <summary>
    /// Possible types of performer events.
    /// </summary>
    public enum PerformerEventType
    {
        Spotlight,
        Singalong,
    }
}