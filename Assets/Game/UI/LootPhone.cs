using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 phone page (phases 24-28): LOOT - free play explained in one card, what you're carrying (and that it's only
    /// yours once stored at home), the day's side jobs (from texts) with ACCEPT, the job you're on, the texts, the open
    /// watch missions (rumours, riddles, trails, vaults) with their hints, your rebuilds (parts can be delivered at a
    /// mark-up), impounded cars, and the collection at home.
    /// </summary>
    public sealed partial class PhoneUI
    {
        static readonly Color LootGold = new Color(1f, 0.8f, 0.3f);

        partial void BuildLoot9(App app)
        {
            var p = game.Session.Progress;
            var s = game.Loot9;
            var top = Card(LootGold);
            Ui.Heading(top, "Free play", LootGold, 30);
            Ui.Body(top, LootRules.FreePlayLoop[0] + " " + LootRules.FreePlayLoop[2], 21, Ui.Cream);

            // Carried.
            if (s.Carried.Count > 0 || s.CarriedCar != null)
            {
                var c = Card(Ui.Danger);
                Ui.Heading(c, $"Carrying {Ui.Credits(s.CarriedValue + (s.CarriedCar is StolenCar sc0 ? sc0.Value : 0))}", Ui.Danger, 26);
                foreach (var it in s.Carried) Ui.Body(c, $"{it.Name}  ·  {Ui.Credits(it.Value)}", 20, Ui.Cream);
                if (s.CarriedCar is StolenCar sc) Ui.Body(c, $"Stolen {sc.Model.Spec().DisplayName}: drive it to a home to keep or sell it.", 20, Ui.Cream);
                Ui.Body(c, "Killed or busted before it's stored at home and it's gone.", 20);
                Ui.Button(c, "GPS TO THE NEAREST HOME", Ui.Teal, () => { game.SetWaypoint(Homes.Spawn(game.HomeNow, game.City.District).Position); Say("Waypoint set."); }, 22, 56);
            }

            // Side jobs.
            var j = Card(Ui.Teal);
            Ui.Heading(j, "Side jobs", Ui.Teal, 28);
            if (game.SideJobNow is SideJob now)
            {
                Ui.Body(j, $"On it: {now.Title} - {now.Current.Line} at {now.Current.Place}.", 21, Ui.Cream);
                Ui.Button(j, "DROP IT", Ui.Dim, () => { game.DropSideJob(); Open(App.Loot); }, 22, 56);
            }
            else if (game.Missions.Active) Ui.Body(j, "Finish the job you're on to take one.", 20);
            else
                foreach (var job in game.SideBoardNow())
                {
                    var jb = job;
                    if (jb.Reward < 0) continue;
                    Ui.Body(j, jb.Text, 20, Ui.Cream);
                    string pay = jb.Wager > 0 ? $"STAKE {Ui.Credits(jb.Wager)} TO WIN {Ui.Credits(jb.Payout)}" : $"PAYS {Ui.Credits(jb.Reward)}";
                    Ui.Button(j, $"ACCEPT: {jb.Title.ToUpperInvariant()}  ·  {pay}", Ui.Teal, () => { Say(game.AcceptSideJob(jb)); if (game.SideJobNow != null) Close(); }, 20, 56);
                }

            // Watch missions.
            var w = Card(Ui.Gold);
            Ui.Heading(w, $"Rare watches  ·  {s.WatchesFound.Count}/{Watches.All.Count} found", Ui.Gold, 28);
            foreach (var watch in Watches.Open(s))
            {
                var wd = watch;
                var m = Watches.MissionFor(s, wd);
                int step = Watches.StepOf(s, wd);
                Ui.Body(w, $"<b>{m.Title}</b> (worth about {Ui.Credits(wd.Value)})", 21, Ui.Cream);
                Ui.Body(w, step == 0 ? m.Intro : step < m.Steps.Count ? m.Steps[step].Hint : "Found.", 20);
                for (int k = 0; k < step && k < m.Steps.Count; k++) if (m.Steps[k].Reveal != null) Ui.Body(w, "• " + m.Steps[k].Reveal, 19);
                if (step < m.Steps.Count && step > 0) Ui.Body(w, m.Steps[step].Hint, 20, Ui.Cream);
                if (wd.Mission != WatchMissionKind.Riddle) Ui.Button(w, "GPS TO THE NEXT SPOT", Ui.Gold, () => Say(game.RouteToWatch(wd)), 20, 54);
            }
            Ui.Body(w, Watches.MakerBlurb(WatchMaker.Aubervane), 19);
            Ui.Body(w, Watches.MakerBlurb(WatchMaker.Kairovant), 19);

            // Rebuilds and the impound.
            foreach (var r in s.Rebuilds)
            {
                var proj = r;
                var c = Card(Ui.Sunset);
                Ui.Heading(c, $"Rebuild: {r.Model.Spec().DisplayName}  ·  {Junkyards.StageName(r.Stage)}", Ui.Sunset, 24);
                if (!r.AtHome) { Ui.Body(c, "Still at the junkyard: tow it home.", 20); continue; }
                if (r.Stage == RebuildStage.Done) { Ui.Body(c, $"Finished: sell for {Ui.Credits(Junkyards.RebuiltValue(r.Model))} or keep it (your stash at home).", 20, Ui.Cream); continue; }
                if (r.Working) { Ui.Body(c, $"Crew working: {Mathf.CeilToInt((float)Junkyards.Left(r, game.Session.Now) / 60f)} min left.", 20, Ui.Cream); continue; }
                Ui.Button(c, $"ORDER {Junkyards.PartsName(r.Stage).ToUpperInvariant()}  {Ui.Credits(Junkyards.PartsCost(r.Model, r.Stage, true))} (delivered)", Ui.Sunset,
                          () => { Say(game.StartRebuildStage(proj, true)); var said = message.text; Open(App.Loot); Say(said); }, 20, 54);
            }
            if (s.Impounded.Count > 0)
            {
                var c = Card(Ui.Danger);
                Ui.Heading(c, "Impounded", Ui.Danger, 24);
                foreach (var car in s.Impounded) Ui.Body(c, $"{car.Model.Spec().DisplayName}: release fee {Ui.Credits(car.Fee)} at the impound lot.", 20, Ui.Cream);
            }

            // Texts.
            if (s.Texts.Count > 0)
            {
                var t = Card(Ui.Violet);
                Ui.Heading(t, "Texts and tips", Ui.Violet, 24);
                for (int i = s.Texts.Count - 1, n = 0; i >= 0 && n < 6; i--, n++) Ui.Body(t, s.Texts[i], 19, Ui.Cream);
            }

            // At home.
            var h = Card(Ui.Teal);
            Ui.Heading(h, "Kept at home", Ui.Teal, 24);
            Ui.Fact(h, "Watches", $"{s.StoredCount(LootKind.Watch)} ({Ui.Credits(s.StoredValue(LootKind.Watch))})", Ui.Gold, 22);
            Ui.Fact(h, "Jewellery, art, packages", Ui.Credits(LootRules.CollectionValue(s) - s.StoredValue(LootKind.Watch)), Ui.Cream, 22);
            Ui.Fact(h, "Safes cracked", s.SafesCracked.ToString(), Ui.Cream, 22);
            Ui.Fact(h, "Stashes found", s.StashesFound.ToString(), Ui.Cream, 22);
        }
    }
}
