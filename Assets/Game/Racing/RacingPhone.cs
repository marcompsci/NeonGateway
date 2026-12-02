using System.Collections.Generic;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 phone page RACING: the driving record (races, wins, podiums, cash, bests, drift score), the title, every
    /// region's ladder (you among the six), your rivals and what they remember, today's side missions (sponsor runs,
    /// grudge matches, escorts) with GPS / START, the night meets with GPS, and the State Race if Rae called.
    /// </summary>
    public sealed partial class PhoneUI
    {
        partial void BuildRacing10()
        {
            var rec = game.RaceSave;
            var p = game.Session.Progress;
            var pink = new Color(1f, 0.25f, 0.68f);
            var top = Card(pink);
            Ui.Heading(top, rec.Champion ? Loc.T("★ Solara's Best Driver") : Loc.T("Driving record"), rec.Champion ? Ui.Gold : pink, 32);
            Ui.Fact(top, "Races", rec.Races.ToString(), Ui.Cream, 22);
            Ui.Fact(top, "Wins / podiums", rec.Wins + " / " + rec.Podiums, Ui.Cream, 22);
            Ui.Fact(top, "Did not finish", rec.Dnfs.ToString(), Ui.Dim, 20);
            Ui.Fact(top, "Racing cash (net)", Ui.Signed((int)System.Math.Max(int.MinValue, System.Math.Min(int.MaxValue, rec.CashNet))), rec.CashNet >= 0 ? Ui.Good : Ui.Danger, 22);
            Ui.Fact(top, "Driver points", rec.DriverPoints.ToString("N0"), Ui.Gold, 22);
            Ui.Fact(top, "State ladder", "#" + RaceStakes.StateRank(rec), Ui.Cream, 22);
            Ui.Fact(top, "State Race", Loc.F("{0} wins of {1}", rec.StateRaceWins, rec.StateRaceEntries), rec.StateRaceWins > 0 ? Ui.Gold : Ui.Dim, 20);
            if (rec.BestDrift > 0) Ui.Fact(top, "Best drift", rec.BestDrift.ToString("N0"), Ui.Teal, 20);
            foreach (var kv in rec.Bests) Ui.Fact(top, Loc.T("Best: ") + kv.Key, (kv.Value / 100.0).ToString("0.00") + " s", Ui.Dim, 18);
            Ui.Body(top, "Challenges come to you on the road: a racer pulls alongside and flashes their lights. RACE to accept, drive off to pass. Night meets run at every meet spot after 8 PM. Wagers are in-game cash only.", 18, Ui.Dim);
            Ui.Button(top, "GAME CENTER", Ui.Violet, () => GameCenterService.Open(GameCenterView.Leaderboards, "driverPoints"), 20, 52);

            if (game.PendingRace != null)
            {
                var c = Card(Ui.Gold);
                Ui.Heading(c, game.PendingRace.Name, Ui.Gold, 26);
                Ui.Body(c, "Waiting for you at the start. Follow the GPS.", 19, Ui.Cream);
                Ui.Button(c, "CANCEL", Ui.Danger, () => { game.CancelPending(); Open(App.Racing); }, 20, 52);
            }

            // Side missions.
            var meets = StateAnchors.All(AnchorKind.RaceMeet);
            int day = (int)(p.PlaytimeSeconds / (13f * 60f));
            foreach (var o in RaceStakes.Board(rec, day, meets.Count))
            {
                var c = Card(Ui.Gold);
                Ui.Heading(c, o.Title, Ui.Gold, 24);
                Ui.Body(c, o.Detail, 19, Ui.Cream);
                Ui.Fact(c, "Pays", Ui.Credits(o.Pay), Ui.Good, 21);
                Ui.Fact(c, "Starts at", meets[Mathf.Clamp(o.Meet, 0, meets.Count - 1)].Name, Ui.Dim, 19);
                var offer = o;
                Ui.Button(c, "TAKE IT  ·  GPS", Ui.Gold, () => { game.StartSide(offer); Close(); }, 20, 52);
            }

            // Ladders.
            string me = p.Profile?.Name ?? Loc.T("You");
            for (int r = 0; r < RaceRegions.All.Length; r++)
            {
                var region = RaceRegions.All[r];
                var c = Card(Ui.Teal);
                Ui.Heading(c, Loc.F("{0} ladder", region.Name), Ui.Teal, 24);
                var ladder = RaceStakes.Ladder(rec, r, me);
                for (int i = 0; i < ladder.Count; i++)
                    Ui.Fact(c, "#" + (i + 1) + "  " + ladder[i].name, ladder[i].points.ToString("N0"), ladder[i].you ? Ui.Gold : Ui.Dim, ladder[i].you ? 21 : 18);
            }

            // Rivals.
            var rc = Card(Ui.Violet);
            Ui.Heading(rc, "Rivals", Ui.Violet, 26);
            if (rec.Rivals.Count == 0) Ui.Body(rc, "Race someone and they'll remember you.", 19, Ui.Dim);
            foreach (var kv in rec.Rivals)
            {
                var r = RaceRoster.ById(kv.Key);
                if (r == null) continue;
                var m = kv.Value;
                string mood = m.Grudge >= 3 ? Loc.T("wants a rematch, badly") : m.Grudge >= 1 ? Loc.T("wants a rematch") : Loc.T("respects you");
                Ui.Fact(rc, r.Display, Loc.F("{0}-{1}  ·  {2}", m.YouWon, m.TheyWon, mood), m.Grudge >= 2 ? Ui.Sunset : Ui.Cream, 18);
            }

            // Meets.
            var mc = Card(pink);
            Ui.Heading(mc, "Night meets", pink, 26);
            for (int i = 0; i < meets.Count; i++)
            {
                var a = meets[i];
                var at = a.Position;
                Ui.Button(mc, Loc.F("{0}  ·  {1}", a.Name.ToUpperInvariant(), a.Region.ToUpperInvariant()), pink, () => { game.SetWaypoint(at); Say(Loc.T("GPS set.")); }, 18, 50);
            }
        }
    }
}
