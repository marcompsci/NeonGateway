using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>
    /// Round 7 phase 21: hiring staff for the businesses. Each hire is paid a wage every business hour the business runs,
    /// and in return serves customers the owner alone would lose (more sales: +25%, then +18%, then +12% for a third:
    /// each extra person adds less, because there are only so many customers) and keeps the place running while the
    /// owner is away (the till runs 4 business hours longer per person before it needs collecting: the owner's time,
    /// freed). Morale (0...1) drifts toward where pay puts it (below the going rate, the going rate, above it) and scales
    /// how much each person gets done. The lesson: a hire pays when the extra profit from extra sales beats the wage;
    /// past that point more staff just costs money. Shown before and after on every business card.
    /// </summary>
    public static class Staffing
    {
        public const int MaxPerBusiness = 3;
        public const double StartMorale = 0.75;
        /// <summary>Extra customers served by the 1st, 2nd and 3rd hire (at full productivity).</summary>
        public static readonly double[] Boost = { 0.25, 0.18, 0.12 };
        /// <summary>Business hours the till keeps filling, per person on staff, beyond the usual.</summary>
        public const double ExtraTillHours = 4;
        /// <summary>The going wage as a share of a business's level-1 revenue per hour.</summary>
        public const double WageShare = 0.12;
        public static readonly double[] PayFactor = { 0.8, 1.0, 1.25 };
        public static readonly string[] PayLabels = { "Below the going rate", "The going rate", "Above the going rate" };
        /// <summary>Where morale settles at each pay level.</summary>
        public static readonly double[] MoraleTarget = { 0.35, 0.75, 0.95 };
        /// <summary>Business hours for morale to move most of the way (about 63%) to its target.</summary>
        public const double MoraleHours = 8;
        /// <summary>Recruiting and training a new hire costs this many hours of their wage, once.</summary>
        public const int HiringHours = 5;

        public static readonly string[] Names =
        {
            "Imani", "Teo", "Saoirse", "Kwame", "Lupe", "Dmitri", "Noor", "Callum", "Yui", "Bastian", "Rosalind", "Ezekiel",
            "Paz", "Henrik", "Adaeze",
        };

        public static int Count(HustleState h, PropertyID id)
        {
            int n = 0;
            for (int i = 0; i < h.Staff.Count; i++) if (h.Staff[i].Business == id) n++;
            return n;
        }

        /// <summary>The wage per business hour at a pay level (0 below, 1 going rate, 2 above).</summary>
        public static int Wage(PropertyID id, int pay) =>
            (int)Math.Round(id.Spec().RevenuePerHour * WageShare * PayFactor[Math.Min(2, Math.Max(0, pay))], MidpointRounding.AwayFromZero);

        public static int HiringCost(PropertyID id) => Wage(id, 1) * HiringHours;

        /// <summary>How much of a full person's work someone gets done at a morale.</summary>
        public static double Productivity(double morale) => 0.5 + 0.5 * Math.Min(1, Math.Max(0, morale));

        /// <summary>Extra customers (share) the staff at a business serve now.</summary>
        public static double VolumeBoost(HustleState h, PropertyID id)
        {
            double v = 0;
            int k = 0;
            for (int i = 0; i < h.Staff.Count; i++)
            {
                var s = h.Staff[i];
                if (s.Business != id) continue;
                v += Boost[Math.Min(k, Boost.Length - 1)] * Productivity(s.Morale);
                k++;
            }
            return v;
        }

        public static int WagesPerHour(HustleState h, PropertyID id)
        {
            int w = 0;
            for (int i = 0; i < h.Staff.Count; i++) if (h.Staff[i].Business == id) w += Wage(id, h.Staff[i].Pay);
            return w;
        }

        /// <summary>Hours a business's till keeps filling with this many staff (the owner's time, freed).</summary>
        public static double TillHours(OwnedProperty o, int staff)
        {
            int li = Math.Min(Math.Max(o.Level, 1), Properties.MaxLevel) - 1;
            return Properties.TillHours[li] + ExtraTillHours * Math.Max(0, staff);
        }

        /// <summary>Moves everyone's morale toward where their pay puts it, for the play time since the last update.</summary>
        public static void UpdateMorale(PlayerProgress p, double now)
        {
            var h = p.Round7.Hustle;
            double hours = Math.Max(0, now - h.MoraleAt) / Properties.SecondsPerHour;
            h.MoraleAt = now;
            if (hours <= 0 || h.Staff.Count == 0) return;
            double k = 1 - Math.Exp(-hours / MoraleHours);
            foreach (var s in h.Staff) s.Morale += (MoraleTarget[Math.Min(2, Math.Max(0, s.Pay))] - s.Morale) * k;
        }

        /// <summary>The staff's part of a business's effect this week: more customers served, wages per hour.</summary>
        public static void Apply(HustleState h, PropertyID id, ref BusinessEffect fx)
        {
            if (Count(h, id) == 0) return;
            fx.Volume *= 1 + VolumeBoost(h, id);
            fx.WagePerHour += WagesPerHour(h, id);
        }

        /// <summary>The till of a business with this week's market, the owner's decision and the staff. Without staff it is
        /// exactly `BusinessWeek.TillOf` (round 6).</summary>
        public static Properties.Till TillOf(PlayerProgress p, OwnedProperty o, double now)
        {
            int hustle = p.Skills.Level(Skill.Hustle);
            var fx = BusinessWeek.Effect(p.Life, o.Kind);
            var h = p.Round7?.Hustle;
            int staff = h == null ? 0 : Count(h, o.Kind);
            if (staff == 0) return BusinessWeek.TillOf(o, hustle, now, fx);
            Apply(h, o.Kind, ref fx);
            double cap = TillHours(o, staff);
            double elapsed = Math.Max(0, now - o.LastCollected) / Properties.SecondsPerHour;
            double hours = Math.Min(cap, elapsed);
            double baseRate = BusinessWeek.BaseRate(o, hustle);
            int revenue = (int)Math.Floor(baseRate * fx.Volume * fx.Price * hours);
            int costs = (int)Math.Round(baseRate * fx.Volume * fx.CostShare * hours + fx.WagePerHour * hours, MidpointRounding.AwayFromZero);
            return new Properties.Till { Revenue = revenue, Costs = costs, Hours = hours, IsFull = elapsed >= cap };
        }

        /// <summary>Profit per business hour for a business this week, with its staff as they are, or with `staffDelta`
        /// people more (+1) or fewer (-1) at the going rate and starting morale (for the before/after on the card).</summary>
        public static double ProfitPerHour(PlayerProgress p, OwnedProperty o, int staffDelta = 0)
        {
            var h = p.Round7.Hustle;
            int hustle = p.Skills.Level(Skill.Hustle);
            var fx = BusinessWeek.Effect(p.Life, o.Kind);
            double boost = VolumeBoost(h, o.Kind);
            int wages = WagesPerHour(h, o.Kind);
            int n = Count(h, o.Kind);
            if (staffDelta > 0 && n < MaxPerBusiness)
            {
                boost += Boost[n] * Productivity(StartMorale);
                wages += Wage(o.Kind, 1);
            }
            else if (staffDelta < 0 && n > 0)
            {
                // The last one hired goes.
                StaffMember last = null;
                for (int i = h.Staff.Count - 1; i >= 0; i--) if (h.Staff[i].Business == o.Kind) { last = h.Staff[i]; break; }
                boost -= Boost[n - 1] * Productivity(last.Morale);
                wages -= Wage(o.Kind, last.Pay);
            }
            fx.Volume *= 1 + boost;
            fx.WagePerHour += wages;
            double rate = BusinessWeek.BaseRate(o, hustle);
            return rate * fx.Volume * fx.Price - rate * fx.Volume * fx.CostShare - fx.WagePerHour;
        }

        public enum Refusal { NotOwned, Full, NotEnoughCredits, NobodyToLetGo }

        /// <summary>Hires someone at a pay level. The till is collected first, so takings so far are paid on the old terms;
        /// the recruiting and training cost is paid now.</summary>
        public static Refusal? Hire(PlayerProgress p, PropertyID id, int pay, double now)
        {
            var o = Properties.Owned(id, p);
            if (o == null) return Refusal.NotOwned;
            var h = p.Round7.Hustle;
            if (Count(h, id) >= MaxPerBusiness) return Refusal.Full;
            int cost = HiringCost(id);
            if (p.Credits < cost) return Refusal.NotEnoughCredits;
            Properties.Collect(id, p, now);
            UpdateMorale(p, now);
            int name = h.Hires % Names.Length;
            h.Hires++;
            h.Staff.Add(new StaffMember { Business = id, Name = name, Pay = Math.Min(2, Math.Max(0, pay)), Morale = StartMorale });
            p.Earn(-cost, LedgerCategory.BusinessCosts, $"Hired {Names[name]} at the {id.Spec().Name} (recruiting and training)", now);
            Dashboard.AddBusiness(p, id, 0, cost);
            return null;
        }

        /// <summary>Lets the most recent hire at a business go (the till is collected first).</summary>
        public static Refusal? LetGo(PlayerProgress p, PropertyID id, double now)
        {
            var h = p.Round7.Hustle;
            for (int i = h.Staff.Count - 1; i >= 0; i--)
            {
                if (h.Staff[i].Business != id) continue;
                if (Properties.Owned(id, p) != null) Properties.Collect(id, p, now);
                h.Staff.RemoveAt(i);
                return null;
            }
            return Refusal.NobodyToLetGo;
        }

        /// <summary>Changes everyone's pay at a business (collected first, so the old wage is paid up to now).</summary>
        public static Refusal? SetPay(PlayerProgress p, PropertyID id, int pay, double now)
        {
            var h = p.Round7.Hustle;
            if (Count(h, id) == 0) return Refusal.NobodyToLetGo;
            if (Properties.Owned(id, p) != null) Properties.Collect(id, p, now);
            UpdateMorale(p, now);
            foreach (var s in h.Staff) if (s.Business == id) s.Pay = Math.Min(2, Math.Max(0, pay));
            return null;
        }

        /// <summary>Selling a business: its staff go with it.</summary>
        public static void Release(PlayerProgress p, PropertyID id) => p.Round7.Hustle.Staff.RemoveAll(s => s.Business == id);

        public static double AverageMorale(HustleState h, PropertyID id)
        {
            double m = 0; int n = 0;
            foreach (var s in h.Staff) if (s.Business == id) { m += s.Morale; n++; }
            return n == 0 ? 0 : m / n;
        }

        public const string Lesson = "Hiring: a person costs their wage every hour the doors are open. They pay for themselves when the extra sales they handle (minus the supplies those sales use) are worth more than the wage. Each extra person adds a little less, so there's a point where one more hire costs more than it brings. Staff also free the owner's time: the business keeps running longer between visits. Fair pay keeps morale up, and people who feel fairly treated get more done.";
    }
}
