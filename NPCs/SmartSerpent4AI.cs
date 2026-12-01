using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using tsorcRevamp.NPCs.Bosses.GreatSerpent;

namespace tsorcRevamp.NPCs
{
    ///<summary>
    ///Pathfinding for the GreatSerpent boss: A* over a grid of HEAD CELLS -- every spot where the head's terrain box
    ///(SerpentAI.HeadTerrainWidth x HeadTerrainHeight, 2 columns x 3 rows) fits without touching a blocking tile.
    ///<para/>
    ///Why a grid and not floor spans: the serpent isn't a biped. It clings to walls, climbs shafts and slithers round
    ///lumps, which a floor-span graph with jump-style edges can't express -- in the crimson caves that graph came back
    ///"no-path" for over half of every fight and the head fell back to ramming straight at the player. Here the rules are:
    ///<para/>- A cell is SUPPORTED when it rests on a floor or touches a wall on either side. The head can move freely
    ///between supported cells in all 8 directions, including straight up a wall (clinging).
    ///<para/>- Its head may stick out up to ReachTiles cells from a supported cell in any direction, up included (pushing out
    ///under a cliff lip and up round it). Beyond that reach it can never rise (no climbing open air), can always drop
    ///(falling off a ledge), and can cross sideways only as a short gap with support on both sides within
    ///BridgeHalfSpanTiles (the body holds it across).
    ///<para/>- If the player can't be reached, the plan goes to the closest reachable cell instead of failing.
    ///<para/>
    ///Division of labour: this file decides the route and hands back a lookahead waypoint each tick (the farthest of the
    ///next few path cells the head can see in a straight line, which is what rounds corners and takes the wider angle).
    ///SerpentAI.RunGroundMovement's path-follow branch steers the head at it. No plan (player close and in sight) =
    ///the reactive close-quarters behaviour.
    ///</summary>
    public static class SmartSerpent4AI
    {
        const int TileSize = 16;

        //-- Search window --
        const int WindowPadTiles = 24;          //cells searched beyond the head/player bounding box
        const int MaxPlanSpanXTiles = 140;      //give up planning beyond this separation ("too-far")
        const int MaxPlanSpanYTiles = 90;
        const int MaxSearchExpansions = 40000;  //hard cap per search (the window is at most ~190x140 cells)

        //-- Movement rules --
        const int BridgeHalfSpanTiles = 6;      //an unsupported sideways cell needs support within this many cells on BOTH sides (gaps up to ~12)
        const int ReachTiles = 3;               //the head may stick out this many cells from a supported cell in any direction (over a lip, rearing up a step)
        const int ReachExtraCost = 8;           //per unsupported cell entered under the reach rule
        const int StraightCost = 10;
        const int DiagonalCost = 14;
        const int ClimbExtraCost = 6;           //per upward cell: prefer floors, but climb readily
        const int BridgeExtraCost = 20;         //per cell crossed over a gap
        const int FallExtraCost = 2;
        const int BadCellPenalty = 80;
        const int BadCellRadiusTiles = 2;

        //-- Replan cadence / execution --
        const int ReplanIntervalTicks = 20;
        const int FailedPlanRetryTicks = 35;
        const int PlanStaleTiles = 6;           //player's goal cell moved this far from the plan's end -> replan
        const int ProgressTimeoutTicks = 60;    //no path cell reached for this long -> mark the spot bad and replan
        const int BadCellTTLTicks = 600;
        const int LookaheadCells = 7;           //how far ahead along the path the steering target may be
        const float ReachedCellPixels = 14f;    //head centre within this of a cell centre = cell reached
        const float LookaheadSampleStepPixels = 8f;

        //-- Direct engagement: close and in sight -> the reactive kite/attack logic owns movement --
        const float DirectEngageXTiles = 13f;
        const float DirectEngageYTiles = 3f;

        public enum StepKind { Slither, Climb, Drop, SpanGap }

        ///<summary>One path cell. TargetX = the head box's left column, TargetY = the head box's bottom row.</summary>
        public struct PlanStep
        {
            public StepKind Kind;
            public int TargetX;
            public int TargetY;

            public PlanStep(StepKind kind, int targetX, int targetY)
            {
                Kind = kind;
                TargetX = targetX;
                TargetY = targetY;
            }
        }

        // ================================================================================
        //  Entry point -- called every RunGroundMovement tick
        // ================================================================================

        ///<summary>
        ///Maintains the plan and returns the waypoint (head centre position) the head should steer at this tick, plus
        ///the kind of the next path cell. Returns false when the player is close and in sight (direct engagement), when
        ///there's no plan, or when the plan just finished.
        ///</summary>
        internal static bool UpdateAndSteer(NPC npc, GreatSerpentHead data, Player player, out Vector2 target, out StepKind kind)
        {
            target = player.Center;
            kind = StepKind.Slither;

            if (data.ReplanCooldownTimer > 0)
            {
                data.ReplanCooldownTimer--;
            }

            float dxTiles = Math.Abs(player.Center.X - npc.Center.X) / TileSize;
            float dyTiles = Math.Abs(player.Center.Y - npc.Center.Y) / TileSize;
            bool lineOfSight = Collision.CanHit(npc.position, npc.width, npc.height, player.position, player.width, player.height);
            if (lineOfSight && dxTiles <= DirectEngageXTiles && dyTiles <= DirectEngageYTiles)
            {
                if (data.Plan != null)
                {
                    data.Plan = null;
                    data.LastPlanResult = "direct";
                }
                return false;
            }

            bool needPlan = data.Plan == null || data.PlanIndex >= data.Plan.Count || PlanStale(data, player);
            if (needPlan && data.ReplanCooldownTimer <= 0)
            {
                Replan(npc, data, player);
                data.ReplanCooldownTimer = ReplanIntervalTicks;
                if (data.Plan == null)
                {
                    data.ReplanCooldownTimer = FailedPlanRetryTicks;
                }
            }

            if (data.Plan == null || data.PlanIndex >= data.Plan.Count)
            {
                return false;
            }

            //-- Progress: jump PlanIndex past the farthest nearby cell the head has reached (tolerates overshoot) --
            int scanEnd = Math.Min(data.Plan.Count, data.PlanIndex + LookaheadCells + 2);
            int reachedIndex = -1;
            for (int i = data.PlanIndex; i < scanEnd; i++)
            {
                Vector2 cellCenter = CellToHeadCenter(data.Plan[i].TargetX, data.Plan[i].TargetY, npc.height);
                if (Vector2.Distance(npc.Center, cellCenter) <= ReachedCellPixels)
                {
                    reachedIndex = i;
                }
            }

            if (reachedIndex >= 0)
            {
                data.PlanIndex = reachedIndex + 1;
                data.PlanStepTimer = ProgressTimeoutTicks;
                if (data.PlanIndex >= data.Plan.Count)
                {
                    data.Plan = null;
                    data.LastPlanResult = "plan-done";
                    return false;
                }
            }
            else
            {
                data.PlanStepTimer--;
                if (data.PlanStepTimer <= 0)
                {
                    //Stalled: the head couldn't reach the next cell (body snag, a tile changed, a squeeze it can't make).
                    //Penalise that spot so the replan prefers another way round.
                    PlanStep stalled = data.Plan[data.PlanIndex];
                    data.BadEdges[(stalled.TargetX, stalled.TargetY)] = (int)Main.GameUpdateCount + BadCellTTLTicks;
                    data.Plan = null;
                    data.LastPlanResult = $"stall {stalled.Kind}->{stalled.TargetX},{stalled.TargetY}";
                    return false;
                }
            }

            //-- Lookahead: steer at the farthest of the next few cells the head box can reach in a straight line (the
            //same box sweep BlockHeadAtTerrain uses, so a shortcut is never into terrain). The first blocked one ends it. --
            int targetIndex = data.PlanIndex;
            StepKind firstKind = data.Plan[data.PlanIndex].Kind;
            int lookaheadEnd = Math.Min(data.Plan.Count, data.PlanIndex + LookaheadCells);
            for (int i = data.PlanIndex + 1; i < lookaheadEnd; i++)
            {
                Vector2 cellCenter = CellToHeadCenter(data.Plan[i].TargetX, data.Plan[i].TargetY, npc.height);
                if (!StraightMoveClear(npc, cellCenter))
                {
                    break;
                }

                targetIndex = i;
            }

            PlanStep step = data.Plan[targetIndex];
            target = CellToHeadCenter(step.TargetX, step.TargetY, npc.height);
            kind = firstKind;
            return true;
        }

        ///<summary>The stuck detector arming its forced-wander recovery means path following demonstrably failed --
        ///drop the plan and penalise the cell it died on so the post-wander replan tries another route.</summary>
        internal static void OnStuckRecoveryArmed(GreatSerpentHead data)
        {
            if (data.Plan != null && data.PlanIndex < data.Plan.Count)
            {
                PlanStep step = data.Plan[data.PlanIndex];
                data.BadEdges[(step.TargetX, step.TargetY)] = (int)Main.GameUpdateCount + BadCellTTLTicks;
            }
            data.Plan = null;
            data.LastPlanResult = "stuck-wander";
        }

        ///<summary>For SerpentAI's log line: `plan=<idx>/<count> <kind>-><x>,<y>`.</summary>
        internal static string DescribePlan(GreatSerpentHead data)
        {
            if (data.Plan == null)
            {
                return "none";
            }

            string value = $"{data.PlanIndex}/{data.Plan.Count}";
            if (data.PlanIndex < data.Plan.Count)
            {
                PlanStep step = data.Plan[data.PlanIndex];
                value += $" {step.Kind}->{step.TargetX},{step.TargetY}";
            }
            return value;
        }

        ///<summary>Head centre when its terrain box sits in cell (x, y): box columns x..x+1, bottom edge on the
        ///boundary under row y (the box is bottom-aligned with the hitbox, so the hitbox bottom sits there too).</summary>
        static Vector2 CellToHeadCenter(int cellX, int cellY, int npcHeight)
        {
            float centerX = cellX * TileSize + TileSize;
            float centerY = (cellY + 1) * TileSize - npcHeight * 0.5f;
            return new Vector2(centerX, centerY);
        }

        ///<summary>True when the head's terrain box can travel in a straight line from where it is to `targetCenter`.
        ///Sampled every LookaheadSampleStepPixels with the same box test BlockHeadAtTerrain uses.</summary>
        static bool StraightMoveClear(NPC npc, Vector2 targetCenter)
        {
            Vector2 move = targetCenter - npc.Center;
            float length = move.Length();
            int samples = Math.Max(1, (int)Math.Ceiling(length / LookaheadSampleStepPixels));
            Vector2 startBox = SerpentAI.HeadTerrainBoxTopLeft(npc.position, npc.width, npc.height);

            for (int i = 1; i <= samples; i++)
            {
                Vector2 sampleBox = startBox + move * (i / (float)samples);
                if (SerpentAI.HeadTerrainBoxBlocked(sampleBox))
                {
                    return false;
                }
            }

            return true;
        }

        static bool PlanStale(GreatSerpentHead data, Player player)
        {
            if (data.Plan == null || data.Plan.Count == 0)
            {
                return true;
            }

            PlanStep last = data.Plan[data.Plan.Count - 1];
            int playerCellX = (int)Math.Round(player.Center.X / TileSize) - 1;
            int playerCellY = (int)((player.Bottom.Y - 1f) / TileSize);
            bool movedX = Math.Abs(playerCellX - last.TargetX) > PlanStaleTiles;
            bool movedY = Math.Abs(playerCellY - last.TargetY) > PlanStaleTiles;
            return movedX || movedY;
        }

        // ================================================================================
        //  Grid
        // ================================================================================

        ///<summary>Per-replan snapshot of the window: which cells the head box fits in and which are supported.
        ///Cell coordinates are world tile coords (box left column, box bottom row); arrays are offset by the origin.</summary>
        class HeadGrid
        {
            public int OriginX;
            public int OriginY;
            public int Width;
            public int Height;
            public bool[] Passable;
            public bool[] Supported;
            public byte[] SupportDistance; //8-way cell steps (through passable cells) to the nearest supported cell; capped at ReachTiles + 1
            public sbyte[] BridgeCache; //0 = unknown, 1 = bridgeable, -1 = not

            public bool InBounds(int cellX, int cellY)
            {
                bool insideX = cellX >= OriginX && cellX < OriginX + Width;
                bool insideY = cellY >= OriginY && cellY < OriginY + Height;
                return insideX && insideY;
            }

            public int Index(int cellX, int cellY)
            {
                return (cellY - OriginY) * Width + (cellX - OriginX);
            }
        }

        static HeadGrid BuildGrid(int xMin, int xMax, int yMin, int yMax)
        {
            HeadGrid grid = new HeadGrid();
            grid.OriginX = xMin;
            grid.OriginY = yMin;
            grid.Width = xMax - xMin + 1;
            grid.Height = yMax - yMin + 1;

            //Tile snapshot with the margin the box tests need: one column left, two right (box is 2 wide + right wall),
            //three rows up (box is 3 tall), one row down (floor).
            int tileOriginX = xMin - 1;
            int tileOriginY = yMin - 2;
            int tileWidth = grid.Width + 3;
            int tileHeight = grid.Height + 3;
            bool[] blocking = new bool[tileWidth * tileHeight];
            bool[] floor = new bool[tileWidth * tileHeight];
            for (int tileY = 0; tileY < tileHeight; tileY++)
            {
                for (int tileX = 0; tileX < tileWidth; tileX++)
                {
                    int worldX = tileOriginX + tileX;
                    int worldY = tileOriginY + tileY;
                    int tileIndex = tileY * tileWidth + tileX;
                    blocking[tileIndex] = SerpentAI.IsSerpentBlockingTile(worldX, worldY);
                    floor[tileIndex] = SerpentAI.IsSerpentFloorTile(worldX, worldY);
                }
            }

            grid.Passable = new bool[grid.Width * grid.Height];
            grid.Supported = new bool[grid.Width * grid.Height];
            grid.BridgeCache = new sbyte[grid.Width * grid.Height];

            for (int cellY = yMin; cellY <= yMax; cellY++)
            {
                for (int cellX = xMin; cellX <= xMax; cellX++)
                {
                    //Local tile coords of the box's top-left tile (column cellX, row cellY - 2).
                    int localX = cellX - tileOriginX;
                    int localTopY = cellY - 2 - tileOriginY;

                    bool fits = true;
                    for (int row = 0; row < SerpentAI.HeadClearanceRows && fits; row++)
                    {
                        for (int column = 0; column < 2; column++)
                        {
                            if (blocking[(localTopY + row) * tileWidth + localX + column])
                            {
                                fits = false;
                                break;
                            }
                        }
                    }

                    int cellIndex = grid.Index(cellX, cellY);
                    grid.Passable[cellIndex] = fits;
                    if (!fits)
                    {
                        continue;
                    }

                    //Supported: a floor under either box column, or a wall beside the box on either side.
                    int floorRowIndex = (localTopY + SerpentAI.HeadClearanceRows) * tileWidth;
                    bool onFloor = floor[floorRowIndex + localX] || floor[floorRowIndex + localX + 1];
                    bool besideWall = false;
                    for (int row = 0; row < SerpentAI.HeadClearanceRows; row++)
                    {
                        int rowIndex = (localTopY + row) * tileWidth;
                        if (blocking[rowIndex + localX - 1] || blocking[rowIndex + localX + 2])
                        {
                            besideWall = true;
                            break;
                        }
                    }

                    grid.Supported[cellIndex] = onFloor || besideWall;
                }
            }

            //Reach field: multi-source BFS out from every supported cell through passable cells, 8-way, stopping at
            //ReachTiles. Cells it never reaches keep ReachTiles + 1 ("out of reach").
            int cellTotal = grid.Width * grid.Height;
            byte outOfReach = (byte)(ReachTiles + 1);
            grid.SupportDistance = new byte[cellTotal];
            Queue<int> frontier = new Queue<int>();
            for (int i = 0; i < cellTotal; i++)
            {
                grid.SupportDistance[i] = outOfReach;
                if (grid.Passable[i] && grid.Supported[i])
                {
                    grid.SupportDistance[i] = 0;
                    frontier.Enqueue(i);
                }
            }

            while (frontier.Count > 0)
            {
                int current = frontier.Dequeue();
                int nextDistance = grid.SupportDistance[current] + 1;
                if (nextDistance > ReachTiles)
                {
                    continue;
                }

                int currentX = grid.OriginX + current % grid.Width;
                int currentY = grid.OriginY + current / grid.Width;
                for (int direction = 0; direction < 8; direction++)
                {
                    int neighbourX = currentX + NeighbourOffsetX[direction];
                    int neighbourY = currentY + NeighbourOffsetY[direction];
                    if (!grid.InBounds(neighbourX, neighbourY))
                    {
                        continue;
                    }

                    int neighbourIndex = grid.Index(neighbourX, neighbourY);
                    if (!grid.Passable[neighbourIndex] || grid.SupportDistance[neighbourIndex] <= nextDistance)
                    {
                        continue;
                    }

                    grid.SupportDistance[neighbourIndex] = (byte)nextDistance;
                    frontier.Enqueue(neighbourIndex);
                }
            }

            return grid;
        }

        ///<summary>An unsupported cell the head may cross SIDEWAYS: a supported cell exists within BridgeHalfSpanTiles on
        ///both sides of it along the same row, through passable cells -- a gap the body can hold the head across.</summary>
        static bool IsBridgeable(HeadGrid grid, int cellX, int cellY)
        {
            int cellIndex = grid.Index(cellX, cellY);
            if (grid.BridgeCache[cellIndex] != 0)
            {
                return grid.BridgeCache[cellIndex] > 0;
            }

            bool supportLeft = false;
            bool supportRight = false;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int step = 1; step <= BridgeHalfSpanTiles; step++)
                {
                    int scanX = cellX + side * step;
                    if (!grid.InBounds(scanX, cellY) || !grid.Passable[grid.Index(scanX, cellY)])
                    {
                        break;
                    }

                    if (grid.Supported[grid.Index(scanX, cellY)])
                    {
                        if (side < 0)
                        {
                            supportLeft = true;
                        }
                        else
                        {
                            supportRight = true;
                        }
                        break;
                    }
                }
            }

            bool bridgeable = supportLeft && supportRight;
            grid.BridgeCache[cellIndex] = (sbyte)(bridgeable ? 1 : -1);
            return bridgeable;
        }

        // ================================================================================
        //  Replan
        // ================================================================================

        static void Replan(NPC npc, GreatSerpentHead data, Player player)
        {
            data.Plan = null;
            data.PlanIndex = 0;

            int headCellX = (int)Math.Round(npc.Center.X / TileSize) - 1;
            int headCellY = (int)((npc.position.Y + npc.height - 1f) / TileSize);
            int playerCellX = (int)Math.Round(player.Center.X / TileSize) - 1;
            int playerCellY = (int)((player.Bottom.Y - 1f) / TileSize);

            if (Math.Abs(playerCellX - headCellX) > MaxPlanSpanXTiles || Math.Abs(playerCellY - headCellY) > MaxPlanSpanYTiles)
            {
                data.LastPlanResult = "too-far";
                return;
            }

            int xMin = Math.Max(2, Math.Min(headCellX, playerCellX) - WindowPadTiles);
            int xMax = Math.Min(Main.maxTilesX - 4, Math.Max(headCellX, playerCellX) + WindowPadTiles);
            int yMin = Math.Max(4, Math.Min(headCellY, playerCellY) - WindowPadTiles);
            int yMax = Math.Min(Main.maxTilesY - 3, Math.Max(headCellY, playerCellY) + WindowPadTiles);

            //Prune expired bad cells before they feed costs.
            int now = (int)Main.GameUpdateCount;
            if (data.BadEdges.Count > 0)
            {
                List<(int, int)> expired = new List<(int, int)>();
                foreach (var entry in data.BadEdges)
                {
                    if (entry.Value <= now)
                    {
                        expired.Add(entry.Key);
                    }
                }
                foreach (var key in expired)
                {
                    data.BadEdges.Remove(key);
                }
            }

            HeadGrid grid = BuildGrid(xMin, xMax, yMin, yMax);

            //Start: the head's own cell, or the nearest cell it fits in (it may be nudged into a seam).
            if (!FindNearestCell(grid, headCellX, headCellY, 3, false, out int startX, out int startY))
            {
                data.LastPlanResult = "no-start-cell";
                return;
            }

            //Goal: a supported cell at or below the player (a jumping/flying player is chased to the floor under them).
            if (!FindGoalCell(grid, playerCellX, playerCellY, out int goalX, out int goalY))
            {
                data.LastPlanResult = "no-goal-cell";
                return;
            }

            //Already standing in the goal cell (typically the player is on a platform or thin ledge right above, which isn't
            //a serpent floor, so the floor "under them" is the head's own cell): nothing to plan, the reactive layer takes it.
            if (startX == goalX && startY == goalY)
            {
                data.LastPlanResult = "at-goal";
                return;
            }

            List<int> path = AStar(grid, data.BadEdges, grid.Index(startX, startY), grid.Index(goalX, goalY), out bool reachedGoal, out int expansions);
            if (path == null || path.Count < 2)
            {
                data.LastPlanResult = $"no-path exp={expansions}";
                return;
            }

            //Skip the start cell (the head is already there).
            List<PlanStep> steps = new List<PlanStep>(path.Count - 1);
            for (int i = 1; i < path.Count; i++)
            {
                int previousIndex = path[i - 1];
                int cellIndex = path[i];
                int cellX = grid.OriginX + cellIndex % grid.Width;
                int cellY = grid.OriginY + cellIndex / grid.Width;
                int previousY = grid.OriginY + previousIndex / grid.Width;

                StepKind kind = StepKind.Slither;
                if (cellY < previousY)
                {
                    kind = StepKind.Climb;
                }
                else if (!grid.Supported[cellIndex])
                {
                    if (cellY > previousY)
                    {
                        kind = StepKind.Drop;
                    }
                    else
                    {
                        kind = StepKind.SpanGap;
                    }
                }

                steps.Add(new PlanStep(kind, cellX, cellY));
            }

            data.Plan = steps;
            data.PlanIndex = 0;
            data.PlanStepTimer = ProgressTimeoutTicks;

            string reach = "full";
            if (!reachedGoal)
            {
                reach = "partial";
            }
            data.LastPlanResult = $"plan {reach} cells={steps.Count} exp={expansions}";
        }

        ///<summary>Nearest passable cell to (cellX, cellY) within `radius` rings (requireSupport: supported cells only).
        ///Rings are walked outward; within a ring the smallest Manhattan offset wins.</summary>
        static bool FindNearestCell(HeadGrid grid, int cellX, int cellY, int radius, bool requireSupport, out int foundX, out int foundY)
        {
            foundX = cellX;
            foundY = cellY;
            for (int ring = 0; ring <= radius; ring++)
            {
                int bestScore = int.MaxValue;
                for (int offsetY = -ring; offsetY <= ring; offsetY++)
                {
                    for (int offsetX = -ring; offsetX <= ring; offsetX++)
                    {
                        bool onRing = Math.Max(Math.Abs(offsetX), Math.Abs(offsetY)) == ring;
                        if (!onRing)
                        {
                            continue;
                        }

                        int candidateX = cellX + offsetX;
                        int candidateY = cellY + offsetY;
                        if (!grid.InBounds(candidateX, candidateY))
                        {
                            continue;
                        }

                        int candidateIndex = grid.Index(candidateX, candidateY);
                        if (!grid.Passable[candidateIndex] || (requireSupport && !grid.Supported[candidateIndex]))
                        {
                            continue;
                        }

                        int score = Math.Abs(offsetX) + Math.Abs(offsetY);
                        if (score < bestScore)
                        {
                            bestScore = score;
                            foundX = candidateX;
                            foundY = candidateY;
                        }
                    }
                }

                if (bestScore != int.MaxValue)
                {
                    return true;
                }
            }

            return false;
        }

        ///<summary>The cell to path to for the player: straight down from their feet to the first supported cell
        ///(within 12 rows -- a jumping player is chased to the floor beneath), else the nearest supported cell nearby.</summary>
        static bool FindGoalCell(HeadGrid grid, int playerCellX, int playerCellY, out int goalX, out int goalY)
        {
            const int GoalDropSearchRows = 12;
            for (int drop = 0; drop <= GoalDropSearchRows; drop++)
            {
                int candidateY = playerCellY + drop;
                if (!grid.InBounds(playerCellX, candidateY))
                {
                    break;
                }

                int candidateIndex = grid.Index(playerCellX, candidateY);
                if (grid.Passable[candidateIndex] && grid.Supported[candidateIndex])
                {
                    goalX = playerCellX;
                    goalY = candidateY;
                    return true;
                }
            }

            return FindNearestCell(grid, playerCellX, playerCellY, 6, true, out goalX, out goalY);
        }

        // ================================================================================
        //  A* over head cells
        // ================================================================================

        static readonly int[] NeighbourOffsetX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] NeighbourOffsetY = { 0, 0, 1, -1, 1, -1, 1, -1 };

        ///<summary>
        ///A* from startIndex to goalIndex. Returns the cell-index path; if the goal can't be reached, the path to the
        ///explored cell closest to it (by heuristic), with reachedGoal = false, so the head still gets as near as it can.
        ///</summary>
        static List<int> AStar(HeadGrid grid, Dictionary<(int x, int y), int> badCells, int startIndex, int goalIndex, out bool reachedGoal, out int expansions)
        {
            reachedGoal = false;
            expansions = 0;

            int cellCount = grid.Width * grid.Height;
            int[] gScore = new int[cellCount];
            int[] cameFrom = new int[cellCount];
            bool[] closed = new bool[cellCount];
            for (int i = 0; i < cellCount; i++)
            {
                gScore[i] = int.MaxValue;
                cameFrom[i] = -1;
            }

            int goalX = grid.OriginX + goalIndex % grid.Width;
            int goalY = grid.OriginY + goalIndex / grid.Width;

            var open = new PriorityQueue<int>();
            gScore[startIndex] = 0;
            open.Push(startIndex, Heuristic(grid, startIndex, goalX, goalY));

            int bestIndex = startIndex;
            int bestHeuristic = Heuristic(grid, startIndex, goalX, goalY);

            while (open.Count > 0 && expansions < MaxSearchExpansions)
            {
                int current = open.Pop();
                if (closed[current])
                {
                    continue;
                }

                closed[current] = true;
                expansions++;

                if (current == goalIndex)
                {
                    reachedGoal = true;
                    bestIndex = current;
                    break;
                }

                int currentHeuristic = Heuristic(grid, current, goalX, goalY);
                if (currentHeuristic < bestHeuristic)
                {
                    bestHeuristic = currentHeuristic;
                    bestIndex = current;
                }

                int currentX = grid.OriginX + current % grid.Width;
                int currentY = grid.OriginY + current / grid.Width;

                for (int direction = 0; direction < 8; direction++)
                {
                    int offsetX = NeighbourOffsetX[direction];
                    int offsetY = NeighbourOffsetY[direction];
                    int nextX = currentX + offsetX;
                    int nextY = currentY + offsetY;
                    if (!grid.InBounds(nextX, nextY))
                    {
                        continue;
                    }

                    int nextIndex = grid.Index(nextX, nextY);
                    if (closed[nextIndex] || !grid.Passable[nextIndex])
                    {
                        continue;
                    }

                    //Diagonals may not cut a corner: both orthogonal neighbours must fit the box too.
                    bool diagonal = offsetX != 0 && offsetY != 0;
                    if (diagonal)
                    {
                        bool sideOpen = grid.Passable[grid.Index(nextX, currentY)];
                        bool verticalOpen = grid.Passable[grid.Index(currentX, nextY)];
                        if (!sideOpen || !verticalOpen)
                        {
                            continue;
                        }
                    }

                    int stepCost = StraightCost;
                    if (diagonal)
                    {
                        stepCost = DiagonalCost;
                    }

                    bool supported = grid.Supported[nextIndex];
                    bool withinReach = grid.SupportDistance[nextIndex] <= ReachTiles;
                    if (!supported && withinReach)
                    {
                        //Sticking the head out from a hold (round a lip, up a step): any direction, small extra cost.
                        stepCost += ReachExtraCost;
                    }
                    else if (!supported)
                    {
                        if (offsetY < 0)
                        {
                            continue; //out of reach: can't climb open air
                        }

                        if (offsetY == 0)
                        {
                            if (!IsBridgeable(grid, nextX, nextY))
                            {
                                continue;
                            }
                            stepCost += BridgeExtraCost;
                        }
                        else
                        {
                            stepCost += FallExtraCost;
                        }
                    }
                    else if (offsetY < 0)
                    {
                        stepCost += ClimbExtraCost;
                    }

                    stepCost += BadCellCost(badCells, nextX, nextY);

                    int tentative = gScore[current] + stepCost;
                    if (tentative < gScore[nextIndex])
                    {
                        gScore[nextIndex] = tentative;
                        cameFrom[nextIndex] = current;
                        open.Push(nextIndex, tentative + Heuristic(grid, nextIndex, goalX, goalY));
                    }
                }
            }

            List<int> path = new List<int>();
            int node = bestIndex;
            while (node != -1)
            {
                path.Add(node);
                node = cameFrom[node];
            }
            path.Reverse();
            return path;
        }

        ///<summary>Octile distance in cost units (10 straight / 14 diagonal), admissible for the costs above.</summary>
        static int Heuristic(HeadGrid grid, int cellIndex, int goalX, int goalY)
        {
            int cellX = grid.OriginX + cellIndex % grid.Width;
            int cellY = grid.OriginY + cellIndex / grid.Width;
            int distanceX = Math.Abs(cellX - goalX);
            int distanceY = Math.Abs(cellY - goalY);
            int diagonalSteps = Math.Min(distanceX, distanceY);
            int straightSteps = Math.Max(distanceX, distanceY) - diagonalSteps;
            return diagonalSteps * DiagonalCost + straightSteps * StraightCost;
        }

        static int BadCellCost(Dictionary<(int x, int y), int> badCells, int cellX, int cellY)
        {
            if (badCells.Count == 0)
            {
                return 0;
            }

            foreach (var entry in badCells)
            {
                bool nearX = Math.Abs(entry.Key.x - cellX) <= BadCellRadiusTiles;
                bool nearY = Math.Abs(entry.Key.y - cellY) <= BadCellRadiusTiles;
                if (nearX && nearY)
                {
                    return BadCellPenalty;
                }
            }

            return 0;
        }

        // ================================================================================
        //  Generic binary min-heap (copied from SmartFighter4AI -- nothing species-specific)
        // ================================================================================

        class PriorityQueue<T>
        {
            private readonly List<(T item, int prio)> heap = new List<(T, int)>();
            public int Count => heap.Count;
            public void Push(T item, int prio)
            {
                heap.Add((item, prio));
                int i = heap.Count - 1;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (heap[parent].prio <= heap[i].prio)
                    {
                        break;
                    }
                    (heap[parent], heap[i]) = (heap[i], heap[parent]);
                    i = parent;
                }
            }
            public T Pop()
            {
                var top = heap[0].item;
                heap[0] = heap[heap.Count - 1];
                heap.RemoveAt(heap.Count - 1);
                int i = 0;
                while (true)
                {
                    int leftChild = i * 2 + 1, rightChild = leftChild + 1, smallest = i;
                    if (leftChild < heap.Count && heap[leftChild].prio < heap[smallest].prio)
                    {
                        smallest = leftChild;
                    }
                    if (rightChild < heap.Count && heap[rightChild].prio < heap[smallest].prio)
                    {
                        smallest = rightChild;
                    }
                    if (smallest == i)
                    {
                        break;
                    }
                    (heap[smallest], heap[i]) = (heap[i], heap[smallest]);
                    i = smallest;
                }
                return top;
            }
        }
    }
}
