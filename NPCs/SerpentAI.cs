using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.Content.Projectiles.Enemy.Weapons;
using tsorcRevamp.NPCs.Bosses.GreatSerpent;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs
{
    ///<summary>
    ///Movement/chain AI for the OolacileSerpent boss. Forked from AIWorm (GlobalNPC.cs:4812) rather than sharing
    ///it, since every other worm/dragon boss using AIWorm flies (noGravity+noTileCollide, ignores terrain
    ///entirely) while this one needs to actually read and follow terrain. Body/tail chain-following math is
    ///ported near-verbatim from AIWorm (that part is generic chain plumbing, independent of head movement); only
    ///the head's movement is new.
    ///</summary>
    public static class SerpentAI
    {
        private const int BreathExpertDamage = 132;
        private const int SpitExpertDamage = 104;
        private const int FissureExpertDamage = 156;

        const int TileSize = 16;

        //Sensing distance for the "obstacle too tall to climb -- look for a shorter spot" fallback.
        public const int NavSearchRadius = 80;

        //Obstacles at or below this height are walked/stepped over smoothly (normal ground-follow).
        //Taller than this (up to MaxClimbHeightTiles) triggers the climb sub-state.
        //(internal: SmartSerpent4AI's edge builder shares these thresholds so the graph never promises a move
        //the reactive executor can't perform.)
        internal const int SmallStepTiles = 2;

        //Tallest obstacle the serpent will rear up and climb over (~half its body length).
        internal const int MaxClimbHeightTiles = 11;

        //How far below/above a chain-follow-predicted position we'll look for ground before treating the
        //segment as spanning a gap (and skipping the ground-snap correction).
        const int GroundSnapToleranceTiles = 4;

        //Wider fallback search used ONLY when the normal tolerance above finds nothing (see SnapHeadToGround).
        //A bad climb (or the old Unstick failsafe, since removed) could otherwise leave the head well above the
        //real floor with "no ground within tolerance" reading as a void -- it would then just glide flat in
        //open air forever instead of ever coming back down (the reported "floats instead of moving back down"
        //bug). This is a wide, slow-descend catch-all for that, separate from the tight tolerance used for
        //normal terrain-hugging.
        const int FarGroundSearchTiles = 200;
        const float MaxFallbackDescendSpeed = 3f;

        const float GroundFollowLerp = 0.25f;

        //Ride smoothing for 1-2 tile terrain steps (see SnapHeadToGround): the head eases over ~half a second instead of
        //snapping in ~4 ticks, and a step up a few tiles ahead raises it early so stairs read as a ramp, not a staircase.
        const int RideLookAheadTiles = 3;       //columns past the head's leading edge checked for a coming step up
        const float RideHeightLerp = 0.09f;     //fraction of a small height gap turned into vertical speed per tick
        const float RideVelocityEase = 0.25f;   //velocity.Y eases toward that speed, so each bob starts and ends gently
        const float RideMinLookAheadSpeed = 0.5f; //px/tick of horizontal travel before the look-ahead applies
        const float PathVelocityLerp = 0.2f;       //path-follow: fraction of the gap to the desired velocity closed per tick

        //-- Run-down: a player running away gets chased down, not escorted --
        //The pursuit cap was 5.2 px/tick (up to ~8.6 only 40+ tiles out), so any run speed past ~6 simply outpaced it.
        const float FleeSpeedThreshold = 1.5f;     //px/tick of the player's velocity straight away from the head = fleeing
        const float RunDownOvertakeMargin = 2.5f;  //chase at the player's flee speed plus this, so it always gains
        const float RunDownMaxSpeedMultiplier = 2.4f; //hard cap: base max speed x this (5.2 -> ~12.5 px/tick)
        const float RunDownBiteMinTiles = 5f;      //the run-down bite fires from this far ...
        const int RunDownBiteTriggerRoll = 3;      //... at a 1-in-3 roll per tick instead of 1-in-10, once AttackCooldown is up
        const float RunDownPounceTiles = 18f;      //beyond this the run-down strike is a Pounce (longer, faster lunge) instead
        const int LungeMaxLeadTicks = 18;          //lunges aim where a moving player will be, up to this many ticks ahead

        ///<summary>How fast the player is moving straight away from the head (px/tick, negative = toward it).</summary>
        static float PlayerFleeSpeed(NPC npc, Player player)
        {
            Vector2 awayFromHead = player.Center - npc.Center;
            if (awayFromHead.LengthSquared() < 1f)
            {
                return 0f;
            }

            awayFromHead.Normalize();
            float fleeSpeed = Vector2.Dot(player.velocity, awayFromHead);
            return fleeSpeed;
        }

        ///<summary>Pursuit speed with the run-down rule applied: when the player is fleeing, at least their flee speed plus
        ///RunDownOvertakeMargin, capped at maxSpeed x RunDownMaxSpeedMultiplier. Otherwise `normalSpeed` unchanged.</summary>
        static float RunDownSpeed(NPC npc, Player player, float normalSpeed, float maxSpeed)
        {
            float fleeSpeed = PlayerFleeSpeed(npc, player);
            if (fleeSpeed < FleeSpeedThreshold)
            {
                return normalSpeed;
            }

            float overtakeSpeed = fleeSpeed + RunDownOvertakeMargin;
            float runDownCap = maxSpeed * RunDownMaxSpeedMultiplier;
            float chaseSpeed = Math.Min(Math.Max(normalSpeed, overtakeSpeed), runDownCap);
            return chaseSpeed;
        }
        const float PathClimbSpeedFactor = 0.75f;  //path-follow: climbing a wall/shaft runs at this fraction of pursuit speed
        const float ClimbRiseSpeed = 1.8f;
        const float WallClimbSpeed = 3.4f;   //px/tick it scales a sheer wall to reach a player on a ledge above
        const float FarSpeedBoostRangeTiles = 32f; //distance past kite range at which the speed boost maxes out
        const float FarSpeedBoostMax = 0.65f;      //up to +65% closing speed above 50% HP
        const float LowHealthSpeedMultiplier = 1.45f; //base pursuit multiplier below 50% HP
        const float LowHealthFarSpeedBoostMax = 1.25f; //much stronger closing-distance speed boost below 50% HP
        const float MoveSoundSpeedFraction = 0.85f; //only slither-sounds when near this fraction of top speed
        const int MoveSoundIntervalTicks = 42;
        //Max consecutive ticks of climbing before it must travel flat again.
        const int ClimbBudgetTicks = 180;

        //Follower spacing = average neighbour sprite-length minus a fixed pixel overlap (the values live on SerpentChain,
        //which the offline rig shares). The sprites are trimmed to sit SegmentOverlap px on top of each other for a
        //seamless body; the first HeadGlueSegments pieces overlap much more so the head stays welded to the body on turns.
        const float SegmentOverlap = SerpentChain.SegmentOverlap;
        const int HeadGlueSegments = SerpentChain.HeadGlueSegments;
        const float HeadGlueOverlap = SerpentChain.HeadGlueOverlap;

        //Facing only flips once the neighbour's center is clearly to one side -- kills per-frame flicker on near-vertical
        //stretches of body (steep slopes, the overhead C). See the spriteDirection block in Run().
        const float SpriteFlipDeadzone = 10f;

        ///<summary>
        ///How fast the HEAD sprite may turn its facing, per tick (~0.05 rad = ~172 deg/sec). Body joints no longer use this:
        ///they are solved by SerpentChain.SolveLink, which holds a thickness-based comfort bend between neighbours instead.
        ///</summary>
        const float JointMaxTurnRadians = 0.05f;

        //The head's TERRAIN footprint, smaller than its 50x64 hitbox: bottom-aligned (so ground-snap rests it on the
        //floor exactly as before) and centred horizontally. 40 px tall fits a 3-tile (player-sized) tunnel with slack for
        //the ground-snap's sub-tile float; 28 px wide fits a 2-tile shaft. The sprite overhang draws behind tiles.
        //HeadClearanceRows is what the nav graph demands above a floor so it never routes through a gap this can't fit.
        internal const int HeadTerrainWidth = 28;
        internal const int HeadTerrainHeight = 40;
        internal const int HeadClearanceRows = 3;

        internal static Vector2 HeadTerrainBoxTopLeft(Vector2 npcPosition, int npcWidth, int npcHeight)
        {
            float boxLeft = npcPosition.X + (npcWidth - HeadTerrainWidth) * 0.5f;
            float boxTop = npcPosition.Y + npcHeight - HeadTerrainHeight;
            return new Vector2(boxLeft, boxTop);
        }

        //-- Anti-stuck failsafe --
        //NEVER phases through terrain (a prior version, Unstick, did -- removed per feedback: the serpent must
        //never clip through solid tiles, not even as an escape hatch). Instead it forces a terrain-respecting
        //RunWander window, exactly like the natural "player unreachable" wander, just triggered by "physically
        //stuck" instead of "can't see/reach the player".
        const int StuckSampleTicks = 90;       //no meaningful movement for this long (while unable to engage) -> stuck
        const float StuckMoveThreshold = 32f;  //px of travel that counts as "made progress"
        const int StuckWanderDurationTicks = 180; //how long the forced recovery-wander runs before it can re-arm

        //-- Unreachable -> wander -> despawn --
        const float AggroRangeTiles = 150f;    //beyond this (with no active nav plan and outside NavSearchRadius) it counts as unreachable
        const int WanderStartTicks = 20 * 60;  //20s unreachable -> stop hunting, wander
        const int DespawnTicks = 60 * 60;      //60s unreachable -> give up and despawn (per design)
        const float WanderSpeedMul = 0.65f;

        //-- Passive wander (the state it spawns in; see RunPassive) --
        const float PassiveWanderSpeed = 1.5f;     //px/tick -- a slow amble, well under the hunting pace
        const int PassiveLegMinTicks = 420;        //how long one walk lasts before it stops to rest (blocked terrain ends it early)
        const int PassiveLegMaxTicks = 900;
        const int PassiveHaltMaxTicks = 90;        //brake window cap; it also ends as soon as the head is nearly still
        const float PassiveHaltStopSpeed = 0.15f;
        const float PassiveTurnSpeed = 1.6f;       //px/tick along the U-turn arc
        const float PassiveTurnMaxRadius = 110f;   //arc radius (px); the head rises 2x this at the top
        const float PassiveTurnMinRadius = 80f;    //about the tightest curve 15 deg joints allow for the ~19 px front links (link / 0.26); a low roof stops the head at the ceiling instead
        const int PassiveTurnClearanceScanTiles = 22;
        const int PassiveRestTicks = 600;
        const float PassiveRestLowerLerp = 0.04f;  //slow settle so the head eases down off the top of the turn
        const float PassiveRestHeadDrop = 0.3f;    //tan of the resting head's downward tilt (~17 deg)
        const int PassiveFlickGapMinTicks = 120;
        const int PassiveFlickGapMaxTicks = 280;
        const int PassiveGraceTicks = 30;          //after spawn, HP is re-baselined each tick so spawn-time scaling can't read as a hit

        //Tail flick: the last TailFlickPieceCount pieces (body pieces + the tail) each bend an equal share of the
        //sweep, so the end of the snake lifts off the ground and curls up into a C, holds a moment, then lays back down.
        //Kept to the very end of the chain on purpose: the C scales with the curled length, and curling the whole
        //rear section (17 pieces, ~420px) towered ~20 tiles. The 98px tail piece alone is ~6 tiles of that height.
        const int TailFlickRiseTicks = 50;
        const int TailFlickHoldTicks = 25;
        const int TailFlickLowerTicks = 70;
        const int TailFlickPieceCount = 7;         //6 body pieces + the tail
        const float TailFlickSweepRadians = 1.5f;  //total curl across those pieces (~86 deg); per joint it must stay near the pieces comfort bend (SerpentChain.ComfortBend)

        //-- Kiting: approach aggressively, stop at close kite range, attack from there, never reverse.
        //When it reaches the player it may cross THROUGH to the far side.
        const float KiteRangeTiles = 9f;         //stop advancing once the player is within this horizontally (tighter below 50% HP)
        const float LowHealthKiteRangeTiles = 6.5f;
        const float DirDeadzoneTiles = 4f;       //hysteresis: don't flip facing until the player is this far to one side
        const float CrossOverTriggerTiles = 6f;  //this close -> a chance to cross to the far side
        const float CrossOverExitTiles = 16f;    //keep crossing until this far past the player on the far side
        const int CrossOverCooldownTicks = 300;
        const int CrossOverTriggerRoll = 120;

        //-- Charge --
        const int ChargeTelegraphTicks = 40;
        const int ChargeDurationTicks = 70;
        const int ChargeCooldownTicks = 240;
        const float ChargeSpeedMultiplier = 2.5f;   //x the base speed -> a telegraphed burst
        const int ChargeMinDistanceTiles = 16;
        const int ChargeTriggerRoll = 40;
        const int ChargeContactDamage = 55;
        const float ChargeMaxHeightDifferenceTiles = 4f; //only charge a player within this many tiles of the head's height

        //-- Idle ripple --
        const int RippleIdleCooldownTicks = 180;      // 3s, per design
        const int RippleDurationTicks = 60;
        const float RippleAmplitude = 5f;
        const float RippleFrequency = 0.25f;
        const float RippleSegmentPhaseOffset = 0.6f;

        //-- Swim --
        const float SwimSpeedMultiplier = 0.8f;
        const float SwimSineAmplitude = 3f;
        const float SwimSineFrequency = 0.15f;
        const float WaterKiteRangeTiles = 14f;   //hold this far off in water instead of overlapping the player
        const float WaterLungeMultiplier = 0.55f; //bite/pounce lunges are slower (heavier) underwater

        //-- Predator-style hunting cloak + scripted HP-threshold ambush --
        //NOT a random blink (that was the wrong reference -- VoodooShaman's style uses a per-frame chance roll,
        //explicitly not wanted here). This is state-driven: cloaks when it loses line of sight to the player
        //while actively hunting (not mid attack/tailstab/charge/ambush/unstick), and only reveals again once LOS
        //is reacquired -- a clean, deterministic transition, not a timer. Gated by CloakCooldownTicks so it
        //can't spam on/off every time LOS flickers. Neither should ever approach 255 (truly invisible).
        const int IdleCloakAlpha = 191;    //25% visible while hunting without LOS (alpha 255 = invisible)
        const int AmbushCloakAlpha = 212;  //deeper cloak during the scripted retreat-then-sneak-attack
        const int CloakCooldownTicks = 600; //must elapse after a hunting-cloak reveal before it can cloak again
        const float AmbushHpThresholdFraction = 0.3f; //fires once per 30%-of-max-HP step lost
        const int AmbushVanishTicks = 70;              //retreat-and-fade window before it starts sneaking back in
        const int AmbushRepositionMaxTicks = 240;      //failsafe cap (4s) so a bad approach can't hide it forever
        const float AmbushRepositionRangeTiles = 20f;  //close enough (while still cloaked) to commit to the reveal
        const float AmbushMoveSpeed = 6f;              //shared retreat/reposition ground speed

        //-- Death: the serpent stays whole. Flail -> flop onto the ground -> loot -> lie limp -> fade -> removed --
        //Every phase is a window of the synced GreatSerpentHead.DeathTimer (ticks since the killing blow), so every
        //machine plays the same motion without extra packets. Only the server drops the loot and removes the chain.
        const int DeathFlailTicks = 110;          //~1.8s rearing up and thrashing
        const int DeathFlopTicks = 45;            //~0.75s falling flat; DeathFallGravity covers a ~600px drop in that time
        public const int DeathLootTick = DeathFlailTicks + DeathFlopTicks; //loot, OnKill and "has been defeated" fire on this tick
        const int DeathLimpTicks = 6 * 60;        //the whole corpse lies still for 6s
        const int DeathCorpseFadeTicks = 90;      //then fades out over 1.5s
        const int DeathEndTick = DeathLootTick + DeathLimpTicks + DeathCorpseFadeTicks;
        const float DeathFlailRisePixels = 70f;   //how far the head rears up above where it died
        const int DeathFlailRiseTicks = 24;       //ease-in time for that rise
        const float DeathFlailSwayPixels = 46f;   //side-to-side thrash at the start; weakens to 40% by the end of the flail
        const float DeathFlailBobPixels = 16f;    //up/down jerk layered on the sway
        const float DeathFlailFollow = 0.3f;      //fraction of the gap to the flail target closed per tick
        const float DeathFlailMaxSpeed = 9f;      //px/tick cap so a death mid-lunge doesn't snap back to the anchor
        const float DeathFallGravity = 0.6f;      //px/tick^2 during the flop
        const float DeathFallMaxSpeed = 14f;
        const float DeathLimpDroop = 0.15f;       //radians the snout sags below level once limp
        const int SegmentDeathFadeTicks = 18;     //~0.3s per body/tail piece in the cascade that cleans up an orphaned chain

        public static int[] BuildBodyTypes()
        {
            int body = ModContent.NPCType<GreatSerpentBody>();
            int body2 = ModContent.NPCType<GreatSerpentBody2>();
            int body3 = ModContent.NPCType<GreatSerpentBody3>();

            //Adaptive to BodySegmentCount: mostly the fat Body, tapering to the two thinner variants near the
            //tail. (Must return exactly BodySegmentCount entries -- the spawn loop indexes bodyTypes[0..count-1].)
            int count = GreatSerpentHead.BodySegmentCount;
            int[] arr = new int[count];
            for (int i = 0; i < count; i++)
            {
                if (i >= count - 2)
                {
                    arr[i] = body3;
                }
                else if (i >= count - 4)
                {
                    arr[i] = body2;
                }
                else
                {
                    arr[i] = body;
                }
            }
            return arr;
        }

        ///<summary>Entry point, called from every OolacileSerpent piece's AI().</summary>
        public static void Run(NPC npc, int headType, int[] bodyTypes, int tailType, int wormLength, float maxSpeed)
        {
            //Flip sprite so it's always facing the right way (verbatim from AIWorm).
            if (npc.type == headType)
            {
                //Mirror from the rotation (as AimHead does) so a branch that never calls AimHead can't leave the sprite
                //mirrored against its own rotation. Velocity-based flipping here flickered whenever velocity.X crossed zero.
                MirrorHeadToSnout(npc);
            }
            else
            {
                //Compare joint CENTERS (not top-left position.X, which shifts by half-width differences between
                //Head=50, Body=26, Body2=22, Body3=14, Tail=10) and require a generous deadzone so segments
                //resting on a slope never flicker their spriteDirection.
                NPC aheadSegment = Main.npc[(int)npc.ai[1]];
                float aheadCenterDx = aheadSegment.Center.X - npc.Center.X;
                if (Math.Abs(aheadCenterDx) > SpriteFlipDeadzone)
                {
                    if (aheadCenterDx < 0f)
                    {
                        npc.spriteDirection = 1;
                    }
                    else
                    {
                        npc.spriteDirection = -1;
                    }
                }
            }

            int linkedHeadIndex = (int)npc.ai[3];
            if (npc.type == headType)
            {
                npc.realLife = npc.whoAmI;
            }
            else if (linkedHeadIndex >= 0 && linkedHeadIndex < Main.maxNPCs && Main.npc[linkedHeadIndex].active
                && Main.npc[linkedHeadIndex].type == headType)
            {
                //NPC slot zero is a valid head too; every client must route body damage to it.
                npc.realLife = linkedHeadIndex;
            }

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                if (npc.localAI[0] == 1 && npc.localAI[0] > 0)
                {
                    npc.netUpdate = true;
                    npc.localAI[0] = -1;
                }
                else
                {
                    npc.localAI[0]--;
                }

                //Bulk-spawn the whole chain from the head, once, the first frame it exists. Ported from
                //AIWorm's fly-spawn branch (GlobalNPC.cs:4872-4913) -- simpler and proven than the incremental
                //one-at-a-time spawn AIWorm also supports, and independent of movement style.
                if (npc.ai[0] == 0f && npc.type == headType)
                {
                    npc.ai[3] = npc.whoAmI;
                    npc.realLife = npc.whoAmI;

                    int npcID = npc.whoAmI;
                    for (int chainIndex = 0; chainIndex < wormLength - 1; chainIndex++)
                    {
                        int npcType = chainIndex == wormLength - 2 ? tailType : bodyTypes[chainIndex];
                        int newnpcID = NPC.NewNPC(npc.GetSource_FromAI(), (int)npc.Center.X, (int)npc.Center.Y, npcType, npc.whoAmI);

                        Main.npc[newnpcID].ai[3] = npc.whoAmI;
                        Main.npc[newnpcID].realLife = npc.whoAmI;
                        Main.npc[newnpcID].ai[1] = npcID;
                        Main.npc[newnpcID].ai[2] = chainIndex; //0-based body position for the free/grounded split
                        Main.npc[newnpcID].rotation = npc.rotation; //start facing the same way as the head (all pieces spawn co-located) so the hose-chain joint limit doesn't have to slowly unwind an arbitrary default-0 rotation
                        Main.npc[npcID].ai[0] = newnpcID;
                        Main.npc[npcID].localAI[0] = 2 + chainIndex * 2;

                        npcID = newnpcID;
                    }
                    npc.netUpdate = true;
                }

                //Body/tail pieces never really die from direct damage (see RunBodyFollow's caller, GetHeadData,
                //and the head-only CheckDead override) -- their removal is entirely this neighbour-cascade. A
                //neighbour counts as "gone" once it's fully inactive OR once it's already mid fade (localAI[2] >
                //0) -- the latter is what lets the WHOLE snake start dissolving together instead of a strictly
                //serial chain (each segment waiting for the previous one to FINISH fading before even starting,
                //which would stretch a ~1s cascade into 50x that). Explicitly excludes the head: its OWN death
                //is entirely owned by CheckDead()/RunDeathSequence, and must never be short-circuited by this generic
                //cascade (which sets npc.active=false directly, bypassing loot/OnKill entirely).
                if (npc.type != headType)
                {
                    NPC aheadOfMe = Main.npc[(int)npc.ai[1]];
                    NPC behindMe = npc.type != tailType ? Main.npc[(int)npc.ai[0]] : null;
                    bool aheadGone = !aheadOfMe.active || aheadOfMe.aiStyle != npc.aiStyle;
                    bool behindGone = behindMe != null && (!behindMe.active || behindMe.aiStyle != npc.aiStyle || behindMe.localAI[2] > 0f);
                    if ((aheadGone || behindGone) && npc.localAI[2] <= 0f)
                    {
                        npc.localAI[2] = SegmentDeathFadeTicks;
                    }
                    if (npc.localAI[2] > 0f)
                    {
                        npc.velocity = default;
                        SpraySegmentDeathBlood(npc);
                        npc.alpha = (int)MathHelper.Clamp(255f * (1f - (npc.localAI[2] - 1f) / SegmentDeathFadeTicks), 0f, 255f);
                        npc.localAI[2]--;
                        if (npc.localAI[2] <= 0f)
                        {
                            npc.life = 0;
                            npc.active = false;
                        }
                        return; //dissolving -- skip normal chain-follow/attacks for the rest of this tick
                    }
                }
            }

            //Enforce phasing through terrain every frame -- the serpent is drawn behind tiles and must never get
            //shoved out of a hill by any stray vanilla collision. Cheap insurance against clip/pop.
            npc.noTileCollide = true;
            npc.noGravity = true;

            if (npc.type == headType)
            {
                Vector2 headPositionBefore = npc.position;

                RunHeadLocomotion(npc, maxSpeed);

                // noTileCollide is on (the engine would drift the head straight into walls), so stop the head at
                // solid tiles by hand. Every locomotion branch above returns early, so this has to wrap them.
                BlockHeadAtTerrain(npc, headPositionBefore);

                // The head is the only piece that emits light (a soft pink-violet glow just ahead of the snout, brighter while
                // the mouth is busy). It fades with the cloak so a hidden snake does not give itself away.
                GreatSerpentHead glowHead = npc.ModNPC as GreatSerpentHead;
                bool corpse = glowHead != null && glowHead.IsCorpse;
                if (!Main.dedServ && !corpse)
                {
                    float cloakVisibility = 1f - npc.alpha / 255f;
                    float pulse = 0.5f + 0.5f * (float)Math.Sin(Main.GlobalTimeWrappedHourly * 2.4f);
                    float glowStrength = 0.45f + 0.1f * pulse;
                    if (glowHead != null && glowHead.IsMouthAttackActive)
                    {
                        glowStrength = 0.85f;
                    }

                    Vector3 glowColor = new Vector3(0.9f, 0.25f, 0.85f);
                    Lighting.AddLight(npc.Center + HeadForward(npc) * EyeForwardPixels, glowColor * glowStrength * cloakVisibility);
                }
            }
            else
            {
                bool isTail = npc.type == tailType;
                int segmentIndex = (int)npc.ai[2];
                bool isRearGrounded = isTail || segmentIndex >= GreatSerpentHead.FrontFreeSegmentCount;
                //Only the last TailAttackSegmentCount pieces (+ tail) participate in the tail attack pose; the
                //rest of the body keeps to the ground even mid-attack.
                bool isTailAttackSeg = isTail || segmentIndex >= GreatSerpentHead.BodySegmentCount - GreatSerpentHead.TailAttackSegmentCount;

                GreatSerpentHead headData = GetHeadData(npc);
                if (headData == null)
                {
                    RunBodyFollow(npc);
                    return;
                }

                //Idle/wander cloak (and the deeper ambush cloak): the head computes one shared alpha target for
                //the whole chain each tick (see RunHeadLocomotion) and every segment just mirrors it here.
                if (isTail)
                {
                    //Tail hide/reveal: invisible (alpha 255) when fully collapsed, fading in as it pokes out for
                    //an attack. Combined with the cloak via Max so whichever wants more transparency wins --
                    //without this, enabling the cloak on the tail would silently clobber its own extend-fade.
                    int tailHideAlpha = (int)(255 * (1f - headData.TailExtend));
                    npc.alpha = Math.Max(tailHideAlpha, headData.CloakAlphaTarget);
                }
                else
                {
                    npc.alpha = headData.CloakAlphaTarget;
                }

                //A dying serpent can't be hit through its body either (realLife would push the head's pegged 1 HP to 0),
                //and the corpse shows no name/HP on hover.
                npc.dontTakeDamage = headData.IsDying;
                npc.ShowNameOnHover = !headData.IsDying;

                //During a tail attack the tail-end pieces are POSED into a C/S by the head each tick
                //(PoseTailStabArc). Those pieces must not run their own follow/ground-snap or they'd fight the pose.
                bool isPosedByArc = headData.TailStab != GreatSerpentHead.TailStabState.None && isTailAttackSeg;
                if (isPosedByArc)
                {
                    int firstPosedIndex = GreatSerpentHead.BodySegmentCount - GreatSerpentHead.TailAttackSegmentCount;
                    if (!isTail && segmentIndex == firstPosedIndex)
                    {
                        //The anchor has completed its own AI/movement now. Pose once here, rather than on
                        //the head's earlier update, so the front socket cannot move away from the raised chain.
                        NPC owningHead = Main.npc[(int)npc.ai[3]];
                        PoseTailStabArc(owningHead, headData);
                    }

                    return;
                }

                if (isTail)
                {
                    npc.damage = 0; //tail only deals damage while the head's stab is driving it
                }

                //Passive tail flick: while the curl amount is up, every rear piece is told to hold a fixed bend
                //relative to the piece ahead of it (instead of "point at the piece ahead"), which makes the end of
                //the chain curl into a C through the normal hose joints. SmoothStep eases the rise and the return.
                bool inFlickSection = isTail || segmentIndex >= GreatSerpentHead.BodySegmentCount - (TailFlickPieceCount - 1);
                bool curling = inFlickSection && headData.TailFlickAmount > 0f;
                float curlJointRadians = 0f;
                if (curling)
                {
                    float curlShape = MathHelper.SmoothStep(0f, 1f, headData.TailFlickAmount);
                    curlJointRadians = headData.TailFlickSign * curlShape * TailFlickSweepRadians / TailFlickPieceCount;
                }

                //The free front pieces normally ride wherever the head leads them. After the passive U-turn the
                //neck is left hanging in a loop, so while it rests the whole body settles onto the ground like the rear does.
                bool restingPassive = !headData.Provoked && headData.Passive == GreatSerpentHead.PassivePhase.Rest;

                //Ground-hug is a bias on the joint's pull (see RunBodyFollow), never a position write, so spacing and the
                //bend limit still hold. Skipped on a curling piece, where it would pull the lifted C straight back down.
                bool hugGround = (isRearGrounded || restingPassive) && !curling;

                RunBodyFollow(npc, curling, curlJointRadians, hugGround, BodyFlexibility(headData));

                if (!hugGround && headData.RippleTimer > 0)
                {
                    ApplyRippleOffset(npc, segmentIndex, headData);
                }

                //Idle tail collapse: not attacking -> pull the (invisible-or-fading) tail toward the piece ahead
                //of it (the last body segment, typically GreatSerpentBody3) instead of trailing at full chain
                //distance, so it visually "lives inside" that segment until an attack pokes it back out.
                if (isTail)
                {
                    NPC aheadOfTail = Main.npc[(int)npc.ai[1]];
                    if (aheadOfTail.active)
                    {
                        npc.Center = Vector2.Lerp(aheadOfTail.Center, npc.Center, headData.TailExtend);
                    }
                }

                //AcidBody: active body pieces (not the tail) trail purple dust + acid pools on the ground they cross
                if (!isTail && headData.AcidBodyTimer > 0 && !headData.IsAbyssalAttack)
                {
                    ApplyAcidBodyTrail(npc);
                }
            }
        }

        static GreatSerpentHead GetHeadData(NPC npc)
        {
            int headIndex = (int)npc.ai[3];
            if (headIndex < 0 || headIndex >= Main.npc.Length || !Main.npc[headIndex].active)
            {
                return null;
            }
            return Main.npc[headIndex].ModNPC as GreatSerpentHead;
        }

        //How loose the body is right now, scaling every joint's comfort bend (see SerpentChain.ComfortBend): an unprovoked
        //snake ambles loosely, a lunge or charge streaks nearly straight, everything else is normal.
        const float RelaxedBodyFlexibility = 1.35f;
        const float StreakingBodyFlexibility = 0.7f;

        static float BodyFlexibility(GreatSerpentHead headData)
        {
            if (!headData.Provoked)
            {
                return RelaxedBodyFlexibility;
            }

            if (headData.IsLunging || headData.ChargeTimer > 0)
            {
                return StreakingBodyFlexibility;
            }

            return 1f;
        }

        //Terrain probe for body pieces: sized so a segment sinking into a floor or wall trips the probe before
        //the sprite visually clips into solid terrain.
        const int BodyProbeSize = 18;

        //Anti-wiggle (see RunBodyFollow): a joint turn that reverses last tick's direction keeps only this fraction.
        const float WiggleReversalDamping = 0.35f;
        const float WiggleReversalMinRadians = 0.03f; //smaller reversals are just settling noise, left alone
        static readonly Func<Vector2, bool> BodyTerrainProbe = IsBodyCenterInsideTerrain;
        static readonly Func<int, int, bool> HeadSupportProbe = IsSerpentFloorTile;

        //Same tile rule as the head (IsSerpentBlockingTile), so the body follows the head through thin grass instead of
        //bending around it. Edges minus a hair so a probe resting on a tile boundary doesn't count the tile it touches.
        static bool IsBodyCenterInsideTerrain(Vector2 center)
        {
            float halfProbe = BodyProbeSize / 2f;
            int leftColumn = (int)Math.Floor((center.X - halfProbe) / TileSize);
            int rightColumn = (int)Math.Floor((center.X + halfProbe - 0.01f) / TileSize);
            int topRow = (int)Math.Floor((center.Y - halfProbe) / TileSize);
            int bottomRow = (int)Math.Floor((center.Y + halfProbe - 0.01f) / TileSize);

            for (int tileX = leftColumn; tileX <= rightColumn; tileX++)
            {
                for (int tileY = topRow; tileY <= bottomRow; tileY++)
                {
                    if (IsSerpentBlockingTile(tileX, tileY))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        ///<summary>
        ///Hose-chain joint, solved by SerpentChain.SolveBodyJoint: this piece's HEADING (the direction from it to the piece
        ///ahead; rotation = heading + 90 deg) chases the pull toward the piece ahead, its bend away from the piece ahead's
        ///heading is held near a comfort angle that comes from the sprites' thickness (and the head's flexibility), and its
        ///position is then DERIVED from that heading at exactly one link from the piece ahead. Position can never disagree
        ///with rotation, spacing is exact, and no joint can kink or fold back -- the chain behaves like a hose.
        ///<para/>
        ///Terrain: if the derived centre lands inside solid tiles, SolveLink tries other legal headings, so the body
        ///wraps corners instead of cutting through them. Ground-hug is a lean on the pull (not a position write).
        ///</summary>
        static void RunBodyFollow(NPC npc, bool curling = false, float curlJointRadians = 0f, bool hugGround = false, float flexibility = 1f)
        {
            if (npc.ai[1] < 0f || npc.ai[1] >= Main.npc.Length)
            {
                return;
            }

            NPC ahead = Main.npc[(int)npc.ai[1]];
            int headIndex = (int)npc.ai[3];
            if (!ahead.active || ahead.whoAmI == npc.whoAmI)
            {
                return;
            }

            bool headStationary = false;
            GreatSerpentHead headData = null;
            NPC headNpc = null;

            if (headIndex >= 0 && headIndex < Main.npc.Length && Main.npc[headIndex].active)
            {
                headNpc = Main.npc[headIndex];
                headData = headNpc.ModNPC as GreatSerpentHead;
                bool tailActive = curling || (headData != null && (headData.TailStab != GreatSerpentHead.TailStabState.None || headData.TailFlickAmount > 0.01f));
                headStationary = !tailActive && headNpc.velocity.LengthSquared() < 0.04f;
            }

            bool deliberateRaise = headData != null && (headData.Attack != GreatSerpentHead.AttackState.None
                || (!headData.Provoked && headData.Passive == GreatSerpentHead.PassivePhase.Turn) || headNpc.velocity.Y < -0.35f);
            if (!hugGround && !curling && !deliberateRaise && headData != null && !IsInWater(headNpc))
            {
                //Keep tree/obstacle-supported circular bends. Only free, unsupported front links gain
                //the same gentle floor bias as the rear; this does not change the terrain/climb rules.
                bool hasBrace = false;
                int centerTileX = (int)(npc.Center.X / TileSize);
                int centerTileY = (int)(npc.Center.Y / TileSize);
                for (int y = centerTileY - 3; y <= centerTileY + 3 && !hasBrace; y++)
                {
                    for (int x = centerTileX - 3; x <= centerTileX + 3; x++)
                    {
                        if (!WorldGen.InWorld(x, y, 1))
                        {
                            continue;
                        }

                        Tile supportTile = Main.tile[x, y];
                        if (!supportTile.HasTile || supportTile.IsActuated)
                        {
                            continue;
                        }

                        bool treeBrace = TileID.Sets.IsATreeTrunk[supportTile.TileType] || supportTile.TileType == TileID.PalmTree;
                        if (treeBrace || IsSolidTile(x, y))
                        {
                            hasBrace = true;
                            break;
                        }
                    }
                }

                if (!hasBrace)
                {
                    hugGround = true;
                }
            }

            // Ground-hug target: the centre height that rests this piece on the floor under it. NaN = no lean (not
            // hugging, or no ground in reach -- a gap or open water -- so the chain spans it).
            // Anchor the search to Center.Y rather than bottom edge so a sub-pixel vertical shift near a tile boundary
            // cannot flip startTileY between adjacent rows and vibrate on slopes.
            float groundCenterY = float.NaN;
            if (hugGround)
            {
                int centerTileX = (int)(npc.Center.X / TileSize);
                int centerTileY = (int)(npc.Center.Y / TileSize);
                int groundTileY = FindGroundSurfaceTileYSmoothed(centerTileX, centerTileY - GroundSnapToleranceTiles, GroundSnapToleranceTiles * 2 + 1);
                if (groundTileY < 0)
                {
                    groundTileY = FindGroundSurfaceTileYSmoothed(centerTileX, centerTileY, 16);
                }

                if (groundTileY >= 0)
                {
                    //A horizontal taper rests on its width; a vertical climbing piece still needs
                    //clearance for its full length. This preserves supported circular bends.
                    float verticalLength = (float)Math.Abs(Math.Cos(npc.rotation)) * npc.height;
                    float verticalWidth = (float)Math.Abs(Math.Sin(npc.rotation)) * npc.width;
                    float halfHeight = (verticalLength + verticalWidth) * 0.5f;
                    groundCenterY = groundTileY * TileSize - halfHeight;
                }
            }

            // The ahead piece has already updated this tick (NPC index order = chain order), so bends accumulate
            // down the chain into one smooth curve.
            Vector2 newCenter;
            float movementBudget = SerpentChain.MaxBodyStepPixels;
            if (headNpc != null)
            {
                movementBudget = Math.Max(movementBudget, headNpc.velocity.Length());
            }

            float newHeading = SerpentChain.SolveBodyJoint(
                ahead.Center, ahead.height, ahead.width, ahead.rotation - MathHelper.PiOver2,
                npc.Center, npc.height, npc.width, npc.rotation - MathHelper.PiOver2,
                (int)npc.ai[2], flexibility, curling, curlJointRadians, groundCenterY, BodyTerrainProbe, out newCenter, movementBudget);

            //Anti-wiggle: a joint whose turn REVERSES direction from last tick (left, right, left...) is what reads as violent
            //wiggling -- in tight terrain the solver's escape search can pick opposite sides on alternate ticks. Each reversal
            //only gets WiggleReversalDamping of its turn, provided the damped spot is clear of terrain and within this tick's
            //motion budget; steady turning (same sign as last tick) is untouched. localAI[3] holds last tick's applied turn.
            float currentHeading = npc.rotation - MathHelper.PiOver2;
            float solvedTurn = MathHelper.WrapAngle(newHeading - currentHeading);
            float lastTurn = npc.localAI[3];
            bool reversal = solvedTurn * lastTurn < 0f && Math.Abs(solvedTurn) > WiggleReversalMinRadians;
            if (reversal)
            {
                float dampedHeading = currentHeading + solvedTurn * WiggleReversalDamping;
                float linkLength = Vector2.Distance(ahead.Center, newCenter);
                Vector2 dampedCenter = ahead.Center - SerpentChain.HeadingToDirection(dampedHeading) * linkLength;
                bool dampedClear = !IsBodyCenterInsideTerrain(dampedCenter);
                bool dampedWithinBudget = Vector2.Distance(dampedCenter, npc.Center) <= movementBudget + 0.5f;
                if (dampedClear && dampedWithinBudget)
                {
                    newHeading = dampedHeading;
                    newCenter = dampedCenter;
                    solvedTurn *= WiggleReversalDamping;
                }
            }

            npc.localAI[3] = solvedTurn;

            float targetRotation = newHeading + MathHelper.PiOver2;

            // At rest on a slope, suppress sub-pixel / sub-degree hunting between quantized tile heights and link angles.
            if (headStationary && !IsBodyCenterInsideTerrain(npc.Center))
            {
                float rotationDelta = Math.Abs(MathHelper.WrapAngle(targetRotation - npc.rotation));
                float positionDeltaSq = Vector2.DistanceSquared(newCenter, npc.Center);
                if (rotationDelta < 0.035f && positionDeltaSq < 0.65f)
                {
                    npc.velocity = default;
                    return;
                }
            }

            if (headData != null && DebugLogging && !Main.dedServ)
            {
                float actualStep = Vector2.Distance(npc.Center, newCenter);
                if (actualStep > headData.DebugBodyMaxStep)
                {
                    headData.DebugBodyMaxStep = actualStep;
                    headData.DebugBodyMaxStepIndex = (int)npc.ai[2];
                    headData.DebugBodyMaxStepTick = Main.GameUpdateCount;
                }

                //The collapsed (usually invisible) tail spins freely while it's tucked into the piece ahead, so it's left
                //out of the turn stat -- it was masking the visible body's numbers.
                bool isTailPiece = (int)npc.ai[2] >= GreatSerpentHead.BodySegmentCount;
                float actualTurn = Math.Abs(MathHelper.WrapAngle(targetRotation - npc.rotation));
                if (!isTailPiece && actualTurn > headData.DebugBodyMaxTurn)
                {
                    headData.DebugBodyMaxTurn = actualTurn;
                    headData.DebugBodyMaxTurnIndex = (int)npc.ai[2];
                }
            }

            npc.rotation = targetRotation;
            npc.velocity = default;
            npc.Center = newCenter;
        }

        ///<summary>
        ///Stops the head at solid tiles. The head runs noTileCollide (so the engine integrates velocity straight through
        ///walls), and locomotion also writes velocity from many branches, so this runs once after all of them: if the
        ///head's end-of-tick box would sit inside terrain, it is swept from where it started and slides along whichever
        ///axes are free. A head that already starts embedded is left alone so it can leave.
        ///<para/>
        ///Collision uses the head's terrain box (HeadTerrainWidth x HeadTerrainHeight, see HeadTerrainBoxTopLeft), not the
        ///50x64 hitbox, and the serpent's own tile rule (IsSerpentBlockingTile), so it fits player-sized tunnels and
        ///pushes through one-tile-thick grass.
        ///</summary>
        static void BlockHeadAtTerrain(NPC npc, Vector2 positionBefore)
        {
            Vector2 intendedEnd = npc.position + npc.velocity;
            Vector2 intendedMove = intendedEnd - positionBefore;
            Vector2 boxBefore = HeadTerrainBoxTopLeft(positionBefore, npc.width, npc.height);
            bool startedInside = HeadTerrainBoxBlocked(boxBefore);

            if (!startedInside)
            {
                if (intendedMove == Vector2.Zero)
                {
                    return;
                }

                // Sweep in sub-steps no longer than half a tile so fast lunges cannot tunnel through a wall. Each
                // sub-step tries the full move, then X alone, then Y alone, so the head slides along whatever it hits.
                const float SweepStepPixels = 8f;
                int subSteps = (int)Math.Ceiling(intendedMove.Length() / SweepStepPixels);
                Vector2 stepMove = intendedMove / subSteps;
                Vector2 allowedMove = Vector2.Zero;
                bool blockedX = false;
                bool blockedY = false;

                for (int step = 0; step < subSteps; step++)
                {
                    Vector2 tryX = Vector2.Zero;
                    Vector2 tryY = Vector2.Zero;

                    if (!blockedX)
                    {
                        tryX = new Vector2(stepMove.X, 0f);
                    }

                    if (!blockedY)
                    {
                        tryY = new Vector2(0f, stepMove.Y);
                    }

                    Vector2 fullCandidate = boxBefore + allowedMove + tryX + tryY;
                    if (!HeadTerrainBoxBlocked(fullCandidate))
                    {
                        allowedMove += tryX + tryY;
                        continue;
                    }

                    Vector2 xCandidate = boxBefore + allowedMove + tryX;
                    if (tryX != Vector2.Zero && !HeadTerrainBoxBlocked(xCandidate))
                    {
                        allowedMove += tryX;
                        blockedY = true;
                        continue;
                    }

                    Vector2 yCandidate = boxBefore + allowedMove + tryY;
                    if (tryY != Vector2.Zero && !HeadTerrainBoxBlocked(yCandidate))
                    {
                        allowedMove += tryY;
                        blockedX = true;
                        continue;
                    }

                    break;
                }

                npc.position = positionBefore;
                npc.velocity = allowedMove;
                return;
            }

            // Already overlapping solid terrain (e.g. a slope seam): allow any move that leaves solid tiles cleanly,
            // otherwise push out toward the nearest open space instead of letting a dash bury the head underground.
            Vector2 boxIntendedEnd = HeadTerrainBoxTopLeft(intendedEnd, npc.width, npc.height);
            if (!HeadTerrainBoxBlocked(boxIntendedEnd))
            {
                return;
            }

            Vector2 escapePos = positionBefore;
            bool foundEscape = false;
            for (int tilesUp = 1; tilesUp <= 8; tilesUp++)
            {
                Vector2 candidate = positionBefore + new Vector2(0f, -tilesUp * TileSize);
                if (!HeadTerrainBoxBlocked(HeadTerrainBoxTopLeft(candidate, npc.width, npc.height)))
                {
                    escapePos = candidate;
                    foundEscape = true;
                    break;
                }
            }

            if (!foundEscape)
            {
                for (int tilesSide = 1; tilesSide <= 6 && !foundEscape; tilesSide++)
                {
                    Vector2 rightCandidate = positionBefore + new Vector2(tilesSide * TileSize, 0f);
                    if (!HeadTerrainBoxBlocked(HeadTerrainBoxTopLeft(rightCandidate, npc.width, npc.height)))
                    {
                        escapePos = rightCandidate;
                        foundEscape = true;
                        break;
                    }

                    Vector2 leftCandidate = positionBefore + new Vector2(-tilesSide * TileSize, 0f);
                    if (!HeadTerrainBoxBlocked(HeadTerrainBoxTopLeft(leftCandidate, npc.width, npc.height)))
                    {
                        escapePos = leftCandidate;
                        foundEscape = true;
                        break;
                    }
                }
            }

            npc.position = positionBefore;
            if (foundEscape)
            {
                Vector2 escapeStep = escapePos - positionBefore;
                float escapeDist = escapeStep.Length();
                if (escapeDist > 6f)
                {
                    escapeStep *= 6f / escapeDist;
                }

                npc.velocity = escapeStep;
            }
            else
            {
                npc.velocity = Vector2.Zero;
            }
        }

        const float TailExtendRate = 0.045f; //~1/rate ticks to fully pop out or retract

        ///<summary>Idles at 0 (hidden); the instant a tail attack starts, ramps to 1 so the tail pokes out
        ///smoothly through the Coiling windup, then eases back to 0 once the attack ends. A dying serpent holds it
        ///at 1, so the corpse shows its tail as well.</summary>
        static void UpdateTailExtend(GreatSerpentHead data)
        {
            float target = 0f;
            if (data.IsDying || data.TailStab != GreatSerpentHead.TailStabState.None || data.TailFlickAmount > 0f)
            {
                target = 1f;
            }
            data.TailExtend = MathHelper.Lerp(data.TailExtend, target, TailExtendRate);
        }

        ///<summary>Decorative sine offset for front-free segments while an idle ripple wave is playing.</summary>
        static void ApplyRippleOffset(NPC npc, int segmentIndex, GreatSerpentHead headData)
        {
            float elapsed = RippleDurationTicks - headData.RippleTimer;
            float fade = headData.RippleTimer / (float)RippleDurationTicks;
            float wave = (float)Math.Sin((elapsed - segmentIndex * RippleSegmentPhaseOffset) * RippleFrequency);
            npc.position.Y += wave * RippleAmplitude * fade;
        }

        ///<summary>
        ///Grounded terrain-aware head locomotion, replacing AIWorm's velocity/gravity head branch entirely.
        ///State priority: stagger flop > burrow > charge > swim > normal ground movement (climb/walk/too-tall).
        ///</summary>
        static void RunHeadLocomotion(NPC npc, float maxSpeed)
        {
            GreatSerpentHead data = npc.ModNPC as GreatSerpentHead;
            tsorcRevampGlobalNPC poise = npc.GetGlobalNPC<tsorcRevampGlobalNPC>();
            Player player = Main.player[npc.target];

            //Scripted death takes over everything else the instant CheckDead() intercepts the killing blow.
            if (data.IsDying)
            {
                RunDeathSequence(npc, data);
                return;
            }

            //Contact damage is OFF by default; only specific attack states below turn it back on.
            npc.damage = 0;

            if (data.MoltCooldown > 0)
            {
                data.MoltCooldown--;
            }

            if (data.MawCooldown > 0)
            {
                data.MawCooldown--;
            }

            //Passive tail flick curl amount: eases toward 1 while a flick is wanted and back to 0 otherwise. Runs
            //before the stagger/passive branches so a flick interrupted by a hit or a stagger still lays itself
            //back down instead of leaving the tail frozen up in the air.
            if (data.TailFlickWanted)
            {
                data.TailFlickTimer++;
                data.TailFlickAmount = Math.Min(1f, data.TailFlickAmount + 1f / TailFlickRiseTicks);
            }
            else
            {
                data.TailFlickAmount = Math.Max(0f, data.TailFlickAmount - 1f / TailFlickLowerTicks);
            }

            if (poise.StaggerTimer > 0)
            {
                RunStaggerFlop(npc);
                return;
            }

            UpdateAcidBody(npc, data);
            UpdateTailExtend(data);

            if (data.ChargeCooldown > 0)
            {
                data.ChargeCooldown--;
            }

            if (data.RippleCooldown > 0)
            {
                data.RippleCooldown--;
            }

            if (data.AttackCooldown > 0)
            {
                data.AttackCooldown--;
            }

            if (data.TailStabCooldown > 0)
            {
                data.TailStabCooldown--;
            }

            if (data.CrossOverCooldown > 0)
            {
                data.CrossOverCooldown--;
            }

            if (data.CloakCooldown > 0)
            {
                data.CloakCooldown--;
            }

            //Passive until struck. Any drop in the head's life (body hits reach it through realLife) provokes it for
            //good; after that every branch below runs exactly as it always has. The authority decides, clients follow
            //the synced Provoked flag. HP is re-baselined for the first PassiveGraceTicks so a spawn-time max-life
            //rescale can't read as a hit.
            if (!data.Provoked)
            {
                if (data.PassiveAge < PassiveGraceTicks)
                {
                    data.PassiveAge++;
                    data.PassiveLifeBaseline = npc.life;
                }

                bool struck = npc.life < data.PassiveLifeBaseline;
                if (struck && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    data.Provoked = true;
                    data.TailFlickWanted = false; //any curl in progress lays itself back down while it gives chase
                    npc.boss = true;
                    npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
                }
            }

            if (!data.Provoked)
            {
                RunPassive(npc, data);
                SerpentLog(npc, data, player);
                return;
            }

            //While busy with a deliberate attack/hold, the head isn't "stuck" -- reset the detector so it doesn't
            //spuriously arm the forced-wander recovery mid-attack (which the log showed happening during the tail stab).
            bool busy = data.TailStab != GreatSerpentHead.TailStabState.None
                || data.Attack != GreatSerpentHead.AttackState.None
                || data.ChargeTelegraphTimer > 0 || data.ChargeTimer > 0
                || data.Ambush != GreatSerpentHead.AmbushState.None;
            if (busy)
            {
                data.StuckTimer = 0;
                data.StuckCheckPos = npc.Center;
            }

            //Predator-style hunting cloak: once cloaked (from losing LOS or exiting an ambush), stays invisible for
            //CloakDurationTicks (7s) even while attacking, then reveals and enters CloakCooldown.
            const int CloakDurationTicks = 7 * 60;
            if (data.Ambush == GreatSerpentHead.AmbushState.None)
            {
                bool hasLOS = Collision.CanHit(npc.position, npc.width, npc.height, player.position, player.width, player.height);
                if (data.CloakTimer > 0)
                {
                    data.CloakTimer--;
                    if (data.CloakTimer <= 0)
                    {
                        data.CloakAlphaTarget = 0;
                        data.CloakCooldown = CloakCooldownTicks;
                        if (Main.netMode != NetmodeID.MultiplayerClient)
                        {
                            npc.netUpdate = true;
                        }
                    }
                }
                else if (data.CloakAlphaTarget > 0)
                {
                    data.CloakAlphaTarget = 0;
                    data.CloakCooldown = CloakCooldownTicks;
                }
                else if (!hasLOS && !busy && data.StuckWanderTimer <= 0 && data.CloakCooldown <= 0
                         && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    data.CloakAlphaTarget = IdleCloakAlpha;
                    data.CloakTimer = CloakDurationTicks;
                    npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
                }
            }
            npc.alpha = data.CloakAlphaTarget;

            //Retreat-then-sneak-attack: once per 30%-of-max-HP step lost, vanish, sneak back in, and reveal
            //itself right as the next attack's telegraph starts. Never interrupts an attack/tailstab/forced-
            //wander already in progress -- only arms between them.
            int thresholdsCrossed = (int)((1f - npc.life / (float)npc.lifeMax) / AmbushHpThresholdFraction);
            //Server arms it: the HP step is the same number everywhere, but a client's copy of npc.life lags, so two
            //machines would start the vanish on different ticks and the reveal (which forces an attack) would drift.
            if (thresholdsCrossed > data.AmbushThresholdsTriggered && data.Ambush == GreatSerpentHead.AmbushState.None
                && data.TailStab == GreatSerpentHead.TailStabState.None && data.Attack == GreatSerpentHead.AttackState.None
                && data.StuckWanderTimer <= 0 && data.ChargeTelegraphTimer <= 0 && data.ChargeTimer <= 0
                && Main.netMode != NetmodeID.MultiplayerClient)
            {
                data.AmbushThresholdsTriggered = thresholdsCrossed;
                data.Ambush = GreatSerpentHead.AmbushState.Vanish;
                data.AmbushTimer = AmbushVanishTicks;
                npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
            }

            if (data.Ambush != GreatSerpentHead.AmbushState.None)
            {
                RunAmbush(npc, data, player);
                data.LastAction = "ambush-" + data.Ambush;
                SerpentLog(npc, data, player);
                return;
            }

            //Unreachable tracking: if it can neither see nor navigate to the player within NavSearchRadius, it
            //eventually wanders and then despawns. Only counts when NOT mid-attack or actively following a nav plan.
            float distanceToPlayerPx = Vector2.Distance(npc.Center, player.Center);
            bool hasActivePlan = data.Plan != null && data.PlanIndex < data.Plan.Count;
            bool withinNavRadius = distanceToPlayerPx <= NavSearchRadius * TileSize;
            bool hasDirectSight = Collision.CanHit(npc.position, npc.width, npc.height, player.position, player.width, player.height)
                && distanceToPlayerPx <= AggroRangeTiles * TileSize;
            bool canReach = hasDirectSight || hasActivePlan || withinNavRadius;

            if (canReach || busy)
            {
                data.UnreachableTimer = 0;
            }
            else
            {
                data.UnreachableTimer++;
            }

            //Removing the boss is the server's call; clients get it through the normal NPC sync. UnreachableTimer is
            //synced so every machine reaches the threshold together, but a client must never retire it on its own.
            if (data.UnreachableTimer >= DespawnTicks && Main.netMode != NetmodeID.MultiplayerClient)
            {
                DespawnPoof(npc);
                return;
            }
            if (!busy && data.StuckWanderTimer <= 0 && data.UnreachableTimer >= WanderStartTicks)
            {
                RunWander(npc, data);
                SerpentLog(npc, data, player);
                return;
            }

            //Overhead tail stab is its own head-state: the head holds on the ground (body settles) while the
            //rear half rears up and arcs over to strike. Runs to completion before the head does anything else.
            if (data.TailStab != GreatSerpentHead.TailStabState.None)
            {
                UpdateTailStab(npc, data, player);
                HoldGround(npc, player);
                data.LastAction = "tailstab-" + data.TailStab;
                SerpentLog(npc, data, player);
                return;
            }

            //Failsafe: wedged / marooned -> forced Wander for a while. This NEVER clips through terrain (unlike
            //the old Unstick failsafe it replaced, which phased straight at the player through walls -- removed
            //entirely per feedback: the serpent must never clip through solid tiles, not even as an escape
            //hatch). RunWander already fully respects terrain (turns at walls/cliffs), so reusing it here is a
            //safe, terrain-honest way to guarantee it can never be permanently marooned.
            if (data.StuckWanderTimer > 0)
            {
                data.StuckWanderTimer--;
                RunWander(npc, data);
                SerpentLog(npc, data, player);
                return;
            }

            if (!busy)
            {
                UpdateStuckDetector(npc, data, player);
            }

            if (data.Attack != GreatSerpentHead.AttackState.None)
            {
                RunAttack(npc, data, poise);
                data.LastAction = "attack-" + data.Attack;
                SerpentLog(npc, data, player);
                return;
            }

            if (data.ChargeTelegraphTimer > 0 || data.ChargeTimer > 0)
            {
                RunCharge(npc, data, maxSpeed);
                data.LastAction = data.ChargeTelegraphTimer > 0 ? "charge-telegraph" : "charge";
                SerpentLog(npc, data, player);
                return;
            }

            if (IsInWater(npc))
            {
                RunSwim(npc, data, player, maxSpeed);
                data.LastAction = "swim";
                SerpentLog(npc, data, player);
                return;
            }

            RunGroundMovement(npc, data, player, maxSpeed);
            SerpentLog(npc, data, player);
        }

        ///<summary>
        ///Watches the head's own position. If it hasn't meaningfully moved for StuckSampleTicks while it still
        ///wants to be doing something (i.e. it isn't legitimately kiting-with-LOS), arm a forced-Wander window
        ///(StuckWanderTimer). Without this the serpent can be permanently marooned: it only ever rides the
        ///surface beneath it, so once it climbs into a spot it can't progress from there is no move that gets
        ///it out. This NEVER phases through terrain (see the StuckWanderTimer dispatch in RunHeadLocomotion) --
        ///a prior version of this failsafe (Unstick) did clip through walls and was removed per feedback.
        ///</summary>
        static void UpdateStuckDetector(NPC npc, GreatSerpentHead data, Player player)
        {
            //Legitimately holding station: a clear line to the player within bite range = not stuck, it can attack from
            //here. (Was kite range, 9 tiles: holding at a wall 10-28 tiles out with LOS armed the 180-tick forced wander,
            //during which it never attacks -- a chunk of the long gaps between attacks in the log.)
            bool engaged = Vector2.Distance(player.Center, npc.Center) <= BiteRangeTiles * TileSize
                && Collision.CanHit(npc.position, npc.width, npc.height, player.position, player.width, player.height);

            if (engaged || Vector2.Distance(npc.Center, data.StuckCheckPos) > StuckMoveThreshold)
            {
                data.StuckCheckPos = npc.Center;
                data.StuckTimer = 0;
                return;
            }

            data.StuckTimer++;
            if (data.StuckTimer >= StuckSampleTicks)
            {
                data.StuckTimer = 0;
                data.StuckCheckPos = npc.Center;
                data.StuckWanderTimer = StuckWanderDurationTicks;
                //Going stuck means the current nav plan (if any) demonstrably failed -- drop it and bad-edge
                //the step it died on so the post-wander replan routes around it.
                SmartSerpent4AI.OnStuckRecoveryArmed(data);
                npc.netUpdate = true;
            }
        }

        ///<summary>Wander: slow ground pacing (no attacks) once the player is unreachable, turning at walls/cliffs.
        ///Climbs 1..MaxClimbHeightTiles steps so recovery-wander never gets wedged on a 1-2 tile step.</summary>
        static void RunWander(NPC npc, GreatSerpentHead data, float maxSpeed = 4.5f)
        {
            data.LastAction = "wander";
            int feetTileY = (int)((npc.position.Y + npc.height) / TileSize);
            int centerTileX = (int)(npc.Center.X / TileSize);
            int headTileY = (int)(HeadTerrainBoxTopLeft(npc.position, npc.width, npc.height).Y / TileSize);
            bool hasHeadroom = !IsSerpentBlockingTile(centerTileX, headTileY - 1) && !IsSerpentBlockingTile(centerTileX, headTileY - 2);

            //Try the current direction, then the reverse. Turn around only if the reverse is actually open; boxed in
            //on both sides (a pocket), hold still facing the same way. Flipping every tick there was the head's
            //left-right mirror flicker in the log (face=+1/-1 alternating for 180 ticks).
            bool canClimb = false;
            bool boxedIn = true;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                int tryDir = data.WanderDir;
                if (attempt == 1)
                {
                    tryDir = -data.WanderDir;
                }

                int obsNear = GetObstacleHeightAhead(centerTileX + tryDir, feetTileY, MaxClimbHeightTiles + 2);
                int obsFar = GetObstacleHeightAhead(centerTileX + tryDir * SmallStepTiles, feetTileY, MaxClimbHeightTiles + 2);
                int obstacleHeight = Math.Max(obsNear, obsFar);
                int aheadGround = FindGroundSurfaceTileYSmoothed(centerTileX + tryDir * 2, feetTileY - GroundSnapToleranceTiles, GroundSnapToleranceTiles * 3);

                bool climbable = obstacleHeight >= 1 && obstacleHeight <= MaxClimbHeightTiles && hasHeadroom && data.ClimbBudget > 0;
                bool blocked = (obstacleHeight > 0 && !climbable) || aheadGround < 0;
                if (!blocked)
                {
                    data.WanderDir = tryDir;
                    canClimb = climbable;
                    boxedIn = false;
                    break;
                }
            }

            data.Facing = data.WanderDir;
            npc.direction = data.WanderDir;
            float wanderSpeedX = data.WanderDir * maxSpeed * WanderSpeedMul;
            if (boxedIn)
            {
                wanderSpeedX = 0f;
            }

            npc.velocity.X = MathHelper.Lerp(npc.velocity.X, wanderSpeedX, 0.08f);

            if (canClimb)
            {
                npc.velocity.Y = -ClimbRiseSpeed;
                data.ClimbBudget--;
            }
            else
            {
                SnapHeadToGround(npc, GroundFollowLerp);
                data.ClimbBudget = ClimbBudgetTicks;
            }

            float aimLookX = data.Facing;
            if (Math.Abs(npc.velocity.X) > 0.4f)
            {
                aimLookX = npc.velocity.X;
            }

            AimHead(npc, aimLookX, npc.velocity.Y);
        }

        ///<summary>
        ///Pre-provocation behaviour (see GreatSerpentHead.Provoked): Wander (slow terrain-following amble that climbs
        ///small steps) -> Halt (brake) -> Turn (head rears up and swings back over its own neck) -> Rest (head laid
        ///down for PassiveRestTicks, tail flicking into a C every 120-280 ticks) -> Wander the other way. Never attacks,
        ///never does contact damage (the caller already zeroed it), never despawns for being unreachable.
        ///<para/>
        ///The authority (server/singleplayer) rolls every random value and makes every phase change; clients run the
        ///same per-tick motion off the synced phase + timers and wait for the next snapshot to change phase.
        ///</summary>
        static void RunPassive(NPC npc, GreatSerpentHead data)
        {
            bool isAuthority = Main.netMode != NetmodeID.MultiplayerClient;
            tsorcRevampGlobalNPC globalNPC = npc.GetGlobalNPC<tsorcRevampGlobalNPC>();

            //Keep the hunting systems quiet: nothing here may arm the stuck-wander, the unreachable->despawn clock
            //or the LOS cloak, all of which key off "can't reach the player" and would misfire on a docile snake.
            data.UnreachableTimer = 0;
            data.StuckTimer = 0;
            data.StuckCheckPos = npc.Center;
            data.CloakAlphaTarget = 0;
            npc.alpha = 0;

            if (!data.PassiveStarted && isAuthority)
            {
                data.PassiveStarted = true;
                data.WanderDir = Main.rand.NextBool() ? 1 : -1;
                data.Passive = GreatSerpentHead.PassivePhase.Wander;
                data.PassiveTimer = Main.rand.Next(PassiveLegMinTicks, PassiveLegMaxTicks + 1);
                data.ClimbBudget = ClimbBudgetTicks; //starts at 0 otherwise, which would read the first climbable step as a wall
                globalNPC.RequestNetworkSnapshot();
            }

            //Counts down in every phase; clamped at 0 so a client waiting on the authority's next snapshot can't run it negative.
            data.PassiveTimer = Math.Max(data.PassiveTimer - 1, 0);

            int centerTileX = (int)(npc.Center.X / TileSize);
            int feetTileY = (int)((npc.position.Y + npc.height) / TileSize);

            switch (data.Passive)
            {
                case GreatSerpentHead.PassivePhase.Wander:
                {
                    data.LastAction = "passive-wander";
                    int dir = data.WanderDir;
                    data.Facing = dir;
                    npc.direction = dir;

                    int obsNear = GetObstacleHeightAhead(centerTileX + dir, feetTileY, MaxClimbHeightTiles + 2);
                    int obsFar = GetObstacleHeightAhead(centerTileX + dir * SmallStepTiles, feetTileY, MaxClimbHeightTiles + 2);
                    int obstacleHeight = Math.Max(obsNear, obsFar);
                    if (obstacleHeight > SmallStepTiles)
                    {
                        int obstacleHeightNext = GetObstacleHeightAhead(centerTileX + dir * (SmallStepTiles + 1), feetTileY, MaxClimbHeightTiles + 2);
                        if (obstacleHeightNext <= SmallStepTiles)
                        {
                            obstacleHeight = 0;
                        }
                    }

                    int aheadGroundTileY = FindGroundSurfaceTileYSmoothed(centerTileX + dir * 2, feetTileY - GroundSnapToleranceTiles, GroundSnapToleranceTiles * 3);
                    int headTileY = (int)(npc.position.Y / TileSize);
                    bool hasHeadroom = !IsSolidTile(centerTileX, headTileY - 1) && !IsSolidTile(centerTileX, headTileY - 2);

                    bool stepUp = obstacleHeight >= 1 && obstacleHeight <= SmallStepTiles && hasHeadroom;
                    bool climbable = obstacleHeight > SmallStepTiles && obstacleHeight <= MaxClimbHeightTiles && hasHeadroom && data.ClimbBudget > 0;
                    bool blocked = (obstacleHeight > 0 && !stepUp && !climbable) || aheadGroundTileY < 0;

                    if (isAuthority && (blocked || data.PassiveTimer <= 0))
                    {
                        data.Passive = GreatSerpentHead.PassivePhase.Halt;
                        data.PassiveTimer = PassiveHaltMaxTicks;
                        globalNPC.RequestNetworkSnapshot();
                    }

                    if (stepUp || climbable)
                    {
                        npc.velocity.X = MathHelper.Lerp(npc.velocity.X, dir * PassiveWanderSpeed * 0.7f, 0.06f);
                        npc.velocity.Y = -ClimbRiseSpeed;
                        if (climbable)
                        {
                            data.ClimbBudget--;
                        }
                    }
                    else if (blocked)
                    {
                        //Don't push into the wall/edge while the authority's Halt arrives.
                        npc.velocity.X = MathHelper.Lerp(npc.velocity.X, 0f, 0.1f);
                        SnapHeadToGround(npc, GroundFollowLerp);
                    }
                    else
                    {
                        npc.velocity.X = MathHelper.Lerp(npc.velocity.X, dir * PassiveWanderSpeed, 0.06f);
                        SnapHeadToGround(npc, GroundFollowLerp);
                        data.ClimbBudget = ClimbBudgetTicks;
                    }

                    float passiveLookX = dir;
                    if (Math.Abs(npc.velocity.X) > 0.4f)
                    {
                        passiveLookX = npc.velocity.X;
                    }

                    AimHead(npc, passiveLookX, npc.velocity.Y);
                    break;
                }

                case GreatSerpentHead.PassivePhase.Halt:
                {
                    data.LastAction = "passive-halt";
                    npc.velocity.X = MathHelper.Lerp(npc.velocity.X, 0f, 0.08f);
                    SnapHeadToGround(npc, GroundFollowLerp);
                    AimHead(npc, data.WanderDir, npc.velocity.Y);

                    bool stopped = Math.Abs(npc.velocity.X) < PassiveHaltStopSpeed || data.PassiveTimer <= 0;
                    if (stopped && isAuthority)
                    {
                        //Size the arc to the headroom: the head rises 2x the radius at the top of the swing, so leave
                        //a tile of margin under the ceiling. A very low roof clamps to the minimum and grazes it.
                        int headTopTileY = (int)(npc.position.Y / TileSize);
                        int clearTiles = 0;
                        while (clearTiles < PassiveTurnClearanceScanTiles && !IsSolidTile(centerTileX, headTopTileY - 1 - clearTiles))
                        {
                            clearTiles++;
                        }

                        float fitRadius = (clearTiles * TileSize - TileSize) * 0.5f;
                        data.PassiveTurnRadius = MathHelper.Clamp(fitRadius, PassiveTurnMinRadius, PassiveTurnMaxRadius);
                        data.PassiveTimer = (int)Math.Ceiling(MathHelper.Pi * data.PassiveTurnRadius / PassiveTurnSpeed);

                        //From here WanderDir is the way it will face (and walk) after the turn; the arc starts the old way.
                        data.WanderDir = -data.WanderDir;
                        data.Passive = GreatSerpentHead.PassivePhase.Turn;
                        globalNPC.RequestNetworkSnapshot();
                    }
                    break;
                }

                case GreatSerpentHead.PassivePhase.Turn:
                {
                    data.LastAction = "passive-turn";

                    //The head follows a half circle: it starts moving the old way, rises, and ends moving the new way
                    //(heading = (oldDir*cos a, -sin a), a = 0..pi). The neck hose-follows that path, folding back over itself.
                    float arcTicks = MathHelper.Pi * data.PassiveTurnRadius / PassiveTurnSpeed;
                    float progress = 1f;
                    if (arcTicks >= 1f)
                    {
                        progress = MathHelper.Clamp(1f - data.PassiveTimer / arcTicks, 0f, 1f);
                    }

                    float arcAngle = MathHelper.Pi * progress;
                    int oldDir = -data.WanderDir;
                    Vector2 heading = new Vector2(oldDir * (float)Math.Cos(arcAngle), -(float)Math.Sin(arcAngle));
                    npc.velocity = heading * PassiveTurnSpeed;

                    //Rotation is driven straight off the heading so the sprite sweeps UP through vertical (AimHead
                    //would take the shortest way round, through the ground). The sprite mirrors at the top of the arc,
                    //where the head points straight up and a horizontal flip is seamless.
                    npc.rotation = heading.ToRotation() + 1.57f;
                    int arcFacing = oldDir;
                    if (arcAngle >= MathHelper.PiOver2)
                    {
                        arcFacing = data.WanderDir;
                    }
                    npc.spriteDirection = -arcFacing;
                    npc.direction = arcFacing;
                    data.Facing = arcFacing;

                    if (isAuthority && data.PassiveTimer <= 0)
                    {
                        data.Passive = GreatSerpentHead.PassivePhase.Rest;
                        data.PassiveTimer = PassiveRestTicks;
                        data.PassiveFlickGapTimer = Main.rand.Next(PassiveFlickGapMinTicks, PassiveFlickGapMaxTicks + 1);
                        globalNPC.RequestNetworkSnapshot();
                    }
                    break;
                }

                case GreatSerpentHead.PassivePhase.Rest:
                {
                    data.LastAction = "passive-rest";
                    data.Facing = data.WanderDir;
                    npc.direction = data.WanderDir;

                    //Ease down off the top of the turn onto the ground, then lie there with the snout drooping a little.
                    npc.velocity.X = MathHelper.Lerp(npc.velocity.X, 0f, 0.1f);
                    SnapHeadToGround(npc, PassiveRestLowerLerp);
                    AimHead(npc, data.WanderDir, PassiveRestHeadDrop);

                    int flickHeldTicks = TailFlickRiseTicks + TailFlickHoldTicks;
                    if (data.TailFlickWanted)
                    {
                        //Held long enough -> let go; the curl amount then eases back down on its own (RunHeadLocomotion).
                        if (isAuthority && data.TailFlickTimer >= flickHeldTicks)
                        {
                            data.TailFlickWanted = false;
                            data.TailFlickTimer = 0;
                            data.PassiveFlickGapTimer = Main.rand.Next(PassiveFlickGapMinTicks, PassiveFlickGapMaxTicks + 1);
                            globalNPC.RequestNetworkSnapshot();
                        }
                    }
                    else
                    {
                        data.PassiveFlickGapTimer = Math.Max(data.PassiveFlickGapTimer - 1, 0);

                        //Only start one that can finish (rise + hold + lower) before the rest does, and only from a settled tail.
                        bool roomToFlick = data.PassiveTimer > flickHeldTicks + TailFlickLowerTicks;
                        bool tailSettled = data.TailFlickAmount <= 0f;
                        if (isAuthority && data.PassiveFlickGapTimer <= 0 && roomToFlick && tailSettled)
                        {
                            //The body trails away from the way the head now faces (it just folded back over itself),
                            //so "up" is a negative bend when the tail trails right and a positive one when it trails left.
                            data.TailFlickSign = -data.WanderDir;
                            data.TailFlickWanted = true;
                            data.TailFlickTimer = 0;
                            globalNPC.RequestNetworkSnapshot();
                        }
                    }

                    //Don't leave mid-flick: wait for the tail to be fully laid back down so walking never starts from a raised C.
                    bool restOver = data.PassiveTimer <= 0 && !data.TailFlickWanted && data.TailFlickAmount <= 0f;
                    if (isAuthority && restOver)
                    {
                        data.Passive = GreatSerpentHead.PassivePhase.Wander;
                        data.PassiveTimer = Main.rand.Next(PassiveLegMinTicks, PassiveLegMaxTicks + 1);
                        data.ClimbBudget = ClimbBudgetTicks;
                        globalNPC.RequestNetworkSnapshot();
                    }
                    break;
                }
            }
        }

        ///<summary>Give-up despawn: a dust poof and gone (kept separate from the boss's all-players-dead handler).</summary>
        static void DespawnPoof(NPC npc)
        {
            //Dust burst disabled per feedback -- the give-up despawn shouldn't explode into dust.
            //if (!Main.dedServ)
            //{
            //    for (int i = 0; i < 40; i++)
            //    {
            //        Vector2 v = Main.rand.NextVector2Circular(8f, 8f);
            //        int d = Dust.NewDust(npc.position, npc.width, npc.height, DustID.AncientLight, v.X, v.Y, 150, Color.Purple, 2f);
            //        Main.dust[d].noGravity = true;
            //    }
            //}
            npc.active = false; //body pieces die on their next tick when the head is gone
        }

        ///<summary>
        ///Retreat-then-sneak-attack, armed once per 30% of max HP lost (see the trigger in RunHeadLocomotion).
        ///Vanish: brake, turn away, and retreat while fading into the deep ambush cloak. Reposition: still
        ///cloaked, sneak back toward the player (or wait out a failsafe timer) until close enough to commit.
        ///Ending Reposition FORCE-STARTS a bite/pounce telegraph directly (bypassing the normal attack roll/
        ///cooldown) and reveals in the same tick -- "coming out of invisible at the point of telegraph" is the
        ///whole point of the ambush.
        ///</summary>
        static void RunAmbush(NPC npc, GreatSerpentHead data, Player player)
        {
            data.AmbushTimer--;
            data.CloakAlphaTarget = AmbushCloakAlpha;
            npc.alpha = data.CloakAlphaTarget;

            switch (data.Ambush)
            {
                case GreatSerpentHead.AmbushState.Vanish:
                {
                    Vector2 away = npc.Center - player.Center;
                    if (away.LengthSquared() < 1f) { away = new Vector2(-npc.direction, 0f); }
                    away.Normalize();
                    data.Facing = away.X >= 0f ? 1 : -1;
                    npc.direction = data.Facing;
                    npc.velocity.X = MathHelper.Lerp(npc.velocity.X, away.X * AmbushMoveSpeed, 0.06f);
                    SnapHeadToGround(npc, GroundFollowLerp);
                    AimHead(npc, npc.velocity.X, npc.velocity.Y);

                    if (data.AmbushTimer <= 0)
                    {
                        data.Ambush = GreatSerpentHead.AmbushState.Reposition;
                        data.AmbushTimer = AmbushRepositionMaxTicks;
                    }
                    break;
                }

                case GreatSerpentHead.AmbushState.Reposition:
                {
                    float dx = player.Center.X - npc.Center.X;
                    data.Facing = dx >= 0f ? 1 : -1;
                    npc.direction = data.Facing;
                    npc.velocity.X = MathHelper.Lerp(npc.velocity.X, data.Facing * AmbushMoveSpeed, 0.05f);
                    SnapHeadToGround(npc, GroundFollowLerp);
                    AimHead(npc, npc.velocity.X, npc.velocity.Y);

                    bool closeEnough = Math.Abs(dx) <= AmbushRepositionRangeTiles * TileSize
                        && Collision.CanHit(npc.position, npc.width, npc.height, player.position, player.width, player.height);
                    //The reveal picks the attack it bursts out with, so the server owns it; a client holds the
                    //reposition until the snapshot brings the chosen attack.
                    if ((closeEnough || data.AmbushTimer <= 0) && Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        data.Ambush = GreatSerpentHead.AmbushState.None;
                        //Stay invisible for 7 seconds (420 ticks) even as the ambush attack and follow-ups launch.
                        data.CloakAlphaTarget = AmbushCloakAlpha;
                        data.CloakTimer = 7 * 60;
                        npc.alpha = data.CloakAlphaTarget;

                        bool pounce = Main.rand.NextBool(2);
                        data.Attack = pounce ? GreatSerpentHead.AttackState.PounceTelegraph : GreatSerpentHead.AttackState.BiteTelegraph;
                        data.AttackTimer = pounce ? PounceTelegraphTicks : BiteTelegraphTicks;
                        data.MouthTransitionTimer = GreatSerpentHead.MouthTransitionTicks;
                        data.AttackAnchorY = npc.position.Y;
                        npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
                    }
                    break;
                }
            }
        }

        ///<summary>Scripted death (see GreatSerpentHead.CheckDead for the intercept). The whole chain stays together:
        ///the head rears and thrashes, flops onto the ground, the server drops the loot through NPCLoot() as it lands,
        ///then the limp body lies there for DeathLimpTicks, fades out, and the server removes every piece without a
        ///second kill. Front body pieces follow the head through the normal chain follow, so they flail with it.</summary>
        static void RunDeathSequence(NPC npc, GreatSerpentHead data)
        {
            npc.damage = 0;
            npc.life = 1; //pegged until removal; dontTakeDamage on every piece blocks further hits
            data.LastAction = "dying";
            int deathTick = data.DeathTimer;

            //Lay a curled tail back down, and slide the tail tip out so it stays visible on the corpse (UpdateTailExtend).
            data.TailFlickAmount = Math.Max(0f, data.TailFlickAmount - 1f / TailFlickLowerTicks);
            UpdateTailExtend(data);

            //Keep facing whichever way the snout already points. Every target rotation below is face * (90deg -/+ tilt)
            //with tilt well under 90deg, so the sign of sin(rotation) never flips mid-sequence.
            int face = 1;
            if (Math.Sin(npc.rotation) < 0f)
            {
                face = -1;
            }

            if (deathTick == 0 && !Main.dedServ)
            {
                Terraria.Audio.SoundEngine.PlaySound(npc.DeathSound, npc.Center);
            }

            if (deathTick < DeathFlailTicks)
            {
                //Flail: rear up over the death spot and thrash side to side, mouth gaping (GreatSerpentHead.FindFrame).
                //strength falls from 1 to 0.4 so the struggle visibly weakens before the flop.
                float strength = 1f - 0.6f * deathTick / DeathFlailTicks;
                float riseProgress = Math.Min(1f, deathTick / (float)DeathFlailRiseTicks);
                float rise = DeathFlailRisePixels * (float)Math.Sin(riseProgress * MathHelper.PiOver2);
                float sway = DeathFlailSwayPixels * strength * (float)Math.Sin(deathTick * 0.32f);
                float bob = DeathFlailBobPixels * strength * (float)Math.Sin(deathTick * 0.55f);
                Vector2 flailTarget = data.DeathAnchor + new Vector2(sway, bob - rise);

                Vector2 flailVelocity = (flailTarget - npc.position) * DeathFlailFollow;
                if (flailVelocity.Length() > DeathFlailMaxSpeed)
                {
                    flailVelocity = Vector2.Normalize(flailVelocity) * DeathFlailMaxSpeed;
                }
                npc.velocity = flailVelocity;

                //Snout tilted ~0.6 rad above level, whipping +-0.45 rad on its own rhythm so the head doesn't move in lockstep with the sway.
                float tilt = 0.6f + 0.45f * strength * (float)Math.Sin(deathTick * 0.47f);
                float flailRotation = face * (MathHelper.PiOver2 - tilt);
                npc.rotation = npc.rotation.AngleLerp(flailRotation, 0.3f);

                SprayHeadDeathBlood(npc);
            }
            else if (deathTick < DeathLootTick)
            {
                //Flop: drop straight down under gravity with the snout sagging. BlockHeadAtTerrain (run right after this)
                //stops the fall at the ground and zeroes velocity.Y, which is how the landing is detected next tick.
                int flopTick = deathTick - DeathFlailTicks;
                if (flopTick == 0)
                {
                    npc.velocity.Y = Math.Max(npc.velocity.Y, 0f); //no upward carry-over, or the apex would read as a landing
                }

                bool landed = flopTick > 0 && npc.velocity.Y < 0.05f;
                if (landed && !data.DeathLanded)
                {
                    data.DeathLanded = true;
                    PlayDeathLanding(npc);
                }

                npc.velocity.X *= 0.85f;
                npc.velocity.Y = Math.Min(npc.velocity.Y + DeathFallGravity, DeathFallMaxSpeed);

                float sagRotation = face * (MathHelper.PiOver2 + DeathLimpDroop);
                npc.rotation = npc.rotation.AngleLerp(sagRotation, 0.12f);
            }
            else
            {
                //Limp: settle onto the surface and lie still. A head that never reached the ground in time still gets its thud.
                if (!data.DeathLanded)
                {
                    data.DeathLanded = true;
                    PlayDeathLanding(npc);
                }

                npc.velocity.X = 0f;
                SnapHeadToGround(npc, GroundFollowLerp);
                float limpRotation = face * (MathHelper.PiOver2 + DeathLimpDroop);
                npc.rotation = npc.rotation.AngleLerp(limpRotation, 0.15f);

                //A few seconds of blood dripping from the mouth after it goes still.
                int limpTick = deathTick - DeathLootTick;
                if (!Main.dedServ && limpTick < 300 && limpTick % 6 == 0) // dust-lint: ok (ambient corpse drip, not an attack beat)
                {
                    Vector2 mouth = npc.Center + HeadForward(npc) * EyeForwardPixels;
                    Dust drip = Dust.NewDustDirect(mouth - new Vector2(6f), 12, 12, DustID.Blood, 0f, 1f, 0, default, 1.3f);
                    drip.noGravity = false;
                }
            }

            //Loot drops the moment it hits the ground. npc.boss is forced on for this tick so NPCLoot's DoDeathEvents posts
            //the "has been defeated" line; from the next tick IsCorpse turns boss, the map icon and the name hover off.
            if (deathTick == DeathLootTick && Main.netMode != NetmodeID.MultiplayerClient)
            {
                npc.boss = true;
                npc.NPCLoot();
                npc.netUpdate = true;
            }

            //Corpse fade over the last DeathCorpseFadeTicks. Every chain piece mirrors CloakAlphaTarget, so this fades the
            //whole body at once; a thin violet mist lifts off random pieces as it goes.
            int fadeStartTick = DeathLootTick + DeathLimpTicks;
            int corpseAlpha = 0;
            if (deathTick > fadeStartTick)
            {
                float fadeProgress = MathHelper.Clamp((deathTick - fadeStartTick) / (float)DeathCorpseFadeTicks, 0f, 1f);
                corpseAlpha = (int)(255f * fadeProgress);

                if (!Main.dedServ)
                {
                    for (int i = 0; i < Main.maxNPCs; i++)
                    {
                        NPC piece = Main.npc[i];
                        bool isChainPiece = piece.active && piece.realLife == npc.whoAmI;
                        if (isChainPiece && Main.rand.NextBool(10)) // dust-lint: ok (ambient corpse dissolve, ~7 motes/tick across the chain)
                        {
                            Dust mist = Dust.NewDustDirect(piece.position, piece.width, piece.height, DustID.Smoke, 0f, -0.6f, 150, new Color(120, 60, 150), 0.7f);
                            mist.noGravity = true;
                            mist.fadeIn = 1.4f;
                        }
                    }
                }
            }
            data.CloakAlphaTarget = corpseAlpha;
            npc.alpha = corpseAlpha;

            //Done: remove every piece directly. NPCLoot already ran, so this must not go through checkDead (a second kill).
            //Body pieces first, so the server-side neighbour cascade never sees a missing head and sprays blood.
            if (deathTick >= DeathEndTick && Main.netMode != NetmodeID.MultiplayerClient)
            {
                for (int i = 0; i < Main.maxNPCs; i++)
                {
                    NPC piece = Main.npc[i];
                    bool isBodyPiece = piece.active && piece.realLife == npc.whoAmI && i != npc.whoAmI;
                    if (isBodyPiece)
                    {
                        piece.life = 0;
                        piece.active = false;
                        if (Main.netMode == NetmodeID.Server)
                        {
                            NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, i);
                        }
                    }
                }

                npc.life = 0;
                npc.active = false;
                if (Main.netMode == NetmodeID.Server)
                {
                    NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, npc.whoAmI);
                }
                return;
            }

            data.DeathTimer++;
        }

        ///<summary>Cosmetic thud when the dying head hits the ground (every machine, once): heavy impact sound, a short
        ///camera punch, and a three-layer burst -- blood body, dirt clods thrown up, slow dark haze.</summary>
        static void PlayDeathLanding(NPC npc)
        {
            if (Main.dedServ)
            {
                return;
            }

            Terraria.Audio.SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.75f, Pitch = -0.6f }, npc.Center);
            Terraria.Audio.SoundEngine.PlaySound(SoundID.NPCHit13 with { Volume = 0.9f, Pitch = -0.5f }, npc.Center);
            Main.instance.CameraModifiers.Add(new Terraria.Graphics.CameraModifiers.PunchCameraModifier(npc.Center, Vector2.UnitY, 5f, 6f, 20, 1200f, "GreatSerpentDeathFlop"));

            Vector2 groundLine = new Vector2(npc.position.X, npc.position.Y + npc.height - 8f);
            for (int i = 0; i < 30; i++)
            {
                Vector2 bloodVelocity = new Vector2(Main.rand.NextFloat(-4f, 4f), Main.rand.NextFloat(-5f, -1f));
                Dust blood = Dust.NewDustDirect(groundLine, npc.width, 16, DustID.Blood, bloodVelocity.X, bloodVelocity.Y, 0, default, Main.rand.NextFloat(1.2f, 1.6f));
                blood.noGravity = false;
            }
            for (int i = 0; i < 16; i++)
            {
                Vector2 clodVelocity = new Vector2(Main.rand.NextFloat(-5f, 5f), Main.rand.NextFloat(-6f, -2f));
                Dust clod = Dust.NewDustDirect(groundLine, npc.width, 16, DustID.Dirt, clodVelocity.X, clodVelocity.Y, 0, default, Main.rand.NextFloat(0.8f, 1.2f));
                clod.noGravity = false;
            }
            for (int i = 0; i < 12; i++)
            {
                Vector2 hazeVelocity = new Vector2(Main.rand.NextFloat(-1.5f, 1.5f), Main.rand.NextFloat(-1f, -0.2f));
                Dust haze = Dust.NewDustDirect(groundLine, npc.width, 16, DustID.Smoke, hazeVelocity.X, hazeVelocity.Y, 150, new Color(90, 70, 80), 0.7f);
                haze.noGravity = true;
                haze.fadeIn = 1.5f;
            }
        }

        static void SprayHeadDeathBlood(NPC npc)
        {
            if (Main.dedServ)
            {
                return;
            }
            for (int i = 0; i < 5; i++)
            {
                Vector2 v = Main.rand.NextVector2Circular(5f, 5f);
                int d = Dust.NewDust(npc.position, npc.width, npc.height, DustID.Blood, v.X, v.Y, 0, default, 2f);
                Main.dust[d].noGravity = false;
            }
        }

        static void SpraySegmentDeathBlood(NPC npc)
        {
            if (Main.dedServ)
            {
                return;
            }
            for (int i = 0; i < 3; i++)
            {
                Vector2 v = Main.rand.NextVector2Circular(4f, 4f);
                int d = Dust.NewDust(npc.position, npc.width, npc.height, DustID.Blood, v.X, v.Y, 0, default, 1.6f);
                Main.dust[d].noGravity = false;
            }
        }

        ///<summary>Head holds its ground position (used while the tail stab plays out): face the player, brake to
        ///a stop, and keep hugging the surface. The front body strings out along the ground behind it.</summary>
        static void HoldGround(NPC npc, Player player)
        {
            npc.velocity.X *= 0.8f;
            if (Math.Abs(player.Center.X - npc.Center.X) > DirDeadzoneTiles * TileSize)
            {
                npc.direction = player.Center.X >= npc.Center.X ? 1 : -1;
            }
            SnapHeadToGround(npc, GroundFollowLerp);

            //Face the player horizontally, level, with the same deadzone as npc.direction above: a player standing near
            //the head's X (common while the tail is up) otherwise flips the look target every few frames, and each flip
            //sends the head into an over-the-top turn-around.
            float lookX = -npc.spriteDirection;
            float playerDx = player.Center.X - npc.Center.X;
            if (Math.Abs(playerDx) > DirDeadzoneTiles * TileSize)
            {
                lookX = playerDx;
            }

            AimHead(npc, lookX, 0f);
        }

        static void RunGroundMovement(NPC npc, GreatSerpentHead data, Player player, float maxSpeed)
        {
            bool isLowHealth = npc.life <= npc.lifeMax / 2;
            float effectiveMaxSpeed = maxSpeed;
            float activeKiteRange = KiteRangeTiles;
            float activeFarBoostMax = FarSpeedBoostMax;
            float horizontalLerp = 0.11f;

            if (isLowHealth)
            {
                effectiveMaxSpeed = maxSpeed * LowHealthSpeedMultiplier;
                activeKiteRange = LowHealthKiteRangeTiles;
                activeFarBoostMax = LowHealthFarSpeedBoostMax;
                horizontalLerp = 0.16f;
            }

            //SmartSerpent4AI plan layer: unless the player is close and in sight, an A* path over head cells gives a
            //waypoint and the path-follow branch below steers the head straight at it (the obstacle/climb reflexes are
            //skipped -- the path already went round them). With no plan, steerTarget == player.Center and the reactive
            //close-quarters logic runs as before. See NPCs/SmartSerpent4AI.cs.
            bool hasPlanStep = SmartSerpent4AI.UpdateAndSteer(npc, data, player, out Vector2 steerTarget, out SmartSerpent4AI.StepKind stepKind);
            if (!hasPlanStep)
            {
                steerTarget = player.Center;
            }

            float targetDx = steerTarget.X - npc.Center.X;
            float absTargetDx = Math.Abs(targetDx);

            //Facing hysteresis: only flip once the target is clearly to one side. Prevents the left/right
            //jitter (and the resulting body thrash) when the player sits right on top of the head's X.
            if (absTargetDx > DirDeadzoneTiles * TileSize)
            {
                if (targetDx >= 0f)
                {
                    data.Facing = 1;
                }
                else
                {
                    data.Facing = -1;
                }
            }
            npc.direction = data.Facing;

            //Decide horizontal intent: pursue / kite-stop / cross-over. It NEVER intentionally reverses.
            //While executing a plan step, kiting/cross-over don't apply (those are close-quarters behaviours;
            //the plan layer already disengages itself when the player is directly engageable).
            float desiredX;
            if (hasPlanStep)
            {
                float planBoost = isLowHealth ? 1.25f : 1.1f;
                if (absTargetDx > TileSize)
                {
                    desiredX = data.Facing * effectiveMaxSpeed * planBoost;
                }
                else
                {
                    desiredX = 0f;
                }
            }
            else if (data.CrossingOver)
            {
                //Committed to crossing through to the far side: keep going in the crossover direction until
                //well past the player, then resume kiting from the new side (and favor an attack there).
                desiredX = data.CrossOverDir * effectiveMaxSpeed * 1.15f;
                bool past = (data.CrossOverDir > 0 && npc.Center.X > player.Center.X + CrossOverExitTiles * TileSize)
                          || (data.CrossOverDir < 0 && npc.Center.X < player.Center.X - CrossOverExitTiles * TileSize);
                if (past)
                {
                    data.CrossingOver = false;
                    data.CrossOverCooldown = CrossOverCooldownTicks;
                    data.AttackCooldown = Math.Min(data.AttackCooldown, 15); //strike soon from the new side
                }
            }
            else if (absTargetDx <= activeKiteRange * TileSize)
            {
                //In kite range: stop advancing (don't back up), hold and attack. Occasionally commit to a cross.
                desiredX = 0f;
                if (absTargetDx <= CrossOverTriggerTiles * TileSize && data.CrossOverCooldown <= 0
                    && data.TailStab == GreatSerpentHead.TailStabState.None && Main.rand.NextBool(CrossOverTriggerRoll)
                    && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    data.CrossingOver = true;
                    data.CrossOverDir = data.Facing; //forward, through the player, to the far side
                    npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
                }
            }
            else
            {
                //Closing distance: scales up to activeFarBoostMax extra speed (much stronger below 50% HP).
                float extraTiles = MathHelper.Clamp(absTargetDx / TileSize - activeKiteRange, 0f, FarSpeedBoostRangeTiles);
                float boost = 1f + (extraTiles / FarSpeedBoostRangeTiles) * activeFarBoostMax;
                float closingSpeed = RunDownSpeed(npc, player, effectiveMaxSpeed * boost, maxSpeed);
                desiredX = data.Facing * closingSpeed;
            }

            int moveDir = data.Facing;
            if (desiredX != 0f)
            {
                moveDir = Math.Sign(desiredX);
            }

            //Tile columns/rows of the head's terrain box (the footprint BlockHeadAtTerrain collides with), not the hitbox.
            Vector2 terrainBox = HeadTerrainBoxTopLeft(npc.position, npc.width, npc.height);
            int feetTileY = (int)((npc.position.Y + npc.height) / TileSize);
            int centerTileX = (int)(npc.Center.X / TileSize);
            int leftTileX = (int)((terrainBox.X + 1f) / TileSize);
            int rightTileX = (int)((terrainBox.X + HeadTerrainWidth - 1f) / TileSize);
            int leadTileX = moveDir > 0 ? rightTileX : leftTileX;
            int headTileY = (int)(terrainBox.Y / TileSize);

            //Obstacle handling only matters when actually advancing. Check both 1 and 2 tiles ahead so a 50px-wide
            //head never hits a 1-2 tile step undetected.
            int obstacleHeight = 0;
            if (desiredX != 0f)
            {
                int obsNear = GetObstacleHeightAhead(centerTileX + moveDir, feetTileY, MaxClimbHeightTiles + 2);
                int obsFar = GetObstacleHeightAhead(centerTileX + moveDir * SmallStepTiles, feetTileY, MaxClimbHeightTiles + 2);
                obstacleHeight = Math.Max(obsNear, obsFar);
                if (obstacleHeight > SmallStepTiles)
                {
                    int obstacleHeightNext = GetObstacleHeightAhead(centerTileX + moveDir * (SmallStepTiles + 1), feetTileY, MaxClimbHeightTiles + 2);
                    if (obstacleHeightNext <= SmallStepTiles)
                    {
                        obstacleHeight = 0; //ignore lone 1-wide spikes
                    }
                }

                //Overhang lip check: after backing out from under a lip, the column directly ahead of the head's
                //leading edge has air at feetTileY but solid tiles up near headTileY. Detect that lip when we are
                //climbing toward a higher target so SnapHeadToGround does not pull us back down underneath it.
                bool aimingHigher = steerTarget.Y < npc.Center.Y - 2 * TileSize;
                if (obstacleHeight == 0 && aimingHigher)
                {
                    int aheadColumn = leadTileX + moveDir;
                    int lipRow = -1;
                    for (int row = feetTileY - 1; row >= headTileY - 1; row--)
                    {
                        if (IsSerpentBlockingTile(aheadColumn, row))
                        {
                            lipRow = row;
                            break;
                        }
                    }

                    if (lipRow >= 0)
                    {
                        int topSolidRow = lipRow;
                        int minScanRow = feetTileY - (MaxClimbHeightTiles + 2);
                        while (topSolidRow - 1 >= minScanRow && IsSerpentBlockingTile(aheadColumn, topSolidRow - 1))
                        {
                            topSolidRow--;
                        }

                        obstacleHeight = feetTileY - topSolidRow + 1;
                    }
                }
            }

            //Headroom across the full 50px head width, not just centerTileX: a 1-tile overhang sitting over only
            //the leading edge blocks TileCollision upward even while centerTileX has open sky above it.
            bool ceilingBlocked = false;
            for (int tileX = leftTileX; tileX <= rightTileX; tileX++)
            {
                if (IsSerpentBlockingTile(tileX, headTileY - 1))
                {
                    ceilingBlocked = true;
                    break;
                }
            }

            //Distinguish a climbable 1-4 tile overhang lip from a true cave roof: if shifting 1..4 tiles away from
            //the wall clears the ceiling above the full head width without hitting a wall behind us, we can back out
            //and climb around the lip instead of wedging underneath it.
            bool canClearOverhang = false;
            if (ceilingBlocked && desiredX != 0f)
            {
                int backDir = -moveDir;
                for (int shift = 1; shift <= 4; shift++)
                {
                    int trailEdgeX = backDir > 0 ? rightTileX + shift : leftTileX - shift;
                    bool backBlocked = false;
                    for (int row = headTileY; row < feetTileY; row++)
                    {
                        if (IsSerpentBlockingTile(trailEdgeX, row))
                        {
                            backBlocked = true;
                            break;
                        }
                    }

                    if (backBlocked)
                    {
                        break;
                    }

                    bool shiftedCeilingClear = true;
                    for (int tileX = leftTileX + backDir * shift; tileX <= rightTileX + backDir * shift; tileX++)
                    {
                        if (IsSerpentBlockingTile(tileX, headTileY - 1))
                        {
                            shiftedCeilingClear = false;
                            break;
                        }
                    }

                    if (shiftedCeilingClear)
                    {
                        canClearOverhang = true;
                        break;
                    }
                }
            }

            bool hasHeadroom = !ceilingBlocked;
            bool lipOverHead = desiredX != 0f && IsSerpentBlockingTile(leadTileX + moveDir, headTileY - 1);
            bool isSmallStep = desiredX != 0f && obstacleHeight >= 1 && obstacleHeight <= SmallStepTiles && hasHeadroom;

            if (hasPlanStep)
            {
                //Path-follow: steer the head straight at the planner's lookahead waypoint in 2D. Every path cell fits the
                //head box and is wall/floor-supported (it clings), so there's no ground-snap or climb reflex here -- those
                //snagged on every lump. Speed matches the far pursuit boost; a climb runs at PathClimbSpeedFactor of it.
                float playerDistanceTiles = Vector2.Distance(player.Center, npc.Center) / TileSize;
                float extraTiles = MathHelper.Clamp(playerDistanceTiles - activeKiteRange, 0f, FarSpeedBoostRangeTiles);
                float farBoost = 1f + (extraTiles / FarSpeedBoostRangeTiles) * activeFarBoostMax;
                float pathSpeed = RunDownSpeed(npc, player, effectiveMaxSpeed * farBoost, maxSpeed);
                if (stepKind == SmartSerpent4AI.StepKind.Climb)
                {
                    pathSpeed *= PathClimbSpeedFactor;
                }

                Vector2 toWaypoint = steerTarget - npc.Center;
                float waypointDistance = toWaypoint.Length();
                Vector2 desiredVelocity = Vector2.Zero;
                if (waypointDistance > 1f)
                {
                    float approachSpeed = Math.Min(pathSpeed, waypointDistance);
                    desiredVelocity = toWaypoint / waypointDistance * approachSpeed;
                }

                npc.velocity = Vector2.Lerp(npc.velocity, desiredVelocity, PathVelocityLerp);

                //Face the way it is actually travelling (the waypoint can be only a few tiles off, inside the deadzone).
                if (Math.Abs(npc.velocity.X) > 1f)
                {
                    data.Facing = Math.Sign(npc.velocity.X);
                    npc.direction = data.Facing;
                }

                data.ClimbBudget = ClimbBudgetTicks;
                data.LastAction = "path-" + stepKind.ToString().ToLowerInvariant();
            }
            else if (isSmallStep)
            {
                //Step smoothly up over 1-2 tile steps so BlockHeadAtTerrain never wedges horizontal motion.
                npc.velocity.X = MathHelper.Lerp(npc.velocity.X, desiredX, horizontalLerp);
                npc.velocity.Y = -ClimbRiseSpeed;
                data.LastAction = isLowHealth ? "pursue-enraged" : "pursue";
            }
            else if (obstacleHeight > SmallStepTiles && ceilingBlocked && canClearOverhang && data.ClimbBudget > 0)
            {
                //Pinned under a climbable overhang lip: slide back away from the wall while holding elevation until
                //the full head width clears the lip, then the normal climb branch rises straight past it.
                float backSpeed = -moveDir * effectiveMaxSpeed * 0.65f;
                npc.velocity.X = MathHelper.Lerp(npc.velocity.X, backSpeed, 0.25f);
                npc.velocity.Y = 0f;
                data.ClimbBudget--;
                data.LastAction = "climb-overhang";
            }
            else if (obstacleHeight > SmallStepTiles && obstacleHeight <= MaxClimbHeightTiles && hasHeadroom && data.ClimbBudget > 0)
            {
                //Climbing: rise while advancing. If an overhang lip sits right at our top-front corner, rise straight
                //up without pushing back underneath it until the head clears the lip's bottom row.
                float climbDesiredX = desiredX * 0.7f;
                if (lipOverHead)
                {
                    climbDesiredX = 0f;
                }

                npc.velocity.X = MathHelper.Lerp(npc.velocity.X, climbDesiredX, lipOverHead ? 0.25f : horizontalLerp);
                npc.velocity.Y = -ClimbRiseSpeed * (isLowHealth ? 1.25f : 1f);
                data.ClimbBudget--;
                data.LastAction = "climb";
            }
            else if (obstacleHeight > SmallStepTiles && steerTarget.Y < npc.Center.Y - 4 * TileSize
                     && hasHeadroom)
            {
                //Tall wall AND the target (the player, or a plan waypoint on the ledge) is up above it: climb
                //the wall face (hug it, rise), not just give up.
                float wallDesiredX = moveDir * 1.6f;
                if (lipOverHead)
                {
                    wallDesiredX = 0f;
                }

                npc.velocity.X = MathHelper.Lerp(npc.velocity.X, wallDesiredX, 0.12f);
                npc.velocity.Y = -WallClimbSpeed;
                bool wallStillAtHead = IsSerpentBlockingTile(leadTileX + moveDir, headTileY) || IsSerpentBlockingTile(leadTileX + moveDir, headTileY + 1);
                if (!wallStillAtHead && !lipOverHead)
                {
                    npc.velocity.X = moveDir * effectiveMaxSpeed; //cleared the lip -> move onto the ledge
                    npc.velocity.Y = -1.5f;
                }
                data.LastAction = "wallclimb";
            }
            else if (obstacleHeight > SmallStepTiles)
            {
                //Can't (or shouldn't) climb this: hold and fight from here. Never reverses.
                desiredX = 0f;
                npc.velocity.X = MathHelper.Lerp(npc.velocity.X, 0f, 0.1f);
                SnapHeadToGround(npc, GroundFollowLerp);
                data.LastAction = hasHeadroom ? "blocked-tall" : "blocked-ceiling";
            }
            else
            {
                npc.velocity.X = MathHelper.Lerp(npc.velocity.X, desiredX, horizontalLerp);
                SnapHeadToGround(npc, GroundFollowLerp);
                //Recharge the climb allowance whenever we're travelling normally on the flat.
                data.ClimbBudget = ClimbBudgetTicks;
                if (desiredX == 0f)
                {
                    data.LastAction = data.CrossingOver ? "cross" : "kite";
                }
                else
                {
                    data.LastAction = isLowHealth ? "pursue-enraged" : "pursue";
                }
            }

            //Head orientation: face travel direction, tilt with the slope, clamped level (never upside-down).
            float aimLookX = data.Facing;
            if (Math.Abs(npc.velocity.X) > 0.4f)
            {
                aimLookX = npc.velocity.X;
            }
            AimHead(npc, aimLookX, npc.velocity.Y);

            //Repeating slither sound -- only while actually moving near its current top speed (not on every twitch).
            if (Math.Abs(npc.velocity.X) >= maxSpeed * MoveSoundSpeedFraction)
            {
                if (data.MoveSoundTimer <= 0)
                {
                    Terraria.Audio.SoundEngine.PlaySound(SoundID.Item151 with { Volume = 0.35f, PitchVariance = 0.15f }, npc.Center);
                    data.MoveSoundTimer = MoveSoundIntervalTicks;
                }
                else
                {
                    data.MoveSoundTimer--;
                }
            }
            else
            {
                data.MoveSoundTimer = 0; //next time it reaches speed, the cue plays right away
            }

            //Idle flourish
            if (data.RippleCooldown <= 0 && data.RippleTimer <= 0)
            {
                data.RippleTimer = RippleDurationTicks;
                data.RippleCooldown = RippleIdleCooldownTicks;
            }
            if (data.RippleTimer > 0)
            {
                data.RippleTimer--;
            }

            float distanceToPlayer = Vector2.Distance(npc.Center, player.Center);
            float playerAbsDx = Math.Abs(player.Center.X - npc.Center.X);
            int activeChargeRoll = isLowHealth ? ChargeTriggerRoll / 2 : ChargeTriggerRoll;

            //Charge: from medium-far range when not mid-plan or crossing over. It's a flat horizontal ram, so only when the
            //player is roughly level and in sight -- a player up on a ledge got rammed into the cliff below them for the
            //whole 70-tick dash (log: charge frozen against the wall, x unchanged).
            bool chargeLaneOpen = Math.Abs(player.Center.Y - npc.Center.Y) <= ChargeMaxHeightDifferenceTiles * TileSize
                && Collision.CanHit(npc.position, npc.width, npc.height, player.position, player.width, player.height);
            if (!hasPlanStep && !data.CrossingOver && data.ChargeCooldown <= 0 && chargeLaneOpen
                && distanceToPlayer >= ChargeMinDistanceTiles * TileSize && Main.rand.NextBool(activeChargeRoll)
                && Main.netMode != NetmodeID.MultiplayerClient)
            {
                data.ChargeTelegraphTimer = ChargeTelegraphTicks;
                data.ChargeDirection = new Vector2(data.Facing, 0f);
                data.ChargeCooldown = isLowHealth ? (int)(ChargeCooldownTicks * 0.65f) : ChargeCooldownTicks;
                npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
            }

            //Tail attack: uses 50% of the body to curve toward the player so the tail can get in range.
            int activeTailRoll = isLowHealth ? Math.Max(8, TailStabTriggerRoll / 2) : TailStabTriggerRoll;
            //Gated on AttackCooldown too: it used to ignore it and fire ~25 ticks after every head attack, which made it
            //37% of all attack starts and chained long tail sequences straight onto other attacks.
            if (data.TailStab == GreatSerpentHead.TailStabState.None && data.Attack == GreatSerpentHead.AttackState.None
                && data.TailStabCooldown <= 0 && data.AttackCooldown <= 0 && Main.rand.NextBool(activeTailRoll)
                && Main.netMode != NetmodeID.MultiplayerClient)
            {
                NPC anchorSeg = FindTailAnchor(npc);
                NPC tail = FindTail(npc);
                Vector2 anchorPos = anchorSeg != null ? anchorSeg.Center : npc.Center;
                float distFromAnchor = Vector2.Distance(anchorPos, player.Center);
                bool hasHeadLOS = Collision.CanHit(npc.position, npc.width, npc.height, player.position, player.width, player.height);
                bool hasAnchorLOS = anchorSeg != null && Collision.CanHit(anchorSeg.position, anchorSeg.width, anchorSeg.height, player.position, player.width, player.height);

                bool inAnchorReach = !hasPlanStep && distFromAnchor <= TailStabReachTiles * TileSize
                    && playerAbsDx <= (TailStabReachTiles - 2f) * TileSize && (hasHeadLOS || hasAnchorLOS);

                bool straddleCase = false;
                if (tail != null)
                {
                    bool between = (player.Center.X - npc.Center.X) * (player.Center.X - tail.Center.X) < 0f;
                    straddleCase = between && (distFromAnchor <= TailStabReachTiles * TileSize || Vector2.Distance(tail.Center, player.Center) <= TailStabReachTiles * TileSize);
                }

                if (inAnchorReach || straddleCase)
                {
                    StartTailStab(npc, data, player);
                    return;
                }
            }

            TryStartAttack(npc, data, player, distanceToPlayer);
        }

        ///<summary>Shortest-path angle lerp (handles the +/-2pi wrap so the head never spins the long way round).
        ///Proportional to the remaining gap -- fine for cosmetic settling, but NOT for chain joints (see
        ///RotateTowardsAngle): a lerp can still whip an arbitrarily large angle in one tick if the gap is big.</summary>
        static float LerpAngle(float from, float to, float t)
        {
            float delta = MathHelper.WrapAngle(to - from);
            return from + delta * t;
        }

        ///<summary>Turns `from` toward `to` by AT MOST `maxDelta` radians this tick, full stop -- a fixed max
        ///angular speed regardless of how large the mismatch is. This (not LerpAngle) is the correct primitive
        ///for a physical joint: a real hose/neck can't instantly whip around just because its target moved far,
        ///it has to visibly catch up over multiple ticks.</summary>
        static float RotateTowardsAngle(float from, float to, float maxDelta)
        {
            float delta = MathHelper.WrapAngle(to - from);
            delta = MathHelper.Clamp(delta, -maxDelta, maxDelta);
            return from + delta;
        }

        ///<summary>Inverse of the `heading.ToRotation() + 1.57f` convention used throughout this file: given a
        ///rotation, returns the unit "forward" direction it represents.</summary>
        static Vector2 DirectionFromRotation(float rotation)
        {
            float a = rotation - 1.57f;
            return new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
        }

        //The head sprite must never tilt past this from horizontal, or it renders upside-down (the reported bug).
        const float MaxHeadTilt = 0.5f; //radians (~29 deg)

        ///<summary>
        ///Orient the head: face `lookX` horizontally (spriteDirection) and tilt toward `lookY`, but CLAMP the
        ///tilt so the head stays near level and can never flip upside-down. Used for both movement and attacks --
        ///attack projectiles still aim freely at the player, but the head sprite only tilts a little.
        ///<para/>
        ///Turn rate is ALWAYS JointMaxTurnRadians, no per-state exceptions (there used to be a per-caller `ease` lerp
        ///fraction here; that let the head snap its facing far faster than the neck behind it could keep up during fast
        ///states like lunges/charges, which is exactly the "head moves independently of the body" bug).
        ///</summary>
        static void AimHead(NPC npc, float lookX, float lookY)
        {
            int face = Math.Abs(lookX) > 0.05f ? (lookX >= 0f ? 1 : -1) : (npc.spriteDirection == 1 ? -1 : 1);
            float xMag = Math.Max(Math.Abs(lookX), 1f);
            float maxRise = xMag * (float)Math.Tan(MaxHeadTilt);
            float cy = MathHelper.Clamp(lookY, -maxRise, maxRise);
            Vector2 heading = new Vector2(face * xMag, cy);
            float targetRotation = heading.ToRotation() + 1.57f;

            //Turning around: swing the snout UP over the top (rotation 0 = pointing straight up), never the shortest way,
            //which for a level head is a coin flip and half the time sweeps it down through the ground. forwardX is the
            //snout's current horizontal direction (HeadForward.X = sin(rotation)).
            float forwardX = (float)Math.Sin(npc.rotation);
            bool turningAround = forwardX * face < 0f;
            if (turningAround)
            {
                float overTheTopStep = JointMaxTurnRadians;
                if (forwardX > 0f)
                {
                    overTheTopStep = -JointMaxTurnRadians; //facing right: decreasing rotation lifts the snout toward up
                }

                npc.rotation += overTheTopStep;
            }
            else
            {
                npc.rotation = RotateTowardsAngle(npc.rotation, targetRotation, JointMaxTurnRadians);
            }

            //Mirror from where the snout actually points, not the requested facing, so the flip lands at the top of
            //the swing (head vertical, flip invisible) instead of snapping the sprite the instant facing changes.
            MirrorHeadToSnout(npc);
        }

        ///<summary>Sets the head's spriteDirection from where its snout points (HeadForward.X = sin(rotation)).
        ///Worm-head convention: snout pointing right -> spriteDirection -1. Exactly vertical keeps the current mirror.</summary>
        static void MirrorHeadToSnout(NPC npc)
        {
            float snoutX = (float)Math.Sin(npc.rotation);
            if (snoutX > 0.001f)
            {
                npc.spriteDirection = -1;
            }
            else if (snoutX < -0.001f)
            {
                npc.spriteDirection = 1;
            }
        }

        //Support the complete collision footprint, not only its center. Otherwise clearing a step
        //switches to the lower floor too early and alternates climb-up with a downward correction.
        //Columns come from the head's terrain box (HeadTerrainWidth), the same footprint BlockHeadAtTerrain collides with.
        static void SnapHeadToGround(NPC npc, float lerp)
        {
            Vector2 terrainBox = HeadTerrainBoxTopLeft(npc.position, npc.width, npc.height);
            int leftColumn = (int)((terrainBox.X + 1f) / TileSize);
            int rightColumn = (int)((terrainBox.X + HeadTerrainWidth - 1f) / TileSize);
            int feetRow = (int)((npc.position.Y + npc.height) / TileSize);
            int startRow = feetRow - GroundSnapToleranceTiles;
            int searchRows = FarGroundSearchTiles + GroundSnapToleranceTiles;
            int supportRow = SerpentChain.FindHeadSupportSurface(leftColumn, rightColumn, startRow, searchRows, HeadSupportProbe);
            if (supportRow < 0)
            {
                npc.velocity.Y = 0f;
                return;
            }

            //Look ahead of the leading edge: a 1-2 tile step up within RideLookAheadTiles becomes the target now, so the
            //head starts rising before it reaches the step. Taller rises (walls) are left to the climb branches.
            if (Math.Abs(npc.velocity.X) > RideMinLookAheadSpeed)
            {
                int aheadLeftColumn = rightColumn + 1;
                int aheadRightColumn = rightColumn + RideLookAheadTiles;
                if (npc.velocity.X < 0f)
                {
                    aheadLeftColumn = leftColumn - RideLookAheadTiles;
                    aheadRightColumn = leftColumn - 1;
                }

                int aheadRow = SerpentChain.FindHeadSupportSurface(aheadLeftColumn, aheadRightColumn, startRow, GroundSnapToleranceTiles * 2, HeadSupportProbe);
                int riseTiles = supportRow - aheadRow;
                bool smallStepAhead = aheadRow >= 0 && riseTiles >= 1 && riseTiles <= SmallStepTiles;
                if (smallStepAhead)
                {
                    supportRow = aheadRow;
                }
            }

            float targetTop = supportRow * TileSize - npc.height;
            float heightGap = targetTop - npc.position.Y;

            //Small gap while cruising (not landing from a lunge/fall): ease. Speed is proportional to the gap and
            //velocity.Y eases toward it (near critically damped, settles a 1-tile step in ~30 ticks, <1px overshoot).
            //A caller asking for a slower settle (passive rest) keeps its own lerp.
            bool smallGap = Math.Abs(heightGap) <= (SmallStepTiles + 1) * TileSize;
            bool cruising = npc.velocity.Y >= -ClimbRiseSpeed - 0.5f && npc.velocity.Y <= MaxFallbackDescendSpeed + 0.5f;
            if (smallGap && cruising)
            {
                float rideLerp = Math.Min(lerp, RideHeightLerp);
                float easedSpeed = MathHelper.Clamp(heightGap * rideLerp, -ClimbRiseSpeed, MaxFallbackDescendSpeed);
                npc.velocity.Y = MathHelper.Lerp(npc.velocity.Y, easedSpeed, RideVelocityEase);
                return;
            }

            float verticalCorrection = heightGap * lerp;
            npc.velocity.Y = MathHelper.Clamp(verticalCorrection, -ClimbRiseSpeed, MaxFallbackDescendSpeed);
        }
        //-- AcidBody --

        ///<summary>Below 50% HP: cycle 10s of acid-trailing on / 10s off. Body segments read AcidBodyTimer.</summary>
        static void UpdateAcidBody(NPC npc, GreatSerpentHead data)
        {
            //Keep the authored escape and punish windows clear. Existing pools expire normally;
            //the body cannot start a fresh acid cycle until the abyssal sequence has finished.
            if (data.IsAbyssalAttack)
            {
                return;
            }

            if (npc.life > npc.lifeMax / 2)
            {
                return;
            }
            if (data.AcidBodyTimer > 0)
            {
                data.AcidBodyTimer--;
                if (data.AcidBodyTimer == 0)
                {
                    data.AcidBodyCooldown = AcidBodyCooldownTicks;
                }
            }
            else if (data.AcidBodyCooldown > 0)
            {
                data.AcidBodyCooldown--;
            }
            else
            {
                data.AcidBodyTimer = AcidBodyActiveTicks;
                npc.netUpdate = true;
            }
        }

        ///<summary>Body segments while AcidBody is active: purple dust (throttled -- see AcidBodyDustSkipChance),
        ///and drop a 6s AcidPool on the ground tile under the segment each time it slides onto a new column
        ///AND no pool already covers that spot. localAI[1] remembers the last column this segment dropped on
        ///(localAI[0] is the AIWorm sync counter -- don't touch it).</summary>
        static void ApplyAcidBodyTrail(NPC npc)
        {
            if (!Main.dedServ && Main.rand.NextBool(AcidBodyDustSkipChance))
            {
                int dust = Dust.NewDust(npc.position, npc.width, npc.height, DustID.AncientLight, 0f, -0.5f, 150, Color.Purple, 1.0f);
                Main.dust[dust].noGravity = true;
                //AncientLight dust lights up its surroundings on its own (cyan, scaled by dust size). The head is the only part
                //that should glow, so the body's acid trail is kept as particles only.
                Main.dust[dust].noLight = true;
                Main.dust[dust].noLightEmittence = true;
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            int centerTileX = (int)(npc.Center.X / TileSize);
            if (centerTileX == (int)npc.localAI[1])
            {
                return;
            }

            //Only drop on ground the segment is actually slithering on (surface within 2 tiles of its bottom)
            int bottomTileY = (int)((npc.position.Y + npc.height) / TileSize);
            int groundTileY = FindGroundSurfaceTileY(centerTileX, bottomTileY - 1, 3);
            if (groundTileY < 0)
            {
                return;
            }

            npc.localAI[1] = centerTileX;

            Vector2 poolCenter = new Vector2(centerTileX * TileSize + TileSize / 2f, groundTileY * TileSize - AcidPool.PoolHeight / 2f + AcidPoolGroundOffset);
            if (AcidPoolExistsNear(poolCenter))
            {
                return; //ground here is already covered -- don't stack another pool (and another dust source) on top
            }
            Projectile.NewProjectile(npc.GetSource_FromAI(), poolCenter, Vector2.Zero, ModContent.ProjectileType<AcidPool>(), AcidBodyPoolDamage, 0f, Main.myPlayer, AcidBodyPoolLifetime);
        }

        ///<summary>True if a live AcidPool projectile already sits within AcidPoolDedupRadiusTiles of `center` --
        ///the 48-segment body slithers over nearly the same ground, so without this every segment independently
        ///re-dropped an overlapping pool (the reported "ground already has acid but it keeps reapplying" bug,
        ///and a real chunk of the lag: every live pool also spawns its own dust every tick).</summary>
        static bool AcidPoolExistsNear(Vector2 center)
        {
            int poolType = ModContent.ProjectileType<AcidPool>();
            float radius = AcidPoolDedupRadiusTiles * TileSize;
            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile p = Main.projectile[i];
                if (p.active && p.type == poolType && Vector2.DistanceSquared(p.Center, center) <= radius * radius)
                {
                    return true;
                }
            }
            return false;
        }

        //-- TailStab: above-ground tail strike using 50% of the body, two modes (OverheadC / LowArch) --
        //The head holds on the ground (HoldGround) while the rear 50% of the body (24 body segments + tail)
        //curves from the grounded anchor to the driven tail tip. Coil -> Aim -> Stab -> (Recover -> Aim)* -> Retract.

        //Pacing: a full 3-sting combo used to hold the head still for ~690 ticks (11.5s) around 3 x 18-tick strikes; now ~464.
        const int TailStabCoilTicks = 80;      //rise into one stable arch (was 120)
        const int TailStabAimTicks = 66;       //first sting: 36 ticks tracking/perching, then 30 ticks locked & vibrating before launch
        const int TailStabFollowUpAimTicks = 48; //later stings: 18 ticks tracking + the same 30-tick lock (the tail is already up)
        const int TailStabLockTicks = 30;
        const int TailStabStabTicks = 18;      //fast, decisive thrust through the target
        const int TailStabLiveTicks = 15;      //three harmless acceleration ticks, then the blade's arrival
        const int TailStabRecoverTicks = 36;   //return to the perch between stings (was 66)
        const int TailStabRetractTicks = 60;   //lower back to the original tail position (was 120)
        const float TailStabRetractLerp = 0.09f; //faster tip lerp while lowering so the shorter retract still lands (~99.6% in 60t)
        const int TailStabEndAttackGapTicks = 30; //after the tail lowers, the next head attack may follow this soon (+0-20 random)
        const int TailStabMaxCombo = 3;
        //Frequency: playtest log had it at 15% of attack starts (19 of 123, ~1 per 21s) against 60 bites; was 240t / 1-in-25.
        const int TailStabCooldownTicks = 180;
        const int TailStabTriggerRoll = 14;
        const int TailStabDamage = 45;
        //Max anchor-to-target distance. Scales with the rear section's length: 32 tiles (512px) was proven for 24 links
        //(~621px of chain, 592px could not reach, so ~82% of the chain). 34 links make ~811px of chain -> ~665px; 40 tiles
        //(640px) keeps a margin under that.
        const float TailStabReachTiles = 40f;
        const float TailStabOverheadHeight = 175f; //C perch height above the head/player
        const float TailStabCoilLerp = 0.055f;
        const float TailStabStrikeLerp = 0.72f;    //fast snap extension during Stabbing so the tip drives through the player
        const float TailStabSettleSpeed = 6f;     //maximum driven-target movement during raise/recovery/lowering
        const float TailStabStrikeSpeed = 48f;
        const float TailStabOvershootPixels = 48f; //drive 3 tiles past the locked player center so stabs never stop short
        const float TailStabLowRise = 72f;     //lower poised tip when the player is alongside the rear half

        const int TailWhipCoilTicks = 80;      //snappier low coil behind the head for the anti-air sweep
        const int TailWhipAimTicks = 50;       //20t tracking + 30t locked vibration before whip launch
        const int TailWhipStabTicks = 22;      //wide 160-degree overhead lash
        const int TailWhipLiveTicks = 19;
        const int TailFeintCoilTicks = 36;     //short coil when chained directly off a Feint Lunge
        const int TailFeintAimTicks = 42;      //12t tracking + 30t locked vibration
        const float TailAimMaxBendRadians = 1.1f;    //~63 deg: how far the needle may cock off the piece ahead to point at the target
        const float TailAimTurnRadians = 0.22f;      //per-tick needle turn while rising/aiming (~13 deg)
        const float TailAimStrikeTurnRadians = 0.5f; //per-tick needle turn during the thrust

        //Lunge -> tail follow-up: when a Bite/Pounce lunge ends, the server may chain straight into a single fast
        //tail stab (the Feint's short coil) instead of the bite recovery. Rolled once per lunge.
        const float LungeTailFollowUpChance = 0.3f;
        const float LowHealthLungeTailFollowUpChance = 0.45f;

        static void StartTailStab(NPC npc, GreatSerpentHead data, Player player, bool singleFeint = false)
        {
            NPC tail = FindTail(npc);
            NPC anchorSeg = FindTailAnchor(npc);

            //A straddled player may be close to the tail but outside the section's actual reach from
            //its anchor. Reject that start rather than clamping the warning and stinging an empty spot.
            if (tail == null || anchorSeg == null || Vector2.Distance(anchorSeg.Center, player.Center) > TailStabReachTiles * TileSize + 1f)
            {
                return;
            }

            data.TailStabAnchor = anchorSeg.Center;

            //A player alongside the rear section gets a lower perch; an airborne or close player can draw the
            //sweeping TailWhip anti-air lash (except on a single-stab Feint follow-up).
            bool straddles = (player.Center.X - npc.Center.X) * (player.Center.X - tail.Center.X) < 0f;
            bool cRoom = HasOverheadClearance(npc, (int)(TailStabOverheadHeight / TileSize) + 2);
            bool playerAbove = player.Center.Y < npc.Center.Y - 40f;
            float distToPlayer = Vector2.Distance(npc.Center, player.Center);
            bool useWhip = false;
            if (!singleFeint && cRoom)
            {
                if (playerAbove && Main.rand.NextFloat() < 0.65f)
                {
                    useWhip = true;
                }
                else if (distToPlayer <= 22f * TileSize && Main.rand.NextFloat() < 0.4f)
                {
                    useWhip = true;
                }
            }

            if (useWhip)
            {
                data.TailStabMode = GreatSerpentHead.TailStabKind.TailWhip;
            }
            else if (straddles || !cRoom)
            {
                data.TailStabMode = GreatSerpentHead.TailStabKind.LowArch;
            }
            else
            {
                data.TailStabMode = GreatSerpentHead.TailStabKind.OverheadC;
            }

            data.TailStab = GreatSerpentHead.TailStabState.Coiling;
            if (singleFeint || data.TailStabMode == GreatSerpentHead.TailStabKind.TailWhip)
            {
                data.TailStabCombo = TailStabMaxCombo - 1; //Feint follow-up and TailWhip are single strikes, not a 3x poke
            }
            else
            {
                data.TailStabCombo = 0;
            }

            data.TailStabTimer = TailStabCoilDuration(data);

            data.TailStabDamaging = false;
            data.RippleTimer = 0;
            Vector2 tailForward = DirectionFromRotation(tail.rotation);
            data.TailStabTip = tail.Center - tailForward * (tail.height * 0.5f - 2f);
            data.TailStabTarget = player.Center;
            data.TailStabRestOffset = data.TailStabTip - data.TailStabAnchor;
            Vector2 perch = TailStabPerch(npc, data, player);
            data.TailStabPerchOffset = perch - data.TailStabAnchor;
            npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
        }

        ///<summary>How long this tail attack's Coiling phase lasts: TailWhip and the single Feint follow-up (both start at
        ///the last combo index) coil faster than the full stab. The arch-raise envelope in PoseTailStabArc divides by this
        ///same number; dividing by the full 120-tick coil instead made those shorter coils start with the arch already
        ///33% (whip) / 70% (feint) raised, a visible pop.</summary>
        static int TailStabCoilDuration(GreatSerpentHead data)
        {
            if (data.TailStabMode == GreatSerpentHead.TailStabKind.TailWhip)
            {
                return TailWhipCoilTicks;
            }

            if (data.TailStabCombo == TailStabMaxCombo - 1)
            {
                return TailFeintCoilTicks;
            }

            return TailStabCoilTicks;
        }

        ///<summary>True if there's `tiles` of open (non-solid) space straight above the head -- room for the C.</summary>
        static bool HasOverheadClearance(NPC npc, int tiles)
        {
            int tx = (int)(npc.Center.X / TileSize);
            int topTileY = (int)(npc.position.Y / TileSize);
            for (int i = 1; i <= tiles; i++)
            {
                if (IsSolidTile(tx, topTileY - i))
                {
                    return false;
                }
            }
            return true;
        }

        ///<summary>The "cocked/perched" tip position the tail rises to during Coiling/Aiming/Recover.</summary>
        static Vector2 TailStabPerch(NPC head, GreatSerpentHead data, Player player)
        {
            Vector2 anchor = data.TailStabAnchor == Vector2.Zero ? head.Center : data.TailStabAnchor;
            float dirToPlayer = player.Center.X >= anchor.X ? 1f : -1f;

            if (data.TailStabMode == GreatSerpentHead.TailStabKind.TailWhip)
            {
                //Coil low behind the anchor away from the player so the upward-forward whip sweeps a wide 160-degree arc.
                return anchor + new Vector2(-dirToPlayer * 110f, -45f);
            }

            if (data.TailStabMode == GreatSerpentHead.TailStabKind.OverheadC)
            {
                //Poise the tail high above the strike zone, curving 50% of the body toward the player and cocked
                //slightly back from the player's X so the downward/forward stab drives straight through them.
                float targetOffsetX = MathHelper.Clamp(player.Center.X - anchor.X - dirToPlayer * 75f, -260f, 260f);
                float highestRefY = Math.Min(head.Center.Y, Math.Min(anchor.Y, player.Center.Y));
                return new Vector2(anchor.X + targetOffsetX, highestRefY - TailStabOverheadHeight);
            }

            //The low-clearance variant uses the same poised arch, closer to the strike lane. Cocking
            //110px away made a distant horizontal sting spend its entire live window just crossing back.
            float horizontalOffset = MathHelper.Clamp(player.Center.X - anchor.X - dirToPlayer * 75f, -260f, 260f);
            return anchor + new Vector2(horizontalOffset, -TailStabLowRise);
        }

        static void UpdateTailStab(NPC npc, GreatSerpentHead data, Player player)
        {
            GreatSerpentHead.TailStabState previousState = data.TailStab;
            bool authoritative = Main.netMode != NetmodeID.MultiplayerClient;
            data.TailStabTimer--;
            data.TailStabDamaging = false;

            NPC anchorSegment = FindTailAnchor(npc);
            if (anchorSegment != null)
            {
                data.TailStabAnchor = anchorSegment.Center;
            }

            Vector2 anchor = data.TailStabAnchor;
            Vector2 perch = anchor + data.TailStabPerchOffset;
            Vector2 tipTarget = perch;

            //Tells belong on the needle the player can see. TailStabTip is only the driven target the arch chases;
            //the posed chain lags it (turn limits, terrain), so tells placed there drifted onto a body piece.
            Vector2 bladeTip = TailBladeTip(npc, data);
            float tipLerp = TailStabCoilLerp;
            float tipSpeed = TailStabSettleSpeed;

            bool cancellable = data.TailStab == GreatSerpentHead.TailStabState.Coiling
                || data.TailStab == GreatSerpentHead.TailStabState.Aiming
                || data.TailStab == GreatSerpentHead.TailStabState.Recover;
            float distanceToPlayer = Vector2.Distance(anchor, player.Center);
            if (authoritative && cancellable && distanceToPlayer > (TailStabReachTiles + 1f) * TileSize)
            {
                //Cancelled mid-coil, the arch is only partly raised: start the lower from that same height (the retract
                //envelope is remaining/RetractTicks) instead of snapping it to full height and lowering from there.
                int retractTicks = TailStabRetractTicks;
                if (data.TailStab == GreatSerpentHead.TailStabState.Coiling)
                {
                    float raiseProgress = 1f - data.TailStabTimer / (float)TailStabCoilDuration(data);
                    retractTicks = Math.Max(1, (int)Math.Ceiling(TailStabRetractTicks * raiseProgress));
                }

                data.TailStab = GreatSerpentHead.TailStabState.Retracting;
                data.TailStabTimer = retractTicks;
            }

            switch (data.TailStab)
            {
                case GreatSerpentHead.TailStabState.Coiling:
                {
                    //Keep the perch and target fresh during the 2s coil so the tail rises into position for
                    //where the player actually is, not where they stood when the attack started.
                    if (authoritative)
                    {
                        Vector2 desiredPerchOffset = TailStabPerch(npc, data, player) - anchor;
                        data.TailStabPerchOffset = Vector2.Lerp(data.TailStabPerchOffset, desiredPerchOffset, 0.08f);
                        Vector2 desiredTarget = Vector2.Lerp(data.TailStabTarget, player.Center, 0.15f);
                        Vector2 fromAnchor = desiredTarget - anchor;
                        float maxTargetReach = TailStabReachTiles * TileSize;
                        if (fromAnchor.Length() > maxTargetReach)
                        {
                            desiredTarget = anchor + Vector2.Normalize(fromAnchor) * maxTargetReach;
                        }

                        data.TailStabTarget = desiredTarget;
                        if (data.TailStabTimer % 10 == 0)
                        {
                            npc.netUpdate = true;
                        }
                    }

                    if (!Main.dedServ && data.TailStabTimer % 3 == 0)
                    {
                        int coilDust = Dust.NewDust(bladeTip - new Vector2(8f, 8f), 16, 16, DustID.AncientLight, 0f, -1.5f, 60, Color.Purple, 1.25f);
                        Main.dust[coilDust].noGravity = true;
                    }

                    if (data.TailStabTimer <= 0)
                    {
                        data.TailStab = GreatSerpentHead.TailStabState.Aiming;
                        if (data.TailStabMode == GreatSerpentHead.TailStabKind.TailWhip)
                        {
                            data.TailStabTimer = TailWhipAimTicks;
                        }
                        else if (data.TailStabCombo == TailStabMaxCombo - 1)
                        {
                            data.TailStabTimer = TailFeintAimTicks;
                        }
                        else
                        {
                            data.TailStabTimer = TailStabAimTicks;
                        }
                        if (authoritative)
                        {
                            data.TailStabTarget = player.Center;
                        }
                    }

                    break;
                }

                case GreatSerpentHead.TailStabState.Aiming:
                {
                    //Only the server tracks the player. Both target and perch adjust smoothly before lock so each
                    //stab in the combo aims cleanly at the player's current position; the final 30 ticks lock both
                    //while the tail vibrates before launch.
                    if (authoritative && data.TailStabTimer >= TailStabLockTicks)
                    {
                        Vector2 desiredPerchOffset = TailStabPerch(npc, data, player) - anchor;
                        data.TailStabPerchOffset = Vector2.Lerp(data.TailStabPerchOffset, desiredPerchOffset, 0.15f);
                        perch = anchor + data.TailStabPerchOffset;
                        tipTarget = perch;

                        float trackLerp = data.TailStabTimer == TailStabLockTicks ? 1f : 0.45f;
                        Vector2 desiredTarget = Vector2.Lerp(data.TailStabTarget, player.Center, trackLerp);
                        Vector2 fromAnchor = desiredTarget - anchor;
                        float maxTargetReach = TailStabReachTiles * TileSize;
                        if (fromAnchor.Length() > maxTargetReach)
                        {
                            desiredTarget = anchor + Vector2.Normalize(fromAnchor) * maxTargetReach;
                        }

                        data.TailStabTarget = desiredTarget;
                        if (data.TailStabTimer % 6 == 0)
                        {
                            npc.netUpdate = true;
                        }
                    }

                    if (!Main.dedServ && data.TailStabCombo == 0 && data.TailStabTimer == TailStabLockTicks + 12)
                    {
                        Terraria.Audio.SoundEngine.PlaySound(SoundID.Item151 with { Volume = 0.65f, Pitch = 0.3f }, bladeTip);
                    }

                    if (!Main.dedServ && data.TailStabTimer % 3 == 0)
                    {
                        Vector2 dustPosition = data.TailStabTarget + new Vector2(Main.rand.NextFloat(-20f, 20f), -Main.rand.NextFloat(16f, 54f));
                        int targetDust = Dust.NewDust(dustPosition, 6, 6, DustID.AncientLight, 0f, 2f, 60, Color.Purple, 1.2f);
                        Main.dust[targetDust].noGravity = true;

                        int tipDust = Dust.NewDust(bladeTip - new Vector2(6f, 6f), 12, 12, DustID.Venom, 0f, -1f, 60, default, 1.15f);
                        Main.dust[tipDust].noGravity = true;
                    }

                    if (data.TailStabTimer == TailStabLockTicks)
                    {
                        tsorcRevampAIs.SpawnTelegraphFlash(npc, Color.Purple, bladeTip);
                        tsorcRevampAIs.SpawnTelegraphFlash(npc, Color.Purple, data.TailStabTarget);
                        if (authoritative)
                        {
                            npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
                        }
                    }

                    if (data.TailStabTimer <= 0)
                    {
                        data.TailStab = GreatSerpentHead.TailStabState.Stabbing;
                        data.TailStabTimer = data.TailStabMode == GreatSerpentHead.TailStabKind.TailWhip ? TailWhipStabTicks : TailStabStabTicks;
                        if (!Main.dedServ)
                        {
                            Terraria.Audio.SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.85f, Pitch = -0.25f }, bladeTip);
                        }
                    }

                    break;
                }

                case GreatSerpentHead.TailStabState.Stabbing:
                {
                    if (data.TailStabMode == GreatSerpentHead.TailStabKind.TailWhip)
                    {
                        //Sweep a 160-degree overhead lash from low-behind across the air in front of the serpent,
                        //flinging short-range venom droplets along the arc while only the tail blade deals melee damage.
                        float sweepProgress = MathHelper.Clamp(1f - data.TailStabTimer / (float)TailWhipStabTicks, 0f, 1f);
                        float sweepDir = data.TailStabTarget.X >= anchor.X ? 1f : -1f;
                        float startAngle = sweepDir > 0f ? -MathHelper.Pi * 0.92f : -MathHelper.Pi * 0.08f;
                        float endAngle = sweepDir > 0f ? -MathHelper.Pi * 0.05f : -MathHelper.Pi * 0.95f;
                        float sweepAngle = MathHelper.Lerp(startAngle, endAngle, sweepProgress);
                        float sweepRadius = MathHelper.Clamp(Vector2.Distance(anchor, data.TailStabTarget) + 48f, 180f, 360f);
                        tipTarget = anchor + new Vector2((float)Math.Cos(sweepAngle), (float)Math.Sin(sweepAngle)) * sweepRadius;
                        tipLerp = TailStabStrikeLerp;
                        tipSpeed = TailStabStrikeSpeed;
                        data.TailStabDamaging = data.TailStabTimer > 0 && data.TailStabTimer <= TailWhipLiveTicks;

                        if (authoritative && (data.TailStabTimer == 16 || data.TailStabTimer == 12 || data.TailStabTimer == 8 || data.TailStabTimer == 4))
                        {
                            Vector2 outward = new Vector2((float)Math.Cos(sweepAngle), (float)Math.Sin(sweepAngle));
                            Vector2 dropVel = outward * 9f + new Vector2(sweepDir * 2.5f, -2f);
                            Projectile.NewProjectile(npc.GetSource_FromAI(), bladeTip, dropVel, ModContent.ProjectileType<VenomSpit>(), ExpertDamage.Projectile(SpitExpertDamage), 1f, Main.myPlayer, 0.28f);
                        }
                    }
                    else
                    {
                        Vector2 strikeDirection = data.TailStabTarget - perch;
                        if (strikeDirection.LengthSquared() <= 1f)
                        {
                            strikeDirection = data.TailStabTarget - anchor;
                        }
                        if (strikeDirection.LengthSquared() > 1f)
                        {
                            strikeDirection.Normalize();
                        }

                        tipTarget = data.TailStabTarget + strikeDirection * TailStabOvershootPixels;
                        Vector2 tipFromAnchor = tipTarget - anchor;
                        float maxStrikeReach = TailStabReachTiles * TileSize;
                        if (tipFromAnchor.Length() > maxStrikeReach)
                        {
                            tipTarget = anchor + Vector2.Normalize(tipFromAnchor) * maxStrikeReach;
                        }

                        tipLerp = TailStabStrikeLerp;
                        tipSpeed = TailStabStrikeSpeed;
                        data.TailStabDamaging = data.TailStabTimer > 0 && data.TailStabTimer <= TailStabLiveTicks;
                    }

                    if (data.TailStabTimer <= 0)
                    {
                        data.TailStab = GreatSerpentHead.TailStabState.Recover;
                        data.TailStabTimer = TailStabRecoverTicks;
                        data.TailStabDamaging = false;
                    }

                    break;
                }

                case GreatSerpentHead.TailStabState.Recover:
                {
                    //If another stab follows, begin repositioning the perch and tracking the player during recovery
                    //so the blade is already lining up on the new position when Aiming starts.
                    if (authoritative && data.TailStabCombo + 1 < TailStabMaxCombo)
                    {
                        Vector2 desiredPerchOffset = TailStabPerch(npc, data, player) - anchor;
                        data.TailStabPerchOffset = Vector2.Lerp(data.TailStabPerchOffset, desiredPerchOffset, 0.08f);
                        perch = anchor + data.TailStabPerchOffset;
                        tipTarget = perch;

                        Vector2 desiredTarget = Vector2.Lerp(data.TailStabTarget, player.Center, 0.15f);
                        Vector2 fromAnchor = desiredTarget - anchor;
                        float maxTargetReach = TailStabReachTiles * TileSize;
                        if (fromAnchor.Length() > maxTargetReach)
                        {
                            desiredTarget = anchor + Vector2.Normalize(fromAnchor) * maxTargetReach;
                        }

                        data.TailStabTarget = desiredTarget;
                        if (data.TailStabTimer % 10 == 0)
                        {
                            npc.netUpdate = true;
                        }
                    }

                    if (data.TailStabTimer <= 0)
                    {
                        data.TailStabCombo++;
                        if (data.TailStabCombo < TailStabMaxCombo)
                        {
                            data.TailStab = GreatSerpentHead.TailStabState.Aiming;
                            data.TailStabTimer = TailStabFollowUpAimTicks;
                            if (authoritative)
                            {
                                data.TailStabTarget = player.Center;
                            }
                        }
                        else
                        {
                            data.TailStab = GreatSerpentHead.TailStabState.Retracting;
                            data.TailStabTimer = TailStabRetractTicks;
                        }
                    }

                    break;
                }

                case GreatSerpentHead.TailStabState.Retracting:
                {
                    tipTarget = anchor + data.TailStabRestOffset;
                    tipLerp = TailStabRetractLerp;
                    if (data.TailStabTimer <= 0)
                    {
                        data.TailStab = GreatSerpentHead.TailStabState.None;
                        data.TailStabCooldown = TailStabCooldownTicks;
                        if (npc.life <= npc.lifeMax / 2)
                        {
                            data.TailStabCooldown = (int)(TailStabCooldownTicks * 0.65f);
                        }

                        //The tail stab shares the head attacks' cooldown (it can't start while AttackCooldown runs), so
                        //set a short one here: the next head attack follows promptly instead of after a full gap.
                        if (authoritative)
                        {
                            data.AttackCooldown = TailStabEndAttackGapTicks + Main.rand.Next(21);
                        }
                    }

                    break;
                }
            }

            Vector2 tipDelta = (tipTarget - data.TailStabTip) * tipLerp;
            float tipDistance = tipDelta.Length();
            if (tipDistance > tipSpeed)
            {
                tipDelta *= tipSpeed / tipDistance;
            }

            data.TailStabTip += tipDelta;
            if (authoritative && data.TailStab != previousState)
            {
                npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
            }
        }

        //Pose after the anchor NPC updates. The pure solver below uses the sprites' overlapping end
        //sockets, not average center spacing, so the 98px tail stays connected while it changes angle.
        static void PoseTailStabArc(NPC head, GreatSerpentHead data)
        {
            int tailType = ModContent.NPCType<GreatSerpentTail>();
            int attackStart = GreatSerpentHead.BodySegmentCount - GreatSerpentHead.TailAttackSegmentCount;
            NPC anchorSegment = null;
            System.Collections.Generic.List<NPC> rear = new System.Collections.Generic.List<NPC>();

            NPC current = head;
            for (int hops = 0; hops < GreatSerpentHead.TotalSegmentCount + 2; hops++)
            {
                int nextIndex = (int)current.ai[0];
                if (nextIndex <= 0 || nextIndex >= Main.npc.Length)
                {
                    break;
                }

                NPC next = Main.npc[nextIndex];
                if (!next.active)
                {
                    break;
                }

                current = next;
                bool isTail = current.type == tailType;
                int segmentIndex = (int)current.ai[2];
                if (!isTail && segmentIndex == attackStart - 1)
                {
                    anchorSegment = current;
                }

                if (isTail || segmentIndex >= attackStart)
                {
                    rear.Add(current);
                }
            }

            if (anchorSegment == null || rear.Count == 0)
            {
                return;
            }

            data.TailStabAnchor = anchorSegment.Center;
            int count = rear.Count;
            float[] heights = new float[count];
            float[] widths = new float[count];
            Vector2[] centers = new Vector2[count];
            float[] headings = new float[count];
            float anchorRearOverlap = SerpentChain.JointOverlap(-1, rear[0].height);
            float chainLength = Math.Max(1f, anchorSegment.height * 0.5f - anchorRearOverlap * 0.5f);

            for (int i = 0; i < count; i++)
            {
                heights[i] = rear[i].height;
                widths[i] = rear[i].width;
                centers[i] = rear[i].Center;
                headings[i] = rear[i].rotation - MathHelper.PiOver2;
                float frontOverlap = SerpentChain.JointOverlap(-1, heights[i]);
                float boneLength;
                if (i == count - 1)
                {
                    boneLength = heights[i] - frontOverlap * 0.5f - 2f;
                }
                else
                {
                    float rearOverlap = SerpentChain.JointOverlap(-1, rear[i + 1].height);
                    boneLength = heights[i] - (frontOverlap + rearOverlap) * 0.5f;
                }

                chainLength += Math.Max(2f, boneLength);
            }

            Vector2 tip = data.TailStabTip;
            Vector2 anchorToTip = tip - anchorSegment.Center;
            //Retraction must reach a nearly straight resting chain. The old 94% clamp forced 37px
            //of permanent slack into this 621px section, leaving an unsupported arch above flat ground.
            float maxChord = Math.Max(2f, chainLength - 1f);
            if (anchorToTip.Length() > maxChord)
            {
                tip = anchorSegment.Center + Vector2.Normalize(anchorToTip) * maxChord;
            }

            float archEnvelope = 1f;
            if (data.TailStab == GreatSerpentHead.TailStabState.Coiling)
            {
                float raiseProgress = 1f - data.TailStabTimer / (float)TailStabCoilDuration(data);
                archEnvelope = MathHelper.SmoothStep(0f, 1f, raiseProgress);
            }
            else if (data.TailStab == GreatSerpentHead.TailStabState.Retracting)
            {
                float remainingRaise = data.TailStabTimer / (float)TailStabRetractTicks;
                archEnvelope = MathHelper.SmoothStep(0f, 1f, remainingRaise);
            }

            //Align the curve's end tangent with the aim/thrust line so the 98px blade visibly points at the player
            //during Aiming and drives point-first through the locked target during Stabbing.
            Vector2? aimDirection = null;
            if (data.TailStab != GreatSerpentHead.TailStabState.Retracting)
            {
                Vector2 rawAim;
                if (data.TailStab == GreatSerpentHead.TailStabState.Stabbing)
                {
                    Vector2 stabPerch = anchorSegment.Center + data.TailStabPerchOffset;
                    rawAim = data.TailStabTarget - stabPerch;
                }
                else
                {
                    rawAim = data.TailStabTarget - tip;
                }

                if (rawAim.LengthSquared() > 1f)
                {
                    aimDirection = Vector2.Normalize(rawAim);
                }
            }

            Vector2 control1;
            Vector2 control2;
            SerpentChain.BuildTailStabCurve(anchorSegment.Center, tip, chainLength, archEnvelope, anchorSegment.rotation - MathHelper.PiOver2, out control1, out control2, aimDirection);

            float turnLimit = SerpentChain.TailSettleTurnRadians;
            if (data.TailStab == GreatSerpentHead.TailStabState.Stabbing)
            {
                turnLimit = SerpentChain.TailStrikeTurnRadians;
            }

            SerpentChain.PoseAlongCurve(anchorSegment.Center, anchorSegment.height, anchorSegment.width, anchorSegment.rotation - MathHelper.PiOver2,
                heights, widths, centers, headings, 1.55f, control1, control2, tip, BodyTerrainProbe, turnLimit);

            //Point the needle at the target while it rises, aims and strikes. The curve solver alone lags the target, so
            //the blade pointed wherever the arch happened to bend. The tail pivots on its front socket (so it stays joined
            //to the body), bent at most TailAimMaxBendRadians off the piece ahead, scaled by the raise envelope so a
            //resting tail doesn't snap. Strikes aim along the locked thrust line, not at the target: once the needle
            //passes the target, aiming at it would flip the blade around mid-thrust. The TailWhip sweep keeps its arc.
            bool whipSweep = data.TailStabMode == GreatSerpentHead.TailStabKind.TailWhip && data.TailStab == GreatSerpentHead.TailStabState.Stabbing;
            bool aimNeedle = data.TailStab != GreatSerpentHead.TailStabState.Retracting && !whipSweep && count >= 2;
            if (aimNeedle)
            {
                int last = count - 1;
                float tailFrontOverlap = SerpentChain.JointOverlap(-1, heights[last]);
                float tailFrontSocketLength = Math.Max(1f, heights[last] * 0.5f - tailFrontOverlap * 0.5f);
                Vector2 tailSocket = centers[last] + SerpentChain.HeadingToDirection(headings[last]) * tailFrontSocketLength;

                Vector2 bladeDirection = data.TailStabTarget - tailSocket;
                if (data.TailStab == GreatSerpentHead.TailStabState.Stabbing && aimDirection.HasValue)
                {
                    bladeDirection = aimDirection.Value;
                }

                if (bladeDirection.LengthSquared() > 1f)
                {
                    //A heading points from a piece toward its front socket, i.e. opposite the blade.
                    float desiredHeading = (float)Math.Atan2(-bladeDirection.Y, -bladeDirection.X);
                    float parentHeading = headings[last - 1];
                    float maxBend = TailAimMaxBendRadians * archEnvelope;
                    float bendFromParent = MathHelper.WrapAngle(desiredHeading - parentHeading);
                    bendFromParent = MathHelper.Clamp(bendFromParent, -maxBend, maxBend);
                    float clampedHeading = parentHeading + bendFromParent;

                    float maxTurn = TailAimTurnRadians;
                    if (data.TailStab == GreatSerpentHead.TailStabState.Stabbing)
                    {
                        maxTurn = TailAimStrikeTurnRadians;
                    }

                    float headingStep = MathHelper.WrapAngle(clampedHeading - headings[last]);
                    headingStep = MathHelper.Clamp(headingStep, -maxTurn, maxTurn);
                    headings[last] = MathHelper.WrapAngle(headings[last] + headingStep);
                    centers[last] = tailSocket - SerpentChain.HeadingToDirection(headings[last]) * tailFrontSocketLength;
                }
            }

            //Vibrate the poised tail section for the final 30 locked ticks before launch so the strike reads clearly.
            bool lockedTremor = data.TailStab == GreatSerpentHead.TailStabState.Aiming
                && data.TailStabTimer > 0 && data.TailStabTimer <= TailStabLockTicks;
            float tremorProgress = 0f;
            float tremorSign = 1f;
            Vector2 tremorAxis = Vector2.UnitY;
            if (lockedTremor)
            {
                tremorProgress = 1f - data.TailStabTimer / (float)TailStabLockTicks;
                if (data.TailStabTimer % 2 == 0)
                {
                    tremorSign = -1f;
                }
                if (aimDirection.HasValue)
                {
                    tremorAxis = new Vector2(-aimDirection.Value.Y, aimDirection.Value.X);
                }
            }

            for (int i = 0; i < count; i++)
            {
                NPC segment = rear[i];
                if (segment.ModNPC is GreatSerpentTail tailData)
                {
                    tailData.PreviousStrikeCenter = segment.Center;
                    tailData.PreviousStrikeRotation = segment.rotation;
                    tailData.SweepReady = segment.damage > 0 && data.TailStabDamaging;
                }

                Vector2 finalCenter = centers[i];
                float finalRotation = headings[i] + MathHelper.PiOver2;
                if (lockedTremor && i >= count - 6)
                {
                    float segmentWeight = (i - (count - 7)) / 6f;
                    float tremorOffset = tremorSign * MathHelper.Lerp(1.5f, 4.5f, tremorProgress) * segmentWeight;
                    finalCenter += tremorAxis * tremorOffset;
                    if (i == count - 1)
                    {
                        finalRotation += tremorSign * 0.045f * tremorProgress;
                    }
                }

                segment.rotation = finalRotation;
                segment.Center = finalCenter;
                segment.velocity = Vector2.Zero;
                segment.damage = 0;
                if (segment.type == tailType && data.TailStabDamaging)
                {
                    segment.damage = TailStabDamage;
                    //Whip lash emits a dense venom trail along the active 98px blade so the damaging tip reads clearly
                    //against the 0-damage body segments.
                    if (data.TailStabMode == GreatSerpentHead.TailStabKind.TailWhip && !Main.dedServ)
                    {
                        Vector2 bladeDir = new Vector2((float)Math.Sin(finalRotation), -(float)Math.Cos(finalRotation));
                        for (int dustIndex = 0; dustIndex < 3; dustIndex++)
                        {
                            float along = MathHelper.Lerp(-44f, 40f, (dustIndex + Main.rand.NextFloat()) / 3f);
                            Vector2 dustPos = finalCenter - bladeDir * along;
                            int dustType = dustIndex == 0 ? DustID.AncientLight : DustID.Venom;
                            Color dustColor = dustIndex == 0 ? new Color(180, 70, 255) : default;
                            Dust whipDust = Dust.NewDustPerfect(dustPos, dustType, Main.rand.NextVector2Circular(1.8f, 1.8f), 45, dustColor, Main.rand.NextFloat(0.95f, 1.35f));
                            whipDust.noGravity = true;
                        }
                    }
                }
            }
        }

        ///<summary>Walk the chain to the grounded anchor segment just ahead of the posed 50% tail section.</summary>
        static NPC FindTailAnchor(NPC head)
        {
            int anchorIndex = GreatSerpentHead.BodySegmentCount - GreatSerpentHead.TailAttackSegmentCount - 1;
            int tailType = ModContent.NPCType<GreatSerpentTail>();
            NPC current = head;

            for (int hops = 0; hops < GreatSerpentHead.TotalSegmentCount + 2; hops++)
            {
                if (current.ai[0] <= 0f || (int)current.ai[0] >= Main.npc.Length)
                {
                    break;
                }
                NPC next = Main.npc[(int)current.ai[0]];
                if (!next.active)
                {
                    break;
                }
                current = next;
                if (current.type != tailType && (int)current.ai[2] == anchorIndex)
                {
                    return current;
                }
            }

            return null;
        }

        ///<summary>Walk the chain from the head to its last piece (the tail), or null if the chain is incomplete.</summary>
        static NPC FindTail(NPC head)
        {
            NPC current = head;
            for (int hops = 0; hops < GreatSerpentHead.TotalSegmentCount + 2; hops++)
            {
                if (current.ai[0] <= 0f || (int)current.ai[0] >= Main.npc.Length)
                {
                    break;
                }
                NPC next = Main.npc[(int)current.ai[0]];
                if (!next.active)
                {
                    break;
                }
                current = next;
            }
            return current == head ? null : current;
        }

        ///<summary>The visible needle point of the posed tail NPC: its center pushed back along the blade by half the
        ///98px sprite, minus the 2 transparent rows at the end. DirectionFromRotation points toward the body, so the
        ///blade runs the opposite way. Falls back to the driven target when the chain is incomplete.</summary>
        static Vector2 TailBladeTip(NPC head, GreatSerpentHead data)
        {
            NPC tail = FindTail(head);
            if (tail == null)
            {
                return data.TailStabTip;
            }

            Vector2 towardBody = DirectionFromRotation(tail.rotation);
            float tipDistance = tail.height * 0.5f - 2f;
            return tail.Center - towardBody * tipDistance;
        }

        //-- Charge --

        static void RunCharge(NPC npc, GreatSerpentHead data, float maxSpeed)
        {
            if (data.ChargeTelegraphTimer > 0)
            {
                data.ChargeTelegraphTimer--;
                npc.velocity.X = MathHelper.Lerp(npc.velocity.X, 0f, 0.2f); //brief pull-back so the burst reads as telegraphed
                if (data.ChargeTelegraphTimer == 0)
                {
                    data.ChargeTimer = ChargeDurationTicks;
                }
            }
            else
            {
                npc.velocity.X = data.ChargeDirection.X * maxSpeed * ChargeSpeedMultiplier;
                data.ChargeTimer--;
                npc.damage = ChargeContactDamage; //the charge is a telegraphed ram -> contact hurts during the dash
                SnapHeadToGround(npc, GroundFollowLerp);

                //End the dash at a wall instead of grinding the face into it for the rest of the timer. A step of up to
                //SmallStepTiles in the lane is fine (ground-snap rides it); anything taller blocks every lifted try.
                Vector2 boxTopLeft = HeadTerrainBoxTopLeft(npc.position, npc.width, npc.height);
                Vector2 dashStep = new Vector2(npc.velocity.X, 0f);
                bool laneBlocked = true;
                for (int liftTiles = 0; liftTiles <= SmallStepTiles; liftTiles++)
                {
                    Vector2 liftedStep = dashStep - new Vector2(0f, liftTiles * TileSize);
                    if (!HeadTerrainBoxBlocked(boxTopLeft + liftedStep))
                    {
                        laneBlocked = false;
                        break;
                    }
                }

                if (laneBlocked)
                {
                    data.ChargeTimer = 0;
                    npc.velocity.X *= 0.2f;
                }
            }

            npc.direction = data.ChargeDirection.X >= 0 ? 1 : -1;
            AimHead(npc, data.ChargeDirection.X, npc.velocity.Y);
        }

        //-- Swim --

        static bool IsInWater(NPC npc)
        {
            int tileX = (int)(npc.Center.X / TileSize);
            int tileY = (int)(npc.Center.Y / TileSize);
            if (tileX < 0 || tileY < 0 || tileX >= Main.maxTilesX || tileY >= Main.maxTilesY)
            {
                return false;
            }
            Tile tile = Main.tile[tileX, tileY];
            return tile.LiquidAmount > 64 && tile.LiquidType == LiquidID.Water;
        }

        static void RunSwim(NPC npc, GreatSerpentHead data, Player player, float maxSpeed)
        {
            Vector2 toPlayer = player.Center - npc.Center;
            float dist = toPlayer.Length();
            if (dist > 1f)
            {
                toPlayer /= dist;
            }

            //Water kiting: keep a distance so the head doesn't try to overlap the player; hold once inside it and
            //let the spit/breath attacks do the work. Never lurches to ram.
            Vector2 desired;
            if (dist <= WaterKiteRangeTiles * TileSize)
            {
                desired = Vector2.Zero;
            }
            else
            {
                desired = toPlayer * maxSpeed * SwimSpeedMultiplier;
            }
            npc.velocity = Vector2.Lerp(npc.velocity, desired, 0.05f);

            data.SwimWaveTimer += SwimSineFrequency;
            npc.velocity.Y += (float)Math.Sin(data.SwimWaveTimer) * SwimSineAmplitude * 0.02f;

            if (Math.Abs(npc.velocity.X) > 0.3f)
            {
                data.Facing = npc.velocity.X >= 0f ? 1 : -1;
            }
            npc.direction = data.Facing;
            AimHead(npc, Math.Abs(npc.velocity.X) > 0.3f ? npc.velocity.X : data.Facing, npc.velocity.Y);

            //Still attacks in water -- especially spitting. (RunAttack handles the actual attack; the lunges are
            //auto-slowed while submerged, see the lunge cases.)
            if (data.AttackCooldown <= 0)
            {
                TryStartAttack(npc, data, player, dist);
            }
        }

        //-- Stagger flop --

        static void RunStaggerFlop(NPC npc)
        {
            npc.velocity.X = 0f; //the poise system's ApplyStaggerMovement drives the knockback slide; we just settle Y/rotation
            SnapHeadToGround(npc, GroundFollowLerp * 1.5f); //velocity-based -> settles onto the surface without sinking
            AimHead(npc, -npc.spriteDirection, 0f); //settle level (flopped on the ground)
        }

        ///<summary>Called via IStaggerable so a poise break cancels any in-progress SerpentAI special state
        ///instead of leaving it stuck mid-attack once the flop ends.</summary>
        public static void OnStagger(NPC npc)
        {
            GreatSerpentHead data = npc.ModNPC as GreatSerpentHead;
            if (data == null)
            {
                return;
            }

            data.ChargeTimer = 0;
            data.ChargeTelegraphTimer = 0;
            data.RippleTimer = 0;
            data.CrossingOver = false;
            data.TailFlickWanted = false; //a rest flick still curled up lays back down instead of holding through the flop

            //Cancel an in-progress attack (windup or active) and put it on cooldown so the flop isn't
            //immediately followed by the attack it interrupted.
            data.Attack = GreatSerpentHead.AttackState.None;
            data.AttackTimer = 0;
            data.MouthTransitionTimer = 0;
            data.FeintToTailStab = false;
            data.FissureWaveFired = false;
            data.AttackCooldown = AttackCooldownBaseTicks;
            npc.damage = 0;
            ClearAttackPoise(npc.GetGlobalNPC<tsorcRevampGlobalNPC>());

            //Cancel an in-progress overhead tail stab -- the rear half falls back into the chain on its own once
            //TailStab clears (normal follow/ground-snap resumes). Half cooldown as the stagger tax.
            if (data.TailStab != GreatSerpentHead.TailStabState.None)
            {
                data.TailStab = GreatSerpentHead.TailStabState.None;
                data.TailStabCooldown = TailStabCooldownTicks / 2;
            }
        }

        //-- Attacks --

        //SnakeBite: small neck arch, white eye flash, then a Leonhard-style locked lunge (fairly dodgeable).
        const int BiteTelegraphTicks = 60;
        const int BiteLungeTicks = 22;
        const int BiteRecoverTicks = 42;
        const float BiteArchPixels = 50f;
        const float BiteLungeSpeed = 13f;   //slower strike to match the slower boss (still a quick lunge)
        const int BiteContactDamage = 60;

        //SnakePounce: forebody raises high into a true S, purple mouth dust, then a bigger lunge.
        const int PounceTelegraphTicks = 85;
        const int PounceLungeTicks = 26;
        const int PounceRecoverTicks = 55;
        const float PounceRaisePixels = 160f;
        const float PounceLungeSpeed = 15f;
        const int PounceContactDamage = 50;

        //Sweeping fire breath.
        const int BreathTelegraphTicks = 65;
        const int BreathSweepTicks = 90;
        const int BreathRecoverTicks = 60;
        const float BreathArchPixels = 54f;
        const float BreathSweepHalfAngle = 0.5f; //radians each side of the initial aim

        //Venom spit.
        const int SpitTelegraphTicks = 25; //purple flash fires at telegraph start = 25 ticks before the combo
        const float SpitStraightSpeed = 12f;
        const float SpitLobSpeed = 12f;
        const float SpitLobGravity = 0.25f;

        //Coiling Constriction / Defensive Ring: compact raised arch -> radial venom burst (no body contact damage).
        const int CoilTelegraphTicks = 45;
        const int CoilBurstTicks = 16;
        const int CoilRecoverTicks = 45;
        const float CoilArchPixels = 85f;
        const int CoilRangeTiles = 16;

        //Venom Mortar / Acid Rain Barrage: high upward rear -> 6 staggered high-arc shells landing on and past the player.
        const int MortarTelegraphTicks = 55;
        const int MortarVolleyTicks = 42;
        const int MortarRecoverTicks = 55;
        const float MortarArchPixels = 130f;
        const int MortarMinRangeTiles = 14;
        const int MortarShellCount = 6;
        const int MortarShellInterval = 7;
        //Ceiling awareness: each shell tries its full high arc, then lower apexes (launch vy, px/tick) until one clears the
        //terrain (LobPathClear); with none clear -- a low cave roof -- it fires a direct shot at the player instead.
        static readonly float[] MortarFallbackLaunchVy = { -11f, -9.5f, -8f, -6.5f };
        const float MortarMaxLaunchVx = 14f;
        const float MortarDirectSpreadDeg = 7f;    //direct shots alternate +-this so six aren't one stacked line
        const int MortarLobRoomTiles = 9;          //open tiles above the head needed to rear up for a lob (pose only)

        //Feint Lunge -> single fast Tail Stab (below 50% HP): stops ~5 tiles short of player before whipping the tail.
        const int FeintTelegraphTicks = 50;
        const float FeintStopShortPixels = 80f;

        //SHM-only Destined Death Ground Fissure: high crimson rear -> terrain-safe head slam -> forward ground waves.
        const int FissureTelegraphTicks = 55;
        const int FissureSlamTicks = 14;
        const int FissureRecoverTicks = 55;
        const float FissureArchPixels = 140f;
        const int FissureRangeTiles = 42;
        const float FissureWaveTravelPixels = 680f;

        //SHM signatures: a fixed shell hazard, and a pull that stops 25t before a locked, rollable bite.
        internal const int MoltTellTicks = 60;
        internal const int MoltEruptTicks = 12;
        internal const int MoltRecoverTicks = 60;
        const int MoltDamage = 30;
        const int MoltCooldownTicks = 900;
        const int MawInhaleTicks = 45;
        const int MawLockTicks = 25;
        internal const int MawSnapTicks = 16;
        const int MawRecoverTicks = 72;
        const int MawContactDamage = 80;
        const int MawCooldownTicks = 540;
        const float MawPullRange = 400f;
        const float MawPullPixels = 2f;

        //The last TelegraphCommitTicks of a telegraph are hyper-armor (white flash fires here); before that the
        //windup is stagger-cancellable, matching the FighterAI AddAttack telegraph/commit convention.
        const int TelegraphCommitTicks = 25;

        //AcidBody (below 50% HP): body pieces trail acid pools for 10s, then 10s cooldown, cycling.
        const int AcidBodyActiveTicks = 10 * 60;
        const int AcidBodyCooldownTicks = 10 * 60;
        const int AcidBodyPoolLifetime = 6 * 60;
        const int AcidBodyPoolDamage = 10;
        //1-in-N chance per eligible tick for a body segment to spawn its trailing dust -- was unconditional
        //every tick for all 48 body segments (~2880 dust/sec), which is what was "killing the computer".
        const int AcidBodyDustSkipChance = 8;
        //Don't drop a new pool within this many tiles of an existing live one -- the 48-segment body slithers
        //over nearly the same columns, so without this every segment independently re-dropped an overlapping
        //pool on ground that was already covered (both the reported "keeps reapplying" bug and a big chunk of
        //the pool-count-driven lag, since each pool ALSO spawns its own dust every tick in AcidPool.AI()).
        const float AcidPoolDedupRadiusTiles = 2f;
        //A "few pixels lower" per feedback -- the pool previously sat exactly on the surface tile's top edge.
        const float AcidPoolGroundOffset = 6f;


        //Gap after an attack's recovery before the next can start (+ the random spread in EndAttack, + the trigger roll).
        //Was 75 (+0-44) / 45 (+0-29): on top of 42-60 tick recoveries that read as dead air between attacks.
        const int AttackCooldownBaseTicks = 50;
        const int AttackCooldownSpreadTicks = 35;
        const int LowHealthAttackCooldownBaseTicks = 30;
        const int LowHealthAttackCooldownSpreadTicks = 25;
        const int AttackTriggerRoll = 10;
        const int LowHealthAttackTriggerRoll = 6;
        const int BiteRangeTiles = 28;
        const int FarAttackRangeTiles = 60;

        //One spit-cadence event: fire `count` shots at combo-tick `tick`, aimed at the player plus `angleDeg`,
        //fanned across `spreadDeg` when count > 1, lobbed (arcing, VenomSpit gravity) when `lob`.
        readonly struct SpitEvent
        {
            public readonly int Tick; public readonly int Count; public readonly float AngleDeg; public readonly float SpreadDeg; public readonly bool Lob;
            public SpitEvent(int tick, int count, float angleDeg, float spreadDeg, bool lob)
            { Tick = tick; Count = count; AngleDeg = angleDeg; SpreadDeg = spreadDeg; Lob = lob; }
        }

        static readonly SpitEvent[][] SpitPatterns = BuildSpitPatterns();
        static readonly int[] SpitPatternRecovery = { 90, 60, 60, 90, 60, 75 };

        static SpitEvent[][] BuildSpitPatterns()
        {
            //V0: S-shaped spray of 12, 5 ticks apart -- aim angle snakes above/below the player line.
            var sSpray = new SpitEvent[12];
            for (int i = 0; i < 12; i++)
            {
                float angle = (float)Math.Sin(i * 0.55f) * 22f;
                sSpray[i] = new SpitEvent(i * 5, 1, angle, 0f, false);
            }

            //V1: three single lobs, 30 ticks apart.
            var tripleLob = new SpitEvent[]
            {
                new SpitEvent(0, 1, 0f, 0f, true),
                new SpitEvent(30, 1, 0f, 0f, true),
                new SpitEvent(60, 1, 0f, 0f, true),
            };

            //V2: two fanned 3-lob bursts, 60 ticks apart.
            var doubleBurst = new SpitEvent[]
            {
                new SpitEvent(0, 3, 0f, 24f, true),
                new SpitEvent(60, 3, 0f, 24f, true),
            };

            //V3: the long combo -- 3 lobs 30 apart, a 60-tick breather, then a fanned burst and 2 more lobs.
            var longCombo = new SpitEvent[]
            {
                new SpitEvent(0, 1, 0f, 0f, true),
                new SpitEvent(30, 1, 0f, 0f, true),
                new SpitEvent(60, 1, 0f, 0f, true),
                new SpitEvent(120, 3, 0f, 24f, true),
                new SpitEvent(150, 1, 0f, 0f, true),
                new SpitEvent(180, 1, 0f, 0f, true),
            };

            //V4: rapid straight 6-shot burst, 8 ticks apart, slight alternating spread.
            var rapidBurst = new SpitEvent[6];
            for (int i = 0; i < 6; i++)
            {
                rapidBurst[i] = new SpitEvent(i * 8, 1, (i % 2 == 0 ? -1 : 1) * 5f, 0f, false);
            }

            //V5: 8 shots alternating lob/straight, 20 ticks apart.
            var alternating = new SpitEvent[8];
            for (int i = 0; i < 8; i++)
            {
                alternating[i] = new SpitEvent(i * 20, 1, 0f, 0f, i % 2 == 0);
            }

            return new SpitEvent[][] { sSpray, tripleLob, doubleBurst, longCombo, rapidBurst, alternating };
        }

        //The head's forward direction (where the mouth points), derived from its rotation so projectiles/dust
        //emit from the actual head tip regardless of how the head is tilted/facing. Convention: rotation R has
        //the sprite's up-local rotated by R, so forward = (sin R, -cos R). (rot 1.57 -> +X, rot 4.71 -> -X.)
        static Vector2 HeadForward(NPC npc) => new Vector2((float)Math.Sin(npc.rotation), -(float)Math.Cos(npc.rotation));
        static Vector2 EyePosition(NPC npc) => npc.Center + HeadForward(npc) * EyeForwardPixels;
        const float EyeForwardPixels = 22f;

        //The jaw gap is not on the skull's centre line: in the open frame it sits at pixel (22,18), i.e. 46px forward of
        //the (38,64) draw pivot and 16px to the sprite's left, which is the lower jaw. PreDraw flips the sprite when the
        //head faces right (sin(rotation) > 0), mirroring that side offset about the pivot. In-game it lands below the snout.
        const float MouthForwardPixels = 46f;
        const float MouthSidePixels = 16f;

        internal static Vector2 MouthPosition(NPC npc)
        {
            float sideSign = -1f;
            if (Math.Sin(npc.rotation) > 0f)
            {
                sideSign = 1f;
            }

            Vector2 spriteLocalOffset = new Vector2(sideSign * MouthSidePixels, -MouthForwardPixels) * npc.scale;
            Vector2 worldOffset = spriteLocalOffset.RotatedBy(npc.rotation);
            return npc.Center + worldOffset;
        }

        static void TryStartAttack(NPC npc, GreatSerpentHead data, Player player, float distanceToPlayer)
        {
            //Server picks the attack. Which one it is decides the telegraph the player reads and, for bite/pounce,
            //where the damaging lunge goes — a client picking its own would show a tell for an attack that never
            //comes. Clients receive Attack/AttackTimer and run the same state machine from there.
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            bool isLowHealth = npc.life < npc.lifeMax / 2;
            int triggerRoll = AttackTriggerRoll;

            if (isLowHealth)
            {
                triggerRoll = LowHealthAttackTriggerRoll;
            }

            //A fleeing player gets a fast follow-up roll; the strike itself is forced to a bite/pounce below.
            bool playerFleeing = PlayerFleeSpeed(npc, player) >= FleeSpeedThreshold;
            if (playerFleeing)
            {
                triggerRoll = Math.Min(triggerRoll, RunDownBiteTriggerRoll);
            }

            if (data.AttackCooldown > 0 || !Main.rand.NextBool(triggerRoll))
            {
                return;
            }

            if (!Collision.CanHit(npc.position, npc.width, npc.height, player.position, player.width, player.height))
            {
                return;
            }

            float distTiles = distanceToPlayer / TileSize;
            if (distTiles > FarAttackRangeTiles)
            {
                return;
            }

            if (data.AttackBag == null)
            {
                data.AttackBagPhaseTwo = isLowHealth;
                data.AttackBag = new AttackBag<GreatSerpentHead.SerpentAttackCard>(cards =>
                {
                    bool phaseTwo = data.AttackBagPhaseTwo;
                    cards.Add(GreatSerpentHead.SerpentAttackCard.Bite);
                    cards.Add(GreatSerpentHead.SerpentAttackCard.Bite);
                    cards.Add(GreatSerpentHead.SerpentAttackCard.Pounce);
                    cards.Add(GreatSerpentHead.SerpentAttackCard.Breath);
                    cards.Add(GreatSerpentHead.SerpentAttackCard.Spit);
                    cards.Add(GreatSerpentHead.SerpentAttackCard.Mortar);
                    cards.Add(GreatSerpentHead.SerpentAttackCard.CoilBurst);

                    if (phaseTwo)
                    {
                        cards.Add(GreatSerpentHead.SerpentAttackCard.FeintLunge);
                        cards.Add(GreatSerpentHead.SerpentAttackCard.FeintLunge);
                        cards.Add(GreatSerpentHead.SerpentAttackCard.CoilBurst);
                    }

                    if (tsorcRevampWorld.SuperHardMode)
                    {
                        cards.Add(GreatSerpentHead.SerpentAttackCard.AbyssalMolt);
                        cards.Add(GreatSerpentHead.SerpentAttackCard.DevouringMaw);
                        cards.Add(GreatSerpentHead.SerpentAttackCard.Fissure);
                        if (phaseTwo)
                        {
                            cards.Add(GreatSerpentHead.SerpentAttackCard.Fissure);
                        }
                    }
                });
            }
            else if (isLowHealth && !data.AttackBagPhaseTwo)
            {
                //Phase 2 transition: clear the bag so FeintLunge and extra close-pressure cards enter immediately.
                data.AttackBagPhaseTwo = true;
                data.AttackBag.Clear();
            }

            bool below75Hp = npc.life <= (int)(npc.lifeMax * 0.75f);
            bool hasTailReach = false;
            NPC anchorSeg = FindTailAnchor(npc);
            if (anchorSeg != null)
            {
                hasTailReach = Vector2.Distance(anchorSeg.Center, player.Center) <= TailStabReachTiles * TileSize;
            }

            //Run-down strike: a player running away inside bite range gets a bite (or, far out, a pounce) straight away,
            //skipping the bag so the chase ends in the head reaching them rather than a breath or mortar from behind.
            GreatSerpentHead.SerpentAttackCard chosenCard;
            bool drewCard;
            bool runDownStrike = playerFleeing && distTiles >= RunDownBiteMinTiles && distTiles <= BiteRangeTiles;
            if (runDownStrike)
            {
                chosenCard = GreatSerpentHead.SerpentAttackCard.Bite;
                if (distTiles > RunDownPounceTiles)
                {
                    chosenCard = GreatSerpentHead.SerpentAttackCard.Pounce;
                }
                drewCard = true;
            }
            else
            {
                drewCard = data.AttackBag.TryDraw(card =>
                {
                    switch (card)
                    {
                        case GreatSerpentHead.SerpentAttackCard.Bite:
                            return distTiles <= BiteRangeTiles;
                        case GreatSerpentHead.SerpentAttackCard.Pounce:
                            return distTiles <= FarAttackRangeTiles;
                        case GreatSerpentHead.SerpentAttackCard.Breath:
                            return distTiles <= FarAttackRangeTiles;
                        case GreatSerpentHead.SerpentAttackCard.Spit:
                            return distTiles <= FarAttackRangeTiles;
                        case GreatSerpentHead.SerpentAttackCard.Mortar:
                            return distTiles >= MortarMinRangeTiles && distTiles <= FarAttackRangeTiles;
                        case GreatSerpentHead.SerpentAttackCard.CoilBurst:
                            return below75Hp && distTiles <= CoilRangeTiles;
                        case GreatSerpentHead.SerpentAttackCard.FeintLunge:
                            return isLowHealth && distTiles <= BiteRangeTiles && distTiles >= 6f
                                && data.TailStabCooldown <= 0 && hasTailReach;
                        case GreatSerpentHead.SerpentAttackCard.Fissure:
                            return tsorcRevampWorld.SuperHardMode && distTiles <= FissureRangeTiles;
                        case GreatSerpentHead.SerpentAttackCard.AbyssalMolt:
                            return tsorcRevampWorld.SuperHardMode && data.MoltCooldown <= 0 && distTiles <= 36f
                                && !IsInWater(npc) && AbyssalArenaClear(npc, 2400f);
                        case GreatSerpentHead.SerpentAttackCard.DevouringMaw:
                            return tsorcRevampWorld.SuperHardMode && data.MawCooldown <= 0 && distTiles <= 18f
                                && Math.Abs(player.Center.Y - npc.Center.Y) <= 80f
                                && !IsInWater(npc) && AbyssalArenaClear(npc, 480f);
                        default:
                            return false;
                    }
                }, out chosenCard);
            }

            if (!drewCard)
            {
                return;
            }

            GreatSerpentHead.AttackState chosen;
            int telegraph;
            data.FeintToTailStab = false;
            data.FissureWaveFired = false;

            switch (chosenCard)
            {
                case GreatSerpentHead.SerpentAttackCard.Bite:
                    chosen = GreatSerpentHead.AttackState.BiteTelegraph;
                    telegraph = BiteTelegraphTicks;
                    break;
                case GreatSerpentHead.SerpentAttackCard.FeintLunge:
                    chosen = GreatSerpentHead.AttackState.BiteTelegraph;
                    telegraph = FeintTelegraphTicks;
                    data.FeintToTailStab = true;
                    break;
                case GreatSerpentHead.SerpentAttackCard.Pounce:
                    chosen = GreatSerpentHead.AttackState.PounceTelegraph;
                    telegraph = PounceTelegraphTicks;
                    break;
                case GreatSerpentHead.SerpentAttackCard.Breath:
                    chosen = GreatSerpentHead.AttackState.BreathTelegraph;
                    telegraph = BreathTelegraphTicks;
                    break;
                case GreatSerpentHead.SerpentAttackCard.Spit:
                    chosen = GreatSerpentHead.AttackState.SpitTelegraph;
                    telegraph = SpitTelegraphTicks;
                    break;
                case GreatSerpentHead.SerpentAttackCard.Mortar:
                    chosen = GreatSerpentHead.AttackState.MortarTelegraph;
                    telegraph = MortarTelegraphTicks;
                    break;
                case GreatSerpentHead.SerpentAttackCard.CoilBurst:
                    chosen = GreatSerpentHead.AttackState.CoilTelegraph;
                    telegraph = CoilTelegraphTicks;
                    break;
                case GreatSerpentHead.SerpentAttackCard.Fissure:
                    chosen = GreatSerpentHead.AttackState.FissureTelegraph;
                    telegraph = FissureTelegraphTicks;
                    break;
                case GreatSerpentHead.SerpentAttackCard.AbyssalMolt:
                    chosen = GreatSerpentHead.AttackState.MoltTelegraph;
                    telegraph = MoltTellTicks;
                    break;
                case GreatSerpentHead.SerpentAttackCard.DevouringMaw:
                    chosen = GreatSerpentHead.AttackState.MawInhale;
                    telegraph = MawInhaleTicks;
                    break;
                default:
                    return;
            }

            data.Attack = chosen;
            data.AttackTimer = telegraph;
            data.MouthTransitionTimer = GreatSerpentHead.MouthTransitionTicks;
            data.AttackAnchorY = npc.position.Y;

            if (data.IsAbyssalAttack)
            {
                //Reveal before the tell, and prevent an old navigation plan or tail flick from changing its pose.
                data.CloakAlphaTarget = 0;
                data.CloakTimer = 0;
                data.CloakCooldown = Math.Max(data.CloakCooldown, 240);
                npc.alpha = 0;
                data.CrossingOver = false;
                data.TailFlickWanted = false;
                data.Plan = null;
                data.PlanIndex = 0;
                data.LungeVelocity = Vector2.Zero;

                if (chosen == GreatSerpentHead.AttackState.MoltTelegraph)
                {
                    data.MoltCooldown = MoltCooldownTicks;
                    int shellIndex = Projectile.NewProjectile(npc.GetSource_FromAI(), npc.Center, Vector2.Zero,
                        ModContent.ProjectileType<AbyssalSerpentMolt>(), MoltDamage, 0f, Main.myPlayer, npc.whoAmI);
                    if (shellIndex < Main.maxProjectiles && Main.projectile[shellIndex].ModProjectile is AbyssalSerpentMolt shell)
                    {
                        shell.Capture(npc);
                    }
                    else
                    {
                        EndAttack(npc, data, npc.GetGlobalNPC<tsorcRevampGlobalNPC>());
                        return;
                    }

                    data.LungeVelocity = new Vector2(-data.Facing * 6f, 0f);
                }
                else
                {
                    data.MawCooldown = MawCooldownTicks;
                    data.Facing = player.Center.X >= npc.Center.X ? 1 : -1;
                    data.BreathBaseAngle = (player.Center - MouthPosition(npc)).ToRotation();
                    data.MawPreviousMouth = MouthPosition(npc);
                }
            }

            if (chosen == GreatSerpentHead.AttackState.SpitTelegraph)
            {
                data.SpitVariation = Main.rand.Next(SpitPatterns.Length);
                //Purple flash right away -- the whole 25-tick telegraph is the warning window
                tsorcRevampAIs.SpawnTelegraphFlash(npc, Color.Purple, EyePosition(npc));
            }
            else if (chosen == GreatSerpentHead.AttackState.BreathTelegraph)
            {
                data.BreathBaseAngle = (player.Center - MouthPosition(npc)).ToRotation();
                Terraria.Audio.SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.7f, Pitch = -0.35f }, npc.Center);
            }
            else if (chosen == GreatSerpentHead.AttackState.MortarTelegraph)
            {
                Terraria.Audio.SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.65f, Pitch = -0.45f }, npc.Center);
            }
            else if (chosen == GreatSerpentHead.AttackState.FissureTelegraph)
            {
                Terraria.Audio.SoundEngine.PlaySound(SoundID.Item20 with { Volume = 0.8f, Pitch = -0.55f }, npc.Center);
            }

            npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
        }

        static bool AbyssalArenaClear(NPC npc, float radius)
        {
            float radiusSquared = radius * radius;
            int acidType = ModContent.ProjectileType<AcidPool>();
            foreach (Projectile hazard in Main.ActiveProjectiles)
            {
                if (hazard.type == acidType && Vector2.DistanceSquared(hazard.Center, npc.Center) <= radiusSquared)
                {
                    return false;
                }
            }

            //Every nearby player needs either a clear lateral escape or a jump-sized vertical opening.
            //TileCollision sweeps the player's full box, rather than checking only the destination tile.
            foreach (Player nearby in Main.ActivePlayers)
            {
                if (nearby.dead || Vector2.DistanceSquared(nearby.Center, npc.Center) > radiusSquared)
                {
                    continue;
                }

                bool canEscape = false;
                Vector2[] escapeSteps = { new Vector2(-96f, 0f), new Vector2(96f, 0f), new Vector2(0f, -96f) };
                foreach (Vector2 step in escapeSteps)
                {
                    Vector2 allowed = Collision.TileCollision(nearby.position, step, nearby.width, nearby.height);
                    if (Vector2.DistanceSquared(allowed, step) < 1f)
                    {
                        canEscape = true;
                        break;
                    }
                }

                if (!canEscape)
                {
                    return false;
                }
            }

            return true;
        }

        static void RunAbyssalAttack(NPC npc, GreatSerpentHead data, tsorcRevampGlobalNPC poise)
        {
            bool authority = Main.netMode != NetmodeID.MultiplayerClient;
            Player target = Main.player[npc.target];
            bool timerAdvanced = data.AttackTimer > 0;
            data.AttackTimer = Math.Max(0, data.AttackTimer - 1);

            if (!Main.dedServ && data.LastAbyssalVisualPhase != data.Attack)
            {
                data.LastAbyssalVisualPhase = data.Attack;
                Vector2 mouth = MouthPosition(npc);
                Vector2 forward = HeadForward(npc);
                if (data.Attack == GreatSerpentHead.AttackState.MawInhale)
                {
                    Terraria.Audio.SoundEngine.PlaySound(SoundID.DD2_BetsyFlameBreath with { Volume = 0.6f, Pitch = -0.6f }, mouth);
                }
                else if (data.Attack == GreatSerpentHead.AttackState.MawLock || data.Attack == GreatSerpentHead.AttackState.MawSnap)
                {
                    SpawnAbyssalMawBurst(mouth, forward);
                    Terraria.Audio.SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.85f, Pitch = -0.55f }, mouth);
                }
                else if (data.Attack == GreatSerpentHead.AttackState.MawRecover)
                {
                    SpawnAbyssalMawBurst(mouth, forward);
                }
            }

            switch (data.Attack)
            {
                case GreatSerpentHead.AttackState.MoltTelegraph:
                {
                    SetTelegraphPoise(poise, data.AttackTimer);
                    HoldGround(npc, target);
                    if (data.AttackTimer > MoltTellTicks / 2)
                    {
                        //The retreat is decorative and harmless. Check the same terrain box used by normal
                        //head movement, so a wall stops the retreat without moving the frozen shell.
                        Vector2 retreatStep = data.LungeVelocity;
                        Vector2 terrainBox = HeadTerrainBoxTopLeft(npc.position, npc.width, npc.height);
                        if (!HeadTerrainBoxBlocked(terrainBox + retreatStep))
                        {
                            npc.velocity.X = retreatStep.X;
                        }
                    }

                    if (data.AttackTimer == 0 && authority)
                    {
                        data.Attack = GreatSerpentHead.AttackState.MoltErupt;
                        data.AttackTimer = MoltEruptTicks;
                        npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.MoltErupt:
                {
                    SetCommittedPoise(poise);
                    HoldGround(npc, target);
                    if (data.AttackTimer == 0 && authority)
                    {
                        data.Attack = GreatSerpentHead.AttackState.MoltRecover;
                        data.AttackTimer = MoltRecoverTicks;
                        npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.MawInhale:
                {
                    SetTelegraphPoise(poise, data.AttackTimer + MawLockTicks);
                    HoldArch(npc, data, target, 42f);
                    if (authority)
                    {
                        data.BreathBaseAngle = (target.Center - MouthPosition(npc)).ToRotation();
                    }

                    SpawnAbyssalMawDust(npc, data, true);

                    //Movement belongs to the victim's physics owner. Remote/server copies do not overwrite
                    //client input; normal player position packets carry this <=2px/t collision-safe displacement.
                    if (!Main.dedServ && timerAdvanced)
                    {
                        Player victim = Main.LocalPlayer;
                        Vector2 mouth = MouthPosition(npc);
                        Vector2 offset = victim.Center - mouth;
                        float distance = offset.Length();
                        Vector2 forward = HeadForward(npc);
                        bool inCone = distance > 64f && distance <= MawPullRange
                            && Vector2.Dot(offset / distance, forward) >= 0.7f;
                        if (victim.active && !victim.dead && !victim.immune && inCone
                            && Collision.CanHitLine(mouth, 1, 1, victim.position, victim.width, victim.height))
                        {
                            float pullX = Math.Sign(mouth.X - victim.Center.X) * MawPullPixels;
                            Vector2 pullStep = new Vector2(pullX, 0f);
                            Vector2 allowed = Collision.TileCollision(victim.position, pullStep, victim.width, victim.height);
                            victim.position += allowed;
                        }
                    }

                    if (data.AttackTimer == 0 && authority)
                    {
                        Vector2 mouth = MouthPosition(npc);
                        Vector2 toTarget = target.Center - mouth;
                        //The skull can tilt only 29 degrees. Commit the lunge to that same visible axis;
                        //players who move above it during the inhale have successfully escaped the bite.
                        float horizontalDistance = Math.Max(1f, Math.Abs(toTarget.X));
                        float maxRise = horizontalDistance * (float)Math.Tan(MaxHeadTilt);
                        toTarget.Y = MathHelper.Clamp(toTarget.Y, -maxRise, maxRise);
                        Vector2 direction = toTarget.SafeNormalize(new Vector2(data.Facing, 0f));
                        float travel = MathHelper.Clamp(toTarget.Length() + 32f, 160f, 320f);
                        data.LungeVelocity = direction * (travel / MawSnapTicks);
                        data.BreathBaseAngle = direction.ToRotation();
                        data.Attack = GreatSerpentHead.AttackState.MawLock;
                        data.AttackTimer = MawLockTicks;
                        npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.MawLock:
                {
                    SetCommittedPoise(poise);
                    npc.velocity = Vector2.Zero;
                    Vector2 direction = data.BreathBaseAngle.ToRotationVector2();
                    AimHead(npc, direction.X, direction.Y);
                    SpawnAbyssalMawDust(npc, data, true);
                    if (data.AttackTimer == 0 && authority)
                    {
                        data.MawPreviousMouth = MouthPosition(npc);
                        data.Attack = GreatSerpentHead.AttackState.MawSnap;
                        //RunAbyssalAttack decrements before dispatch; the extra entry tick gives exactly
                        //16 moving/damaging updates, followed by a harmless wait if a phase packet is late.
                        data.AttackTimer = MawSnapTicks + 1;
                        npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.MawSnap:
                {
                    SetCommittedPoise(poise);
                    if (data.AttackTimer == 0)
                    {
                        //A client waiting for the recovery packet cannot extend the advertised 16t hit window.
                        npc.damage = 0;
                        npc.velocity = Vector2.Zero;
                    }

                    data.MawPreviousMouth = MouthPosition(npc);
                    bool hitTerrain = false;
                    if (data.AttackTimer > 0)
                    {
                        hitTerrain = AdvanceLunge(npc, data);
                        npc.damage = MawContactDamage;
                        SpawnAbyssalMawDust(npc, data, false);
                        if (hitTerrain)
                        {
                            npc.damage = 0;
                            npc.velocity = Vector2.Zero;
                        }
                    }
                    if ((hitTerrain || data.AttackTimer == 0) && authority)
                    {
                        npc.damage = 0;
                        npc.velocity *= 0.2f;
                        data.Attack = GreatSerpentHead.AttackState.MawRecover;
                        data.AttackTimer = MawRecoverTicks;
                        npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.MoltRecover:
                case GreatSerpentHead.AttackState.MawRecover:
                {
                    ClearAttackPoise(poise);
                    RunRecovery(npc);
                    if (data.AttackTimer == 0 && authority)
                    {
                        EndAttack(npc, data, poise);
                    }
                    break;
                }
            }
        }

        static void SpawnAbyssalMawDust(NPC npc, GreatSerpentHead data, bool gathering)
        {
            if (Main.dedServ)
            {
                return;
            }

            Vector2 mouth = MouthPosition(npc) + npc.velocity;
            Vector2 forward = HeadForward(npc);
            float charge = 1f;
            if (data.Attack == GreatSerpentHead.AttackState.MawInhale)
            {
                charge = 1f - data.AttackTimer / (float)MawInhaleTicks;
            }

            Lighting.AddLight(mouth, new Vector3(0.9f, 0.08f, 0.18f) * (0.35f + charge * 0.65f));
            int bodyCount = 4;
            if (gathering)
            {
                bodyCount = 1 + (int)(charge * 3f);
            }

            for (int i = 0; i < bodyCount; i++)
            {
                Vector2 position;
                Vector2 velocity;
                if (gathering)
                {
                    float gatherRange = 120f;
                    if (data.Attack == GreatSerpentHead.AttackState.MawLock)
                    {
                        gatherRange = 32f;
                    }

                    Vector2 offset = forward.RotatedByRandom(0.7f) * Main.rand.NextFloat(20f, gatherRange);
                    position = mouth + offset;
                    velocity = -offset * 0.11f;
                }
                else
                {
                    position = mouth - npc.velocity * (i / (float)bodyCount);
                    velocity = -forward * Main.rand.NextFloat(1f, 3f);
                }

                Dust body = Dust.NewDustPerfect(position, DustID.RedTorch, velocity, 45, default, Main.rand.NextFloat(0.95f, 1.45f));
                body.noGravity = true;
            }

            for (int i = 0; i < 2; i++)
            {
                Vector2 offset = Main.rand.NextVector2Circular(10f, 10f);
                Dust spark = Dust.NewDustPerfect(mouth + offset, DustID.TintableDustLighted, -forward * 2.5f, 10, new Color(255, 120, 130), 0.7f);
                spark.noGravity = true;
            }

            if (data.AttackTimer % 2 == 0)
            {
                Dust haze = Dust.NewDustPerfect(mouth + forward * 18f, DustID.Smoke, -forward * 1.5f, 150, new Color(45, 15, 30), 0.65f);
                haze.noGravity = true;
                haze.noLight = true;
                haze.fadeIn = 1.4f;
            }

        }

        internal static void SpawnAbyssalMawBurst(Vector2 position, Vector2 forward)
        {
            if (Main.dedServ)
            {
                return;
            }

            for (int i = 0; i < 24; i++)
            {
                Vector2 velocity = forward.RotatedByRandom(0.8f) * Main.rand.NextFloat(2f, 6f);
                Dust body = Dust.NewDustPerfect(position, DustID.RedTorch, velocity, 40, default, Main.rand.NextFloat(0.95f, 1.55f));
                body.noGravity = true;
            }

            for (int i = 0; i < 14; i++)
            {
                Vector2 velocity = forward.RotatedByRandom(0.6f) * Main.rand.NextFloat(5f, 10f);
                Dust spark = Dust.NewDustPerfect(position, DustID.TintableDustLighted, velocity, 10, new Color(255, 160, 150), Main.rand.NextFloat(0.55f, 0.9f));
                spark.noGravity = true;
            }

            for (int i = 0; i < 10; i++)
            {
                Vector2 velocity = forward.RotatedByRandom(1f) * Main.rand.NextFloat(0.5f, 2f);
                Dust haze = Dust.NewDustPerfect(position, DustID.Smoke, velocity, 150, new Color(45, 15, 30), Main.rand.NextFloat(0.55f, 0.8f));
                haze.noGravity = true;
                haze.noLight = true;
                haze.fadeIn = 1.4f;
            }
        }

        static void RunAttack(NPC npc, GreatSerpentHead data, tsorcRevampGlobalNPC poise)
        {
            if (data.IsAbyssalAttack)
            {
                RunAbyssalAttack(npc, data, poise);
                return;
            }

            Player player = Main.player[npc.target];
            data.AttackTimer--;

            //Cancel a WIND-UP (only the *Telegraph phases) if the player has left range/LOS -- the actual strike
            //(lunge / sweep / spit combo) is committed and always finishes. This is the "cancel attacks when the
            //player goes out of range unless already committed" behaviour.
            bool telegraphing = data.IsTelegraphing;
            if (telegraphing)
            {
                bool inRange = Vector2.Distance(npc.Center, player.Center) <= (FarAttackRangeTiles + 8) * TileSize
                    && Collision.CanHit(npc.position, npc.width, npc.height, player.position, player.width, player.height);
                if (!inRange)
                {
                    EndAttack(npc, data, poise);
                    RunRecovery(npc);
                    return;
                }

                //Phantom / Cloak Double-Strike tell: while cloaked, flash a bright predatory eye glint during the
                //commit window so attacks launched from invisibility remain fair and readable in the dark.
                if (data.CloakAlphaTarget > 0 && data.AttackTimer <= TelegraphCommitTicks && !Main.dedServ)
                {
                    Vector2 eyePos = EyePosition(npc);
                    Lighting.AddLight(eyePos, 0.75f, 0.3f, 0.95f);
                    Color glintColor = tsorcRevampWorld.SuperHardMode ? new Color(255, 80, 145) : new Color(220, 140, 255);
                    for (int i = 0; i < 2; i++)
                    {
                        Dust glint = Dust.NewDustPerfect(
                            eyePos + Main.rand.NextVector2Circular(3f, 3f),
                            DustID.AncientLight,
                            Main.rand.NextVector2Circular(1.4f, 1.4f),
                            0,
                            glintColor,
                            Main.rand.NextFloat(0.65f, 0.95f));
                        glint.noGravity = true;
                    }
                }
            }

            switch (data.Attack)
            {
                case GreatSerpentHead.AttackState.BiteTelegraph:
                {
                    SetTelegraphPoise(poise, data.AttackTimer);
                    HoldArch(npc, data, player, BiteArchPixels);
                    if (data.AttackTimer == TelegraphCommitTicks)
                    {
                        Color flashColor = data.FeintToTailStab ? Color.MediumPurple : Color.White;
                        tsorcRevampAIs.SpawnTelegraphFlash(npc, flashColor, EyePosition(npc));
                        Terraria.Audio.SoundEngine.PlaySound(SoundID.NPCHit23, npc.Center);
                    }
                    if (data.AttackTimer <= 0)
                    {
                        data.Attack = GreatSerpentHead.AttackState.BiteLunge;
                        float stopShort = data.FeintToTailStab ? FeintStopShortPixels : 0f;
                        data.AttackTimer = StartLunge(npc, data, player, BiteLungeSpeed, BiteLungeTicks, stopShort);
                        Terraria.Audio.SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.8f, PitchVariance = 0.2f }, npc.Center);
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.BiteLunge:
                {
                    SetCommittedPoise(poise);
                    bool hitTerrain = AdvanceLunge(npc, data);
                    npc.damage = BiteContactDamage; //head contact damage is ON only during the lunge
                    if (hitTerrain || data.AttackTimer <= 0)
                    {
                        npc.velocity *= 0.25f;
                        if (data.FeintToTailStab)
                        {
                            //Feint complete: cancel into a single fast Tail Stab while the player watches the head.
                            data.FeintToTailStab = false;
                            data.Attack = GreatSerpentHead.AttackState.None;
                            data.MouthTransitionTimer = 0;
                            ClearAttackPoise(poise);
                            if (Main.netMode != NetmodeID.MultiplayerClient)
                            {
                                StartTailStab(npc, data, player, singleFeint: true);
                            }
                            break;
                        }

                        if (TryChainTailStabAfterLunge(npc, data, player, poise))
                        {
                            break;
                        }

                        data.Attack = GreatSerpentHead.AttackState.BiteRecover;
                        data.AttackTimer = BiteRecoverTicks;
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.BiteRecover:
                {
                    ClearAttackPoise(poise);
                    RunRecovery(npc);
                    if (data.AttackTimer <= 0)
                    {
                        EndAttack(npc, data, poise);
                    }
                    break;
                }

                case GreatSerpentHead.AttackState.PounceTelegraph:
                {
                    SetTelegraphPoise(poise, data.AttackTimer);
                    HoldArch(npc, data, player, PounceRaisePixels);
                    SpawnMouthVenomDust(npc);
                    if (data.AttackTimer == TelegraphCommitTicks)
                    {
                        tsorcRevampAIs.SpawnTelegraphFlash(npc, Color.White, EyePosition(npc));
                        Terraria.Audio.SoundEngine.PlaySound(SoundID.NPCHit23, npc.Center);
                    }
                    if (data.AttackTimer <= 0)
                    {
                        data.Attack = GreatSerpentHead.AttackState.PounceLunge;
                        data.AttackTimer = StartLunge(npc, data, player, PounceLungeSpeed, PounceLungeTicks);
                        npc.damage = PounceContactDamage;
                        Terraria.Audio.SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.9f, Pitch = -0.2f }, npc.Center);
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.PounceLunge:
                {
                    SetCommittedPoise(poise);
                    bool hitTerrain = AdvanceLunge(npc, data);
                    npc.damage = PounceContactDamage; //ON every tick of the lunge (baseline is reset to 0 each tick)
                    SpawnMouthVenomDust(npc);
                    if (hitTerrain || data.AttackTimer <= 0)
                    {
                        npc.velocity *= 0.25f;
                        if (TryChainTailStabAfterLunge(npc, data, player, poise))
                        {
                            break;
                        }

                        data.Attack = GreatSerpentHead.AttackState.PounceRecover;
                        data.AttackTimer = PounceRecoverTicks;
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.PounceRecover:
                {
                    ClearAttackPoise(poise);
                    RunRecovery(npc);
                    if (data.AttackTimer <= 0)
                    {
                        EndAttack(npc, data, poise);
                    }
                    break;
                }

                case GreatSerpentHead.AttackState.BreathTelegraph:
                {
                    SetTelegraphPoise(poise, data.AttackTimer);
                    HoldArch(npc, data, player, BreathArchPixels);

                    Vector2 mouthPos = MouthPosition(npc);

                    // Track aim until commit so the player can read the locked sweep axis during the final 25 ticks.
                    if (data.AttackTimer > TelegraphCommitTicks)
                    {
                        data.BreathBaseAngle = (player.Center - mouthPos).ToRotation();
                    }

                    bool isSuperHardMode = tsorcRevampWorld.SuperHardMode;

                    if (!Main.dedServ)
                    {
                        float chargeProgress = 1f - data.AttackTimer / (float)BreathTelegraphTicks;
                        float chargeScale = MathHelper.Lerp(1.1f, 2.1f, chargeProgress);
                        Vector2 aimDir = data.BreathBaseAngle.ToRotationVector2();

                        // Converging inhale ring pulling into the jaws so the breath windup is unmistakable.
                        for (int i = 0; i < 2; i++)
                        {
                            float ringAngle = Main.rand.NextFloat(MathHelper.TwoPi);
                            float ringDist = Main.rand.NextFloat(26f, 56f) * (1.15f - 0.55f * chargeProgress);
                            Vector2 spawnPos = mouthPos + ringAngle.ToRotationVector2() * ringDist;
                            Vector2 pullVel = (mouthPos - spawnPos) * 0.14f + npc.velocity;

                            if (isSuperHardMode)
                            {
                                int dustType = Main.rand.NextBool(3) ? DustID.Wraith : DustID.TintableDustLighted;
                                Color dustColor = dustType == DustID.Wraith ? default : new Color(255, 64, 140);
                                Dust inhaleDust = Dust.NewDustPerfect(spawnPos, dustType, pullVel, 90, dustColor, chargeScale * 0.85f);
                                inhaleDust.noGravity = true;
                            }
                            else
                            {
                                int dustType = Main.rand.NextBool(3) ? DustID.InfernoFork : DustID.Torch;
                                Dust inhaleDust = Dust.NewDustPerfect(spawnPos, dustType, pullVel, 80, default, chargeScale);
                                inhaleDust.noGravity = true;
                            }
                        }

                        // Growing flame core at the mouth plus short-range warning sparks along the aim vector.
                        Vector2 sparkVel = aimDir.RotatedByRandom(0.22f) * Main.rand.NextFloat(2.5f, 6.5f);
                        if (isSuperHardMode)
                        {
                            Dust coreDust = Dust.NewDustPerfect(mouthPos, DustID.Blood, sparkVel * 0.5f, 70, default, chargeScale);
                            coreDust.noGravity = true;
                            Lighting.AddLight(mouthPos, 0.85f * chargeProgress, 0.12f * chargeProgress, 0.35f * chargeProgress);
                        }
                        else
                        {
                            Dust coreDust = Dust.NewDustPerfect(mouthPos, DustID.Torch, sparkVel, 70, default, chargeScale * 1.15f);
                            coreDust.noGravity = true;
                            Lighting.AddLight(mouthPos, 0.9f * chargeProgress, 0.45f * chargeProgress, 0.1f * chargeProgress);
                        }
                    }

                    if (data.AttackTimer == TelegraphCommitTicks)
                    {
                        Color flashColor = Color.OrangeRed;
                        if (isSuperHardMode)
                        {
                            flashColor = new Color(232, 30, 86);
                        }

                        tsorcRevampAIs.SpawnTelegraphFlash(npc, flashColor, mouthPos);
                    }

                    if (data.AttackTimer <= 0)
                    {
                        data.Attack = GreatSerpentHead.AttackState.BreathSweep;
                        data.AttackTimer = BreathSweepTicks;
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.BreathSweep:
                {
                    SetCommittedPoise(poise);
                    npc.velocity *= 0.9f; //hold roughly still while sweeping
                    float progress = 1f - data.AttackTimer / (float)BreathSweepTicks;
                    float angle = data.BreathBaseAngle + MathHelper.Lerp(-BreathSweepHalfAngle, BreathSweepHalfAngle, progress);
                    //Head faces the breath horizontally (clamped level); the breath itself sweeps up/down freely.
                    AimHead(npc, (float)Math.Cos(angle), (float)Math.Sin(angle));

                    bool isSuperHardMode = tsorcRevampWorld.SuperHardMode;

                    if (data.AttackTimer % 3 == 0 && Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        Vector2 breathVelocity = angle.ToRotationVector2() * 10f;
                        if (isSuperHardMode)
                        {
                            // ai[1] = 1f selects breath-stream mode on DestinedDeathBreath (inflicts DestinedDeath debuff).
                            Projectile.NewProjectile(
                                npc.GetSource_FromThis(),
                                MouthPosition(npc),
                                breathVelocity,
                                ModContent.ProjectileType<DestinedDeathBreath>(),
                                ExpertDamage.Projectile(BreathExpertDamage),
                                1f,
                                Main.myPlayer,
                                0f,
                                1f);
                        }
                        else
                        {
                            Projectile.NewProjectile(
                                npc.GetSource_FromThis(),
                                MouthPosition(npc),
                                breathVelocity,
                                ModContent.ProjectileType<FireBreath>(),
                                ExpertDamage.Projectile(BreathExpertDamage),
                                1f,
                                Main.myPlayer);
                        }
                    }
                    if (data.AttackTimer % 12 == 0)
                    {
                        Terraria.Audio.SoundEngine.PlaySound(SoundID.Item34 with { Volume = 0.3f, Pitch = -0.5f }, npc.Center);
                    }
                    if (data.AttackTimer <= 0)
                    {
                        data.Attack = GreatSerpentHead.AttackState.BreathRecover;
                        data.AttackTimer = BreathRecoverTicks;
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.BreathRecover:
                {
                    ClearAttackPoise(poise);
                    RunRecovery(npc);
                    if (data.AttackTimer <= 0)
                    {
                        EndAttack(npc, data, poise);
                    }
                    break;
                }

                case GreatSerpentHead.AttackState.SpitTelegraph:
                {
                    //The whole 25-tick window is the commit (flash already fired at entry)
                    SetCommittedPoise(poise);
                    HoldArch(npc, data, player, BreathArchPixels);
                    if (data.AttackTimer <= 0)
                    {
                        data.Attack = GreatSerpentHead.AttackState.SpitCombo;
                        data.SpitTick = 0;
                        SpitEvent[] pattern = SpitPatterns[data.SpitVariation];
                        data.AttackTimer = pattern[pattern.Length - 1].Tick + 1;
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.SpitCombo:
                {
                    SetCommittedPoise(poise);
                    npc.velocity *= 0.9f;
                    int dirToPlayer = player.Center.X >= npc.Center.X ? 1 : -1;
                    npc.direction = dirToPlayer;
                    AimHead(npc, player.Center.X - npc.Center.X, player.Center.Y - npc.Center.Y);

                    SpitEvent[] pattern = SpitPatterns[data.SpitVariation];
                    foreach (SpitEvent evt in pattern)
                    {
                        if (evt.Tick == data.SpitTick)
                        {
                            FireSpitEvent(npc, player, evt);
                        }
                    }
                    data.SpitTick++;
                    if (data.AttackTimer <= 0)
                    {
                        data.Attack = GreatSerpentHead.AttackState.SpitRecover;
                        data.AttackTimer = SpitPatternRecovery[data.SpitVariation];
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.SpitRecover:
                {
                    ClearAttackPoise(poise);
                    RunRecovery(npc);
                    if (data.AttackTimer <= 0)
                    {
                        EndAttack(npc, data, poise);
                    }
                    break;
                }

                //-- Coiling Constriction / Defensive Ring --
                case GreatSerpentHead.AttackState.CoilTelegraph:
                {
                    SetTelegraphPoise(poise, data.AttackTimer);
                    HoldArch(npc, data, player, CoilArchPixels);
                    if (!Main.dedServ)
                    {
                        float charge = 1f - data.AttackTimer / (float)CoilTelegraphTicks;
                        for (int i = 0; i < 2; i++)
                        {
                            float angle = Main.rand.NextFloat(MathHelper.TwoPi);
                            float dist = Main.rand.NextFloat(38f, 84f) * (1.15f - 0.55f * charge);
                            Vector2 spawnPos = npc.Center + angle.ToRotationVector2() * dist;
                            Vector2 pullVel = (npc.Center - spawnPos) * 0.12f;
                            int dustType = i == 0 ? DustID.AncientLight : DustID.Venom;
                            Color dustColor = i == 0 ? new Color(180, 70, 255) : default;
                            Dust coilDust = Dust.NewDustPerfect(spawnPos, dustType, pullVel, 50, dustColor, MathHelper.Lerp(0.9f, 1.35f, charge));
                            coilDust.noGravity = true;
                        }
                    }

                    if (data.AttackTimer == TelegraphCommitTicks)
                    {
                        tsorcRevampAIs.SpawnTelegraphFlash(npc, Color.Purple, EyePosition(npc));
                        Terraria.Audio.SoundEngine.PlaySound(SoundID.NPCHit23, npc.Center);
                    }

                    if (data.AttackTimer <= 0)
                    {
                        data.Attack = GreatSerpentHead.AttackState.CoilBurst;
                        data.AttackTimer = CoilBurstTicks;
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.CoilBurst:
                {
                    SetCommittedPoise(poise);
                    npc.velocity.X *= 0.85f;
                    SnapHeadToGround(npc, GroundFollowLerp);
                    AimHead(npc, player.Center.X - npc.Center.X, 0f);

                    if (data.AttackTimer == CoilBurstTicks - 1)
                    {
                        if (!Main.dedServ)
                        {
                            Terraria.Audio.SoundEngine.PlaySound(SoundID.Item74 with { Volume = 0.85f, Pitch = -0.25f }, npc.Center);
                            //3-layer radial venom burst (body + fast sparks + billowing smoke).
                            for (int i = 0; i < 36; i++)
                            {
                                Vector2 dir = Main.rand.NextVector2Unit();
                                Dust body = Dust.NewDustPerfect(npc.Center + dir * Main.rand.NextFloat(8f, 24f), DustID.AncientLight, dir * Main.rand.NextFloat(3f, 7.5f), 45, new Color(180, 70, 255), Main.rand.NextFloat(0.95f, 1.45f));
                                body.noGravity = true;
                            }
                            for (int i = 0; i < 18; i++)
                            {
                                Vector2 dir = Main.rand.NextVector2Unit();
                                Dust spark = Dust.NewDustPerfect(npc.Center + dir * Main.rand.NextFloat(4f, 16f), DustID.Venom, dir * Main.rand.NextFloat(6.5f, 11f), 30, default, Main.rand.NextFloat(0.65f, 1.0f));
                                spark.noGravity = true;
                            }
                            for (int i = 0; i < 12; i++)
                            {
                                Vector2 dir = Main.rand.NextVector2Unit();
                                Dust mist = Dust.NewDustPerfect(npc.Center + dir * Main.rand.NextFloat(8f, 22f), DustID.Smoke, dir * Main.rand.NextFloat(1.2f, 3.2f), 150, new Color(105, 45, 150), Main.rand.NextFloat(0.6f, 0.8f));
                                mist.noGravity = true;
                                mist.noLight = true;
                                mist.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                            }
                        }

                        if (Main.netMode != NetmodeID.MultiplayerClient)
                        {
                            //Upward radial fan (-155 deg to -25 deg) so shells arc out both sides into AcidPools without spawning into the floor.
                            const int RingCount = 8;
                            for (int i = 0; i < RingCount; i++)
                            {
                                float frac = i / (float)(RingCount - 1);
                                float angle = MathHelper.ToRadians(MathHelper.Lerp(-155f, -25f, frac));
                                float speed = MathHelper.Lerp(8.5f, 10.5f, (i % 2) * 0.7f);
                                Vector2 shotVel = angle.ToRotationVector2() * speed;
                                Projectile.NewProjectile(npc.GetSource_FromAI(), npc.Center, shotVel, ModContent.ProjectileType<VenomSpit>(), ExpertDamage.Projectile(SpitExpertDamage), 1f, Main.myPlayer, SpitLobGravity);
                            }
                        }
                    }

                    if (data.AttackTimer <= 0)
                    {
                        data.Attack = GreatSerpentHead.AttackState.CoilRecover;
                        data.AttackTimer = CoilRecoverTicks;
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.CoilRecover:
                {
                    ClearAttackPoise(poise);
                    RunRecovery(npc);
                    if (data.AttackTimer <= 0)
                    {
                        EndAttack(npc, data, poise);
                    }
                    break;
                }

                //-- Venom Mortar / Acid Rain Barrage --
                case GreatSerpentHead.AttackState.MortarTelegraph:
                {
                    SetTelegraphPoise(poise, data.AttackTimer);
                    HoldArch(npc, data, player, MortarArchPixels);
                    int facingDir = player.Center.X >= npc.Center.X ? 1 : -1;

                    //Rear up to lob when there's sky above; under a low roof the shells go direct, so aim the head at the player.
                    if (HasOverheadClearance(npc, MortarLobRoomTiles))
                    {
                        AimHead(npc, facingDir, -2.5f);
                    }
                    else
                    {
                        AimHead(npc, player.Center.X - npc.Center.X, player.Center.Y - npc.Center.Y);
                    }

                    if (!Main.dedServ)
                    {
                        Vector2 mouthPos = MouthPosition(npc);
                        for (int i = 0; i < 2; i++)
                        {
                            Vector2 offset = Main.rand.NextVector2CircularEdge(26f, 26f);
                            Dust gulp = Dust.NewDustPerfect(mouthPos + offset, DustID.AncientLight, -offset * 0.14f, 50, new Color(180, 70, 255), Main.rand.NextFloat(0.95f, 1.3f));
                            gulp.noGravity = true;
                        }
                        Dust bubble = Dust.NewDustPerfect(mouthPos + Main.rand.NextVector2Circular(8f, 8f), DustID.Venom, new Vector2(0f, -Main.rand.NextFloat(1.5f, 3f)), 40, default, Main.rand.NextFloat(0.85f, 1.2f));
                        bubble.noGravity = true;
                    }

                    if (data.AttackTimer == TelegraphCommitTicks)
                    {
                        tsorcRevampAIs.SpawnTelegraphFlash(npc, Color.Purple, MouthPosition(npc));
                    }

                    if (data.AttackTimer <= 0)
                    {
                        data.Attack = GreatSerpentHead.AttackState.MortarVolley;
                        data.AttackTimer = MortarVolleyTicks;
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.MortarVolley:
                {
                    SetCommittedPoise(poise);
                    HoldArch(npc, data, player, MortarArchPixels);
                    int facingDir = player.Center.X >= npc.Center.X ? 1 : -1;
                    if (HasOverheadClearance(npc, MortarLobRoomTiles))
                    {
                        AimHead(npc, facingDir, -2.5f);
                    }
                    else
                    {
                        AimHead(npc, player.Center.X - npc.Center.X, player.Center.Y - npc.Center.Y);
                    }

                    int elapsed = MortarVolleyTicks - data.AttackTimer;
                    if (elapsed % MortarShellInterval == 0)
                    {
                        int shellIndex = elapsed / MortarShellInterval;
                        if (shellIndex < MortarShellCount)
                        {
                            Vector2 mouthPos = MouthPosition(npc);
                            if (!Main.dedServ)
                            {
                                Terraria.Audio.SoundEngine.PlaySound(SoundID.Item17 with { Volume = 0.7f, Pitch = -0.35f }, mouthPos);
                                for (int i = 0; i < 6; i++)
                                {
                                    Dust puff = Dust.NewDustPerfect(mouthPos, DustID.Venom, new Vector2(facingDir * Main.rand.NextFloat(1f, 3.5f), -Main.rand.NextFloat(2.5f, 5.5f)), 45, default, Main.rand.NextFloat(0.9f, 1.3f));
                                    puff.noGravity = true;
                                }
                            }

                            if (Main.netMode != NetmodeID.MultiplayerClient)
                            {
                                //Solve ballistic horizontal speed for gravity = 0.25 so shells carpet from 6 tiles before
                                //to 10 tiles past the player's current X with staggered high-arc landing times.
                                float frac = shellIndex / (float)(MortarShellCount - 1);
                                float landX = player.Center.X + facingDir * MathHelper.Lerp(-96f, 160f, frac);
                                float dy = player.Center.Y - mouthPos.Y;

                                //Candidate apexes, highest first: the shell's own staggered arc, then the lower fallbacks.
                                //The first that keeps vx in range AND clears the terrain (no ceiling/overhang) is fired.
                                float[] launchVyOptions = new float[MortarFallbackLaunchVy.Length + 1];
                                launchVyOptions[0] = -13f - shellIndex * 0.45f;
                                MortarFallbackLaunchVy.CopyTo(launchVyOptions, 1);

                                bool firedLob = false;
                                foreach (float launchVy in launchVyOptions)
                                {
                                    float disc = launchVy * launchVy + 2f * SpitLobGravity * dy;
                                    if (disc < 0f)
                                    {
                                        continue; //this apex can't even get up to the player's height
                                    }

                                    float flightTicks = (-launchVy + (float)Math.Sqrt(disc)) / SpitLobGravity;
                                    float launchVx = (landX - mouthPos.X) / Math.Max(20f, flightTicks);
                                    if (Math.Abs(launchVx) > MortarMaxLaunchVx)
                                    {
                                        break; //can't reach that far at this apex; a lower apex flies shorter and needs even more vx
                                    }

                                    Vector2 mortarVel = new Vector2(launchVx, launchVy);
                                    if (!LobPathClear(mouthPos, mortarVel, SpitLobGravity, player.Center.Y))
                                    {
                                        continue;
                                    }

                                    Projectile.NewProjectile(npc.GetSource_FromAI(), mouthPos, mortarVel, ModContent.ProjectileType<VenomSpit>(), ExpertDamage.Projectile(SpitExpertDamage), 1f, Main.myPlayer, SpitLobGravity);
                                    firedLob = true;
                                    break;
                                }

                                //No arc fits under the roof: fire straight at the player instead, alternating a small spread.
                                if (!firedLob)
                                {
                                    float spreadSign = shellIndex % 2 == 0 ? -1f : 1f;
                                    float spreadRadians = MathHelper.ToRadians(MortarDirectSpreadDeg * spreadSign);
                                    float directAngle = (player.Center - mouthPos).ToRotation() + spreadRadians;
                                    Vector2 directVel = directAngle.ToRotationVector2() * SpitStraightSpeed;
                                    Projectile.NewProjectile(npc.GetSource_FromAI(), mouthPos, directVel, ModContent.ProjectileType<VenomSpit>(), ExpertDamage.Projectile(SpitExpertDamage), 1f, Main.myPlayer, 0f);
                                }
                            }
                        }
                    }

                    if (data.AttackTimer <= 0)
                    {
                        data.Attack = GreatSerpentHead.AttackState.MortarRecover;
                        data.AttackTimer = MortarRecoverTicks;
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.MortarRecover:
                {
                    ClearAttackPoise(poise);
                    RunRecovery(npc);
                    if (data.AttackTimer <= 0)
                    {
                        EndAttack(npc, data, poise);
                    }
                    break;
                }

                //-- SHM-Only Destined Death Ground Fissure (just ground in front) --
                case GreatSerpentHead.AttackState.FissureTelegraph:
                {
                    SetTelegraphPoise(poise, data.AttackTimer);
                    HoldArch(npc, data, player, FissureArchPixels);
                    int facingDir = player.Center.X >= npc.Center.X ? 1 : -1;
                    data.Facing = facingDir;
                    npc.direction = facingDir;

                    if (!Main.dedServ)
                    {
                        float charge = 1f - data.AttackTimer / (float)FissureTelegraphTicks;
                        Vector2 mouthPos = MouthPosition(npc);
                        Lighting.AddLight(mouthPos, 0.9f * charge, 0.1f * charge, 0.3f * charge);
                        for (int i = 0; i < 2; i++)
                        {
                            Vector2 offset = Main.rand.NextVector2CircularEdge(48f * (1.15f - 0.55f * charge), 48f * (1.15f - 0.55f * charge));
                            int dustType = i == 0 ? DustID.TintableDustLighted : DustID.Blood;
                            Color dustColor = i == 0 ? new Color(255, 64, 140) : default;
                            Dust gather = Dust.NewDustPerfect(mouthPos + offset, dustType, -offset * 0.14f, 55, dustColor, MathHelper.Lerp(0.95f, 1.45f, charge));
                            gather.noGravity = true;
                        }
                        if (data.AttackTimer % 2 == 0)
                        {
                            Dust soot = Dust.NewDustPerfect(mouthPos + Main.rand.NextVector2Circular(18f, 18f), DustID.Wraith, new Vector2(0f, -1.2f), 145, default, 0.65f);
                            soot.noGravity = true;
                            soot.noLight = true;
                            soot.fadeIn = 1.25f;
                        }
                    }

                    if (data.AttackTimer == TelegraphCommitTicks)
                    {
                        tsorcRevampAIs.SpawnTelegraphFlash(npc, new Color(232, 30, 86), MouthPosition(npc));
                        Terraria.Audio.SoundEngine.PlaySound(SoundID.NPCHit23 with { Pitch = -0.35f }, npc.Center);
                    }

                    if (data.AttackTimer <= 0)
                    {
                        data.Attack = GreatSerpentHead.AttackState.FissureSlam;
                        data.AttackTimer = FissureSlamTicks;
                        data.FissureWaveFired = false;
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.FissureSlam:
                {
                    SetCommittedPoise(poise);
                    Vector2 slamStep = new Vector2(0f, 14f);
                    Vector2 allowedSlam = Collision.TileCollision(npc.position, slamStep, npc.width, npc.height, true, true);
                    bool hitFloor = allowedSlam.Y < slamStep.Y - 1f
                        || Collision.SolidCollision(npc.position + allowedSlam + new Vector2(0f, 4f), npc.width, npc.height);
                    npc.velocity = allowedSlam;
                    AimHead(npc, data.Facing, 1.2f);

                    if (!data.FissureWaveFired && (hitFloor || data.AttackTimer <= 8))
                    {
                        data.FissureWaveFired = true;
                        Vector2 impactOrigin = new Vector2(npc.Center.X + data.Facing * 36f, npc.Bottom.Y);

                        if (!Main.dedServ)
                        {
                            Terraria.Audio.SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.85f, Pitch = -0.3f }, impactOrigin);
                            Terraria.Audio.SoundEngine.PlaySound(SoundID.DD2_BetsyFlameBreath with { Volume = 0.65f, Pitch = -0.25f }, impactOrigin);
                            //3-layer Destined Death floor-slam burst.
                            for (int i = 0; i < 30; i++)
                            {
                                Vector2 vel = new Vector2(data.Facing * Main.rand.NextFloat(1.5f, 8.5f) + Main.rand.NextFloat(-2f, 2f), -Main.rand.NextFloat(1.5f, 6.5f));
                                Dust body = Dust.NewDustPerfect(impactOrigin + Main.rand.NextVector2Circular(18f, 6f), i % 3 == 0 ? DustID.RedTorch : DustID.Blood, vel, 55, default, Main.rand.NextFloat(1.0f, 1.55f));
                                body.noGravity = true;
                            }
                            for (int i = 0; i < 16; i++)
                            {
                                Vector2 vel = new Vector2(data.Facing * Main.rand.NextFloat(4f, 12f), -Main.rand.NextFloat(2.5f, 8f));
                                Dust spark = Dust.NewDustPerfect(impactOrigin, DustID.TintableDustLighted, vel, 25, new Color(255, 72, 150), Main.rand.NextFloat(0.6f, 0.95f));
                                spark.noGravity = true;
                            }
                            for (int i = 0; i < 12; i++)
                            {
                                Vector2 vel = new Vector2(data.Facing * Main.rand.NextFloat(0.8f, 3.5f), -Main.rand.NextFloat(0.6f, 2.2f));
                                Dust soot = Dust.NewDustPerfect(impactOrigin + Main.rand.NextVector2Circular(16f, 6f), DustID.Wraith, vel, 145, default, Main.rand.NextFloat(0.6f, 0.8f));
                                soot.noGravity = true;
                                soot.noLight = true;
                                soot.fadeIn = Main.rand.NextFloat(1.3f, 1.65f);
                            }
                        }

                        if (Main.netMode != NetmodeID.MultiplayerClient)
                        {
                            //Two staggered forward Destined Death waves crawling strictly along the ground in front.
                            Projectile.NewProjectile(npc.GetSource_FromAI(), impactOrigin, new Vector2(data.Facing * 10.5f, 0f), ModContent.ProjectileType<RedKnightGroundWave>(), ExpertDamage.Projectile(FissureExpertDamage), 2f, Main.myPlayer, FissureWaveTravelPixels);
                            Projectile.NewProjectile(npc.GetSource_FromAI(), impactOrigin - new Vector2(data.Facing * 16f, 0f), new Vector2(data.Facing * 7.5f, 0f), ModContent.ProjectileType<RedKnightGroundWave>(), ExpertDamage.Projectile(FissureExpertDamage), 2f, Main.myPlayer, FissureWaveTravelPixels);
                            npc.netUpdate = true;
                        }
                    }

                    if (data.AttackTimer <= 0)
                    {
                        data.Attack = GreatSerpentHead.AttackState.FissureRecover;
                        data.AttackTimer = FissureRecoverTicks;
                    }
                    break;
                }
                case GreatSerpentHead.AttackState.FissureRecover:
                {
                    ClearAttackPoise(poise);
                    RunRecovery(npc);
                    if (data.AttackTimer <= 0)
                    {
                        EndAttack(npc, data, poise);
                    }
                    break;
                }
            }
        }

        ///<summary>Telegraph windup: cancellable by a poise break until the last TelegraphCommitTicks, then hyper-armor.
        ///Mirrors SimpleProjectile's telegraph/commit split so the serpent plays by the same rules as FighterAI enemies.</summary>
        static void SetTelegraphPoise(tsorcRevampGlobalNPC poise, int ticksRemaining)
        {
            poise.AttackTelegraphing = ticksRemaining > TelegraphCommitTicks;
            poise.AttackCommitted = ticksRemaining <= TelegraphCommitTicks;
        }

        static void SetCommittedPoise(tsorcRevampGlobalNPC poise)
        {
            poise.AttackTelegraphing = false;
            poise.AttackCommitted = true;
        }

        static void ClearAttackPoise(tsorcRevampGlobalNPC poise)
        {
            poise.AttackTelegraphing = false;
            poise.AttackCommitted = false;
        }

        ///<summary>Neck arch: brake horizontally and ease the head up toward the anchor height minus archPixels.
        ///The front-free chain segments trace the raised curve on their own -- the taller the raise, the more S it reads.</summary>
        static void HoldArch(NPC npc, GreatSerpentHead data, Player player, float archPixels)
        {
            npc.velocity.X *= 0.9f;
            npc.velocity.Y = 0f;
            float nextY = MathHelper.Lerp(npc.position.Y, data.AttackAnchorY - archPixels, 0.08f);
            Vector2 riseMove = Collision.TileCollision(npc.position, new Vector2(0f, nextY - npc.position.Y), npc.width, npc.height, true, true);
            npc.position.Y += riseMove.Y;
            npc.direction = player.Center.X >= npc.Center.X ? 1 : -1;
            AimHead(npc, player.Center.X - npc.Center.X, player.Center.Y - npc.Center.Y);
        }

        //Lunge reach: aim THROUGH the player and stop LungeOvershootPixels past where they stood, so a lunge that's on
        //time always connects and the answer is to dodge, never to wait it out. Duration is solved from that distance,
        //capped so a lunge from very far away doesn't turn into an absurdly long committed dash.
        const float LungeOvershootPixels = 112f; //7 tiles past the player's centre
        const int MinLungeTicks = 10;
        const int MaxLungeExtraTicks = 60;

        //When the lunge line runs into a floor or ceiling, the head slides along it at full speed (AdvanceLunge) as long
        //as the line is at least this horizontal; a near-vertical lunge into the ground just ends.
        const float LungeMinSlideFraction = 0.3f;
        const float LungeStepUpPixels = 32f; //a 1-2 tile step in the slide lane is ridden over, not treated as a wall

        ///<summary>Locks a straight-line lunge at the player's CURRENT position (no homing -- dodge by moving off
        ///the line) and returns how many ticks it runs: long enough to reach LungeOvershootPixels past them. When
        ///stopShortPixels > 0 (Feint Lunge), caps duration to brake short of the player before chaining.</summary>
        static int StartLunge(NPC npc, GreatSerpentHead data, Player player, float speed, int baseDuration, float stopShortPixels = 0f)
        {
            //Lead a moving player: aim where they'll be after the lunge's travel time (capped at LungeMaxLeadTicks), still
            //locked at launch. A standing player is aimed at directly; stopping, turning back or rolling dodges a lead.
            //The feint deliberately aims at the player's current spot (it brakes short anyway).
            Vector2 aimPoint = player.Center;
            if (stopShortPixels <= 0f)
            {
                float directDistance = Vector2.Distance(player.Center, npc.Center);
                float leadTicks = MathHelper.Clamp(directDistance / speed, 0f, LungeMaxLeadTicks);
                aimPoint += player.velocity * leadTicks;
            }

            Vector2 toPlayer = aimPoint - npc.Center;
            float dist = toPlayer.Length();
            if (dist < 1f)
            {
                toPlayer = new Vector2(npc.direction, 0f);
                dist = 0f;
            }
            else
            {
                toPlayer /= dist;
            }
            data.LungeVelocity = toPlayer * speed; //locked at launch, no homing -- dodge by moving off the line

            if (stopShortPixels > 0f)
            {
                float feintDist = Math.Max(32f, dist - stopShortPixels);
                int feintTicks = (int)Math.Ceiling(feintDist / speed);
                return Math.Clamp(feintTicks, 6, baseDuration + MaxLungeExtraTicks);
            }

            //The old rule ran the full base duration whenever the player was inside it (and only 1.15x the distance
            //beyond), but the lunge was also cancelled at the first floor contact, so most bites from the raised arch
            //ended 2-6 tiles short (log: 9.5 of 15.4, 8.1 of 10.5 tiles travelled).
            float travel = dist + LungeOvershootPixels;
            int lungeTicks = (int)Math.Ceiling(travel / speed);
            return Math.Clamp(lungeTicks, MinLungeTicks, baseDuration + MaxLungeExtraTicks);
        }

        ///<summary>
        ///One tick of a Bite/Pounce lunge along the locked LungeVelocity. Collision uses the head's terrain box (the same
        ///test BlockHeadAtTerrain runs afterwards). If the straight line is blocked by a floor or ceiling, the head
        ///slides along it horizontally at full lunge speed, riding over a step of up to LungeStepUpPixels, so a strike
        ///aimed down at a grounded player keeps its reach instead of stopping where the line meets the floor.
        ///Returns true when it hit a real wall (or a near-vertical lunge met the ground) and the lunge should end.
        ///</summary>
        static bool AdvanceLunge(NPC npc, GreatSerpentHead data)
        {
            Vector2 desiredLunge = data.LungeVelocity;
            if (IsInWater(npc))
            {
                desiredLunge *= WaterLungeMultiplier;
            }

            Vector2 boxTopLeft = HeadTerrainBoxTopLeft(npc.position, npc.width, npc.height);
            if (!HeadTerrainBoxBlocked(boxTopLeft + desiredLunge))
            {
                npc.velocity = desiredLunge;
                AimHead(npc, desiredLunge.X, desiredLunge.Y);
                return false;
            }

            float lungeSpeed = desiredLunge.Length();
            float horizontalShare = Math.Abs(desiredLunge.X) / Math.Max(lungeSpeed, 0.001f);
            if (horizontalShare < LungeMinSlideFraction)
            {
                npc.velocity = Vector2.Zero;
                return true;
            }

            //Slide lane: full speed, horizontal. Try it flat, then lifted a half and a full step for a small rise.
            Vector2 slide = new Vector2(Math.Sign(desiredLunge.X) * lungeSpeed, 0f);
            float[] lifts = { 0f, LungeStepUpPixels * 0.5f, LungeStepUpPixels };
            foreach (float lift in lifts)
            {
                Vector2 candidate = slide - new Vector2(0f, lift);
                if (!HeadTerrainBoxBlocked(boxTopLeft + candidate))
                {
                    npc.velocity = candidate;
                    AimHead(npc, slide.X, 0f);
                    return false;
                }
            }

            npc.velocity = Vector2.Zero;
            return true;
        }

        ///<summary>
        ///End of a Bite/Pounce lunge: the server may chain straight into a single fast tail stab (the Feint's short coil)
        ///instead of the head's recovery, so the player who dodged the head gets the needle next. Needs the tail stab off
        ///cooldown and the player inside the tail's reach (StartTailStab rejects otherwise). Clients enter the recovery as
        ///usual; the server's snapshot (Attack None + TailStab Coiling) replaces it, and the tail stab branch runs first.
        ///Returns true when the tail stab started.
        ///</summary>
        static bool TryChainTailStabAfterLunge(NPC npc, GreatSerpentHead data, Player player, tsorcRevampGlobalNPC poise)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return false;
            }

            if (data.TailStabCooldown > 0 || data.TailStab != GreatSerpentHead.TailStabState.None)
            {
                return false;
            }

            float chance = LungeTailFollowUpChance;
            if (npc.life <= npc.lifeMax / 2)
            {
                chance = LowHealthLungeTailFollowUpChance;
            }

            if (Main.rand.NextFloat() >= chance)
            {
                return false;
            }

            StartTailStab(npc, data, player, singleFeint: true);
            bool started = data.TailStab != GreatSerpentHead.TailStabState.None;
            if (!started)
            {
                return false;
            }

            data.Attack = GreatSerpentHead.AttackState.None;
            data.MouthTransitionTimer = 0;
            ClearAttackPoise(poise);
            npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
            return true;
        }

        static void RunRecovery(NPC npc)
        {
            npc.velocity.X *= 0.9f;
            SnapHeadToGround(npc, GroundFollowLerp); //drives velocity.Y -- keeps the head on the surface, no sink
            AimHead(npc, -npc.spriteDirection, 0f); //settle level, keep current facing
        }

        static void EndAttack(NPC npc, GreatSerpentHead data, tsorcRevampGlobalNPC poise)
        {
            data.Attack = GreatSerpentHead.AttackState.None;
            data.MouthTransitionTimer = 0;
            data.FeintToTailStab = false;
            data.FissureWaveFired = false;
            //Clients run this transition too (it is timer-driven), but only the server rolls the gap to the next
            //attack — that roll decides when the next telegraph starts, and it arrives with the snapshot.
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                bool isLowHealth = npc.life < npc.lifeMax / 2;
                if (isLowHealth)
                {
                    data.AttackCooldown = LowHealthAttackCooldownBaseTicks + Main.rand.Next(LowHealthAttackCooldownSpreadTicks);
                }
                else
                {
                    data.AttackCooldown = AttackCooldownBaseTicks + Main.rand.Next(AttackCooldownSpreadTicks);
                }
                npc.GetGlobalNPC<tsorcRevampGlobalNPC>().RequestNetworkSnapshot();
            }
            ClearAttackPoise(poise);
        }

        //Venom drool at the jaw gap. AI runs before the head's own move this tick, so the spawn point is advanced by
        //npc.velocity; otherwise a lunging head (15+ px/tick) leaves its drool a full step behind the mouth.
        static void SpawnMouthVenomDust(NPC npc)
        {
            if (Main.dedServ)
            {
                return;
            }

            Vector2 mouth = MouthPosition(npc) + npc.velocity;
            Dust drool = Dust.NewDustPerfect(mouth + Main.rand.NextVector2Circular(4f, 4f), DustID.AncientLight, new Vector2(0f, -0.5f), 70, Color.Purple, 1.1f);
            drool.noGravity = true;
            if (Main.rand.NextBool(2))
            {
                Dust bubble = Dust.NewDustPerfect(mouth + Main.rand.NextVector2Circular(4f, 4f), DustID.Venom, new Vector2(0f, -0.8f), 120, default, 1.0f);
                bubble.noGravity = true;
            }
        }

        //Lob path check, mirroring VenomSpit's physics: 15x15 box, gravity added to velocity.Y before the move, fall speed
        //capped at 16. Stepped until the shell is falling and within LobLandingSlackPixels above the target's height --
        //landing on the floor near the target is the point, so only a hit before that (a ceiling, an overhang, the
        //lip of a ledge in the way) counts as blocked.
        const int VenomSpitSize = 15;
        const float VenomSpitMaxFallSpeed = 16f;
        const float LobLandingSlackPixels = 48f;
        const int LobSimulationMaxTicks = 300;

        static bool LobPathClear(Vector2 launchCenter, Vector2 launchVelocity, float gravity, float targetY)
        {
            Vector2 boxTopLeft = launchCenter - new Vector2(VenomSpitSize * 0.5f);
            Vector2 velocity = launchVelocity;

            for (int tick = 0; tick < LobSimulationMaxTicks; tick++)
            {
                velocity.Y = Math.Min(velocity.Y + gravity, VenomSpitMaxFallSpeed);
                boxTopLeft += velocity;

                float shellCenterY = boxTopLeft.Y + VenomSpitSize * 0.5f;
                bool falling = velocity.Y > 0f;
                bool nearLanding = falling && shellCenterY >= targetY - LobLandingSlackPixels;
                if (nearLanding)
                {
                    return true;
                }

                if (Collision.SolidCollision(boxTopLeft, VenomSpitSize, VenomSpitSize))
                {
                    return false;
                }
            }

            return true;
        }

        static void FireSpitEvent(NPC npc, Player player, SpitEvent evt)
        {
            SpawnMouthVenomDust(npc);
            Terraria.Audio.SoundEngine.PlaySound(SoundID.Item17 with { Volume = 0.5f, PitchVariance = 0.2f }, npc.Center);

            //Release spray out of the jaw gap toward the player: purple body, bright venom sparks, slow violet haze.
            if (!Main.dedServ)
            {
                Vector2 sprayOrigin = MouthPosition(npc) + npc.velocity;
                Vector2 sprayDirection = player.Center - sprayOrigin;
                if (sprayDirection.LengthSquared() < 1f)
                {
                    sprayDirection = HeadForward(npc);
                }
                sprayDirection.Normalize();

                for (int i = 0; i < 9; i++)
                {
                    Vector2 bodyVelocity = sprayDirection.RotatedByRandom(0.35f) * Main.rand.NextFloat(2f, 5.5f);
                    Dust body = Dust.NewDustPerfect(sprayOrigin, DustID.AncientLight, bodyVelocity, 45, new Color(180, 70, 255), Main.rand.NextFloat(0.95f, 1.4f));
                    body.noGravity = true;
                }

                for (int i = 0; i < 5; i++)
                {
                    Vector2 sparkVelocity = sprayDirection.RotatedByRandom(0.2f) * Main.rand.NextFloat(5f, 8.5f);
                    Dust spark = Dust.NewDustPerfect(sprayOrigin, DustID.Venom, sparkVelocity, 25, default, Main.rand.NextFloat(0.6f, 0.9f));
                    spark.noGravity = true;
                }

                for (int i = 0; i < 3; i++)
                {
                    Vector2 hazeVelocity = sprayDirection.RotatedByRandom(0.5f) * Main.rand.NextFloat(0.8f, 2f);
                    Dust haze = Dust.NewDustPerfect(sprayOrigin, DustID.Smoke, hazeVelocity, 150, new Color(105, 45, 150), Main.rand.NextFloat(0.6f, 0.8f));
                    haze.noGravity = true;
                    haze.fadeIn = 1.4f;
                }
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                return;
            }

            Vector2 mouth = MouthPosition(npc);
            for (int i = 0; i < evt.Count; i++)
            {
                //Fan multi-shot events evenly across SpreadDeg; vary lob targets so arcs don't stack
                float fan = evt.Count > 1 ? MathHelper.Lerp(-evt.SpreadDeg, evt.SpreadDeg, i / (float)(evt.Count - 1)) : 0f;
                Vector2 velocity;
                float gravity;
                Vector2 lobVelocity = Vector2.Zero;
                bool lobClear = false;
                if (evt.Lob)
                {
                    Vector2 target = player.Center + new Vector2(fan * 8f, 0f); //spread lobs land a few tiles apart
                    lobVelocity = UsefulFunctions.BallisticTrajectory(mouth, target, SpitLobSpeed, SpitLobGravity, false, true);
                    lobClear = LobPathClear(mouth, lobVelocity, SpitLobGravity, player.Center.Y);
                }

                //A lob whose arc would hit the ceiling is fired as a straight shot instead (same rule as the mortar).
                if (evt.Lob && lobClear)
                {
                    velocity = lobVelocity;
                    gravity = SpitLobGravity;
                }
                else
                {
                    float angle = (player.Center - mouth).ToRotation() + MathHelper.ToRadians(evt.AngleDeg + fan);
                    velocity = angle.ToRotationVector2() * SpitStraightSpeed;
                    gravity = 0f;
                }
                Projectile.NewProjectile(npc.GetSource_FromThis(), mouth, velocity, ModContent.ProjectileType<VenomSpit>(), ExpertDamage.Projectile(SpitExpertDamage), 1f, Main.myPlayer, gravity);
            }
        }

        //-- Diagnostics --

        ///<summary>Flip to false to silence the log once the boss is dialled in.</summary>
        public static bool DebugLogging = true;
        const int LogIntervalTicks = 5; //finer than before -- diagnosing a FAST rear-body rotation oscillation needs more resolution than a 12-tick (0.2s) sample can show
        static int _lastLogTick;

        ///<summary>
        ///Writes head state to Logs/tsorcRevamp-serpent.log (same convention as the SF4 nav log).
        ///Key tells: `act` = what the head decided this tick; `gY` = the ground row it sensed (-1 = none found,
        ///i.e. it thinks it's over a void); `obs` = obstacle height ahead; `room` = headroom above (false while
        ///it's under a ceiling); `climb` = remaining climb budget; `stuck`/`unstick` = the failsafe.
        ///</summary>
        ///<summary>
        ///Debug-only: samples one body piece deep in the "last third" of the chain (index BodySegmentCount-6,
        ///well inside the reported oscillation zone) so a fresh log can show its rotation frame-to-frame instead
        ///of only ever seeing the head's (sane-looking) numbers. Walks the chain by hop count each call --
        ///O(segments), fine at the log's throttled interval, don't call this every tick.
        ///</summary>
        static string RearSegmentSample(NPC head)
        {
            int targetIdx = Math.Max(0, GreatSerpentHead.BodySegmentCount - 6);
            NPC current = head;
            for (int hops = 0; hops <= targetIdx; hops++)
            {
                if (current.ai[0] <= 0f || (int)current.ai[0] >= Main.npc.Length)
                {
                    return " rear=n/a";
                }
                NPC next = Main.npc[(int)current.ai[0]];
                if (!next.active)
                {
                    return " rear=n/a";
                }
                current = next;
            }
            bool isTailAttackSeg = (int)current.ai[2] >= GreatSerpentHead.BodySegmentCount - GreatSerpentHead.TailAttackSegmentCount;
            GreatSerpentHead headData = head.ModNPC as GreatSerpentHead;
            bool posed = headData != null && headData.TailStab != GreatSerpentHead.TailStabState.None && isTailAttackSeg;
            return $" rear[{targetIdx}]=pos({current.Center.X / TileSize:F1},{current.Center.Y / TileSize:F1})rot={current.rotation:F2}eligible={isTailAttackSeg}posed={posed}";
        }

        ///<summary>Debug-only: the actual TAIL piece's position/rotation (not the rear[N] body sample above) --
        ///added to directly verify the tail-stab tangent fix (the tail's rotation used to freeze/go stale for
        ///the whole stab because its own segDir sample degenerated to zero; see PoseTailStabArc).</summary>
        static string TailSample(NPC head)
        {
            NPC tail = FindTail(head);
            if (tail == null)
            {
                return " tail=n/a";
            }
            return $" tail=pos({tail.Center.X / TileSize:F1},{tail.Center.Y / TileSize:F1})rot={tail.rotation:F2}dmg={tail.damage}";
        }

        static void SerpentLog(NPC npc, GreatSerpentHead data, Player player)
        {
            if (!DebugLogging || Main.dedServ)
            {
                return;
            }
            int now = (int)Main.GameUpdateCount;
            if (now - _lastLogTick < LogIntervalTicks)
            {
                return;
            }
            _lastLogTick = now;

            try
            {
                int centerTileX = (int)(npc.Center.X / TileSize);
                int feetTileY = (int)((npc.position.Y + npc.height) / TileSize);
                int headTileY = (int)(npc.position.Y / TileSize);
                int groundY = FindGroundSurfaceTileYSmoothed(centerTileX, feetTileY - GroundSnapToleranceTiles, GroundSnapToleranceTiles * 2);
                int obs = GetObstacleHeightAhead(centerTileX + data.Facing * SmallStepTiles, feetTileY, MaxClimbHeightTiles + 2);
                bool room = !IsSolidTile(centerTileX, headTileY - 1) && !IsSolidTile(centerTileX, headTileY - 2);
                bool los = Collision.CanHit(npc.position, npc.width, npc.height, player.position, player.width, player.height);
                float distTiles = Vector2.Distance(npc.Center, player.Center) / TileSize;
                //Remaining lunge travel (speed * ticks left) -- only meaningful while act=attack-BiteLunge/
                //PounceLunge; lets a log confirm a lunge's total reach actually covers distTiles at launch
                //instead of stopping short (the reported "doesn't connect at range" bug).
                float lungeReachTiles = data.LungeVelocity.Length() * data.AttackTimer / TileSize;

                string sep = System.IO.Path.DirectorySeparatorChar.ToString();
                string dir = Main.SavePath + sep + "Logs";
                System.IO.Directory.CreateDirectory(dir);
                string path = dir + sep + "tsorcRevamp-serpent.log";

                string line = $"[{DateTime.Now:HH:mm:ss}] head#{npc.whoAmI} tick={Main.GameUpdateCount}"
                    + $" pos=({npc.Center.X / TileSize:F1},{npc.Center.Y / TileSize:F1})"
                    + $" player=({player.Center.X / TileSize:F1},{player.Center.Y / TileSize:F1}) dist={distTiles:F1}"
                    + $" vel=({npc.velocity.X:F2},{npc.velocity.Y:F2})"
                    + $" face={data.Facing} rot={npc.rotation:F2} los={los}"
                    + $" act={data.LastAction}"
                    + $" gY={groundY} feetY={feetTileY} obs={obs} room={room} climb={data.ClimbBudget}"
                    + $" stuck={data.StuckTimer} stuckWander={data.StuckWanderTimer} cloak={data.CloakAlphaTarget}/{data.CloakCooldown}"
                    + $" plan={SmartSerpent4AI.DescribePlan(data)} planRes=\"{data.LastPlanResult}\""
                    + $" cross={data.CrossingOver}/{data.CrossOverCooldown}"
                    + $" atk={data.Attack}/{data.AttackTimer} atkCD={data.AttackCooldown} lungeReach={lungeReachTiles:F1}"
                    + $" stab={data.TailStab}/{data.TailStabTimer} stabCD={data.TailStabCooldown} combo={data.TailStabCombo}"
                    + $" acid={data.AcidBodyTimer}"
                    + $" bodyMaxStep={data.DebugBodyMaxStep:F3}px@{data.DebugBodyMaxStepIndex}/t{data.DebugBodyMaxStepTick}"
                    + $" bodyMaxTurn={MathHelper.ToDegrees(data.DebugBodyMaxTurn):F2}deg@{data.DebugBodyMaxTurnIndex}"
                    + RearSegmentSample(npc)
                    + TailSample(npc);
                System.IO.File.AppendAllText(path, line + Environment.NewLine);
                data.DebugBodyMaxStep = 0f;
                data.DebugBodyMaxTurn = 0f;
            }
            catch
            {
                //Diagnostics must not interrupt the fight if the log file is temporarily unavailable.
            }
        }

        //-- Tile sensing --

        ///<summary>
        ///What the serpent treats as terrain: REAL solid blocks only. Platforms (and other jump-through /
        ///solid-top tiles) are deliberately excluded.
        ///<para/>
        ///This is the fix for the boss snagging on platforms and its body zig-zagging: Main.tileSolid is true for
        ///platforms, so every segment was independently snapping to whatever platform layer happened to be nearest
        ///it, and the head read platform columns as climbable walls. A 22-segment serpent that already phases
        ///through tiles (noTileCollide + behindTiles) should just ignore them and ride the real floor.
        ///</summary>
        internal static bool IsSolidTile(int tileX, int tileY)
        {
            if (tileX < 0 || tileY < 0 || tileX >= Main.maxTilesX || tileY >= Main.maxTilesY)
            {
                return true; //treat out-of-world as blocking rather than as an open gap
            }
            Tile tile = Main.tile[tileX, tileY];
            if (!tile.HasTile || tile.IsActuated || !Main.tileSolid[tile.TileType])
            {
                return false;
            }
            if (TileID.Sets.Platforms[tile.TileType] || Main.tileSolidTop[tile.TileType])
            {
                return false; //platforms are not terrain to this boss
            }
            return true;
        }

        //-- Thin grass the serpent slithers straight through --
        //A grass tile that is only one tile thick is not a wall to this boss: it pushes through it like long grass.
        //"Thin wall" = open on both its left and right (a 1-wide pillar / fence). "Thin slab" = open above and below
        //(a 1-thick floating ledge or overhang). Slabs still hold the serpent up as a floor; pillars do not.
        static bool IsGrassTile(int tileX, int tileY)
        {
            if (!WorldGen.InWorld(tileX, tileY))
            {
                return false;
            }

            //Sets.Grass = forest/corrupt/crimson/hallowed/ash/golf grass; GrassSpecial adds jungle, mushroom and the
            //corrupt/crimson jungle grasses, so "any grass" really is any.
            Tile tile = Main.tile[tileX, tileY];
            if (!tile.HasTile)
            {
                return false;
            }

            bool isGrass = TileID.Sets.Grass[tile.TileType] || TileID.Sets.GrassSpecial[tile.TileType];
            return isGrass;
        }

        static bool IsThinGrassWall(int tileX, int tileY)
        {
            if (!IsGrassTile(tileX, tileY))
            {
                return false;
            }

            bool openLeft = !IsSolidTile(tileX - 1, tileY);
            bool openRight = !IsSolidTile(tileX + 1, tileY);
            return openLeft && openRight;
        }

        static bool IsThinGrassSlab(int tileX, int tileY)
        {
            if (!IsGrassTile(tileX, tileY))
            {
                return false;
            }

            bool openAbove = !IsSolidTile(tileX, tileY - 1);
            bool openBelow = !IsSolidTile(tileX, tileY + 1);
            return openAbove && openBelow;
        }

        ///<summary>A tile that stops the serpent's head and body moving into it: real solid terrain, except
        ///one-tile-thick grass (see IsThinGrassWall / IsThinGrassSlab), which it pushes straight through.</summary>
        internal static bool IsSerpentBlockingTile(int tileX, int tileY)
        {
            if (!IsSolidTile(tileX, tileY))
            {
                return false;
            }

            if (IsThinGrassWall(tileX, tileY) || IsThinGrassSlab(tileX, tileY))
            {
                return false;
            }

            return true;
        }

        ///<summary>A tile the serpent can rest on: real solid terrain, including a thin grass slab (a floating
        ///1-thick ledge still holds it up), but not a 1-wide grass pillar, which it passes through.</summary>
        internal static bool IsSerpentFloorTile(int tileX, int tileY)
        {
            if (!IsSolidTile(tileX, tileY))
            {
                return false;
            }

            bool isPillar = IsThinGrassWall(tileX, tileY);
            return !isPillar;
        }

        ///<summary>True when any tile under the head's terrain box (see HeadTerrainBoxTopLeft) blocks the serpent.
        ///Columns/rows are taken from the box edges minus a hair, so a box resting exactly on a tile boundary
        ///does not count the row or column it only touches.</summary>
        internal static bool HeadTerrainBoxBlocked(Vector2 boxTopLeft)
        {
            int leftColumn = (int)Math.Floor(boxTopLeft.X / TileSize);
            int rightColumn = (int)Math.Floor((boxTopLeft.X + HeadTerrainWidth - 0.01f) / TileSize);
            int topRow = (int)Math.Floor(boxTopLeft.Y / TileSize);
            int bottomRow = (int)Math.Floor((boxTopLeft.Y + HeadTerrainHeight - 0.01f) / TileSize);

            for (int tileX = leftColumn; tileX <= rightColumn; tileX++)
            {
                for (int tileY = topRow; tileY <= bottomRow; tileY++)
                {
                    if (IsSerpentBlockingTile(tileX, tileY))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        ///<summary>Height (in tiles) of the contiguous blocking column at tileX, scanning up from feetTileY.
        ///Thin grass does not count (the serpent pushes through it).</summary>
        internal static int GetObstacleHeightAhead(int tileX, int feetTileY, int maxUpTiles)
        {
            if (!IsSerpentBlockingTile(tileX, feetTileY))
            {
                return 0;
            }
            int height = 0;
            for (int h = 0; h < maxUpTiles; h++)
            {
                if (IsSerpentBlockingTile(tileX, feetTileY - h))
                {
                    height = h + 1;
                }
                else
                {
                    break;
                }
            }
            return height;
        }

        ///<summary>First floor tile row (IsSerpentFloorTile) found scanning down from startTileY, or -1 if none within maxDownTiles.</summary>
        internal static int FindGroundSurfaceTileY(int tileX, int startTileY, int maxDownTiles)
        {
            for (int d = 0; d <= maxDownTiles; d++)
            {
                int y = startTileY + d;
                if (IsSerpentFloorTile(tileX, y))
                {
                    return y;
                }
            }
            return -1;
        }

        ///<summary>
        ///Samples centerTileX-1/0/+1 and returns a smoothed surface row that ignores 1-tile notches without ever
        ///reporting a floor deeper than the solid column directly under centerTileX (which would pull segments
        ///down into the solid tile they sit on).
        ///</summary>
        static int FindGroundSurfaceTileYSmoothed(int centerTileX, int startTileY, int maxDownTiles)
        {
            int leftY = FindGroundSurfaceTileY(centerTileX - 1, startTileY, maxDownTiles);
            int centerY = FindGroundSurfaceTileY(centerTileX, startTileY, maxDownTiles);
            int rightY = FindGroundSurfaceTileY(centerTileX + 1, startTileY, maxDownTiles);

            int validCount = 0;
            int firstY = -1;
            int secondY = -1;
            int thirdY = -1;

            if (leftY >= 0)
            {
                firstY = leftY;
                validCount++;
            }

            if (centerY >= 0)
            {
                if (validCount == 0)
                {
                    firstY = centerY;
                }
                else
                {
                    secondY = centerY;
                }
                validCount++;
            }

            if (rightY >= 0)
            {
                if (validCount == 0)
                {
                    firstY = rightY;
                }
                else if (validCount == 1)
                {
                    secondY = rightY;
                }
                else
                {
                    thirdY = rightY;
                }
                validCount++;
            }

            if (validCount == 0)
            {
                return -1;
            }

            if (validCount == 1)
            {
                return firstY;
            }

            if (validCount == 2)
            {
                int shallower = Math.Min(firstY, secondY);
                return shallower;
            }

            // Median of three valid columns, clamped so we never sink below the center column's actual surface.
            int minVal = Math.Min(firstY, Math.Min(secondY, thirdY));
            int maxVal = Math.Max(firstY, Math.Max(secondY, thirdY));
            int medianY = firstY + secondY + thirdY - minVal - maxVal;

            if (centerY >= 0 && medianY > centerY)
            {
                return centerY;
            }

            return medianY;
        }

        ///<summary>
        ///When the obstacle ahead is too tall to climb, look both directions (preferring the player's side)
        ///within NavSearchRadius for a column whose obstacle height IS climbable. Returns 0 if nothing found.
        ///</summary>
        static int FindShorterPathDirection(int centerTileX, int feetTileY, int preferredDir)
        {
            int firstDir = preferredDir >= 0 ? 1 : -1;
            int secondDir = -firstDir;
            for (int d = 1; d <= NavSearchRadius; d++)
            {
                int xFirst = centerTileX + firstDir * d;
                if (GetObstacleHeightAhead(xFirst, feetTileY, MaxClimbHeightTiles + 2) <= MaxClimbHeightTiles)
                {
                    return firstDir;
                }
                int xSecond = centerTileX + secondDir * d;
                if (GetObstacleHeightAhead(xSecond, feetTileY, MaxClimbHeightTiles + 2) <= MaxClimbHeightTiles)
                {
                    return secondDir;
                }
            }
            return 0;
        }
    }

    ///<summary>
    ///The serpent's hose-chain joint maths with no Terraria state in it, so the game (SerpentAI.RunBodyFollow and
    ///PoseTailStabArc) and the offline rig (.agents/tools/SerpentRig) run literally the same code and cannot drift.
    ///<para/>
    ///Heading convention: a piece's heading is the direction from it to the piece AHEAD of it (toward the head).
    ///Its sprite rotation is heading + 90 degrees.
    ///<para/>
    ///Bend rule (how stiff the body is) is a guide that adapts, not a fixed angle: each joint has a COMFORT bend worked out
    ///from the sprites (a piece may curve no tighter than MinBendRadiusInWidths x its own thickness, so the thin tapering
    ///rear is more flexible than the fat front), scaled by a flexibility the head passes in (loose when relaxed, stiff in a
    ///lunge). Past the comfort bend the joint resists smoothly (SoftLimit) up to HardBendFactor x comfort, so curves never
    ///sit at one identical clamped angle (no faceted polygon look) and nothing kinks.
    ///</summary>
    public static class SerpentChain
    {
        ///<summary>How tight a piece may curve in comfort, as a multiple of its own thickness: minimum bend radius = this x
        ///width. Per-joint comfort angle = linkLength / that radius (~15-17 deg for the fat front pieces, ~28 deg for Body2,
        ///more for the thin tail end). Static fields so the rig can sweep them.</summary>
        public static float MinBendRadiusInWidths = 2.5f;

        ///<summary>The most a joint can ever bend, as a multiple of its comfort bend. Between 1x and this it resists smoothly.</summary>
        public static float HardBendFactor = 1.6f;

        ///<summary>Floor on the comfort bend for the first few neck pieces. Their links are very short (heavy head-glue overlap),
        ///so the width rule alone would make the neck stiffer than the body.</summary>
        public const float NeckComfortBendRadians = 0.35f;

        ///<summary>Comfort bend for the first body piece, which hangs off the head. The head sprite's heading is clamped
        ///near-horizontal (so it never renders upside-down) even while the neck climbs a wall, so it can't be tied to it tightly.</summary>
        public const float HeadJointComfortBendRadians = 1.0f;

        public const float ComfortBendFloorRadians = 0.12f;
        public const float ComfortBendCeilingRadians = 0.6f; //~34 deg comfort, so ~55 deg at the hard limit: the thin tail end flexes but never hooks

        ///<summary>Per-tick cap on how fast a heading chases its pull. Only a guard against one-tick teleports; the bend
        ///limit is what actually shapes the body.</summary>
        public const float MaxTurnPerTickRadians = 0.2f;
        public const float MaxBodyStepPixels = 8f;

        //A wide head remains supported by a ledge until its whole footprint clears it. Ignore solid
        //columns whose top is above the search window; a tall wall is not a floor to climb forever.
        public static int FindHeadSupportSurface(int leftColumn, int rightColumn, int startRow, int maxDownRows, Func<int, int, bool> isSolid)
        {
            int highestSurface = -1;
            for (int x = leftColumn; x <= rightColumn; x++)
            {
                for (int y = startRow; y <= startRow + maxDownRows; y++)
                {
                    if (!isSolid(x, y))
                    {
                        continue;
                    }

                    bool exposedTop = !isSolid(x, y - 1);
                    if (exposedTop && (highestSurface < 0 || y < highestSurface))
                    {
                        highestSurface = y;
                    }

                    break;
                }
            }

            return highestSurface;
        }

        ///<summary>Fraction of the gap between a joint's heading and its pull closed each tick. Below 1 it low-passes head
        ///jitter (ground-snap noise) so it doesn't whip down the whole body as a wiggle.</summary>
        public const float HeadingFollow = 0.5f;

        ///<summary>Extra bend a joint may use, only when the alternative is putting the piece inside terrain (25 degrees).</summary>
        public const float TerrainEscapeExtraBendRadians = 0.436f;

        const float TerrainSearchStepRadians = 0.05f; //candidate headings tried each side, nearest first
        const int TerrainSearchMaxSteps = 24;         //up to +-1.2 rad from the unblocked heading
        const float HeadingDeadzoneRadians = 0.008f;  //suppresses sub-degree micro-hunting when resting on slopes

        //Faster turn rate used when actively posing the tail along the tail-stab Bezier arch and thrust line.
        public const float TailSettleTurnRadians = 0.045f;
        public const float TailStrikeTurnRadians = 0.55f;

        //Follower spacing = average neighbour sprite-length minus a fixed pixel overlap, so the tight-trimmed sprites sit
        //SegmentOverlap px on top of each other for a seamless tube. The first HeadGlueSegments pieces overlap much more
        //so the head stays welded to the body on turns; the longer tapered tail segments (Body2/Body3/Tail) also need
        //deeper overlap so sharper rear bends never open gaps on the outside of a curve.
        public const float SegmentOverlap = 9f;
        public const float TailTaperOverlap = 16f;
        public const int HeadGlueSegments = 3;
        public const float HeadGlueOverlap = 18f;

        public static float JointOverlap(int bodyIndex, float selfHeight)
        {
            if (bodyIndex >= 0 && bodyIndex < HeadGlueSegments)
            {
                return HeadGlueOverlap;
            }

            if (selfHeight >= 40f)
            {
                return TailTaperOverlap;
            }

            return SegmentOverlap;
        }

        //How strongly a ground-hugging joint's pull leans toward the sensed floor each tick. Soft on purpose: the lean
        //only tilts the joint's heading (inside the bend limit), so a gentle settle looks like a body easing onto the ground.
        public const float GroundHugLerp = 0.1f;

        ///<summary>
        ///The comfort bend (radians) of a joint between a piece and the one ahead of it: link length over the minimum bend
        ///radius the thinner of the two allows, floored for the neck, times the head's current flexibility, kept in sane bounds.
        ///</summary>
        public static float ComfortBend(float linkLength, float selfWidth, float aheadWidth, int bodyIndex, float flexibility)
        {
            if (bodyIndex == 0)
            {
                return HeadJointComfortBendRadians;
            }

            float thickness = Math.Min(selfWidth, aheadWidth);
            float comfort = linkLength / (MinBendRadiusInWidths * Math.Max(thickness, 1f));
            if (bodyIndex < HeadGlueSegments)
            {
                comfort = Math.Max(comfort, NeckComfortBendRadians);
            }

            comfort *= flexibility;

            return MathHelper.Clamp(comfort, ComfortBendFloorRadians, ComfortBendCeilingRadians);
        }

        ///<summary>
        ///Resistance curve: identity up to the comfort bend (free), then a smooth tanh roll-off that approaches
        ///comfort x HardBendFactor and never exceeds it. Continuous in value and slope at the comfort bend.
        ///</summary>
        public static float SoftLimit(float offset, float comfort)
        {
            float magnitude = Math.Abs(offset);
            if (magnitude <= comfort)
            {
                return offset;
            }

            float reserve = comfort * (HardBendFactor - 1f);
            float limited = comfort + reserve * (float)Math.Tanh((magnitude - comfort) / reserve);

            return Math.Sign(offset) * limited;
        }

        ///<summary>
        ///One ordinary body joint: the piece at bodyIndex (0 = first piece behind the head), its pull toward the piece ahead,
        ///then SolveLink. groundCenterY (NaN = none) leans the pull toward the floor; curling instead holds a fixed bend
        ///relative to the piece ahead (the passive tail flick). Heights are the sprites' along-chain lengths, widths their
        ///thickness, in pixels. flexibility scales the comfort bend (1 = normal). Returns the new heading; newCenter is where
        ///the piece goes.
        ///</summary>
        public static float SolveBodyJoint(Vector2 aheadCenter, float aheadHeight, float aheadWidth, float aheadHeading,
            Vector2 selfCenter, float selfHeight, float selfWidth, float selfHeading, int bodyIndex, float flexibility,
            bool curling, float curlJointRadians, float groundCenterY, Func<Vector2, bool> isBlocked, out Vector2 newCenter,
            float maxMovement = MaxBodyStepPixels)
        {
            float overlap = JointOverlap(bodyIndex, selfHeight);

            float linkLength = (selfHeight + aheadHeight) * 0.5f - overlap;
            if (linkLength < 2f)
            {
                linkLength = 2f;
            }

            // Where the pull comes from: this piece's own centre, leaned toward the floor when hugging ground.
            Vector2 pullFrom = selfCenter;
            if (!float.IsNaN(groundCenterY))
            {
                pullFrom.Y = MathHelper.Lerp(pullFrom.Y, groundCenterY, GroundHugLerp);
            }

            Vector2 toAhead = aheadCenter - pullFrom;
            float desiredHeading = selfHeading;
            if (toAhead.LengthSquared() > 0.01f)
            {
                desiredHeading = (float)Math.Atan2(toAhead.Y, toAhead.X);
            }
            if (curling)
            {
                desiredHeading = aheadHeading + curlJointRadians;
            }

            float comfort = ComfortBend(linkLength, selfWidth, aheadWidth, bodyIndex, flexibility);

            return SolveLink(aheadCenter, aheadHeading, comfort, selfHeading, desiredHeading, linkLength, isBlocked, out newCenter,
                selfCenter, groundCenterY, maxMovement);
        }

        //One upward arch replaces the alternating S lobes. Arc-length matching gives the existing
        //chain enough room without changing its curvature plane whenever the target moves.
        public static void BuildTailStabCurve(Vector2 anchor, Vector2 tip, float chainLength, float envelope, float anchorHeading,
            out Vector2 control1, out Vector2 control2, Vector2? aimDirection = null)
        {
            float lowBow = 0f;
            float highBow = chainLength;
            control1 = anchor;
            control2 = tip;
            float rootDirection = 1f;
            if (Math.Cos(anchorHeading) < 0f)
            {
                rootDirection = -1f;
            }

            for (int i = 0; i < 12; i++)
            {
                float bow = (lowBow + highBow) * 0.5f * envelope;
                float peakY = Math.Min(anchor.Y, tip.Y) - bow;
                control1 = new Vector2(anchor.X - rootDirection * bow * 1.1f, MathHelper.Lerp(anchor.Y, peakY, 0.65f));
                Vector2 defaultControl2 = new Vector2(tip.X - rootDirection * bow * 0.1f, peakY);
                if (aimDirection.HasValue && envelope > 0.05f)
                {
                    //Place control2 behind the tip along -aimDirection so the Bezier end tangent points the 98px blade at the target.
                    float aimHandle = MathHelper.Clamp(bow * 0.35f, 65f * envelope, 120f);
                    Vector2 aimedControl2 = tip - aimDirection.Value * aimHandle;
                    control2 = Vector2.Lerp(defaultControl2, aimedControl2, envelope);
                }
                else
                {
                    control2 = defaultControl2;
                }

                float arcLength = 0f;
                Vector2 previous = anchor;
                for (int j = 1; j <= 48; j++)
                {
                    Vector2 sample = CubicBezier(anchor, control1, control2, tip, j / 48f);
                    arcLength += Vector2.Distance(previous, sample);
                    previous = sample;
                }

                if (arcLength < chainLength)
                {
                    lowBow = (lowBow + highBow) * 0.5f;
                }
                else
                {
                    highBow = (lowBow + highBow) * 0.5f;
                }
            }
        }

        //Build a curve-shaped joint skeleton, solve its endpoint, then approach those angles once per
        //tick. Unlike a local pull toward each sample, this cannot chase its own error into small loops.
        public static void PoseAlongCurve(Vector2 anchorCenter, float anchorHeight, float anchorWidth, float anchorHeading,
            float[] heights, float[] widths, Vector2[] centers, float[] headings, float flexibility,
            Vector2 control1, Vector2 control2, Vector2 tip, Func<Vector2, bool> isBlocked,
            float turnLimit = TailSettleTurnRadians)
        {
            const int SampleCount = 96;
            int count = heights.Length;
            Vector2[] curve = new Vector2[SampleCount + 1];
            float[] arcLengths = new float[SampleCount + 1];
            float[] boneLengths = new float[count];
            Vector2[] joints = new Vector2[count + 1];
            float anchorRearOverlap = count > 0 ? JointOverlap(-1, heights[0]) : SegmentOverlap;
            float anchorSocketLength = Math.Max(1f, anchorHeight * 0.5f - anchorRearOverlap * 0.5f);
            Vector2 root = anchorCenter - HeadingToDirection(anchorHeading) * anchorSocketLength;
            curve[0] = root;
            float totalLength = 0f;

            for (int i = 0; i < count; i++)
            {
                float frontOverlap = JointOverlap(-1, heights[i]);
                if (i == count - 1)
                {
                    //The endpoint is the visible needle point, two pixels inside the PNG's last row.
                    boneLengths[i] = Math.Max(2f, heights[i] - frontOverlap * 0.5f - 2f);
                }
                else
                {
                    float rearOverlap = JointOverlap(-1, heights[i + 1]);
                    boneLengths[i] = Math.Max(2f, heights[i] - (frontOverlap + rearOverlap) * 0.5f);
                }

                totalLength += boneLengths[i];
            }

            for (int i = 1; i <= SampleCount; i++)
            {
                curve[i] = CubicBezier(root, control1, control2, tip, i / (float)SampleCount);
                arcLengths[i] = arcLengths[i - 1] + Vector2.Distance(curve[i - 1], curve[i]);
            }

            joints[0] = root;
            float coveredLength = 0f;
            int sampleIndex = 1;
            for (int i = 0; i < count; i++)
            {
                coveredLength += boneLengths[i];
                float sampleDistance = arcLengths[SampleCount] * coveredLength / totalLength;
                while (sampleIndex < SampleCount && arcLengths[sampleIndex] < sampleDistance)
                {
                    sampleIndex++;
                }

                float sampleSpan = arcLengths[sampleIndex] - arcLengths[sampleIndex - 1];
                float sampleFraction = 0f;
                if (sampleSpan > 0.001f)
                {
                    sampleFraction = (sampleDistance - arcLengths[sampleIndex - 1]) / sampleSpan;
                }

                joints[i + 1] = Vector2.Lerp(curve[sampleIndex - 1], curve[sampleIndex], sampleFraction);
            }

            //Forward/backward length projection keeps the raised arch and places its terminal joint on
            //the committed tip target. Actual sprites still obey the per-tick turn budget below.
            for (int iteration = 0; iteration < 16; iteration++)
            {
                joints[count] = tip;
                for (int i = count - 1; i >= 0; i--)
                {
                    Vector2 towardRoot = joints[i] - joints[i + 1];
                    if (towardRoot.LengthSquared() < 0.001f)
                    {
                        towardRoot = HeadingToDirection(headings[i]);
                    }

                    towardRoot.Normalize();
                    joints[i] = joints[i + 1] + towardRoot * boneLengths[i];
                }

                joints[0] = root;
                for (int i = 0; i < count; i++)
                {
                    Vector2 towardTip = joints[i + 1] - joints[i];
                    if (towardTip.LengthSquared() < 0.001f)
                    {
                        towardTip = -HeadingToDirection(headings[i]);
                    }

                    towardTip.Normalize();
                    joints[i + 1] = joints[i] + towardTip * boneLengths[i];
                }
            }

            Vector2 socket = root;
            float aheadHeading = anchorHeading;
            float aheadHeight = anchorHeight;
            float aheadWidth = anchorWidth;
            for (int i = 0; i < count; i++)
            {
                bool striking = turnLimit > TailSettleTurnRadians;
                float effectiveHardBend = striking ? HardBendFactor * 1.4f : HardBendFactor;
                Vector2 desiredDirection = joints[i] - joints[i + 1];
                float desiredHeading = (float)Math.Atan2(desiredDirection.Y, desiredDirection.X);
                float frontOverlap = JointOverlap(-1, heights[i]);
                float rearOverlap = i + 1 < count ? JointOverlap(-1, heights[i + 1]) : SegmentOverlap;
                float linkLength = Math.Max(2f, (aheadHeight + heights[i]) * 0.5f - frontOverlap);
                float comfort = ComfortBend(linkLength, widths[i], aheadWidth, int.MaxValue, flexibility);
                float bend = MathHelper.WrapAngle(desiredHeading - aheadHeading);
                desiredHeading = aheadHeading + MathHelper.Clamp(bend, -comfort * effectiveHardBend, comfort * effectiveHardBend);
                float headingDelta = MathHelper.WrapAngle(desiredHeading - headings[i]);
                float jointFraction = i / (float)Math.Max(1, count - 1);
                float jointTurnLimit = turnLimit * MathHelper.Lerp(striking ? 0.85f : 0.5f, striking ? 1.45f : 1f, jointFraction);
                float headingFollow = striking ? 0.92f : 0.25f;

                float headingStep = MathHelper.Clamp(headingDelta * headingFollow, -jointTurnLimit, jointTurnLimit);
                float newHeading = headings[i] + headingStep;
                float frontSocketLength = Math.Max(1f, heights[i] * 0.5f - frontOverlap * 0.5f);
                float rearSocketLength = Math.Max(1f, heights[i] * 0.5f - rearOverlap * 0.5f);
                Vector2 newCenter = socket - HeadingToDirection(newHeading) * frontSocketLength;

                //Allow the terminal tail needle to pierce down to a grounded player during Stabbing instead of
                //deflecting upward away from the floor.
                bool checkTerrain = isBlocked != null && !(striking && i == count - 1);
                if (checkTerrain && isBlocked(newCenter))
                {
                    for (int j = 1; j <= 8; j++)
                    {
                        int side = 1;
                        if (j % 2 == 0)
                        {
                            side = -1;
                        }

                        float candidateStep = headingStep + side * ((j + 1) / 2) * jointTurnLimit * 0.25f;
                        candidateStep = MathHelper.Clamp(candidateStep, -jointTurnLimit, jointTurnLimit);
                        float candidateHeading = headings[i] + candidateStep;
                        Vector2 candidateCenter = socket - HeadingToDirection(candidateHeading) * frontSocketLength;
                        if (!isBlocked(candidateCenter))
                        {
                            newHeading = candidateHeading;
                            newCenter = candidateCenter;
                            break;
                        }
                    }
                }

                centers[i] = newCenter;
                headings[i] = MathHelper.WrapAngle(newHeading);
                socket = newCenter - HeadingToDirection(newHeading) * rearSocketLength;
                aheadHeading = newHeading;
                aheadHeight = heights[i];
                aheadWidth = widths[i];
            }
        }

        //Bend and terrain corrections share the ordinary turn/motion budget. A later projection must
        //never undo that limit and whip the remainder of the chain across the arena in one tick.
        public static float SolveLink(Vector2 aheadCenter, float aheadHeading, float comfortBend, float selfHeading, float desiredHeading,
            float linkLength, Func<Vector2, bool> isBlocked, out Vector2 newCenter,
            Vector2? previousCenter = null, float floorCenterY = float.NaN, float maxMovement = MaxBodyStepPixels)
        {
            Vector2 oldCenter = aheadCenter - HeadingToDirection(selfHeading) * linkLength;
            if (previousCenter.HasValue)
            {
                oldCenter = previousCenter.Value;
            }

            float bend = MathHelper.WrapAngle(desiredHeading - aheadHeading);
            float constrainedHeading = aheadHeading + SoftLimit(bend, comfortBend);
            float gap = MathHelper.WrapAngle(constrainedHeading - selfHeading);
            if (Math.Abs(gap) < HeadingDeadzoneRadians)
            {
                gap = 0f;
            }

            float turn = MathHelper.Clamp(gap * HeadingFollow, -MaxTurnPerTickRadians, MaxTurnPerTickRadians);
            float goalHeading = selfHeading + turn;
            Vector2 toAhead = aheadCenter - oldCenter;
            float aheadDistance = toAhead.Length();
            float motionBearing = selfHeading;
            float motionHalfAngle = MathHelper.Pi;
            float movementBudget = maxMovement;
            if (aheadDistance > 0.001f)
            {
                //A valid old link plus a bounded parent always has a reachable point on this circle.
                //Only spawn overlap or an authoritative position correction can require a larger repair.
                float requiredRepair = Math.Abs(aheadDistance - linkLength);
                movementBudget = Math.Max(movementBudget, requiredRepair + 0.001f);
                motionBearing = (float)Math.Atan2(toAhead.Y, toAhead.X);
                float numerator = aheadDistance * aheadDistance + linkLength * linkLength - movementBudget * movementBudget;
                float denominator = 2f * aheadDistance * linkLength;
                float cosine = MathHelper.Clamp(numerator / denominator, -1f, 1f);
                motionHalfAngle = (float)Math.Acos(cosine);
            }

            float motionOffset = MathHelper.WrapAngle(goalHeading - motionBearing);
            goalHeading = motionBearing + MathHelper.Clamp(motionOffset, -motionHalfAngle, motionHalfAngle);
            float goalTurn = MathHelper.WrapAngle(goalHeading - selfHeading);
            goalHeading = selfHeading + MathHelper.Clamp(goalTurn, -MaxTurnPerTickRadians, MaxTurnPerTickRadians);
            newCenter = aheadCenter - HeadingToDirection(goalHeading) * linkLength;

            if (Vector2.DistanceSquared(newCenter, oldCenter) > movementBudget * movementBudget + 0.01f)
            {
                goalHeading = motionBearing;
                newCenter = aheadCenter - HeadingToDirection(goalHeading) * linkLength;
            }

            //Search only within this tick's allowed turn, retaining exact spacing and the motion cap.
            //If already embedded, keep the bounded proposal rather than snapping to a distant clear side.
            for (int i = 0; i < 26; i++)
            {
                float candidateHeading = goalHeading;
                if (i == 1)
                {
                    candidateHeading = selfHeading;
                }
                else if (i >= 2)
                {
                    int side = 1;
                    if (i % 2 != 0)
                    {
                        side = -1;
                    }

                    float fraction = ((i - 2) / 2 + 1) / 12f;
                    candidateHeading = selfHeading + side * MaxTurnPerTickRadians * fraction;
                }

                Vector2 candidateCenter = aheadCenter - HeadingToDirection(candidateHeading) * linkLength;
                float candidateStepSquared = Vector2.DistanceSquared(candidateCenter, oldCenter);
                bool withinMotionBudget = candidateStepSquared <= movementBudget * movementBudget + 0.01f;
                bool belowFloor = !float.IsNaN(floorCenterY) && candidateCenter.Y > floorCenterY + 0.5f;
                if (!withinMotionBudget || belowFloor)
                {
                    continue;
                }

                if (isBlocked != null && isBlocked(candidateCenter))
                {
                    continue;
                }

                newCenter = candidateCenter;
                return MathHelper.WrapAngle(candidateHeading);
            }

            return MathHelper.WrapAngle(goalHeading);
        }

        ///<summary>Unit vector for a heading angle (radians, +X = 0, +Y down as in Terraria).</summary>
        public static Vector2 HeadingToDirection(float heading)
        {
            return new Vector2((float)Math.Cos(heading), (float)Math.Sin(heading));
        }

        public static Vector2 CubicBezier(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
        {
            float u = 1f - t;
            return (u * u * u) * a + (3f * u * u * t) * b + (3f * u * t * t) * c + (t * t * t) * d;
        }
    }
}
