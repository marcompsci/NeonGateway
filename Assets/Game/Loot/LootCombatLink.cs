using System;
using NeonCore;

namespace NeonGateway
{
    /// <summary>Round 9: loot ↔ combat (NeonCore/Combat). Carried loot is lost on <see cref="CombatOutcome"/>'s OnKilled /
    /// OnBusted; debt-collection jobs read the combat block's kill count; cabin and mansion safes can hold a rare weapon.</summary>
    public static partial class LootLinks
    {
        static partial void HookCombat()
        {
            CombatOutcome.OnKilled += _ => Lost(false);
            CombatOutcome.OnBusted += _ => Lost(true);
            if (LootHooks.RareWeapon == null) LootHooks.RareWeapon = GiveRare;
        }

        static partial void KillsOf(PlayerProgress p, ref int kills) => kills = Round9State.Of<CombatState>(p, CombatState.Key).Kills;

        /// <summary>A rare weapon the player doesn't have yet (the combat block keeps it).</summary>
        static string GiveRare(PlayerProgress p, ulong seed)
        {
            var s = Round9State.Of<CombatState>(p, CombatState.Key);
            var rares = Arms.Rares;
            for (int i = 0; i < rares.Length; i++)
            {
                var w = rares[(int)((seed + (ulong)i) % (ulong)rares.Length)];
                if (s.Owns(w)) continue;
                var info = Arms.Info(w);
                s.Give(w, Math.Max(info.Magazine * 3, 1));
                s.Found.Add(w.RawValue());
                return info.Maker + " " + info.Model;
            }
            return null;
        }
    }
}
