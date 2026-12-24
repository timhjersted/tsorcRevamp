using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;

namespace tsorcRevamp
{
    ///<summary>Opt-in for floaters that touch terrain with a smaller box than their hitbox, so they snag less: the hitbox
    ///rounded down to whole tiles, minus 4px of slack, centred. Applied by MethodSwaps to vanilla's tile collision, which
    ///RunLargeBody also reads, so routes and collision always agree. Hits on and by the NPC still use the full hitbox.</summary>
    public interface ISmallTerrainBody
    {
    }

    ///<summary>
    ///Reusable movement AI for HOVERING FLOATERS — demon-eye / hummingbird enemies that drift, can fully
    ///stop and hover, and move in any direction (unlike forward-flyers that must keep momentum, or ground
    ///walkers driven by FighterAI / SmartProjectileFighterAI). Works on any <see cref="Entity"/> (NPC or
    ///Projectile): it only reads/sets velocity + reads size, so the caller owns tileCollide and gravity
    ///(a floater should have NO gravity). State is caller-owned (store a <see cref="FloaterState"/> field).
    ///
    ///Navigation is a FLYING A* over open-air tiles (8-directional, ignores platforms) — the flying
    ///counterpart to SF4's ground A*. When it has line-of-sight to the target it hovers directly in a
    ///distance band (with a little drift/bob); when LOS is blocked it paths AROUND terrain to regain it,
    ///so a ranged floater's shots never spawn inside walls.
    ///</summary>
    public static class FloaterAI
    {
        const float Tile = 16f;

        public class FloaterState
        {
            public List<Point> Path;
            public int PathIndex;
            public int ReplanTimer;
            public float Bob;
            public int StuckTimer;
            public Vector2 LastCenter;

            // RunLargeBody only.
            public Vector2 StandoffDirection; // target -> hover spot it is committed to; Zero = none
            public int DirectRouteTicks;      // consecutive ticks a straight flight to the hover spot has been open
            public Point PathGoal;            // target tile the current path was planned for
        }

        ///<summary>Steer <paramref name="self"/> toward <paramref name="target"/>, hovering in
        ///[hoverMin,hoverMax] px and pathing around terrain to keep line-of-sight. Sets self.velocity.
        ///Returns true if it currently has LOS to the target (a good moment to fire).</summary>
        public static bool Run(Entity self, Entity target, FloaterState s,
            float topSpeed = 6f, float accel = 0.10f,
            float hoverMin = 180f, float hoverMax = 360f,
            int navRadius = 30, float bobAmplitude = 10f, bool keepLOS = true, float driftAmount = 22f)
        {
            s.Bob += 0.06f;
            if (target == null || !target.active)
            {
                self.velocity *= 0.92f;
                return false;
            }

            Vector2 toTarget = target.Center - self.Center;
            float dist = toTarget.Length();
            bool los = Collision.CanHitLine(self.Center, 1, 1, target.Center, 1, 1);

            int fw = Math.Max(1, self.width / 16);
            int fh = Math.Max(1, self.height / 16);

            Vector2 desired;
            if (los || !keepLOS)
            {
                // Direct hover: sit at the band midpoint on the sightline, with a little lateral drift + bob.
                s.Path = null;
                Vector2 dir = toTarget.SafeNormalize(Vector2.UnitX);
                float band = (hoverMin + hoverMax) * 0.5f;
                desired = target.Center - dir * band;
                desired += new Vector2((float)Math.Cos(s.Bob * 0.7f) * driftAmount, (float)Math.Sin(s.Bob) * bobAmplitude);
            }
            else
            {
                // LOS blocked: fly a path around the terrain.
                if (s.ReplanTimer <= 0 || s.Path == null || s.PathIndex >= s.Path.Count)
                {
                    Point start = self.position.ToTileCoordinates();
                    Point goal = target.position.ToTileCoordinates();
                    s.Path = FindFlyingPath(start, goal, navRadius, fw, fh);
                    s.PathIndex = 0;
                    s.ReplanTimer = 30;
                }
                if (s.ReplanTimer > 0) s.ReplanTimer--;

                if (s.Path != null && s.PathIndex < s.Path.Count)
                {
                    Point wp = s.Path[s.PathIndex];
                    Vector2 wpCenter = new Vector2(wp.X * Tile + fw * Tile * 0.5f, wp.Y * Tile + fh * Tile * 0.5f);
                    if (Vector2.Distance(self.Center, wpCenter) < 24f) s.PathIndex++;
                    desired = wpCenter;
                }
                else
                {
                    desired = target.Center; // no path found — steer straight and let physics stop us
                }
            }

            // Eased seek toward the desired point, clamped to top speed.
            Vector2 seek = desired - self.Center;
            float sd = seek.Length();
            Vector2 wanted = sd > 1f ? seek / sd * MathHelper.Min(sd * 0.06f, topSpeed) : Vector2.Zero;
            self.velocity = Vector2.Lerp(self.velocity, wanted, accel);

            HandleStuck(self, s);
            s.LastCenter = self.Center;
            return los;
        }

        ///<summary>Run for floaters wider than a tile: every route and hover spot is checked against the box the floater really
        ///collides with, so it never picks a gap it cannot fit through. Walks round to another standoff angle when the straight
        ///one is walled off. Commits to a hover spot, a route and a switch between them, so it does not jitter at corners.
        ///The owner must fall through platforms (NPC: CanFallThroughPlatforms => true).
        ///Returns true with a clear sightline to the target.</summary>
        public static bool RunLargeBody(Entity self, Entity target, FloaterState state, float topSpeed, float acceleration,
            float hoverMin, float hoverMax, int navRadius = 40, float bobAmplitude = 10f, float driftAmount = 22f)
        {
            Vector2 bodyPosition = self.position;
            int bodyWidth = self.width;
            int bodyHeight = self.height;
            if (self is NPC npc)
            {
                npc.GetTileCollisionParameters(out bodyPosition, out bodyWidth, out bodyHeight);
            }

            Vector2 bodyCenter = bodyPosition + new Vector2(bodyWidth, bodyHeight) * 0.5f;
            Vector2 toTarget = target.Center - bodyCenter;
            float distance = toTarget.Length();
            bool lineOfSight = Collision.CanHitLine(self.Center, 1, 1, target.Center, 1, 1);

            state.Bob += 0.06f;
            Vector2 drift = new Vector2((float)Math.Cos(state.Bob * 0.7f) * driftAmount, (float)Math.Sin(state.Bob) * bobAmplitude);

            // Hover spot: keep flying to the committed one while it works. Otherwise mid-band on the sightline, then fanned
            // out 25 degrees at a time to either side, until one has a clear shot and the body can fly straight to it.
            bool hoverSpotFound = false;
            Vector2 desired = bodyCenter;

            if (lineOfSight)
            {
                Vector2 awayFromTarget = -toTarget.SafeNormalize(Vector2.UnitX);
                float standoff = (hoverMin + hoverMax) * 0.5f;

                for (int i = -1; i < 11 && !hoverSpotFound; i++)
                {
                    Vector2 direction = state.StandoffDirection;
                    if (i >= 0)
                    {
                        float fanDegrees = (i + 1) / 2 * 25f;
                        if (i % 2 == 0)
                        {
                            fanDegrees = -fanDegrees;
                        }

                        direction = awayFromTarget.RotatedBy(MathHelper.ToRadians(fanDegrees));
                    }
                    else if (direction == Vector2.Zero)
                    {
                        continue;
                    }

                    Vector2 spot = target.Center + direction * standoff;
                    bool clearShot = Collision.CanHitLine(spot, 1, 1, target.Center, 1, 1);

                    if (clearShot && BodyCanFlyStraight(bodyPosition, bodyWidth, bodyHeight, spot))
                    {
                        hoverSpotFound = true;
                        desired = spot + drift;

                        // Only an off-angle spot needs committing to. Once there, the plain sightline spot takes over.
                        bool offAngle = i != 0;
                        bool arrived = Vector2.Distance(bodyCenter, spot) < 48f;
                        state.StandoffDirection = Vector2.Zero;
                        if (offAngle && !arrived)
                        {
                            state.StandoffDirection = direction;
                        }
                    }
                }
            }

            if (!hoverSpotFound)
            {
                state.StandoffDirection = Vector2.Zero;
            }

            // Leave a route only after 10 straight ticks of open flight. Peeking round a corner opens and shuts it every tick.
            bool canHover = hoverSpotFound || (lineOfSight && distance <= hoverMax);
            if (canHover)
            {
                state.DirectRouteTicks++;
            }
            else
            {
                state.DirectRouteTicks = 0;
            }

            bool onRoute = false;
            bool liningUp = false;

            if (canHover && (state.Path == null || state.DirectRouteTicks >= 10))
            {
                // Settled, or cornered inside the band with nowhere better: desired is then its own centre, so it holds.
                state.Path = null;
                state.ReplanTimer = 0;
            }
            else
            {
                // The footprint is the box rounded up to whole tiles, so any tile spot the A* allows really fits.
                int footprintWidth = (int)Math.Ceiling(bodyWidth / Tile);
                int footprintHeight = (int)Math.Ceiling(bodyHeight / Tile);
                Vector2 footprintCenter = new Vector2(footprintWidth, footprintHeight) * Tile * 0.5f;
                Point goal = target.position.ToTileCoordinates();

                if (state.ReplanTimer > 0)
                {
                    state.ReplanTimer--;
                }

                bool routeOutdated = state.Path == null;
                if (state.Path != null)
                {
                    int goalShift = Math.Abs(goal.X - state.PathGoal.X) + Math.Abs(goal.Y - state.PathGoal.Y);
                    Vector2 routeEnd = state.Path[state.Path.Count - 1].ToVector2() * Tile + footprintCenter;
                    routeOutdated = goalShift >= 4 || Vector2.Distance(bodyCenter, routeEnd) < 24f;
                }

                // Replan at most twice a second, and only for a reason: swapping between two equally long routes looks like
                // dithering. A failed search is not retried every tick either, as it can visit 5000 tiles.
                if (routeOutdated && state.ReplanTimer <= 0)
                {
                    Vector2 footprintTopLeft = (bodyCenter - footprintCenter) / Tile;
                    Point start = new Point((int)Math.Round(footprintTopLeft.X), (int)Math.Round(footprintTopLeft.Y));
                    start = NearestFit(start, footprintWidth, footprintHeight, 1);

                    state.Path = FindFlyingPath(start, goal, navRadius, footprintWidth, footprintHeight, wholeBodyDiagonals: true);
                    if (state.Path != null)
                    {
                        // Keep the start: when it sits off the tile grid, lining up there first makes the first move clear.
                        state.Path.Insert(0, start);
                    }

                    state.PathGoal = goal;
                    state.PathIndex = 0;
                    state.ReplanTimer = 30;
                }

                desired = bodyCenter;

                if (state.Path != null)
                {
                    // Cut to the farthest of the next 12 waypoints the body can reach in a straight line, instead of
                    // creeping tile to tile. None reachable: line up exactly on the current one, which opens the next.
                    int farthestIndex = Math.Min(state.PathIndex + 12, state.Path.Count - 1);
                    for (int i = farthestIndex; i > state.PathIndex; i--)
                    {
                        Vector2 candidate = state.Path[i].ToVector2() * Tile + footprintCenter;
                        if (BodyCanFlyStraight(bodyPosition, bodyWidth, bodyHeight, candidate))
                        {
                            state.PathIndex = i;
                            break;
                        }
                    }

                    desired = state.Path[state.PathIndex].ToVector2() * Tile + footprintCenter;
                    onRoute = state.PathIndex < state.Path.Count - 1;
                    liningUp = onRoute && Vector2.Distance(bodyCenter, desired) < 48f;
                }
            }

            // Ease toward the desired point. Mid-route keeps top speed; hovering and the last leg slow down on arrival.
            // Lining up at a tight corner brakes harder and steers sharper, or momentum would carry it past and back.
            Vector2 seek = desired - bodyCenter;
            float seekDistance = seek.Length();
            float speed = MathHelper.Min(seekDistance * 0.06f, topSpeed);
            float steering = acceleration;
            if (liningUp)
            {
                speed = MathHelper.Min(seekDistance * 0.12f, topSpeed);
                steering = MathHelper.Max(acceleration, 0.25f);
            }
            else if (onRoute)
            {
                speed = topSpeed;
            }

            Vector2 wantedVelocity = seek.SafeNormalize(Vector2.Zero) * speed;
            self.velocity = Vector2.Lerp(self.velocity, wantedVelocity, steering);

            // Only count as stuck while it still has somewhere to go, or a calm hover would get shoved around.
            if (onRoute || seekDistance > 48f)
            {
                bool shovedFree = HandleStuck(self, state);
                if (shovedFree)
                {
                    state.Path = null;
                    state.StandoffDirection = Vector2.Zero;
                }
            }
            else
            {
                state.StuckTimer = 0;
            }

            state.LastCenter = self.Center;
            return lineOfSight;
        }

        // Sweeps the terrain box to a destination centre in 12px steps (under one tile, so no wall is skipped).
        // Platforms do not block, matching the A*.
        static bool BodyCanFlyStraight(Vector2 bodyPosition, int bodyWidth, int bodyHeight, Vector2 destinationCenter)
        {
            Vector2 travel = destinationCenter - bodyPosition - new Vector2(bodyWidth, bodyHeight) * 0.5f;
            int steps = Math.Max(1, (int)Math.Ceiling(travel.Length() / 12f));

            for (int i = 1; i <= steps; i++)
            {
                Vector2 sweptPosition = bodyPosition + travel * (i / (float)steps);
                if (Collision.SolidCollision(sweptPosition, bodyWidth, bodyHeight))
                {
                    return false;
                }
            }

            return true;
        }

        // Pressed against terrain (barely moved for a while though it wants to): give a perpendicular nudge
        // and force a replan so it tries a new route. Returns true on the tick it does.
        static bool HandleStuck(Entity self, FloaterState s)
        {
            if (self.velocity.Length() > 0.6f && Vector2.Distance(self.Center, s.LastCenter) > 1.5f)
            {
                s.StuckTimer = 0;
                return false;
            }
            s.StuckTimer++;
            if (s.StuckTimer > 40)
            {
                s.StuckTimer = 0;
                s.ReplanTimer = 0;
                // The nudge is a random shove: server-only, or every machine shoves the floater a different way and
                // it visibly fights itself between position syncs. Clients keep replanning and take the velocity.
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    self.velocity += new Vector2(Main.rand.NextFloat(-3f, 3f), Main.rand.NextFloat(-4f, -1f));
                }

                return true;
            }

            return false;
        }

        #region Flying A*

        static bool Solid(int x, int y)
        {
            if (x < 5 || y < 5 || x > Main.maxTilesX - 5 || y > Main.maxTilesY - 5) return true;
            Tile t = Main.tile[x, y];
            // Platforms (solid-top) are passable for a floater; only real solids block.
            return t.HasTile && !t.IsActuated && Main.tileSolid[t.TileType] && !Main.tileSolidTop[t.TileType];
        }

        static bool Fits(int x, int y, int fw, int fh)
        {
            for (int dx = 0; dx < fw; dx++)
                for (int dy = 0; dy < fh; dy++)
                    if (Solid(x + dx, y + dy)) return false;
            return true;
        }

        static Point NearestFit(Point p, int fw, int fh, int maxR)
        {
            for (int r = 0; r <= maxR; r++)
                for (int dx = -r; dx <= r; dx++)
                    for (int dy = -r; dy <= r; dy++)
                        if (Math.Abs(dx) == r || Math.Abs(dy) == r)
                            if (Fits(p.X + dx, p.Y + dy, fw, fh))
                                return new Point(p.X + dx, p.Y + dy);
            return p;
        }

        static readonly Point[] Dirs8 =
        {
            new Point(1,0), new Point(-1,0), new Point(0,1), new Point(0,-1),
            new Point(1,1), new Point(1,-1), new Point(-1,1), new Point(-1,-1),
        };

        static List<Point> FindFlyingPath(Point start, Point goal, int radius, int fw, int fh, bool wholeBodyDiagonals = false)
        {
            if (!Fits(goal.X, goal.Y, fw, fh)) goal = NearestFit(goal, fw, fh, 6);
            if (start == goal) return null;

            int minX = start.X - radius, maxX = start.X + radius;
            int minY = start.Y - radius, maxY = start.Y + radius;

            var open = new PriorityQueue<Point, float>();
            var g = new Dictionary<Point, float>();
            var came = new Dictionary<Point, Point>();
            open.Enqueue(start, 0f);
            g[start] = 0f;

            int budget = 5000;
            Point best = start;
            float bestH = Heuristic(start, goal);

            while (open.Count > 0 && budget-- > 0)
            {
                Point cur = open.Dequeue();
                if (cur == goal) return Reconstruct(came, cur, start);

                float h = Heuristic(cur, goal);
                if (h < bestH) { bestH = h; best = cur; }

                float cg = g[cur];
                for (int i = 0; i < Dirs8.Length; i++)
                {
                    Point d = Dirs8[i];
                    Point nb = new Point(cur.X + d.X, cur.Y + d.Y);
                    if (nb.X < minX || nb.X > maxX || nb.Y < minY || nb.Y > maxY) continue;
                    if (!Fits(nb.X, nb.Y, fw, fh)) continue;
                    bool diag = d.X != 0 && d.Y != 0;
                    if (diag && (Solid(cur.X + d.X, cur.Y) || Solid(cur.X, cur.Y + d.Y))) continue; // no corner cutting

                    // The check above only covers the footprint's top-left tile; a big body also needs its other corners clear.
                    if (diag && wholeBodyDiagonals && (!Fits(nb.X, cur.Y, fw, fh) || !Fits(cur.X, nb.Y, fw, fh)))
                    {
                        continue;
                    }

                    float ng = cg + (diag ? 1.414f : 1f);
                    if (!g.TryGetValue(nb, out float old) || ng < old)
                    {
                        g[nb] = ng;
                        came[nb] = cur;
                        open.Enqueue(nb, ng + Heuristic(nb, goal));
                    }
                }
            }
            // No complete path — head toward the closest node we reached (still routes partway around).
            return best == start ? null : Reconstruct(came, best, start);
        }

        static float Heuristic(Point a, Point b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        static List<Point> Reconstruct(Dictionary<Point, Point> came, Point cur, Point start)
        {
            var path = new List<Point>();
            while (cur != start && came.ContainsKey(cur))
            {
                path.Add(cur);
                cur = came[cur];
            }
            path.Reverse();
            return path.Count > 0 ? path : null;
        }

        #endregion
    }
}
