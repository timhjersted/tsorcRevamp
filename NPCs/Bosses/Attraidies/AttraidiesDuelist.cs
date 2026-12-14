using System;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Projectiles.Enemy.Attraidies;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.Attraidies
{
    /// <summary>
    /// Attraidies fighting on foot with the conjured Rune Blade, as the illusions do. Used by the second form while the
    /// Shadow Dragon lives, and by the walking copy that fights beside the third and fourth forms.
    /// The server picks every move; the move, its clock and its locked facing are synced, and every machine runs the
    /// same poses and movement from them.
    ///
    /// Moves (on-screen ticks):
    ///  Rune Cut, overhand or underhand: 40t tell (32t when chained) with the staff raised to the blade's start and the
    ///    blade hanging frozen in its start pose; a 40t sweep live for ticks 1-15 (IllusionRuneBlade); 16t fade.
    ///    Starts only with the target within 130px ahead and 90px up or down: the blade reaches about 160px ahead.
    ///    A chained cut alternates overhand and underhand; its live window starts 73t after the last one ended.
    ///  Rune Lunge: the blade forms in front of him aimed at the target and trembles for 60t (tracks 40, locked 20),
    ///    then flies alone to 80px past the target (RuneBladeLunge). Starts at 220-640px, then 300t cooldown.
    ///  Recovery: staff lowered, walking after the target. Length set per form.
    /// Damage is the real Expert hit before defense: cut 130, lunge 150.
    /// </summary>
    public abstract class AttraidiesDuelist : AttraidiesPuppet, IRuneBladeCaster
    {
        protected enum DuelMove : byte
        {
            Walk,
            Cut,
            Lunge,
            Recover,
        }

        // On-foot hitbox: the 1.5x rig itself, so the feet stand on its bottom edge.
        public const int DuelWidth = 42;
        public const int DuelHeight = 66;

        private const int CutDamage = 130;
        private const int LungeDamage = 150;

        private const int FirstCutTellTicks = 40;
        private const int ChainedCutTellTicks = RuneBladeConjuration.RepeatTellTicks;
        private const int CutFinishTicks = RuneBladeConjuration.SweepTicks + RuneBladeConjuration.FadeTicks;

        // Lunge: the staff points at the blade while it trembles, thrusts as it flies, and he stands until it lands.
        private const int LungeThrowTicks = 10;
        private const int LungeTotalTicks = RuneBladeLunge.TrembleTicks + 40;
        private const int LungeCooldownTicks = 300;

        private const float CutStartRange = 130f;
        private const float CutStartHeight = 90f;
        private const float LungeMinRange = 220f;
        private const float LungeMaxRange = 640f;

        // During a cut's live window he steps 3px a tick into it, while the target is more than 40px ahead.
        private const float CutStride = 3f;
        private const float StaffEaseRate = 0.18f;

        // Synced.
        private DuelMove move = DuelMove.Walk;
        private int moveTimer;
        private int chainLeft;
        private int cutTellTicks = FirstCutTellTicks;
        private bool cutUnderhand;
        private bool nextCutUnderhand;
        private int lockedFacing = 1;
        private int recoveryTicks;
        private int lungeCooldown;

        // Derived on every machine.
        private float staffAngle = CarryAngle;

        protected override float TopSpeed => 2.8f;
        protected override float Acceleration => 0.12f;

        /// <summary>True while this form fights on foot. The copy always does; the second form only with its dragon alive.</summary>
        protected abstract bool DuelActive { get; }

        /// <summary>How many moves the form strings together before it recovers.</summary>
        protected abstract int RollChainLength();

        /// <summary>Recovery length in ticks after a string ends.</summary>
        protected abstract int RollRecoveryTicks();

        protected override bool WalksOnGround => DuelActive;

        public bool RuneBladeChannelActive
        {
            get
            {
                if (!DuelActive || !NPC.active)
                {
                    return false;
                }

                if (move == DuelMove.Cut)
                {
                    return moveTimer <= cutTellTicks + CutFinishTicks;
                }

                return move == DuelMove.Lunge && moveTimer <= RuneBladeLunge.TrembleTicks;
            }
        }

        // Facing is locked from a move's first tick to its last, so a roll through him costs only the current move.
        protected override Vector2 FacingPoint
        {
            get
            {
                if (DuelActive && (move == DuelMove.Cut || move == DuelMove.Lunge))
                {
                    return NPC.Center + new Vector2(lockedFacing * 100f, 0f);
                }

                return base.FacingPoint;
            }
        }

        public override void OnStagger(NPC npc)
        {
            base.OnStagger(npc);
            // Closing the channel dissolves any held blade. Already released blades finish their flight.
            ResetDuel();
        }

        /// <summary>Back to walking with no move in hand, as when the duel resumes after the form was hovering.</summary>
        protected void ResetDuel()
        {
            move = DuelMove.Walk;
            moveTimer = 0;
            chainLeft = 0;
            staffAngle = CarryAngle;
            ScriptedStaffAngle = null;
            FreeHandGesture = null;
        }

        /// <summary>One tick of the duel, on every machine. The caller has already checked DuelActive.</summary>
        protected void TickDuel(bool authority)
        {
            NPC.noGravity = false;
            NPC.noTileCollide = false;

            moveTimer++;
            if (lungeCooldown > 0)
            {
                lungeCooldown--;
            }

            Player target = TargetPlayer;
            Vector2 toTarget = target.Center - NPC.Center;
            float staffGoal = CarryAngle;
            float? freeHand = null;

            switch (move)
            {
                case DuelMove.Walk:
                {
                    DebugAttackLabel = "Duel: Walk";

                    if (authority && target.active && !target.dead)
                    {
                        TryStartMove(toTarget, firstInChain: true);
                    }
                    break;
                }

                case DuelMove.Recover:
                {
                    DebugAttackLabel = "Duel: Recover";

                    // Staff lowered while he walks after the target.
                    staffGoal = RestAngle;

                    if (authority && moveTimer >= recoveryTicks)
                    {
                        move = DuelMove.Walk;
                        moveTimer = 0;
                        RequestNetworkSnapshot();
                    }
                    break;
                }

                case DuelMove.Cut:
                {
                    string side = cutUnderhand ? "Underhand" : "Overhand";
                    int sweepTick = moveTimer - cutTellTicks;

                    if (sweepTick < 0)
                    {
                        // Tell: the staff rises to the blade's start pose while the blade hangs there, near hand raised.
                        DebugAttackLabel = "Rune Cut " + side + " (Tell)";
                        float tellProgress = MathHelper.SmoothStep(0f, 1f, moveTimer / (float)cutTellTicks);
                        staffGoal = MathHelper.Lerp(CarryAngle, RuneBladeConjuration.BladeSweep(cutUnderhand, 0f), tellProgress);
                        freeHand = FreeHandRaisedAngle;

                        // The blade forms 36 ticks before its cut, or on the first tick of a shorter chained tell.
                        int spawnTick = Math.Max(0, cutTellTicks - RuneBladeConjuration.HangTicks);
                        if (authority && moveTimer == spawnTick + 1)
                        {
                            SpawnCutBlade(moveTimer - 1 - cutTellTicks);
                        }

                        NPC.velocity.X *= 0.85f;
                    }
                    else
                    {
                        bool live = RuneBladeConjuration.Live(sweepTick);
                        DebugAttackLabel = "Rune Cut " + side + (live ? " (Live)" : " (Settle)");

                        // The staff conducts the blade: it points along the blade's own sweep, and holds the end pose after.
                        float clampedSweep = Math.Min(sweepTick, RuneBladeConjuration.SweepTicks);
                        staffGoal = RuneBladeConjuration.BladeSweep(cutUnderhand, clampedSweep);
                        staffAngle = staffGoal;

                        bool targetAhead = toTarget.X * lockedFacing > 40f;
                        if (live && targetAhead)
                        {
                            NPC.velocity.X = CutStride * lockedFacing;
                        }
                        else
                        {
                            NPC.velocity.X *= 0.8f;
                        }
                    }

                    if (authority && moveTimer >= cutTellTicks + CutFinishTicks)
                    {
                        FinishMove(toTarget);
                    }
                    break;
                }

                case DuelMove.Lunge:
                {
                    NPC.velocity.X *= 0.8f;

                    // The staff points at the target the blade is tracking. A target that slips behind him is not followed,
                    // since the aim pose would turn him round and carry the blade to his other side.
                    Vector2 aimPoint = target.Center;
                    if (toTarget.X * lockedFacing < 0f)
                    {
                        aimPoint = NPC.Center + new Vector2(lockedFacing * 100f, 0f);
                    }

                    if (moveTimer <= RuneBladeLunge.TrembleTicks)
                    {
                        DebugAttackLabel = "Rune Lunge (Tremble)";
                        SetAimPose(aimPoint);
                    }
                    else if (moveTimer <= RuneBladeLunge.TrembleTicks + LungeThrowTicks)
                    {
                        DebugAttackLabel = "Rune Lunge (Release)";
                        SetThrowPose(aimPoint - NPC.Center);
                    }
                    else
                    {
                        DebugAttackLabel = "Rune Lunge (Watch)";
                        SetPose(AttraidiesPose.Carry);
                    }

                    if (authority && moveTimer >= LungeTotalTicks)
                    {
                        FinishMove(toTarget);
                    }
                    break;
                }
            }

            // The lunge drives the staff through the pose table; every other move eases its own staff angle.
            if (move == DuelMove.Lunge)
            {
                ScriptedStaffAngle = null;
                FreeHandGesture = null;
            }
            else
            {
                SetPose(AttraidiesPose.Carry);
                staffAngle += MathHelper.WrapAngle(staffGoal - staffAngle) * StaffEaseRate;
                ScriptedStaffAngle = staffAngle;
                FreeHandGesture = freeHand;
            }

        }

        // Server only. Picks the next move from where the target stands, or leaves him walking when none can land.
        private void TryStartMove(Vector2 toTarget, bool firstInChain)
        {
            Player target = TargetPlayer;
            bool sightLine = Collision.CanHitLine(NPC.Center, 1, 1, target.Center, 1, 1);
            float distance = toTarget.Length();

            bool cutInRange = Math.Abs(toTarget.X) <= CutStartRange && Math.Abs(toTarget.Y) <= CutStartHeight && sightLine;
            bool lungeInRange = lungeCooldown <= 0 && distance >= LungeMinRange && distance <= LungeMaxRange && sightLine;

            lockedFacing = 1;
            if (toTarget.X < 0f)
            {
                lockedFacing = -1;
            }

            if (firstInChain && (cutInRange || lungeInRange))
            {
                chainLeft = RollChainLength();
            }

            if (cutInRange)
            {
                // A fresh string opens on a coin flip; a chained cut takes the other side, so each starts where the last ended.
                if (firstInChain)
                {
                    nextCutUnderhand = Main.rand.NextBool();
                }

                move = DuelMove.Cut;
                cutUnderhand = nextCutUnderhand;
                nextCutUnderhand = !nextCutUnderhand;
                cutTellTicks = firstInChain ? FirstCutTellTicks : ChainedCutTellTicks;
                moveTimer = 0;
                RequestNetworkSnapshot();
                return;
            }

            if (lungeInRange)
            {
                move = DuelMove.Lunge;
                moveTimer = 0;
                lungeCooldown = LungeCooldownTicks;

                Vector2 formPoint = NPC.Center + new Vector2(lockedFacing * RuneBladeLunge.FormDistance, RuneBladeLunge.FormLift);
                Projectile.NewProjectile(NPC.GetSource_FromAI(), formPoint, Vector2.Zero, ModContent.ProjectileType<RuneBladeLunge>(),
                    ExpertDamage.Projectile(LungeDamage), 0f, Main.myPlayer, NPC.whoAmI, NPC.target);
                RequestNetworkSnapshot();
                return;
            }

            // Mid-string with nothing that can land: the string ends early and he recovers.
            if (!firstInChain)
            {
                BeginRecovery();
            }
        }

        // Server only. Strings the next move if one is left and can land, otherwise recovers.
        private void FinishMove(Vector2 toTarget)
        {
            chainLeft--;

            if (chainLeft > 0)
            {
                TryStartMove(toTarget, firstInChain: false);
                return;
            }

            BeginRecovery();
        }

        private void BeginRecovery()
        {
            move = DuelMove.Recover;
            moveTimer = 0;
            recoveryTicks = RollRecoveryTicks();
            RequestNetworkSnapshot();
        }

        // Server only. The blade's own clock starts this many ticks before its cut (a negative age).
        private void SpawnCutBlade(int bladeAge)
        {
            Vector2 gripPoint = NPC.Center + RuneBladeConjuration.GripOffset(RuneBladeConjuration.BladeSweep(cutUnderhand, 0f), lockedFacing);
            float sideAndFacing = lockedFacing;
            if (cutUnderhand)
            {
                sideAndFacing *= 2f;
            }

            Projectile.NewProjectile(NPC.GetSource_FromAI(), gripPoint, Vector2.Zero, ModContent.ProjectileType<IllusionRuneBlade>(),
                ExpertDamage.Projectile(CutDamage), 0f, Main.myPlayer, NPC.whoAmI, sideAndFacing, bladeAge);
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            base.SendExtraAI(writer);
            writer.Write((byte)move);
            writer.Write((short)moveTimer);
            writer.Write((sbyte)chainLeft);
            writer.Write((byte)cutTellTicks);
            writer.Write(cutUnderhand);
            writer.Write(nextCutUnderhand);
            writer.Write((sbyte)lockedFacing);
            writer.Write((short)recoveryTicks);
            writer.Write((short)lungeCooldown);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            base.ReceiveExtraAI(reader);
            move = (DuelMove)reader.ReadByte();
            moveTimer = reader.ReadInt16();
            chainLeft = reader.ReadSByte();
            cutTellTicks = reader.ReadByte();
            cutUnderhand = reader.ReadBoolean();
            nextCutUnderhand = reader.ReadBoolean();
            lockedFacing = reader.ReadSByte();
            recoveryTicks = reader.ReadInt16();
            lungeCooldown = reader.ReadInt16();
        }
    }

    /// <summary>
    /// The walking Attraidies that fights beside the third and fourth forms, sharing their life. ai[0] = host. It fades in
    /// over 30t, waits 60t, then duels: 2-3 moves strung together, then a 2-3s walking recovery (2-2.5s beside the
    /// fourth form). When its host gives way to the fourth form it follows the new one; with no host left it fades out.
    /// </summary>
    public class AttraidiesDuelCopy : AttraidiesDuelist
    {
        private const int FadeInTicks = 30;
        private const int ArrivalWaitTicks = 60;
        private const int FadeOutTicks = 30;

        private int arrivalTimer;
        private int exitTimer;

        private NPC HostNPC => Main.npc[(int)NPC.ai[0]];

        private bool HostValid
        {
            get
            {
                NPC host = HostNPC;
                return host.active && (host.type == ModContent.NPCType<Okiku>() || host.type == ModContent.NPCType<BrokenOkiku>());
            }
        }

        // Stop navigation before it can start a jump or teleport while the shared meter is broken.
        protected override bool DuelActive => arrivalTimer >= FadeInTicks + ArrivalWaitTicks
            && exitTimer == 0 && HostValid && !BossStagger.IsStaggered(HostNPC);
        protected override bool ShowsTeleportFlash => false;

        public override void SetDefaults()
        {
            ApplyBodyDefaults(DuelWidth, DuelHeight);
            NPC.defense = 36;
            NPC.lifeMax = 1000;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = SoundID.NPCDeath1;
            NPC.timeLeft = 9999999;
            NPC.npcSlots = 2f;
            NPC.alpha = 255;
        }

        protected override int RollChainLength()
        {
            return Main.rand.Next(2, 4);
        }

        protected override int RollRecoveryTicks()
        {
            if (HostNPC.type == ModContent.NPCType<BrokenOkiku>())
            {
                return Main.rand.Next(120, 151);
            }

            return Main.rand.Next(120, 181);
        }

        protected override void TickForm()
        {
            bool authority = IsAuthority;

            // Okiku hands over to Broken Okiku by replacing itself; follow the new form rather than vanish.
            if (!HostValid && authority)
            {
                int? brokenIndex = UsefulFunctions.GetFirstNPC(ModContent.NPCType<BrokenOkiku>());
                if (brokenIndex.HasValue)
                {
                    NPC.ai[0] = brokenIndex.Value;
                    NPC.netUpdate = true;
                }
            }

            if (!HostValid)
            {
                TickExit(authority);
                return;
            }

            NPC host = HostNPC;
            NPC.target = host.target;
            NPC.realLife = host.whoAmI;
            NPC.lifeMax = host.lifeMax;
            NPC.life = host.life;
            NPC.defense = host.defense;
            NPC.dontTakeDamage = host.dontTakeDamage;

            if (arrivalTimer < FadeInTicks + ArrivalWaitTicks)
            {
                TickArrival();
                return;
            }

            NPC.alpha = 0;
            if (BossStagger.IsStaggered(host))
            {
                // Keep the linked duelist grounded and cancel its channel for the host's entire break.
                ResetDuel();
                SetPose(AttraidiesPose.Carry);
                DebugAttackLabel = "Staggered";
                NPC.velocity.X = 0f;
                NPC.velocity.Y = Math.Max(0f, NPC.velocity.Y);
                return;
            }

            TickDuel(authority);
        }

        // Falls to the floor and forms out of rising violet motes, then stands a second before the first move.
        private void TickArrival()
        {
            arrivalTimer++;
            NPC.noGravity = false;
            NPC.noTileCollide = false;
            NPC.velocity.X *= 0.85f;
            DebugAttackLabel = "Duel: Arrive";
            SetPose(AttraidiesPose.Carry);

            float formed = MathHelper.Clamp(arrivalTimer / (float)FadeInTicks, 0f, 1f);
            NPC.alpha = 255 - (int)(255f * formed);

            if (Main.dedServ)
            {
                return;
            }

            if (arrivalTimer <= FadeInTicks)
            {
                GatherDust(NPC.Center, ArrivalColor, 30f, 1.1f);
                GatherDust(NPC.Center + new Vector2(0f, 20f), ArrivalColor, 22f);
            }

            if (arrivalTimer == FadeInTicks)
            {
                SoundEngine.PlaySound(SoundID.Item8 with { Volume = 0.8f, Pitch = -0.2f }, NPC.Center);
                BurstTeleportDust(NPC.Center, ArrivalColor);
            }
        }

        // No host left: fade out with dust over 30t, then the server removes it. It has no loot, so no kill is needed.
        private void TickExit(bool authority)
        {
            exitTimer++;
            NPC.dontTakeDamage = true;
            NPC.velocity.X *= 0.85f;
            NPC.alpha = Math.Min(255, (int)(255f * exitTimer / FadeOutTicks));
            DebugAttackLabel = "Duel: Fade";

            if (!Main.dedServ)
            {
                BurstDust(NPC.Center, ArrivalColor, 3, 3f);
            }

            if (authority && exitTimer >= FadeOutTicks)
            {
                NPC.active = false;
                if (Main.netMode == NetmodeID.Server)
                {
                    NetMessage.SendData(MessageID.SyncNPC, number: NPC.whoAmI);
                }
            }
        }

        // The third form can't die until it transforms, so a hit through the copy is capped the same way.
        public override void ModifyIncomingHit(ref NPC.HitModifiers modifiers)
        {
            base.ModifyIncomingHit(ref modifiers);

            if (HostValid && HostNPC.type == ModContent.NPCType<Okiku>())
            {
                modifiers.DisableCrit();
                modifiers.SetMaxDamage(HostNPC.life - 50);
            }
        }

        public override bool CheckDead()
        {
            if (HostValid)
            {
                NPC.life = 1;
                return false;
            }

            return true;
        }

        public override bool CheckActive()
        {
            return false;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            base.SendExtraAI(writer);
            writer.Write((short)arrivalTimer);
            writer.Write((short)exitTimer);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            base.ReceiveExtraAI(reader);
            arrivalTimer = reader.ReadInt16();
            exitTimer = reader.ReadInt16();
        }
    }
}
