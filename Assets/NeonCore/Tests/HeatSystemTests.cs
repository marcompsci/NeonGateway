using System;

namespace NeonCore.Tests
{
    public class HeatSystemTests
    {
        public void TestStarThresholdsAndLabels()
        {
            Check.Equal(0, HeatRules.Stars(0));
            Check.Equal(0, HeatRules.Stars(9.9));
            Check.Equal(1, HeatRules.Stars(10));
            Check.Equal(2, HeatRules.Stars(30));
            Check.Equal(3, HeatRules.Stars(50));
            Check.Equal(4, HeatRules.Stars(70));
            Check.Equal(5, HeatRules.Stars(90));
            Check.Equal(5, HeatRules.Stars(100));
            Check.Equal("Wanted", new HeatState(35).Label);
            Check.Equal(6, HeatRules.Labels.Length, "one label per star count, 0...5");
        }

        public void TestEventsAddTheRightPoints()
        {
            var s = new HeatState();
            s = HeatSystem.Apply(HeatEvent.WallHit, s);
            Check.Equal(4.0, s.Points);
            s = HeatSystem.Apply(HeatEvent.PatrolHit, s);
            Check.Equal(19.0, s.Points);
            s = HeatSystem.Apply(HeatEvent.MissionEvent(12), s);
            Check.Equal(31.0, s.Points);
        }

        public void TestHeatIsClampedToZeroAndOneHundred()
        {
            Check.Equal(100.0, HeatSystem.Apply(HeatEvent.MissionEvent(500), new HeatState(90)).Points);
            Check.Equal(0.0, HeatSystem.Apply(HeatEvent.MissionEvent(-50), new HeatState(10)).Points);
            Check.Equal(100.0, new HeatState(400).Points);
        }

        public void TestRestrictedZoneAddsFourPerSecond()
        {
            var s = new HeatState();
            for (int n = 0; n < 60; n++) s = HeatSystem.Step(s, 1.0 / 60, true, true, false);
            Check.Near(4, s.Points, 0.001);
        }

        public void TestHeatHoldsDuringTheGracePeriodThenDecays()
        {
            var s = new HeatState(40);
            // 4 s unseen: inside the grace period, nothing drops.
            for (int n = 0; n < 240; n++) s = HeatSystem.Step(s, 1.0 / 60, false, false, false);
            Check.Near(40, s.Points, 0.001);
            // 1 more second: −8.
            for (int n = 0; n < 60; n++) s = HeatSystem.Step(s, 1.0 / 60, false, false, false);
            Check.Near(32, s.Points, 0.2);
        }

        public void TestBeingSeenResetsTheGraceTimer()
        {
            var s = new HeatState(40);
            for (int n = 0; n < 200; n++) s = HeatSystem.Step(s, 1.0 / 60, false, false, false);
            s = HeatSystem.Step(s, 1.0 / 60, true, false, false);
            Check.Equal(0.0, s.TimeUnseen);
            for (int n = 0; n < 200; n++) s = HeatSystem.Step(s, 1.0 / 60, false, false, false);
            Check.Near(40, s.Points, 0.001, "a fresh sighting restarts the 4 s grace");
        }

        public void TestSafehouseClearsHeat()
        {
            var s = HeatSystem.Step(new HeatState(95), 1.0 / 60, true, false, true);
            Check.Equal(0.0, s.Points);
            Check.Equal(0, s.Stars);
        }

        public void TestLosingTwoStarsTakesAboutEightSecondsUnseen()
        {
            var s = new HeatState(35);
            double t = 0.0;
            while (s.Stars > 0 && t < 60)
            {
                s = HeatSystem.Step(s, 1.0 / 60, false, false, false);
                t += 1.0 / 60;
            }
            Check.Near(4 + 25.0 / 8, t, 0.1, "4 s grace, then 35 → 10 points at 8/s");
        }
    }
}
