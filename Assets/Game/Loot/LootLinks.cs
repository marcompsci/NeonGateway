using System;
using NeonCore;

namespace NeonGateway
{
    /// <summary>
    /// Round 9: the loot system's only contact points with the other round-9 work, kept small so a rename on their side
    /// is a one-line change here. Vehicles: the exotics that park in mansion drives (<see cref="Round9Fleet.MansionCars"/>)
    /// and <see cref="TowHitch"/> for junkyard runs. Movement: <see cref="Movement.SetCarryLoad"/>. Combat (OnKilled /
    /// OnBusted, the kill count, rare weapons) is in Loot/LootCombatLink.cs through the partial hooks below, so this file
    /// compiles in a tree that doesn't have the combat code yet.
    /// </summary>
    public static partial class LootLinks
    {
        static Bootstrap current;
        static bool hooked;

        static partial void HookCombat();
        static partial void KillsOf(PlayerProgress p, ref int kills);

        public static void Hook(Bootstrap game)
        {
            current = game;
            if (hooked) return;
            hooked = true;
            HookCombat();
            if (LootHooks.Exotics == null && Round9Fleet.MansionCars != null && Round9Fleet.MansionCars.Length > 0) LootHooks.Exotics = Round9Fleet.MansionCars;
        }

        /// <summary>The combat side's death / arrest: carried loot is lost.</summary>
        public static void Lost(bool busted) => current?.LootLost(busted);

        /// <summary>The weight of what's carried, for the walk (slower, no climbing over 20 kg).</summary>
        public static void CarryLoad(double kg) => Movement.SetCarryLoad(kg);

        /// <summary>People the player has killed so far (the combat block's count; 0 without combat).</summary>
        public static int Kills(PlayerProgress p)
        {
            int k = 0;
            try { KillsOf(p, ref k); } catch (Exception) { }
            return k;
        }
    }
}
