using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Round 9 contract between the map work and the content that sits on it.
    ///
    /// Content (junkyards, the impound lot, mansions, mountain cabins, hoods and stash houses, airfields, safes,
    /// watch hideouts...) never hard-codes positions: it asks for an anchor by kind (and index) here. The built-in
    /// anchors are the real places on the Solara State map (round 9, <see cref="SolaraSites"/>) plus Port Aurora's
    /// own; tests may still Register() their own.
    ///
    /// Positions are sim points of <see cref="District.Solara"/> (Port Aurora keeps its exact coordinates; state
    /// places lie outside its 120 × 64 grid, so check reachability on District.Solara, not District.PortAurora);
    /// headings are sim radians (facing into the lot from its gate). Each gate is a drivable tile joined to the
    /// state's roads.</summary>
    public enum AnchorKind
    {
        /// <summary>A scrapyard: wrecks to tow away and rebuild, parts to buy.</summary>
        Junkyard,
        /// <summary>The police impound lot (robbable; heavy police response).</summary>
        ImpoundLot,
        /// <summary>A mansion or very expensive home (cash stash, safe, supercar in the drive).</summary>
        Mansion,
        /// <summary>An ordinary house that may have a small cash stash.</summary>
        House,
        /// <summary>A mountain cabin in the Grizzly Mountains (rare weapons, stashes).</summary>
        MountainCabin,
        /// <summary>An abandoned warehouse (stolen cars, stashes).</summary>
        Warehouse,
        /// <summary>The centre of a gang hood.</summary>
        Hood,
        /// <summary>A stash house inside a hood.</summary>
        StashHouse,
        /// <summary>An airport or airstrip runway start (planes, jets).</summary>
        Airfield,
        /// <summary>A helipad.</summary>
        Helipad,
        /// <summary>A hidden spot used by the secret watch missions.</summary>
        WatchHideout,
        /// <summary>Where the player wakes after being killed.</summary>
        Hospital,
        /// <summary>The jail / police HQ (bail).</summary>
        Jail,
        /// <summary>A weapon shop.</summary>
        GunShop,
        /// <summary>A luxury dealer that buys watches and jewellery.</summary>
        Fence,
        /// <summary>A side-mission start point.</summary>
        SideMission,
        /// <summary>A scenic high point for flying or the overlook.</summary>
        Overlook,
        /// <summary>Round 10: a repair shop (fix damage, wash).</summary>
        RepairShop,
        /// <summary>Round 10: a tuning garage (engine, gearbox, suspension, tyres, handling setup).</summary>
        TuneShop,
        /// <summary>Round 10: a body and paint shop (paint, wraps, kits, wheels, tint, lights).</summary>
        BodyShop,
        /// <summary>Round 10: a street-race meet spot (late-night crowds, race starts).</summary>
        RaceMeet,
    }

    public readonly struct StateAnchor
    {
        public readonly AnchorKind Kind;
        public readonly int Index;
        /// <summary>Stable id for saves and tests ("junkyard.0").</summary>
        public readonly string Id;
        /// <summary>The player-facing place name (invented).</summary>
        public readonly string Name;
        /// <summary>The region it sits in ("Port Aurora", "Grizzly Mountains"...).</summary>
        public readonly string Region;
        public readonly Vec2 Position;
        public readonly double Heading;

        public StateAnchor(AnchorKind kind, int index, string name, string region, Vec2 position, double heading = 0)
        {
            Kind = kind; Index = index; Name = name; Region = region; Position = position; Heading = heading;
            Id = kind.ToString().ToLowerInvariant() + "." + index;
        }
    }

    public static class StateAnchors
    {
        /// <summary>Added to every fallback anchor if the map work places Port Aurora somewhere else in a bigger world.</summary>
        public static Vec2 Offset = Vec2.Zero;

        static readonly List<StateAnchor> registered = new List<StateAnchor>();

        /// <summary>The map work calls this to put the real anchors in (replacing fallbacks of the same id).</summary>
        public static void Register(StateAnchor a)
        {
            for (int i = 0; i < registered.Count; i++)
                if (registered[i].Id == a.Id) { registered[i] = a; return; }
            registered.Add(a);
        }

        public static void ClearRegistered() => registered.Clear();

        /// <summary>All anchors of a kind: the registered ones if any, else the Port Aurora fallbacks.</summary>
        public static List<StateAnchor> All(AnchorKind kind)
        {
            var list = new List<StateAnchor>();
            foreach (var a in registered) if (a.Kind == kind) list.Add(a);
            if (list.Count > 0) return list;
            foreach (var a in Fallbacks()) if (a.Kind == kind) list.Add(a);
            return list;
        }

        public static StateAnchor Get(AnchorKind kind, int index = 0)
        {
            var all = All(kind);
            if (all.Count == 0) throw new InvalidOperationException("No anchor of kind " + kind);
            return all[Math.Abs(index) % all.Count];
        }

        public static int Count(AnchorKind kind) => All(kind).Count;

        static Vec2 T(double col, double row)
        {
            var d = District.PortAurora;
            return new Vec2(col * d.TileSize + Offset.X, (d.Rows - row) * d.TileSize + Offset.Y);
        }

        static List<StateAnchor> builtIn;
        static readonly object gate = new object();

        /// <summary>Round 9: the real anchors - Port Aurora's own places (below) plus every site on the Solara State map
        /// (<see cref="SolaraSites"/>: lots beside the roads, joined to them by a drive, in <see cref="District.Solara"/>).
        /// Positions are sim points of <see cref="District.Solara"/> (Port Aurora keeps its coordinates).</summary>
        static IEnumerable<StateAnchor> Fallbacks()
        {
            lock (gate)
            {
                if (builtIn != null) return builtIn;
                var list = new List<StateAnchor>();
                var pa = new Dictionary<string, StateAnchor>();
                foreach (var a in PortAuroraPlaces()) pa[a.Name] = a;
                foreach (var (kind, index, name) in SolaraSites.PortAuroraSpecs())
                    if (pa.TryGetValue(name, out var a)) list.Add(new StateAnchor(kind, index, a.Name, a.Region, OnGround(a.Position), a.Heading));
                foreach (var s in SolaraSites.All)
                    list.Add(new StateAnchor(s.Kind, s.Index, s.Name, s.Region, s.SimPosition + Offset, s.SimHeading));
                builtIn = list;
                return list;
            }
        }

        /// <summary>A Port Aurora spot moved (if needed) to the nearest open tile with a road within three tiles.</summary>
        static Vec2 OnGround(Vec2 p)
        {
            var d = District.PortAurora;
            var c = d.Coord(p - Offset);
            for (int r = 0; r <= 10; r++)
                for (int dr = -r; dr <= r; dr++)
                    for (int dc = -r; dc <= r; dc++)
                    {
                        if (Math.Abs(dr) != r && Math.Abs(dc) != r) continue;
                        var t = new TileCoord(c.Col + dc, c.Row + dr);
                        if (d.Tile(t).IsSolid() || !RoadNear(d, t)) continue;
                        return r == 0 ? p : d.Center(t) + Offset;
                    }
            return p;
        }

        static bool RoadNear(District d, TileCoord t)
        {
            for (int dr = -3; dr <= 3; dr++)
                for (int dc = -3; dc <= 3; dc++)
                    if (d.Tile(new TileCoord(t.Col + dc, t.Row + dr)).IsRoad()) return true;
            return false;
        }

        /// <summary>Port Aurora's places (sim points of the city grid).</summary>
        static IEnumerable<StateAnchor> PortAuroraPlaces()
        {
            const string pa = "Port Aurora";
            yield return new StateAnchor(AnchorKind.Junkyard, 0, "Ironside Salvage", pa, T(96, 50));
            yield return new StateAnchor(AnchorKind.ImpoundLot, 0, "Port Aurora Police Impound", pa, T(88, 44));
            yield return new StateAnchor(AnchorKind.Mansion, 0, "Paloma Hills estate", pa, T(30, 8));
            yield return new StateAnchor(AnchorKind.House, 0, "Lantern Heights row house", pa, T(40, 20));
            yield return new StateAnchor(AnchorKind.Warehouse, 0, "Old Ironside warehouse", pa, T(104, 46));
            yield return new StateAnchor(AnchorKind.Hood, 0, "Cinder Row", pa, T(78, 34));
            yield return new StateAnchor(AnchorKind.StashHouse, 0, "Cinder Row stash house", pa, T(80, 36));
            yield return new StateAnchor(AnchorKind.Helipad, 0, "Aurora Center helipad", pa, T(48, 30));
            yield return new StateAnchor(AnchorKind.WatchHideout, 0, "Gull Point lookout", pa, T(16, 48));
            yield return new StateAnchor(AnchorKind.Hospital, 0, "Aurora General", pa, T(46, 26));
            yield return new StateAnchor(AnchorKind.Jail, 0, "Port Aurora Central Station", pa, T(56, 26));
            yield return new StateAnchor(AnchorKind.GunShop, 0, "Harbor Arms", pa, T(64, 38));
            yield return new StateAnchor(AnchorKind.Fence, 0, "Crown & Dial Exchange", pa, T(50, 24));
            yield return new StateAnchor(AnchorKind.SideMission, 0, "Aurora Plaza", pa, T(44, 31));
            yield return new StateAnchor(AnchorKind.Overlook, 0, "Gull Point overlook", pa, T(14, 46));
            yield return new StateAnchor(AnchorKind.RepairShop, 0, "Kettle Street Auto Repair", pa, T(70, 40));
            yield return new StateAnchor(AnchorKind.TuneShop, 0, "Signal Tune Works", pa, T(92, 30));
            yield return new StateAnchor(AnchorKind.BodyShop, 0, "Ember Hill Body & Paint", pa, T(58, 48));
            yield return new StateAnchor(AnchorKind.RaceMeet, 0, "Pier 9 night meet", pa, T(100, 18));
        }

        /// <summary>The nearest anchor of a kind to a sim point (e.g. the hospital to wake at). Null if none.</summary>
        public static StateAnchor? Nearest(AnchorKind kind, Vec2 sim)
        {
            StateAnchor? best = null;
            double bd = double.MaxValue;
            foreach (var a in All(kind))
            {
                double d = (a.Position - sim).Length;
                if (d < bd) { bd = d; best = a; }
            }
            return best;
        }

        /// <summary>Every anchor of every kind (registered ones replace built-in ones of the same id).</summary>
        public static List<StateAnchor> Everything()
        {
            var list = new List<StateAnchor>();
            foreach (AnchorKind k in Enum.GetValues(typeof(AnchorKind))) list.AddRange(All(k));
            return list;
        }
    }
}
