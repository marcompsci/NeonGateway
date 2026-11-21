using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// The Street Challenge ghosts: Nova (the game's own courier, magenta) drives her recorded line, and the player's
    /// best run this week (teal) races alongside, both as see-through cars that nothing collides with. They're
    /// posed every frame at the job's clock and vanish when the run ends.
    /// </summary>
    public sealed class GhostRacer
    {
        readonly Transform parent;
        VehicleView nova, mine;
        Ghost novaGhost, mineGhost;
        public bool NovaShown => nova != null && nova.Root.activeSelf;
        public bool BestShown => mine != null && mine.Root.activeSelf;
        public Vector3 NovaPosition => nova != null ? nova.Root.transform.position : Vector3.zero;

        public GhostRacer(Transform parent) { this.parent = parent; }

        VehicleView Make(VehicleView old, Ghost g, Color tint, string key)
        {
            string model = Bootstrap.ModelFor(g.Vehicle);
            if (old != null && old.ModelName == model) return old;
            old?.Dispose();
            var v = new VehicleView(model, tint, parent);
            v.SetGhost(Mats.Clear(key, tint, 0.9f, 0.2f));
            v.Root.name = "Ghost " + key;
            return v;
        }

        /// <summary>Per frame. Null ghosts hide their car.</summary>
        public void Update(Ghost rival, Ghost best, double t, float dt)
        {
            if (!ReferenceEquals(rival, novaGhost)) { novaGhost = rival; if (rival != null) nova = Make(nova, rival, new Color(1f, 0.25f, 0.68f, 0.33f), "ghost.nova"); }
            if (!ReferenceEquals(best, mineGhost)) { mineGhost = best; if (best != null) mine = Make(mine, best, new Color(0.25f, 0.96f, 0.93f, 0.28f), "ghost.best"); }
            Pose(nova, novaGhost, t, dt);
            Pose(mine, mineGhost, t, dt);
        }

        static void Pose(VehicleView v, Ghost g, double t, float dt)
        {
            if (v == null) return;
            var pose = g?.Pose(t);
            bool on = pose != null;
            v.SetVisible(on);
            if (!on) return;
            var (position, heading) = pose.Value;
            v.Pose(Units.ToWorld(position), Units.Yaw(heading), 12f, 0f, false, false, dt);
        }

        public void Hide() => Update(null, null, 0, 0);
    }
}
