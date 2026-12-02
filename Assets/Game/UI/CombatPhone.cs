using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 9 phone page CREWS: every crew in Solara State with its colour, turf, contact, your standing and rep. Call a
    /// contact for work (courier run, collect a debt, protect the stash: paid, and they stop being hostile), sell product
    /// packages to the rival of the crew you took them from, pay to make peace with a crew you've crossed, or set the GPS
    /// to their hood. Also shows your armour, the carry permit and the penalties (hospital ¢1,000; busted ¢1,000 + ¢2,500 bail).
    /// </summary>
    public sealed partial class PhoneUI
    {
        partial void BuildCombat9()
        {
            var p = game.Session.Progress;
            var s = game.CombatSave;
            var top = Card(new Color(1f, 0.32f, 0.4f));
            Ui.Heading(top, "Crews", new Color(1f, 0.32f, 0.4f), 32);
            Ui.Body(top, "Work for a crew and they leave you alone. Rob them and they shoot on sight. Violence in a hood brings the police in two or three minutes.", 20);
            if (s.Product > 0)
            {
                var from = Crews.ByKey(s.ProductFrom);
                string rival = from != null ? Crews.Rival(from.Value).Name : "?";
                Ui.Fact(top, "Product carried", Loc.F("{0} packages (only {1} will buy)", s.Product, rival), Ui.Gold, 22);
            }
            Ui.Fact(top, "Carry permit", Loc.T(s.Permit ? "On file" : "None"), s.Permit ? Ui.Good : Ui.Dim, 22);
            Ui.Fact(top, "If you're killed", Loc.F("Hospital, {0}; you keep what you own", Ui.Credits(CombatOutcome.DeathFee)), Ui.Cream, 20);
            Ui.Fact(top, "If you're busted", Loc.F("{0} fine + {1} bail", Ui.Credits(CombatOutcome.BustFine), Ui.Credits(CombatOutcome.Bail)), Ui.Cream, 20);

            var hoods = StateAnchors.All(AnchorKind.Hood);
            for (int i = 0; i < hoods.Count; i++)
            {
                var hood = hoods[i];
                var crew = Crews.ForHood(i);
                var colour = Ui.ToColor(crew.Colour);
                var c = Card(colour);
                var stance = s.StanceWith(crew.Key);
                Ui.Heading(c, crew.Name, colour, 28);
                Ui.Body(c, Loc.F("{0} · {1} · \"{2}\"", hood.Name, hood.Region, crew.Motto), 20);
                Ui.Fact(c, "Standing", Loc.T(stance == CrewStance.Working ? "Working with them" : stance == CrewStance.Hostile ? "Hostile" : "Neutral"),
                        stance == CrewStance.Hostile ? Ui.Danger : stance == CrewStance.Working ? Ui.Good : Ui.Cream, 22);
                Ui.Fact(c, "Rep", s.RepWith(crew.Key).ToString(), Ui.Cream, 22);
                Ui.Fact(c, "Rivals", Crews.Rival(crew).Name, Ui.Dim, 20);
                var crewCopy = crew;
                int hoodIndex = i;
                if (stance == CrewStance.Hostile)
                {
                    int price = Crews.PeacePrice(s, crew);
                    Ui.Button(c, Loc.F("CALL {0}: MAKE PEACE  ·  {1}", crew.Contact.ToUpperInvariant(), Ui.Credits(price)), colour, () =>
                    {
                        if (Crews.MakePeace(game.Session.Progress, game.CombatSave, crewCopy)) { game.CrewChanged(crewCopy); Say(Loc.F("{0}: \"Fine. We're square.\"", crewCopy.Contact)); }
                        else Say("Not enough cash.");
                        Open(App.Crews);
                    }, 22, 56);
                }
                else if (game.CrewJobActive)
                    Ui.Body(c, "Finish the crew job you're on first.", 20, Ui.Dim);
                else
                    foreach (CrewJobKind k in new[] { CrewJobKind.Courier, CrewJobKind.Collect, CrewJobKind.Protect })
                    {
                        var kind = k;
                        Ui.Button(c, Loc.F("{0}  ·  {1}", Loc.T(Crews.JobTitle(k)).ToUpperInvariant(), Ui.Credits(Crews.JobPay(k, s.RepWith(crew.Key)))), colour, () =>
                        {
                            if (game.StartCrewJob(hoodIndex, kind)) { Say(Crews.JobBrief(kind, crewCopy)); Close(); }
                            else Say("They won't work with you right now.");
                        }, 21, 54);
                    }
                if (s.Product > 0 && Crews.ByKey(s.ProductFrom) is CrewDef src && Crews.Rival(src).Key == crew.Key && stance != CrewStance.Hostile)
                    Ui.Button(c, Loc.F("SELL {0} PACKAGES  ·  {1}", s.Product, Ui.Credits(s.Product * Crews.PackagePrice)), Ui.Gold, () =>
                    {
                        int paid = Crews.SellProduct(game.Session.Progress, game.CombatSave, crewCopy);
                        game.Session.Save();
                        Say(paid > 0 ? Loc.F("{0} paid {1}.", crewCopy.Contact, Ui.Credits(paid)) : "They won't buy.");
                        Open(App.Crews);
                    }, 22, 56);
                Ui.Button(c, "GPS TO THEIR HOOD", Ui.Dim, () => { game.SetWaypoint(hood.Position); Say(Loc.F("Waypoint set: {0}.", hood.Name)); }, 20, 50);
            }
        }
    }
}
