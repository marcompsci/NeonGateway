using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>Round 9 contract between the map work and the content that sits on it.
    ///
    /// Content (junkyards, the impound lot, mansions, mountain cabins, hoods and stash houses, airfields, safes,
    /// watch hideouts...) never hard-codes positions: it asks for an anchor by kind (and index) here. The map
    /// work owns this file and moves the anchors onto the Solara State map as regions are built; until then every
    /// anchor falls back to a spot inside Port Aurora so the content still runs and tests.
    ///
    /// Positions are sim points (the same space as <see cref="District.PortAurora"/> unless the map work says
    /// otherwise via <see cref="Offset"/>), headings are sim radians.</summary>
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

        /// <summary>Spots inside today's Port Aurora so content runs before the state map exists. The map work
        /// may move or replace any of these; content must not depend on the exact numbers.</summary>
        static IEnumerable<StateAnchor> Fallbacks()
        {
            const string pa = "Port Aurora";
            yield return new StateAnchor(AnchorKind.Junkyard, 0, "Ironside Salvage", pa, T(96, 50));
            yield return new StateAnchor(AnchorKind.Junkyard, 1, "Gull Point Wreckers", pa, T(20, 56));
            yield return new StateAnchor(AnchorKind.ImpoundLot, 0, "Port Aurora Police Impound", pa, T(88, 44));
            yield return new StateAnchor(AnchorKind.Mansion, 0, "Paloma Hills estate", pa, T(30, 8));
            yield return new StateAnchor(AnchorKind.Mansion, 1, "Ember Hill villa", pa, T(52, 10));
            yield return new StateAnchor(AnchorKind.House, 0, "Lantern Heights row house", pa, T(40, 20));
            yield return new StateAnchor(AnchorKind.House, 1, "Brisa bungalow", pa, T(60, 30));
            yield return new StateAnchor(AnchorKind.MountainCabin, 0, "Canyon cabin", pa, T(10, 6));
            yield return new StateAnchor(AnchorKind.Warehouse, 0, "Old Ironside warehouse", pa, T(104, 46));
            yield return new StateAnchor(AnchorKind.Hood, 0, "Cinder Row", pa, T(78, 34));
            yield return new StateAnchor(AnchorKind.StashHouse, 0, "Cinder Row stash house", pa, T(80, 36));
            yield return new StateAnchor(AnchorKind.Airfield, 0, "Bayfront airstrip", pa, T(70, 58), Math.PI / 2);
            yield return new StateAnchor(AnchorKind.Helipad, 0, "Aurora Center helipad", pa, T(48, 30));
            yield return new StateAnchor(AnchorKind.WatchHideout, 0, "Gull Point lookout", pa, T(16, 48));
            yield return new StateAnchor(AnchorKind.Hospital, 0, "Aurora General", pa, T(46, 26));
            yield return new StateAnchor(AnchorKind.Jail, 0, "Port Aurora Central Station", pa, T(56, 26));
            yield return new StateAnchor(AnchorKind.GunShop, 0, "Harbor Arms", pa, T(64, 38));
            yield return new StateAnchor(AnchorKind.Fence, 0, "Crown & Dial Exchange", pa, T(50, 24));
            yield return new StateAnchor(AnchorKind.SideMission, 0, "Aurora Plaza", pa, T(44, 31));
            yield return new StateAnchor(AnchorKind.Overlook, 0, "Gull Point overlook", pa, T(14, 46));
        }
    }
}
