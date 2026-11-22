using System;
using System.Collections.Generic;

namespace NeonCore
{
    /// <summary>One car's showing at the meet, part by part.</summary>
    public readonly struct MeetScore
    {
        public readonly int Build, Paint, Clean, Rarity;
        public MeetScore(int build, int paint, int clean, int rarity) { Build = build; Paint = paint; Clean = clean; Rarity = rarity; }
        public int Total => Math.Max(0, Build + Paint + Clean + Rarity);
    }

    /// <summary>
    /// The Ironside night meet: park one of your cars in a bay after dark and the crowd scores it on its build
    /// (upgrades), paint (colour, finish, rims, design), how clean and straight it is, and how rare it is. Each night's
    /// score adds to your meet rep (once a night; a better showing the same night tops it up), and rep unlocks special
    /// paints at the body shop and a rare bike at the dealer.
    /// </summary>
    public static class CarMeet
    {
        public const string Name = "Ironside Night Meet";

        /// <summary>Rep → unlock tag → what it is.</summary>
        public static readonly IReadOnlyList<(int rep, string tag, string reward)> Rewards = new[]
        {
            (60, "meet.candy", "Candy Apple paint at the body shop"),
            (160, "meet.chrome", "Liquid Chrome paint at the body shop"),
            (300, "meet.pearl", "Aurora Pearl paint at the body shop"),
            (450, "meet.rare", "The Flicker Nightline bike at the dealer"),
        };

        /// <summary>The meet bike: sold at the dealer once meet rep reaches this.</summary>
        public const VehicleID RareCar = VehicleID.Flicker;
        public const int RareCarRep = 450;

        public static MeetScore Score(OwnedVehicle car, UpgradeLevels up)
        {
            int build = (up.Speed + up.Handling + up.Durability) * 6;
            int paint = (car.Colour >= 0 ? 8 : 0) + (car.Finish == PaintFinish.Matte ? 10 : car.Finish == PaintFinish.Metallic ? 8 : 3)
                        + (car.Rims != null ? 10 : 0) + (car.Design != null ? 6 : 0) + (PaintShop.IsMeetColour(car.Colour) ? 8 : 0);
            double dirt = car.Wear?.Dirt ?? 0;
            int clean = (int)Math.Round((1 - Math.Min(1, Math.Max(0, dirt))) * 20, MidpointRounding.AwayFromZero);
            if (car.Damage != null)
            {
                int lamps = 0;
                for (int bits = (int)car.Damage.Broken; bits != 0; bits &= bits - 1) lamps++;
                clean -= Math.Min(20, car.Damage.Dents.Count * 4) + lamps * 5;
            }
            // A street-found Flicker is a plain bike; only the meet's Nightline build (Aurora Pearl) is the rare one.
            var tier = car.Model == RareCar && car.Colour != PaintShop.BaseColourCount + 2 ? CarTier.Street : CarLineup.Tier(car.Model);
            int rarity = tier == CarTier.Legendary ? 40 : tier == CarTier.Exclusive ? 26 : tier == CarTier.Dealer ? 12 : 4;
            rarity += Math.Min(15, car.Model.MarketValue() / 2500);
            return new MeetScore(build, paint, clean, rarity);
        }

        /// <summary>The in-game night a meet belongs to (an evening and the small hours after it are one night).</summary>
        public static int Night(int day, float hour) => hour < LifeSpots.MeetEnds ? day - 1 : day;

        /// <summary>
        /// Shows a car at tonight's meet: the rep for the night is the best score shown that night (a second, better car
        /// tops it up; a worse one adds nothing). Returns the rep gained; `unlocked` gets any new reward tags.
        /// </summary>
        public static int Show(PlayerProgress p, int garageSlot, int night, List<string> unlocked)
        {
            unlocked?.Clear();
            if (garageSlot < 0 || garageSlot >= p.Garage.Count) return 0;
            var life = p.Life;
            var car = p.Garage[garageSlot];
            int score = Score(car, p.Upgrades).Total;
            int gained;
            if (life.LastMeetDay != night)
            {
                life.LastMeetDay = night;
                life.Meets++;
                life.MeetTonight = score;
                gained = score;
            }
            else
            {
                gained = Math.Max(0, score - life.MeetTonight);
                life.MeetTonight = Math.Max(life.MeetTonight, score);
            }
            life.MeetRep += gained;
            if (score > life.MeetBest) { life.MeetBest = score; life.MeetBestCar = car.Model.Spec().DisplayName; }
            foreach (var (rep, tag, _) in Rewards)
                if (life.MeetRep >= rep && !life.Has(tag)) { life.Unlock(tag); unlocked?.Add(tag); }
            return gained;
        }

        public static string RewardFor(string tag)
        {
            foreach (var r in Rewards) if (r.tag == tag) return r.reward;
            return tag;
        }

        /// <summary>The next reward and the rep it needs (null when everything's unlocked).</summary>
        public static (int rep, string reward)? NextReward(LifeState life)
        {
            foreach (var r in Rewards) if (!life.Has(r.tag)) return (r.rep, r.reward);
            return null;
        }
    }
}
