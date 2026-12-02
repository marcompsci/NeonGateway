using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 10 garage save block ("garage10" in round9): a build per owned car (parts, setup, looks), the extra garage
    /// bays bought, owned aircraft, used cars already sold off the lots this week, and counters.
    ///
    /// Builds follow the car, not the garage slot: while the game runs each build is tied to its OwnedVehicle object
    /// (selling a car shifts the slots after it, the builds stay with their cars); the save writes the slot index and
    /// model, and a load ties them back to the cars by slot (checking the model). Cars nobody owns (traffic, NPCs)
    /// never have a build, so they always drive stock.
    /// </summary>
    public sealed class GarageState : Round9Block
    {
        public const string Key = "garage10";

        sealed class Entry
        {
            public int Slot;
            public VehicleID Model;
            public CarBuild Build;
            public OwnedVehicle Car;
        }

        readonly List<Entry> entries = new List<Entry>();
        List<OwnedVehicle> garage;
        /// <summary>Garage bays bought on top of GarageRules.Slots.</summary>
        public int ExtraBays;
        /// <summary>Aircraft the player owns (kept at an airfield or helipad), with where they're kept (anchor id).</summary>
        public readonly List<(VehicleID id, string home)> Aircraft = new List<(VehicleID, string)>();
        /// <summary>Used-lot offers already sold ("week:dealer:slot").</summary>
        public readonly HashSet<string> Sold = new HashSet<string>();
        public int Repairs, PartsFitted, BodyJobs, CarsBought, CarsSold, TopUpsOffered;

        public static GarageState Of(PlayerProgress p)
        {
            var s = Round9State.Of<GarageState>(p, Key);
            s.Bind(p.Garage);
            return s;
        }

        /// <summary>Ties saved builds to the cars in `list` (by slot, checking the model) and forgets builds of cars
        /// that are gone.</summary>
        public void Bind(List<OwnedVehicle> list)
        {
            if (ReferenceEquals(garage, list) && !Unbound()) { Prune(); return; }
            garage = list;
            foreach (var e in entries)
            {
                if (e.Car != null && list.Contains(e.Car)) continue;
                e.Car = null;
                if (e.Slot >= 0 && e.Slot < list.Count && list[e.Slot].Model == e.Model && !Taken(list[e.Slot])) e.Car = list[e.Slot];
            }
            entries.RemoveAll(e => e.Car == null);
        }

        bool Unbound() { foreach (var e in entries) if (e.Car == null) return true; return false; }

        bool Taken(OwnedVehicle v) { foreach (var e in entries) if (ReferenceEquals(e.Car, v)) return true; return false; }

        void Prune()
        {
            for (int i = entries.Count - 1; i >= 0; i--)
                if (!ContainsRef(garage, entries[i].Car)) entries.RemoveAt(i);
        }

        static bool ContainsRef(List<OwnedVehicle> l, OwnedVehicle v) { foreach (var x in l) if (ReferenceEquals(x, v)) return true; return false; }

        /// <summary>The car's build, created (factory) on first use. Null for null.</summary>
        public CarBuild For(OwnedVehicle car)
        {
            if (car == null) return null;
            foreach (var e in entries) if (ReferenceEquals(e.Car, car)) return e.Build;
            var b = new CarBuild();
            entries.Add(new Entry { Car = car, Model = car.Model, Slot = garage != null ? garage.IndexOf(car) : -1, Build = b });
            return b;
        }

        /// <summary>The build if the car has one (no allocation; null = factory).</summary>
        public CarBuild Find(OwnedVehicle car)
        {
            if (car == null) return null;
            for (int i = 0; i < entries.Count; i++) if (ReferenceEquals(entries[i].Car, car)) return entries[i].Build;
            return null;
        }

        public int BuildCount => entries.Count;

        /// <summary>Sets a car's build (null = back to the factory: no build).</summary>
        public void Put(OwnedVehicle car, CarBuild b)
        {
            for (int i = 0; i < entries.Count; i++)
                if (ReferenceEquals(entries[i].Car, car))
                {
                    if (b == null) entries.RemoveAt(i); else entries[i].Build = b;
                    return;
                }
            if (b != null && car != null) entries.Add(new Entry { Car = car, Model = car.Model, Slot = garage != null ? garage.IndexOf(car) : -1, Build = b });
        }

        public override Round9Block CloneBlock()
        {
            var c = new GarageState { ExtraBays = ExtraBays, Repairs = Repairs, PartsFitted = PartsFitted, BodyJobs = BodyJobs, CarsBought = CarsBought, CarsSold = CarsSold, TopUpsOffered = TopUpsOffered };
            foreach (var e in entries)
            {
                int slot = e.Car != null && garage != null ? IndexOfRef(garage, e.Car) : e.Slot;
                if (slot < 0) continue;
                c.entries.Add(new Entry { Slot = slot, Model = e.Model, Build = e.Build.Clone() });
            }
            c.Aircraft.AddRange(Aircraft);
            foreach (var s in Sold) c.Sold.Add(s);
            return c;
        }

        static int IndexOfRef(List<OwnedVehicle> l, OwnedVehicle v) { for (int i = 0; i < l.Count; i++) if (ReferenceEquals(l[i], v)) return i; return -1; }

        public override Dictionary<string, object> Encode()
        {
            var cars = new List<object>();
            foreach (var e in entries)
            {
                int slot = e.Car != null && garage != null ? IndexOfRef(garage, e.Car) : e.Slot;
                if (slot < 0) continue;
                var d = e.Build.Encode();
                d["slot"] = (long)slot;
                d["model"] = (long)e.Model;
                cars.Add(d);
            }
            var air = new List<object>();
            foreach (var (id, home) in Aircraft) air.Add(new Dictionary<string, object> { ["id"] = (long)id, ["home"] = home ?? "" });
            var sold = new List<object>();
            foreach (var s in Sold) sold.Add(s);
            return new Dictionary<string, object>
            {
                ["cars"] = cars, ["bays"] = (long)ExtraBays, ["air"] = air, ["sold"] = sold,
                ["n"] = new List<object> { (long)Repairs, (long)PartsFitted, (long)BodyJobs, (long)CarsBought, (long)CarsSold, (long)TopUpsOffered },
            };
        }

        public override void Decode(Dictionary<string, object> d)
        {
            if (d == null) return;
            if (d.TryGetValue("cars", out var cv) && cv is List<object> cars)
                foreach (var o in cars)
                {
                    if (!(o is Dictionary<string, object> cd)) continue;
                    int slot = (int)CarBuild.Num(cd.TryGetValue("slot", out var s) ? s : null, -1);
                    int model = (int)CarBuild.Num(cd.TryGetValue("model", out var m) ? m : null, -1);
                    if (slot < 0 || !Enum.IsDefined(typeof(VehicleID), model)) continue;
                    CarBuild b;
                    try { b = CarBuild.Decode(cd); } catch { b = new CarBuild(); }
                    entries.Add(new Entry { Slot = slot, Model = (VehicleID)model, Build = b });
                }
            ExtraBays = Math.Max(0, Math.Min(Dealers.MaxExtraBays, (int)CarBuild.Num(d.TryGetValue("bays", out var bv) ? bv : null, 0)));
            if (d.TryGetValue("air", out var av) && av is List<object> air)
                foreach (var o in air)
                    if (o is Dictionary<string, object> ad)
                    {
                        int id = (int)CarBuild.Num(ad.TryGetValue("id", out var iv) ? iv : null, -1);
                        if (Enum.IsDefined(typeof(VehicleID), id) && ((VehicleID)id).IsAircraft())
                            Aircraft.Add(((VehicleID)id, ad.TryGetValue("home", out var h) ? h as string ?? "" : ""));
                    }
            if (d.TryGetValue("sold", out var sv) && sv is List<object> sold)
                foreach (var o in sold) if (o is string s) Sold.Add(s);
            if (d.TryGetValue("n", out var nv) && nv is List<object> n && n.Count >= 6)
            {
                Repairs = (int)CarBuild.Num(n[0], 0); PartsFitted = (int)CarBuild.Num(n[1], 0); BodyJobs = (int)CarBuild.Num(n[2], 0);
                CarsBought = (int)CarBuild.Num(n[3], 0); CarsSold = (int)CarBuild.Num(n[4], 0); TopUpsOffered = (int)CarBuild.Num(n[5], 0);
            }
        }

        /// <summary>A save without the block: builds start from the classic paint and rims the cars already wear.</summary>
        public override void Migrate(PlayerProgress p)
        {
            Bind(p.Garage);
            foreach (var car in p.Garage)
            {
                if (car.Colour < 0 && car.Rims == null) continue;
                var b = For(car);
                if (car.Colour >= 0) b.Look.Primary = car.Colour;
                b.Look.Paint = car.Finish == PaintFinish.Matte ? PaintType.Matte : car.Finish == PaintFinish.Metallic ? PaintType.Metallic : PaintType.Gloss;
                if (car.Rims is RimSetup r) { b.Look.RimColour = r.Color; b.Look.RimDesign = DesignOf(r.Style); }
            }
        }

        static int DesignOf(RimStyle s) => s == RimStyle.Mesh ? 2 : s == RimStyle.Turbofan ? 3 : s == RimStyle.DeepDish ? 5 : s == RimStyle.Wire ? 4 : s == RimStyle.FiveSplit ? 6 : 0;
    }
}
