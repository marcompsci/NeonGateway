using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>The clock in free roam: dawn → day → dusk → night. A whole day takes about 13 minutes.</summary>
    public struct DayClock : IEquatable<DayClock>
    {
        /// <summary>Minutes since midnight on the game's clock (0..&lt;1440).</summary>
        public double Minutes { get; private set; }

        /// <summary>Real seconds each part of the day lasts.</summary>
        public static readonly IReadOnlyDictionary<TimeOfDay, double> Seconds = new Dictionary<TimeOfDay, double>
        {
            [TimeOfDay.Dawn] = 90, [TimeOfDay.Day] = 300, [TimeOfDay.Dusk] = 90, [TimeOfDay.Night] = 300,
        };

        public DayClock(double hour)
        {
            double m = (hour * 60) % 1440;
            if (m < 0) m += 1440;
            Minutes = m;
        }

        /// <summary>A clock early in the given part of the day (Swift `init(light:)`).</summary>
        public static DayClock ForLight(TimeOfDay light)
        {
            switch (light)
            {
                case TimeOfDay.Dawn: return new DayClock(5.25);
                case TimeOfDay.Day: return new DayClock(9.0);
                case TimeOfDay.Dusk: return new DayClock(18.25);
                default: return new DayClock(21.5);
            }
        }

        public int Hour => (int)(Minutes / 60);
        public TimeOfDay Light => TimeOfDayExtensions.At(Hour);

        /// <summary>"07:45".</summary>
        public string Label
        {
            get
            {
                int m = (int)Minutes;
                return $"{m / 60:00}:{m % 60:00}";
            }
        }

        /// <summary>Game minutes per real second in the current part of the day.</summary>
        public double Rate
        {
            get
            {
                double hours;
                switch (Light)
                {
                    case TimeOfDay.Dawn: hours = 3; break;   // 05–08
                    case TimeOfDay.Day: hours = 10; break;   // 08–18
                    case TimeOfDay.Dusk: hours = 3; break;   // 18–21
                    default: hours = 8; break;               // 21–05
                }
                return hours * 60 / Seconds[Light];
            }
        }

        /// <summary>Moves the clock on by `dt` real seconds. True when the light changed.</summary>
        public bool Advance(double dt)
        {
            var before = Light;
            Minutes = (Minutes + Rate * dt) % 1440;
            return Light != before;
        }

        public bool Equals(DayClock o) => Minutes == o.Minutes;
        public override bool Equals(object obj) => obj is DayClock o && Equals(o);
        public override int GetHashCode() => Minutes.GetHashCode();
    }
}
