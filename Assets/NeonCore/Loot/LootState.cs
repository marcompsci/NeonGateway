using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What a piece of loot is. Watches, jewellery and art go in the home display/stash; a cash bag goes in the
    /// home cash safe (it becomes credits); product packages are only ever "packages" (sold, never opened).</summary>
    public enum LootKind { Watch, Jewellery, Art, CashBag, Package }

    /// <summary>One piece of loot (carried or stored).</summary>
    public struct LootItem : IEquatable<LootItem>
    {
        public LootKind Kind;
        /// <summary>Watches: the catalogue id ("lerique.abysse"). Others: a unique id from where it was found.</summary>
        public string Id;
        public string Name;
        /// <summary>What it's worth (a cash bag: the cash in it).</summary>
        public int Value;

        public LootItem(LootKind kind, string id, string name, int value) { Kind = kind; Id = id; Name = name; Value = value; }

        /// <summary>Kilograms on the player's back (for the movement agent's carry load).</summary>
        public double Weight => Kind switch
        {
            LootKind.Watch => 0.2,
            LootKind.Jewellery => 0.5,
            LootKind.Art => 6,
            LootKind.Package => 2,
            _ => 1 + Value / 10_000.0,   // a cash bag: about a kilo per ¢10,000 in mixed notes
        };

        public bool Equals(LootItem o) => Kind == o.Kind && Id == o.Id && Name == o.Name && Value == o.Value;
        public override bool Equals(object obj) => obj is LootItem o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Kind, Id, Value);
        public override string ToString() => $"{Kind}:{Id}={Value}";

        public Dictionary<string, object> Encode() => new Dictionary<string, object>
        {
            ["k"] = (long)Kind, ["id"] = Id ?? "", ["n"] = Name ?? "", ["v"] = (long)Value,
        };

        public static LootItem? Decode(object o)
        {
            if (!(o is Dictionary<string, object> d)) return null;
            int k = d.Int("k", -1);
            if (k < 0 || k > (int)LootKind.Package) return null;
            var id = d.Str("id");
            if (string.IsNullOrEmpty(id)) return null;
            return new LootItem((LootKind)k, id, d.Str("n", id), Math.Max(0, d.Int("v")));
        }
    }

    /// <summary>A stolen car the player is driving that isn't theirs yet (delivered home, it can be kept or sold).</summary>
    public struct StolenCar : IEquatable<StolenCar>
    {
        public VehicleID Model;
        /// <summary>Where it came from ("mansion.0", "warehouse.0", "impoundlot.0").</summary>
        public string Source;
        public int Value;
        /// <summary>The street vehicle index while it's being driven (-1 = none).</summary>
        public int Index;

        public StolenCar(VehicleID model, string source, int value, int index = -1) { Model = model; Source = source; Value = value; Index = index; }
        public bool Equals(StolenCar o) => Model == o.Model && Source == o.Source && Value == o.Value && Index == o.Index;
        public override bool Equals(object obj) => obj is StolenCar o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Model, Source, Value);
    }

    /// <summary>One of the player's own cars held at the police impound (busted in it). Released for a fee.</summary>
    public struct ImpoundedCar : IEquatable<ImpoundedCar>
    {
        public VehicleID Model;
        public int Colour;
        public PaintFinish Finish;
        public int Fee;

        public bool Equals(ImpoundedCar o) => Model == o.Model && Colour == o.Colour && Finish == o.Finish && Fee == o.Fee;
        public override bool Equals(object obj) => obj is ImpoundedCar o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Model, Colour, Fee);
    }

    /// <summary>
    /// Round 9 loot and economy save block ("loot" inside "round9"). Holds the per-slot seed that every safe code,
    /// clue, stash and junkyard listing is drawn from, what has been opened and found, what is stored at home, rebuild
    /// projects, impounded cars, side-mission and watch-mission progress, and lifetime counts for the trophies.
    ///
    /// Carried loot (<see cref="Carried"/>, <see cref="CarriedCar"/>) is deliberately NOT encoded: loot only becomes the
    /// player's once it is stored at one of their homes (which saves the game). Quit, die or get busted while carrying
    /// it and it's gone.
    /// </summary>
    public sealed class LootState : Round9Block
    {
        public const string Key = "loot";

        /// <summary>Where a fresh slot's seed comes from (the game mixes in the slot and the clock; tests set it).</summary>
        public static Func<ulong> NewSeed = () => (ulong)DateTime.UtcNow.Ticks ^ 0x9E3779B97F4A7C15UL;

        public ulong Seed;
        /// <summary>Safe id → how many times it has been emptied (each refill gets a new code).</summary>
        public readonly Dictionary<string, int> SafeRound = new Dictionary<string, int>();
        /// <summary>Safe id → play time it was last emptied (it refills after <see cref="Safes.RefillSeconds"/>).</summary>
        public readonly Dictionary<string, double> SafeOpenedAt = new Dictionary<string, double>();
        /// <summary>Safe id → wrong tries on the current code.</summary>
        public readonly Dictionary<string, int> SafeTries = new Dictionary<string, int>();
        /// <summary>Clues read ("safe id/round").</summary>
        public readonly HashSet<string> CluesRead = new HashSet<string>();
        /// <summary>Stash id → play time it was emptied.</summary>
        public readonly Dictionary<string, double> StashTaken = new Dictionary<string, double>();
        /// <summary>Loot stored at home (yours for good).</summary>
        public readonly List<LootItem> Stored = new List<LootItem>();
        /// <summary>Watch ids ever found (a watch exists once per playthrough).</summary>
        public readonly HashSet<string> WatchesFound = new HashSet<string>();
        public readonly List<RebuildProject> Rebuilds = new List<RebuildProject>();
        public readonly List<ImpoundedCar> Impounded = new List<ImpoundedCar>();
        /// <summary>Watch missions: id → step reached (≥ steps = done).</summary>
        public readonly Dictionary<string, int> WatchSteps = new Dictionary<string, int>();
        /// <summary>Side-mission texts received (newest last, capped).</summary>
        public readonly List<string> Texts = new List<string>();
        public int SideBoardDay = -1;
        public int SideSerial;

        // Lifetime counts (trophies, LOOT app).
        public int SafesCracked, AlarmsTripped, StashesFound, SideJobsDone, CarsKept, CarsChopped, Rebuilt, ImpoundRaids,
                   WatchesStored, CashBanked, LootLost, FencedTotal, CarsReleased;

        // Carried (never saved).
        public readonly List<LootItem> Carried = new List<LootItem>();
        public StolenCar? CarriedCar;

        public int CarriedValue
        {
            get
            {
                int v = 0;
                for (int i = 0; i < Carried.Count; i++) v += Carried[i].Value;
                return v;
            }
        }

        public double CarriedWeight
        {
            get
            {
                double w = 0;
                for (int i = 0; i < Carried.Count; i++) w += Carried[i].Weight;
                return w;
            }
        }

        public bool HasWatch(string id)
        {
            for (int i = 0; i < Stored.Count; i++) if (Stored[i].Kind == LootKind.Watch && Stored[i].Id == id) return true;
            return false;
        }

        public int StoredCount(LootKind kind)
        {
            int n = 0;
            for (int i = 0; i < Stored.Count; i++) if (Stored[i].Kind == kind) n++;
            return n;
        }

        public int StoredValue(LootKind kind)
        {
            int n = 0;
            for (int i = 0; i < Stored.Count; i++) if (Stored[i].Kind == kind) n += Stored[i].Value;
            return n;
        }

        public void AddText(string line)
        {
            Texts.Add(line);
            while (Texts.Count > 20) Texts.RemoveAt(0);
        }

        public static LootState Of(PlayerProgress p) => Round9State.Of<LootState>(p, Key);

        // MARK: Round9Block

        public override Round9Block CloneBlock()
        {
            var c = new LootState { Seed = Seed, SideBoardDay = SideBoardDay, SideSerial = SideSerial };
            foreach (var kv in SafeRound) c.SafeRound[kv.Key] = kv.Value;
            foreach (var kv in SafeOpenedAt) c.SafeOpenedAt[kv.Key] = kv.Value;
            foreach (var kv in SafeTries) c.SafeTries[kv.Key] = kv.Value;
            foreach (var s in CluesRead) c.CluesRead.Add(s);
            foreach (var kv in StashTaken) c.StashTaken[kv.Key] = kv.Value;
            c.Stored.AddRange(Stored);
            foreach (var s in WatchesFound) c.WatchesFound.Add(s);
            foreach (var r in Rebuilds) c.Rebuilds.Add(r.Clone());
            c.Impounded.AddRange(Impounded);
            foreach (var kv in WatchSteps) c.WatchSteps[kv.Key] = kv.Value;
            c.Texts.AddRange(Texts);
            c.SafesCracked = SafesCracked; c.AlarmsTripped = AlarmsTripped; c.StashesFound = StashesFound; c.SideJobsDone = SideJobsDone;
            c.CarsKept = CarsKept; c.CarsChopped = CarsChopped; c.Rebuilt = Rebuilt; c.ImpoundRaids = ImpoundRaids;
            c.WatchesStored = WatchesStored; c.CashBanked = CashBanked; c.LootLost = LootLost; c.FencedTotal = FencedTotal; c.CarsReleased = CarsReleased;
            c.Carried.AddRange(Carried);
            c.CarriedCar = CarriedCar;
            return c;
        }

        static Dictionary<string, object> IntMap(Dictionary<string, int> m)
        {
            var d = new Dictionary<string, object>();
            foreach (var kv in m) d[kv.Key] = (long)kv.Value;
            return d;
        }

        static Dictionary<string, object> DoubleMap(Dictionary<string, double> m)
        {
            var d = new Dictionary<string, object>();
            foreach (var kv in m) d[kv.Key] = kv.Value;
            return d;
        }

        static List<object> Strings(IEnumerable<string> s)
        {
            var l = new List<object>();
            foreach (var x in s) l.Add(x);
            return l;
        }

        public override Dictionary<string, object> Encode()
        {
            var stored = new List<object>();
            foreach (var it in Stored) stored.Add(it.Encode());
            var rebuilds = new List<object>();
            foreach (var r in Rebuilds) rebuilds.Add(r.Encode());
            var impound = new List<object>();
            foreach (var c in Impounded)
                impound.Add(new Dictionary<string, object> { ["m"] = c.Model.ToString(), ["c"] = (long)c.Colour, ["f"] = (long)c.Finish, ["fee"] = (long)c.Fee });
            return new Dictionary<string, object>
            {
                ["seed"] = Seed.ToString(),
                ["safeRound"] = IntMap(SafeRound),
                ["safeOpened"] = DoubleMap(SafeOpenedAt),
                ["safeTries"] = IntMap(SafeTries),
                ["clues"] = Strings(CluesRead),
                ["stash"] = DoubleMap(StashTaken),
                ["stored"] = stored,
                ["watches"] = Strings(WatchesFound),
                ["rebuilds"] = rebuilds,
                ["impound"] = impound,
                ["watchSteps"] = IntMap(WatchSteps),
                ["texts"] = Strings(Texts),
                ["sideDay"] = (long)SideBoardDay,
                ["sideSerial"] = (long)SideSerial,
                ["counts"] = new List<object> { (long)SafesCracked, (long)AlarmsTripped, (long)StashesFound, (long)SideJobsDone, (long)CarsKept, (long)CarsChopped,
                                                  (long)Rebuilt, (long)ImpoundRaids, (long)WatchesStored, (long)CashBanked, (long)LootLost, (long)FencedTotal, (long)CarsReleased },
            };
        }

        static void ReadInts(Dictionary<string, object> d, string key, Dictionary<string, int> into)
        {
            if (d.Obj(key) is Dictionary<string, object> m)
                foreach (var kv in m)
                    if (kv.Value is long l) into[kv.Key] = (int)l;
                    else if (kv.Value is double x) into[kv.Key] = (int)x;
        }

        static void ReadDoubles(Dictionary<string, object> d, string key, Dictionary<string, double> into)
        {
            if (d.Obj(key) is Dictionary<string, object> m)
                foreach (var kv in m)
                    if (kv.Value is double x && !double.IsNaN(x)) into[kv.Key] = x;
                    else if (kv.Value is long l) into[kv.Key] = l;
        }

        static void ReadStrings(Dictionary<string, object> d, string key, ICollection<string> into)
        {
            if (d.Arr(key) is List<object> a)
                foreach (var o in a) if (o is string s && s.Length > 0) into.Add(s);
        }

        public override void Decode(Dictionary<string, object> d)
        {
            if (d == null) return;
            if (ulong.TryParse(d.Str("seed", ""), out var seed)) Seed = seed;
            ReadInts(d, "safeRound", SafeRound);
            ReadDoubles(d, "safeOpened", SafeOpenedAt);
            ReadInts(d, "safeTries", SafeTries);
            ReadStrings(d, "clues", CluesRead);
            ReadDoubles(d, "stash", StashTaken);
            if (d.Arr("stored") is List<object> st) foreach (var o in st) if (LootItem.Decode(o) is LootItem it) Stored.Add(it);
            ReadStrings(d, "watches", WatchesFound);
            if (d.Arr("rebuilds") is List<object> rb) foreach (var o in rb) if (RebuildProject.Decode(o) is RebuildProject r) Rebuilds.Add(r);
            if (d.Arr("impound") is List<object> im)
                foreach (var o in im)
                    if (o is Dictionary<string, object> c && Enum.TryParse<VehicleID>(c.Str("m", ""), out var model))
                        Impounded.Add(new ImpoundedCar { Model = model, Colour = c.Int("c", -1), Finish = (PaintFinish)Math.Max(0, c.Int("f")), Fee = Math.Max(0, c.Int("fee")) });
            ReadInts(d, "watchSteps", WatchSteps);
            ReadStrings(d, "texts", Texts);
            SideBoardDay = d.Int("sideDay", -1);
            SideSerial = d.Int("sideSerial");
            if (d.Arr("counts") is List<object> n)
            {
                int At(int i) => i < n.Count ? (n[i] is long l ? (int)l : n[i] is double x ? (int)x : 0) : 0;
                SafesCracked = At(0); AlarmsTripped = At(1); StashesFound = At(2); SideJobsDone = At(3); CarsKept = At(4); CarsChopped = At(5);
                Rebuilt = At(6); ImpoundRaids = At(7); WatchesStored = At(8); CashBanked = At(9); LootLost = At(10); FencedTotal = At(11); CarsReleased = At(12);
            }
            if (Seed == 0) Seed = NewSeed() | 1;
        }

        public override void Migrate(PlayerProgress p)
        {
            Seed = NewSeed() | 1;
        }
    }
}
