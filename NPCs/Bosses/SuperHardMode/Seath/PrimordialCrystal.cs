using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Buffs.Debuffs;

namespace tsorcRevamp.NPCs.Bosses.SuperHardMode.Seath
{
    [AutoloadBossHead]
    class PrimordialCrystal : ModNPC
    {
        public override void SetStaticDefaults()
        {
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Frostburn] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Frostburn2] = true;
        }
        public override void SetDefaults()
        {
            NPC.netAlways = true;
            NPC.width = 64;
            NPC.height = 64;
            DrawOffsetY = 7;
            NPC.aiStyle = 0;
            NPC.knockBackResist = 0;
            NPC.timeLeft = 22500;
            NPC.damage = 0;
            NPC.defense = 85;
            NPC.HitSound = SoundID.NPCHit5 with { Pitch = 1.2f };
            NPC.DeathSound = SoundID.NPCDeath51;
            NPC.lifeMax = 32000;
            NPC.noGravity = true;
            NPC.noTileCollide = false;
        }
        int? seathID;
        private const uint FrostTouchCooldownTicks = 40;
        private const float MinCrystalSeparationPixels = 560f;
        private const int SpreadSettleTicks = 110;
        private static uint nextCrystalFrostTick;

        public override void AI()
        {
            // Trigger crystal birth flash on the first AI tick so multiplayer clients see flung crystals materialize.
            if (NPC.localAI[0] == 0f)
            {
                NPC.localAI[0] = 1f;

                if (!Main.dedServ)
                {
                    for (int i = 0; i < 12; i++)
                    {
                        Vector2 bodyVel = Main.rand.NextVector2Unit() * Main.rand.NextFloat(2.5f, 7f);
                        int bodyType = i % 2 == 0 ? DustID.IceTorch : DustID.Frost;
                        Dust body = Dust.NewDustPerfect(NPC.Center, bodyType, bodyVel, 35, default, Main.rand.NextFloat(0.95f, 1.45f));
                        body.noGravity = true;
                    }

                    for (int i = 0; i < 8; i++)
                    {
                        Vector2 sparkVel = Main.rand.NextVector2Unit() * Main.rand.NextFloat(5.5f, 10f);
                        Dust spark = Dust.NewDustPerfect(NPC.Center, DustID.AncientLight, sparkVel, 15, new Color(220, 250, 255), Main.rand.NextFloat(0.55f, 0.9f));
                        spark.noGravity = true;
                    }

                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 hazeVel = Main.rand.NextVector2Unit() * Main.rand.NextFloat(0.8f, 2.5f);
                        Dust haze = Dust.NewDustPerfect(NPC.Center, DustID.Cloud, hazeVel, 150, new Color(175, 228, 255), Main.rand.NextFloat(0.55f, 0.78f));
                        haze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                        haze.noGravity = true;
                    }
                }
            }

            NPC.rotation += 0.02f;

            // Server-authoritative wall bounce and sibling repulsion during the first 110 ticks so the final 3 crystals
            // never bunch up against a wall or next to each other before locking in for Prism Thread beams.
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                int settleAge = (int)NPC.ai[1];
                if (settleAge <= SpreadSettleTicks + 40)
                {
                    NPC.ai[1] += 1f;
                }

                if (settleAge < SpreadSettleTicks)
                {
                    if (NPC.oldVelocity.LengthSquared() > 4f)
                    {
                        if (NPC.collideX)
                        {
                            NPC.velocity.X = -NPC.oldVelocity.X * 0.85f;
                        }

                        if (NPC.collideY)
                        {
                            NPC.velocity.Y = -NPC.oldVelocity.Y * 0.85f;
                        }
                    }

                    int crystalType = NPC.type;
                    for (int i = 0; i < Main.maxNPCs; i++)
                    {
                        if (i == NPC.whoAmI)
                        {
                            continue;
                        }

                        NPC other = Main.npc[i];
                        if (!other.active || other.type != crystalType)
                        {
                            continue;
                        }

                        Vector2 offset = NPC.Center - other.Center;
                        float distance = offset.Length();

                        if (distance < MinCrystalSeparationPixels)
                        {
                            Vector2 awayDir;
                            if (distance > 2f)
                            {
                                awayDir = offset / distance;
                            }
                            else
                            {
                                float tieAngle = (NPC.whoAmI - i) * 2.0943951f;
                                awayDir = tieAngle.ToRotationVector2();
                            }

                            float pushStrength = MathHelper.Lerp(1.65f, 0.25f, distance / MinCrystalSeparationPixels);
                            NPC.velocity += awayDir * pushStrength;
                        }
                    }

                    float currentSpeed = NPC.velocity.Length();
                    if (currentSpeed > 26f)
                    {
                        NPC.velocity = (NPC.velocity / currentSpeed) * 26f;
                    }

                    NPC.velocity *= 0.95f;

                    if (settleAge % 8 == 0 || settleAge == SpreadSettleTicks - 1)
                    {
                        NPC.netUpdate = true;
                    }
                }
                else
                {
                    NPC.velocity *= 0.88f;

                    if (NPC.velocity.LengthSquared() < 0.25f && NPC.velocity != Vector2.Zero)
                    {
                        NPC.velocity = Vector2.Zero;
                        NPC.netUpdate = true;
                    }
                }
            }
            else
            {
                NPC.velocity *= 0.95f;
            }

            // Contact damage stays 0 so players cannot farm post-hit i-frames on the crystal;
            // still build Frost on the touching player's own client at most once per 40 ticks.
            if (!Main.dedServ)
            {
                Player localPlayer = Main.LocalPlayer;
                bool touchingCrystal = localPlayer.active && !localPlayer.dead && NPC.Hitbox.Intersects(localPlayer.Hitbox);

                if (touchingCrystal && Main.GameUpdateCount >= nextCrystalFrostTick)
                {
                    nextCrystalFrostTick = Main.GameUpdateCount + FrostTouchCooldownTicks;
                    FrostBuildup.Apply(localPlayer, SeathTheScalelessHead.FrostBuildupPerHit);
                }

                UsefulFunctions.DustRing(NPC.Center, 50, DustID.MagicMirror);
            }

            if (seathID == null || !Main.npc[seathID.Value].active)
            {
                seathID = UsefulFunctions.GetFirstNPC(ModContent.NPCType<NPCs.Bosses.SuperHardMode.Seath.SeathTheScalelessHead>());
            }
            else if (!Main.dedServ)
            {
                Vector2 dustVel = UsefulFunctions.Aim(NPC.Center, Main.npc[seathID.Value].Center, 24);
                dustVel = dustVel.RotatedByRandom(MathHelper.ToRadians(12));
                Dust.NewDustDirect(NPC.position, NPC.width, NPC.height, DustID.IceRod, dustVel.X, dustVel.Y, 60, Color.White, 1.5f).noGravity = true;
                Dust.NewDustDirect(NPC.position, NPC.width, NPC.height, DustID.BlueCrystalShard, dustVel.X, dustVel.Y, 60, Color.White, 1.5f).noGravity = true;
                Dust.NewDustDirect(NPC.position, NPC.width, NPC.height, DustID.IceTorch, dustVel.X, dustVel.Y, 45, default, 1.4f).noGravity = true;
            }

            if (!NPC.AnyNPCs(ModContent.NPCType<NPCs.Bosses.SuperHardMode.Seath.SeathTheScalelessHead>()))
            {
                if (!Main.dedServ)
                {
                    for (int i = 0; i < 32; i++)
                    {
                        Vector2 vel = Main.rand.NextVector2Circular(12f, 12f);
                        Dust bodyDust = Dust.NewDustPerfect(NPC.Center, DustID.IceTorch, vel, 45, default, Main.rand.NextFloat(1.0f, 1.55f));
                        bodyDust.noGravity = true;
                        Dust sparkDust = Dust.NewDustPerfect(NPC.Center, DustID.Electric, vel * 1.4f, 20, default, Main.rand.NextFloat(0.6f, 0.95f));
                        sparkDust.noGravity = true;
                    }
                }

                NPC.active = false;

                if (Main.netMode == NetmodeID.Server)
                {
                    NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, NPC.whoAmI);
                }
            }
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            return true;
        }

        public override void HitEffect(NPC.HitInfo hit)
        {
            if (NPC.life > 0 || Main.dedServ)
            {
                return;
            }

            // Run shatter and barrier-break bursts in HitEffect so multiplayer clients see crystal breaks too.
            for (int i = 0; i < 36; i++)
            {
                Vector2 vel = Main.rand.NextVector2Circular(14f, 14f);
                Dust bodyDust = Dust.NewDustPerfect(NPC.Center, DustID.IceTorch, vel, 45, default, Main.rand.NextFloat(1.0f, 1.55f));
                bodyDust.noGravity = true;
                Dust sparkDust = Dust.NewDustPerfect(NPC.Center, DustID.Electric, vel * 1.4f, 20, default, Main.rand.NextFloat(0.6f, 0.95f));
                sparkDust.noGravity = true;
            }

            for (int i = 0; i < 12; i++)
            {
                Vector2 hazeVel = Main.rand.NextVector2Circular(3.5f, 3.5f);
                Dust haze = Dust.NewDustPerfect(NPC.Center, DustID.Cloud, hazeVel, 150, new Color(175, 228, 255), Main.rand.NextFloat(0.6f, 0.8f));
                haze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                haze.noGravity = true;
            }

            bool lastCrystal = NPC.CountNPCS(ModContent.NPCType<PrimordialCrystal>()) <= 1;
            int dustCount = lastCrystal ? 15 : 4;

            int headType = ModContent.NPCType<SeathTheScalelessHead>();
            int bodyType = ModContent.NPCType<SeathTheScalelessBody>();
            int body2Type = ModContent.NPCType<SeathTheScalelessBody2>();
            int body3Type = ModContent.NPCType<SeathTheScalelessBody3>();
            int legsType = ModContent.NPCType<SeathTheScalelessLegs>();
            int tailType = ModContent.NPCType<SeathTheScalelessTail>();

            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC segment = Main.npc[i];
                if (!segment.active)
                {
                    continue;
                }

                bool isSeathSegment = segment.type == headType
                    || segment.type == bodyType
                    || segment.type == body2Type
                    || segment.type == body3Type
                    || segment.type == legsType
                    || segment.type == tailType;

                if (!isSeathSegment)
                {
                    continue;
                }

                for (int j = 0; j < dustCount; j++)
                {
                    Vector2 vel = Main.rand.NextVector2Circular(12f, 12f);
                    Dust bodyDust = Dust.NewDustPerfect(segment.Center, DustID.IceTorch, vel, 45, default, Main.rand.NextFloat(0.95f, 1.45f));
                    bodyDust.noGravity = true;
                    Dust sparkDust = Dust.NewDustPerfect(segment.Center, DustID.Electric, vel * 1.35f, 20, default, Main.rand.NextFloat(0.55f, 0.9f));
                    sparkDust.noGravity = true;
                }

                // When the last standing crystal breaks Seath's immunity, billow pale cyan haze along every segment.
                if (lastCrystal)
                {
                    for (int j = 0; j < 4; j++)
                    {
                        Vector2 hazeVel = Main.rand.NextVector2Circular(3.2f, 3.2f);
                        Dust shellHaze = Dust.NewDustPerfect(segment.Center, DustID.Cloud, hazeVel, 150, new Color(175, 228, 255), Main.rand.NextFloat(0.55f, 0.78f));
                        shellHaze.fadeIn = Main.rand.NextFloat(1.35f, 1.65f);
                        shellHaze.noGravity = true;
                    }
                }
            }
        }

        public override bool CheckActive()
        {
            return false;
        }

    }
}