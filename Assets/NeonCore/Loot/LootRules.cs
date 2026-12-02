using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>What storing the carried loot at home did.</summary>
    public struct StoreResult
    {
        public int Watches, Items, Cash, Packages;
        public int Total => Watches + Items + Packages + (Cash > 0 ? 1 : 0);
    }

    /// <summary>
    /// Phase 28, "keep it home": loot the player is carrying (watches, jewellery, art, cash bags, product packages and an
    /// unclaimed stolen car) only becomes theirs once it is stored at one of their homes and the game is saved (the
    /// caller saves right after <see cref="StoreAll"/>). Killed or busted while carrying it, it's gone
    /// (<see cref="LoseCarried"/>; the money penalties are the combat side's). Carried loot is never written to the save.
    /// </summary>
    public static class LootRules
    {
        /// <summary>Metres from a home's front door (or its parking spot) that count as "at home".</summary>
        public const double HomeMetres = 16;

        /// <summary>The owned home the player is at, if any.</summary>
        public static HomeID? HomeAt(PlayerProgress p, Vec2 position)
        {
            double r = HomeMetres * Records.PointsPerMetre;
            foreach (var h in Homes.AllCases)
            {
                if (!Homes.Owns(h, p)) continue;
                var spec = h.Spec();
                if ((District.PortAurora.Center(spec.SpawnTile) - position).Length <= r) return h;
                if ((District.PortAurora.Center(spec.ParkTile) - position).Length <= r) return h;
            }
            return null;
        }

        /// <summary>Moves everything carried into the home: watches to the display case, jewellery/art/packages to the
        /// stash, cash bags into the cash safe (credits). The stolen car is handled by the keep-or-sell choice.</summary>
        public static StoreResult StoreAll(PlayerProgress p, LootState s, double now = 0)
        {
            var r = new StoreResult();
            for (int i = 0; i < s.Carried.Count; i++)
            {
                var it = s.Carried[i];
                switch (it.Kind)
                {
                    case LootKind.CashBag:
                        r.Cash += it.Value;
                        break;
                    case LootKind.Watch:
                        r.Watches++;
                        s.WatchesStored++;
                        s.Stored.Add(it);
                        break;
                    case LootKind.Package:
                        r.Packages++;
                        s.Stored.Add(it);
                        break;
                    default:
                        r.Items++;
                        s.Stored.Add(it);
                        break;
                }
            }
            s.Carried.Clear();
            if (r.Cash > 0)
            {
                p.Earn(r.Cash, LedgerCategory.SideHustle, "Cash put in the home safe", now);
                s.CashBanked += r.Cash;
            }
            return r;
        }

        /// <summary>Killed or busted: everything carried is lost (and an unclaimed stolen car). Returns the value lost.
        /// Calling it again with nothing carried does nothing (the combat event and the street event may both report it).</summary>
        public static int LoseCarried(LootState s)
        {
            int lost = s.CarriedValue;
            if (s.CarriedCar is StolenCar c) lost += c.Value;
            if (lost == 0 && s.Carried.Count == 0 && s.CarriedCar == null) return 0;
            s.Carried.Clear();
            s.CarriedCar = null;
            s.LootLost += lost;
            return lost;
        }

        /// <summary>What the player's collection at home is worth (watches, jewellery, art, packages).</summary>
        public static int CollectionValue(LootState s)
        {
            int v = 0;
            foreach (var it in s.Stored) v += it.Value;
            return v;
        }

        /// <summary>The free-play loop, for Help and the LOOT app.</summary>
        public static readonly string[] FreePlayLoop =
        {
            "There's no story to follow: Port Aurora and Solara State are yours to work however you like.",
            "Find loot: crack safes (the code is always written down somewhere in the same room), search for cash stashes that glow faintly when you're close and looking, steal supercars from mansions, chase rare watches through rumours, riddles and trails.",
            "Carry it home: loot only becomes yours once you store it at one of your homes - that saves the game. Get killed or busted on the way and you lose what you're carrying.",
            "Spend it: keep a stolen car (papers & plates) or sell it to the chop shop, rebuild junkyard wrecks for profit, sell watches and jewellery to the fence, buy homes and businesses.",
            "Side jobs (deliveries, retrievals, photo jobs, escorts, race wagers, debt collection) pay clean cash. Story jobs are still there as optional side jobs.",
        };
    }
}
