using System;
using System.Collections.Generic;
using NeonCore;
using UnityEngine;
using UnityEngine.UI;

namespace NeonGateway
{
    /// <summary>
    /// The end of a job (Swift MissionCompleteView): the verdict, then the pay slip line by line (base, time
    /// bonus, drift bonus, damage, total), reputation, records, unlocks and the Street Challenge medal. Round 6: a
    /// failed job offers RETRY FROM CHECKPOINT (long jobs) and RETRY FROM START, both free; the intro camera is skipped.
    /// </summary>
    public sealed class ResultsPanel
    {
        public readonly Fader Fader;
        public event Action Continue;
        /// <summary>Round 6: retry the failed job (true = from the last checkpoint).</summary>
        public event Action<bool> Retry;
        readonly NeonButton continueButton, retryStart, retryCheckpoint;
        readonly Text verdict, jobTitle, tip;
        readonly RectTransform lines;
        readonly List<CanvasGroup> rows = new List<CanvasGroup>();
        readonly Image panel;
        float reveal;
        public JobReport Report { get; private set; }

        public ResultsPanel(RectTransform parent)
        {
            var root = Ui.Rect("Results", parent);
            Ui.Stretch(root);
            Fader = new Fader(root, new Vector2(0, -60));
            Ui.Dimmer(root, 0.7f);
            panel = Ui.Panel(root, "Panel", Ui.Ink, Ui.Gold);
            Ui.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 690));
            verdict = Ui.Label(panel.rectTransform, "", 64, Ui.Gold, TextAnchor.UpperCenter);
            Ui.Place(verdict.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -22), new Vector2(860, 80));
            verdict.gameObject.AddComponent<Outline>().effectColor = new Color(1, 0.8f, 0.3f, 0.3f);
            jobTitle = Ui.Label(panel.rectTransform, "", 28, Ui.Cream, TextAnchor.UpperCenter);
            Ui.Place(jobTitle.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -104), new Vector2(860, 40));
            lines = Ui.Rect("Lines", panel.rectTransform);
            Ui.Stretch(lines, 70, 70, 160, 140);
            Ui.Column(lines, 4);
            tip = Ui.Label(panel.rectTransform, "", 22, Ui.Dim, TextAnchor.LowerCenter, false);
            Ui.Stretch(tip.rectTransform, 60, 60, 520, 112);
            continueButton = Ui.Button(panel.rectTransform, "CONTINUE", Ui.Teal, () => Continue?.Invoke(), 34);
            Ui.Place(continueButton.Rt, new Vector2(0.5f, 0), new Vector2(0, 26), new Vector2(420, 80));
            retryCheckpoint = Ui.Button(panel.rectTransform, "RETRY FROM CHECKPOINT", Ui.Gold, () => Retry?.Invoke(true), 24);
            Ui.Place(retryCheckpoint.Rt, new Vector2(0, 0), new Vector2(30, 26), new Vector2(270, 80));
            retryStart = Ui.Button(panel.rectTransform, "RETRY FROM START", Ui.Sunset, () => Retry?.Invoke(false), 24);
            Ui.Place(retryStart.Rt, new Vector2(1, 0), new Vector2(-30, 26), new Vector2(270, 80));
            retryCheckpoint.Active = retryStart.Active = false;
        }

        static string Title(MissionOutcome o)
        {
            switch (o)
            {
                case MissionOutcome.Success: return "JOB DONE";
                case MissionOutcome.TimeUp: return "TIME'S UP";
                case MissionOutcome.Busted: return "BUSTED";
                case MissionOutcome.Wrecked: return "WRECKED";
                case MissionOutcome.KnockedOut: return "KNOCKED OUT";
                default: return "JOB DROPPED";
            }
        }

        static string Tip(JobReport r)
        {
            if (r.Success)
            {
                return r.Def.Kind == MissionKind.Taxi ? "Repeat customers and quick, clean rides are how drivers earn more per hour."
                     : "Revenue is what a job pays. Profit is what's left after what it cost you (repairs, fines, fuel).";
            }
            switch (r.Outcome)
            {
                case MissionOutcome.TimeUp: return "Too slow this time. Drifting through corners keeps the speed up, and every second left pays a bonus.";
                case MissionOutcome.Busted: return "Getting caught cost an impound fee. Lose the stars before you head for the drop.";
                case MissionOutcome.KnockedOut: return "Knocked out: a clinic bill and no pay. Pick your fights.";
                case MissionOutcome.Wrecked: return "The car gave out. A tougher ride, or fewer walls, next time.";
                default: return "No pay for a dropped job, but no harm done either. Take another from the phone.";
            }
        }

        void Line(string label, string value, Color c, int size = 30)
        {
            var row = Ui.Row(lines, size + 18, 10);
            var l = Ui.Label(row.transform, label, size, Ui.Cream, TextAnchor.MiddleLeft, false);
            Ui.Size(l, -1, -1, 1);
            var v = Ui.Label(row.transform, value, size, c, TextAnchor.MiddleRight);
            Ui.Size(v, -1, 300, 0);
            var group = row.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0;
            rows.Add(group);
        }

        public void Open(JobReport r)
        {
            Report = r;
            Ui.Clear(lines);
            rows.Clear();
            verdict.text = Loc.T(Title(r.Outcome));   // Round 8
            var colour = r.Success ? Ui.Gold : r.Outcome == MissionOutcome.Quit ? Ui.Cream : Ui.Danger;
            verdict.color = colour;
            panel.transform.Find("Rim").GetComponent<Image>().color = new Color(colour.r, colour.g, colour.b, 0.8f);
            int secs = Mathf.RoundToInt((float)r.Elapsed);
            jobTitle.text = $"{r.Def.Title}  ·  {secs / 60}:{secs % 60:00}";
            var p = r.Update.Payout;
            if (r.Success)
            {
                Line("Base pay", Ui.Credits(p.Base), Ui.Cream);
                if (p.TimeBonus > 0) Line("Time bonus", "+" + Ui.Credits(p.TimeBonus), Ui.Good);
                if (p.DriftBonus > 0) Line("Drift bonus", "+" + Ui.Credits(p.DriftBonus), Ui.Good);
                if (p.DamagePenalty > 0) Line("Damage", "−" + Ui.Credits(p.DamagePenalty), Ui.Danger);
                if (r.Challenge is StreetChallenge.Outcome c)
                {
                    Line($"{c.Medal.Label()} medal vs {StreetChallenge.RivalName} ({r.RivalTime:0.0}s)", c.Bonus > 0 ? "+" + Ui.Credits(c.Bonus) : "kept", Ui.Gold);
                }
                if (r.Race is RaceSeries.Result race && r.RaceIndex >= 0)
                {
                    var rival = RaceSeries.Rivals[r.RaceIndex];
                    Line(race.Won ? $"Beat {rival.Name} ({race.RivalTime:0.0}s)" : $"{rival.Name} won ({race.RivalTime:0.0}s)",
                         race.Bonus > 0 ? "+" + Ui.Credits(race.Bonus) : race.Won ? "won again" : "rematch?", race.Won ? Ui.Gold : Ui.Dim);
                    if (race.Series) Line("Street race series", "CHAMPION", Ui.Magenta);
                }
                if (!string.IsNullOrEmpty(r.Extra)) Line(r.Extra, "", Ui.Magenta, 26);
                Line("Paid", Ui.Credits(r.CreditsAfter - r.CreditsBefore), Ui.Gold, 36);
                Line("Reputation", $"+{p.RepXP} XP", Ui.Teal);
                if (r.Update.LeveledUpTo is int lvl) Line($"Rep level {lvl}!", "new work", Ui.Magenta);
                foreach (var id in r.Update.UnlockedJobs) Line("Unlocked", Missions.With(id)?.Title ?? id.ToString(), Ui.Magenta, 26);
                if (r.Update.NewBestScore) Line("New best score", p.Score.ToString("N0"), Ui.Sunset, 26);
            }
            else
            {
                Line("Pay", Ui.Credits(0), Ui.Dim);
                if (r.CreditsAfter != r.CreditsBefore) Line("Fees", Ui.Signed(r.CreditsAfter - r.CreditsBefore), Ui.Danger);
            }
            tip.text = Tip(r);
            // Round 6: retries (free) for a failed job; the continue button moves to the middle between them.
            retryStart.Active = r.CanRetry;
            retryCheckpoint.Active = r.CanRetry && r.HasCheckpoint;
            continueButton.Rt.sizeDelta = new Vector2(r.CanRetry ? 260 : 420, 80);
            if (r.CanRetry) tip.text += "\nRetrying is free.";
            reveal = 0;
            Fader.Rt.SetAsLastSibling();
            Fader.Show(true);
        }

        public void Close() => Fader.Show(false);

        public bool OffersCheckpoint => retryCheckpoint.Rt.gameObject.activeSelf;
        public void ScriptRetry(bool fromCheckpoint) => Retry?.Invoke(fromCheckpoint);
        public bool IsOpen => Fader.Shown;

        public void Tick(float dt)
        {
            Fader.Tick(dt);
            if (!Fader.Visible) return;
            // Each line slides in after the one before.
            reveal += dt;
            for (int i = 0; i < rows.Count; i++)
            {
                float a = Mathf.Clamp01((reveal - 0.25f - i * 0.18f) * 4f);
                rows[i].alpha = a;
            }
        }

        /// <summary>Called by the director when lines are added (fees after the report).</summary>
        public void AddFee(int paid)
        {
            if (paid > 0) Line("Fee", "−" + Ui.Credits(paid), Ui.Danger);
        }
    }
}
