using System;

namespace NeonCore
{
    /// <summary>
    /// Round 7 phase 24: the Business app's dashboard. Day books for the last `Days` business days (in-game days): each
    /// business's revenue and costs as tills are collected (wages and food-truck event sales included) and the take-home
    /// from each kind of side hustle. Kept as a ring buffer of plain int arrays in the save (`HustleState.Dash*`), so the
    /// charts read it without allocating.
    /// </summary>
    public static class Dashboard
    {
        public const int Days = 7;
        public static readonly int Businesses = PropertyIDExtensions.AllCases.Length;

        public static int[] EmptyDays()
        {
            var a = new int[Days];
            for (int i = 0; i < a.Length; i++) a[i] = -1;
            return a;
        }

        static int Today(PlayerProgress p) => Math.Max(0, p.Life?.Day ?? 0);

        /// <summary>The ring slot for `day`, cleared if it held an older day.</summary>
        static int SlotFor(HustleState h, int day)
        {
            int s = day % Days;
            if (h.DashDay[s] != day)
            {
                h.DashDay[s] = day;
                for (int b = 0; b < Businesses; b++) { h.DashIncome[s * Businesses + b] = 0; h.DashCosts[s * Businesses + b] = 0; }
                for (int k = 0; k < HustleKindExtensions.Count; k++) h.DashHustle[s * HustleKindExtensions.Count + k] = 0;
            }
            return s;
        }

        public static void AddBusiness(PlayerProgress p, PropertyID id, int revenue, int costs)
        {
            if (revenue == 0 && costs == 0) return;
            var h = p.Round7.Hustle;
            int s = SlotFor(h, Today(p));
            h.DashIncome[s * Businesses + (int)id] += Math.Max(0, revenue);
            h.DashCosts[s * Businesses + (int)id] += Math.Max(0, costs);
        }

        public static void AddHustle(PlayerProgress p, HustleKind k, int takeHome)
        {
            if (takeHome == 0) return;
            var h = p.Round7.Hustle;
            int s = SlotFor(h, Today(p));
            h.DashHustle[s * HustleKindExtensions.Count + (int)k] += takeHome;
            h.HustleTotals[(int)k] += takeHome;
        }

        static int Find(HustleState h, int day) { int s = ((day % Days) + Days) % Days; return day >= 0 && h.DashDay[s] == day ? s : -1; }

        /// <summary>Revenue on `day` for one business, or all of them (`business` -1).</summary>
        public static int Income(HustleState h, int day, int business = -1)
        {
            int s = Find(h, day);
            if (s < 0) return 0;
            if (business >= 0) return h.DashIncome[s * Businesses + business];
            int sum = 0;
            for (int b = 0; b < Businesses; b++) sum += h.DashIncome[s * Businesses + b];
            return sum;
        }

        public static int Costs(HustleState h, int day, int business = -1)
        {
            int s = Find(h, day);
            if (s < 0) return 0;
            if (business >= 0) return h.DashCosts[s * Businesses + business];
            int sum = 0;
            for (int b = 0; b < Businesses; b++) sum += h.DashCosts[s * Businesses + b];
            return sum;
        }

        public static int Profit(HustleState h, int day, int business = -1) => Income(h, day, business) - Costs(h, day, business);

        /// <summary>Hustle take-home on `day` for one kind, or all (`kind` -1).</summary>
        public static int Hustle(HustleState h, int day, int kind = -1)
        {
            int s = Find(h, day);
            if (s < 0) return 0;
            int n = HustleKindExtensions.Count;
            if (kind >= 0) return h.DashHustle[s * n + kind];
            int sum = 0;
            for (int k = 0; k < n; k++) sum += h.DashHustle[s * n + k];
            return sum;
        }

        /// <summary>Totals over the window ending today (`business` / `kind` -1 = all).</summary>
        public static void Window(HustleState h, int today, int business, out int income, out int costs, out int hustle)
        {
            income = costs = hustle = 0;
            for (int i = 0; i < Days; i++)
            {
                int day = today - i;
                if (day < 0) break;
                income += Income(h, day, business);
                costs += Costs(h, day, business);
                hustle += Hustle(h, day);
            }
        }

        /// <summary>The largest bar in the window (for one scale across a chart), at least 1.</summary>
        public static int Scale(HustleState h, int today, int business)
        {
            int m = 1;
            for (int i = 0; i < Days; i++)
            {
                int day = today - i;
                if (day < 0) break;
                m = Math.Max(m, Math.Max(Income(h, day, business), Math.Max(Costs(h, day, business), Math.Abs(Hustle(h, day)))));
            }
            return m;
        }
    }
}
