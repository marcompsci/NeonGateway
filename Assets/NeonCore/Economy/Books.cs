using System;
using System.Collections.Generic;

namespace NeonCore
{
    // Port of the ledger half of Swift Economy/Business.swift (LedgerCategory, LedgerEntry, Books).

    /// <summary>What a credit movement was for. Income categories are positive, costs negative.</summary>
    public enum LedgerCategory
    {
        JobPay, Upgrades, Weapons, Ammo, VehicleSale, Mods, Paint, DesignSales,
        BusinessRevenue, BusinessCosts, Investments, Interest, Bonuses, Prizes, Fines,
        /// <summary>Round 5: cab fares.</summary>
        Travel,
        /// <summary>Round 6: clothes, haircuts and street food.</summary>
        Lifestyle,
        /// <summary>Round 6: money made on the side (fish sold at the bait shop, favours for people on the street).</summary>
        SideHustle,
    }

    public static class LedgerCategoryExtensions
    {
        public static readonly LedgerCategory[] AllCases = (LedgerCategory[])Enum.GetValues(typeof(LedgerCategory));

        public static string RawValue(this LedgerCategory c)
        {
            var s = c.ToString();
            return char.ToLowerInvariant(s[0]) + s.Substring(1);
        }

        public static LedgerCategory? FromRaw(string raw)
        {
            foreach (var c in AllCases) if (c.RawValue() == raw) return c;
            return null;
        }

        public static string Label(this LedgerCategory c)
        {
            switch (c)
            {
                case LedgerCategory.JobPay: return "Job pay";
                case LedgerCategory.Upgrades: return "Car upgrades";
                case LedgerCategory.Weapons: return "Weapons";
                case LedgerCategory.Ammo: return "Ammo";
                case LedgerCategory.VehicleSale: return "Vehicle sales";
                case LedgerCategory.Mods: return "Mods";
                case LedgerCategory.Paint: return "Paint jobs";
                case LedgerCategory.DesignSales: return "Design sales";
                case LedgerCategory.BusinessRevenue: return "Business revenue";
                case LedgerCategory.BusinessCosts: return "Business running costs";
                case LedgerCategory.Investments: return "Investments";
                case LedgerCategory.Interest: return "Savings interest";
                case LedgerCategory.Bonuses: return "Bonuses";
                case LedgerCategory.Prizes: return "Prizes";
                case LedgerCategory.Travel: return "Cab fares";
                case LedgerCategory.Lifestyle: return "Clothes, haircuts and food";
                case LedgerCategory.SideHustle: return "Side hustles";
                default: return "Fines and fees";
            }
        }

        public static bool IsIncome(this LedgerCategory c)
        {
            switch (c)
            {
                case LedgerCategory.JobPay: case LedgerCategory.VehicleSale: case LedgerCategory.DesignSales:
                case LedgerCategory.BusinessRevenue: case LedgerCategory.Interest: case LedgerCategory.Bonuses:
                case LedgerCategory.Prizes: case LedgerCategory.SideHustle:
                    return true;
                default: return false;
            }
        }

        /// <summary>Buying an asset swaps cash for something worth money; it isn't counted as an expense.</summary>
        public static bool IsInvestment(this LedgerCategory c) => c == LedgerCategory.Investments;
    }

    public struct LedgerEntry : IEquatable<LedgerEntry>
    {
        public int Id;
        /// <summary>Play-time seconds when it happened (Unity; Swift used a calendar date).</summary>
        public double Time;
        /// <summary>Signed credits: + money in, − money out.</summary>
        public int Amount;
        public LedgerCategory Category;
        public string Note;
        /// <summary>The calendar date (ISO 8601) of an entry imported from the Swift app; null for Unity entries.</summary>
        public string Date;

        public bool Equals(LedgerEntry o) => Id == o.Id && Time == o.Time && Amount == o.Amount && Category == o.Category && Note == o.Note && Date == o.Date;
        public override bool Equals(object obj) => obj is LedgerEntry o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Id, Amount, Category);
    }

    /// <summary>The player's books: every credit in and out. Totals are running sums, so trimming old entries
    /// never changes them.</summary>
    public sealed class Books
    {
        public const int KeepEntries = 150;
        public List<LedgerEntry> Entries = new List<LedgerEntry>();
        /// <summary>Lifetime totals per category raw value (signed).</summary>
        public Dictionary<string, int> Totals = new Dictionary<string, int>();
        public int NextID;

        public Books Clone() => new Books
        {
            Entries = new List<LedgerEntry>(Entries), Totals = new Dictionary<string, int>(Totals), NextID = NextID,
        };

        public void Record(int amount, LedgerCategory category, string note, double time = 0)
        {
            if (amount == 0) return;
            Entries.Add(new LedgerEntry { Id = NextID, Time = Math.Floor(time), Amount = amount, Category = category, Note = note });
            NextID++;
            var key = category.RawValue();
            Totals[key] = (Totals.TryGetValue(key, out var t) ? t : 0) + amount;
            if (Entries.Count > KeepEntries) Entries.RemoveRange(0, Entries.Count - KeepEntries);
        }

        public int Total(LedgerCategory c) => Totals.TryGetValue(c.RawValue(), out var t) ? t : 0;

        public int Income
        {
            get { int s = 0; foreach (var c in LedgerCategoryExtensions.AllCases) if (c.IsIncome()) s += Total(c); return s; }
        }

        /// <summary>Money out, lifetime, as a positive number (investments aren't expenses).</summary>
        public int Expenses
        {
            get { int s = 0; foreach (var c in LedgerCategoryExtensions.AllCases) if (!c.IsIncome() && !c.IsInvestment()) s += Total(c); return -s; }
        }

        public int Invested => -Total(LedgerCategory.Investments);
        public int Profit => Income - Expenses;
        public double? Margin => Income > 0 ? (double)Profit / Income : (double?)null;
        public int EntryCount => NextID;
    }
}
