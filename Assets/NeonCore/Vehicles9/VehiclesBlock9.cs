using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Round 9 vehicles save block ("vehicles9" in the round-9 state): the driving assist, the nitro left in the
    /// meter, aircraft owned, and flight / tow records.</summary>
    public sealed class VehiclesBlock9 : Round9Block
    {
        public const string Key = "vehicles9";

        public DriveAssist Assist = DriveAssist.Light;
        public double Nitro;
        public readonly List<VehicleID> Aircraft = new List<VehicleID>();
        public int Takeoffs, Landings, HelipadLandings, Tows, NearMisses, Wheelies;
        public double LongestDrift, FlightSeconds;

        public static VehiclesBlock9 Of(PlayerProgress p) => Round9State.Of<VehiclesBlock9>(p, Key);

        public override Round9Block CloneBlock() => CopyFrom(this, Aircraft);

        static VehiclesBlock9 CopyFrom(VehiclesBlock9 src, List<VehicleID> aircraft)
        {
            var c = new VehiclesBlock9
            {
                Assist = src.Assist, Nitro = src.Nitro, Takeoffs = src.Takeoffs, Landings = src.Landings,
                HelipadLandings = src.HelipadLandings, Tows = src.Tows, NearMisses = src.NearMisses, Wheelies = src.Wheelies,
                LongestDrift = src.LongestDrift, FlightSeconds = src.FlightSeconds,
            };
            c.Aircraft.AddRange(aircraft);
            return c;
        }

        public override Dictionary<string, object> Encode()
        {
            var air = new List<object>();
            foreach (var a in Aircraft) air.Add((long)a);
            return new Dictionary<string, object>
            {
                ["assist"] = (long)Assist, ["nitro"] = Nitro, ["aircraft"] = air, ["takeoffs"] = (long)Takeoffs,
                ["landings"] = (long)Landings, ["padLandings"] = (long)HelipadLandings, ["tows"] = (long)Tows,
                ["nearMisses"] = (long)NearMisses, ["wheelies"] = (long)Wheelies, ["longestDrift"] = LongestDrift,
                ["flightSeconds"] = FlightSeconds,
            };
        }

        public override void Decode(Dictionary<string, object> d)
        {
            long a = Long(d, "assist", 1);
            Assist = a >= 0 && a <= 2 ? (DriveAssist)a : DriveAssist.Light;
            Nitro = Math.Max(0, Math.Min(1, Dbl(d, "nitro")));
            Aircraft.Clear();
            if (d.TryGetValue("aircraft", out var v) && v is List<object> list)
                foreach (var o in list)
                {
                    long id = o is long l ? l : o is double x ? (long)x : -1;
                    if (id >= 0 && Enum.IsDefined(typeof(VehicleID), (int)id) && ((VehicleID)id).IsAircraft() && !Aircraft.Contains((VehicleID)id))
                        Aircraft.Add((VehicleID)id);
                }
            Takeoffs = (int)Long(d, "takeoffs");
            Landings = (int)Long(d, "landings");
            HelipadLandings = (int)Long(d, "padLandings");
            Tows = (int)Long(d, "tows");
            NearMisses = (int)Long(d, "nearMisses");
            Wheelies = (int)Long(d, "wheelies");
            LongestDrift = Math.Max(0, Dbl(d, "longestDrift"));
            FlightSeconds = Math.Max(0, Dbl(d, "flightSeconds"));
        }

        static long Long(Dictionary<string, object> d, string k, long fallback = 0) =>
            d.TryGetValue(k, out var v) ? v is long l ? Math.Max(0, l) : v is double x ? Math.Max(0, (long)x) : fallback : fallback;

        static double Dbl(Dictionary<string, object> d, string k) =>
            d.TryGetValue(k, out var v) ? v is double x && !double.IsNaN(x) && !double.IsInfinity(x) ? x : v is long l ? l : 0 : 0;
    }
}
