using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items;
using tsorcRevamp.Content.Items.BossBags;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.NPCs.Enemies.JungleWyvernJuvenile;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.JungleWyvern
{
    [AutoloadBossHead]
    class JungleWyvernHead : ModNPC, IStaggerable
    {

        int breathCD = 180;
        bool breath = false;
        int juvenileSpawnTimer = 0;
        // Real Expert damage per hit, before defense (ported from raw: projectile x4, contact x2).
        public const int DamageHeadContact = 170;
        public const int DamageBodyContact = 130;  // Body, Legs
        public const int DamageRearContact = 70;   // Body2, Body3, Tail
        public const int DamageBreath = 92;
        public const int DamagePoisonFlames = 100;
        public int CursedFlamesDamage = EnemyDamage.Projectile(DamageBreath);
        public override void SetStaticDefaults()
        {
            //NPCID.Sets.ImmuneToRegularBuffs[Type] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Poisoned] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.OnFire] = true;
        }
        public override void SetDefaults()
        {
            NPC.aiStyle = 6;
            NPC.netAlways = true;
            NPC.npcSlots = 1;
            NPC.width = 45;
            NPC.height = 45;
            NPC.timeLeft = 22000;
            EnemyDamage.SetContact(NPC, DamageHeadContact);
            NPC.defense = 16;
            NPC.HitSound = SoundID.NPCHit7;
            NPC.DeathSound = SoundID.NPCDeath8;
            NPC.lifeMax = 22000;
            NPC.knockBackResist = 0f;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.behindTiles = true;
            NPC.boss = true;
            NPC.value = 113490;
            NPC.rarity =13;
            despawnHandler = new NPCDespawnHandler(LangUtils.GetTextValue("NPCs.JungleWyvernHead.DespawnHandler"), Color.GreenYellow, DustID.GreenFairy);

            // Poise: the head owns the bar (PoiseProfiles); body hits feed it at half. Its stagger drives its own body.
            tsorcRevampGlobalNPC poise = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            poise.SegmentPoiseShare = 0.5f;
            poise.StaggerOwnsMovement = true;
            // Stagger = crash to the ground and lie limp (TickStaggerCrash ends it); this is only the upper bound.
            poise.StaggerDurationTicks = StaggerMaxFallTicks + StaggerLimpTicks + 30;
        }

        // ---- Stagger crash (modelled on Seath's) ----
        // The wings give out, it drops out of the sky, crashes, lies limp with the body draped behind it, then lifts off.
        // Runs on every machine from PreAI while StaggerTimer > 0.
        const int StaggerMaxFallTicks = 120;      // give up falling after 2s (no floor below) and go limp in place
        const int StaggerLimpTicks = 180;         // 3s down on the ground
        const int StaggerRiseImmunityTicks = 240; // no re-stagger for 4s after it gets back up
        bool wasStaggered;
        bool staggerLanded;
        int staggerFallTicks;
        int staggerLimpTicks;
        int staggerFacing = 1;   // latched when the crash starts so the head never flips as its skid stops

        /// <summary>True while the wyvern is down (falling or limp): segments slump and nothing deals contact damage.</summary>
        internal bool IsStaggerSlumping => wasStaggered && NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer > 0;

        static JungleWyvernHead HeadOf(NPC segment)
        {
            int headIndex = segment.realLife >= 0 ? segment.realLife : segment.whoAmI;
            if (headIndex < 0 || headIndex >= Main.maxNPCs || !Main.npc[headIndex].active)
            {
                return null;
            }
            return Main.npc[headIndex].ModNPC as JungleWyvernHead;
        }

        /// <summary>No contact damage from any part of the wyvern while it is down.</summary>
        internal static bool SegmentIsSlumping(NPC segment) => HeadOf(segment)?.IsStaggerSlumping == true;

        /// <summary>Called from every follower segment's PostAI: drapes it onto the floor while the head is down.</summary>
        internal static void TryApplyStaggerSlump(NPC segment)
        {
            JungleWyvernHead head = HeadOf(segment);
            if (head == null || !head.IsStaggerSlumping)
            {
                return;
            }
            BossStagger.SlumpSegment(segment, head.staggerFallTicks + head.staggerLimpTicks);
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot) => !IsStaggerSlumping;

        void TickStaggerCrash(tsorcRevampGlobalNPC poise)
        {
            if (!wasStaggered)
            {
                staggerFallTicks = 0;
                staggerLimpTicks = 0;
                staggerFacing = NPC.velocity.X != 0f ? Math.Sign(NPC.velocity.X) : (NPC.rotation.ToRotationVector2().Y >= 0f ? 1 : -1);
                // Staggered while buried in terrain: collapse right where it is.
                staggerLanded = Collision.SolidCollision(NPC.position, NPC.width, NPC.height, true);
            }

            int facing = staggerFacing;
            if (!staggerLanded)
            {
                // Falling: gravity takes it, keeping a little of its forward drift so the body drapes rather than stacks.
                staggerFallTicks++;
                NPC.velocity.X = MathHelper.Lerp(NPC.velocity.X, facing * 2.4f, 0.06f);
                NPC.velocity.Y = Math.Min(NPC.velocity.Y + 0.55f, 15f);
                NPC.rotation = (float)Math.Atan2(NPC.velocity.Y, NPC.velocity.X) + 1.57f;

                float probeDepth = Math.Max(6f, NPC.velocity.Y + 2f);
                bool hitFloor = NPC.velocity.Y > 0f
                    && Collision.SolidCollision(new Vector2(NPC.position.X, NPC.Bottom.Y), NPC.width, (int)probeDepth, true);
                if (!Main.dedServ && Main.rand.NextBool(2))
                {
                    Dust leaf = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(22f, 18f), DustID.GreenFairy,
                        -NPC.velocity * 0.15f, 100, default, Main.rand.NextFloat(1f, 1.4f));
                    leaf.noGravity = true;
                }
                if (hitFloor || staggerFallTicks >= StaggerMaxFallTicks)
                {
                    staggerLanded = true;
                    if (hitFloor)
                    {
                        CrashImpact();
                    }
                    if (Main.netMode == NetmodeID.Server)
                    {
                        NPC.netUpdate = true;
                    }
                }
                return;
            }

            // Down: a short skid along the floor, then still, the head rolled onto its side.
            staggerLimpTicks++;
            NPC.velocity.X *= 0.86f;
            NPC.velocity.Y = 0f;
            if (Math.Abs(NPC.velocity.X) < 0.05f)
            {
                NPC.velocity.X = 0f;
            }
            float lyingRotation = facing * MathHelper.PiOver2 + facing * 0.18f;
            NPC.rotation = NPC.rotation.AngleLerp(lyingRotation, 0.12f);

            if (!Main.dedServ)
            {
                // Laboured, poisonous breaths from the jaw and daze sparks over the head.
                if (staggerLimpTicks % 40 == 20)
                {
                    Vector2 mouth = NPC.Center + new Vector2(facing * 24f, 4f);
                    for (int i = 0; i < 10; i++)
                    {
                        Dust breathPuff = Dust.NewDustPerfect(mouth, DustID.CursedTorch, new Vector2(facing * Main.rand.NextFloat(0.8f, 2.4f), Main.rand.NextFloat(-1.1f, 0.2f)),
                            80, default, Main.rand.NextFloat(0.9f, 1.3f));
                        breathPuff.noGravity = true;
                    }
                }
                BossStagger.DazeDust(NPC, DustID.GreenFairy);
                // Stirring: the last half-second before it rises, leaves whip up under the wings.
                if (staggerLimpTicks > StaggerLimpTicks - 30)
                {
                    Dust stir = Dust.NewDustPerfect(NPC.Center + new Vector2(Main.rand.NextFloat(-50f, 50f), 14f), DustID.JungleGrass,
                        new Vector2(0f, -Main.rand.NextFloat(1f, 3f)), 40, default, Main.rand.NextFloat(1.1f, 1.5f));
                    stir.noGravity = true;
                }
            }

            if (staggerLimpTicks >= StaggerLimpTicks)
            {
                // Back up: end the stagger now and grant a window before it can be broken again.
                poise.StaggerTimer = 0;
                poise.PoiseBreakCooldown = Math.Max(poise.PoiseBreakCooldown, StaggerRiseImmunityTicks);
                NPC.velocity = new Vector2(facing * 2f, -6f);
                if (Main.netMode == NetmodeID.Server)
                {
                    NPC.netUpdate = true;
                }
            }
        }

        void CrashImpact()
        {
            if (Main.dedServ)
            {
                return;
            }
            Terraria.Audio.SoundEngine.PlaySound(SoundID.DD2_OgreGroundPound with { Volume = 1f, Pitch = -0.1f }, NPC.Center);
            Terraria.Audio.SoundEngine.PlaySound(SoundID.NPCHit7 with { Volume = 0.8f, Pitch = -0.5f }, NPC.Center);
            UsefulFunctions.ScreenShake(NPC.Center, 8f, 18, 900f);

            Vector2 ground = NPC.Bottom;
            // Mud and grass thrown out low along the floor both ways.
            for (int i = 0; i < 46; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                Vector2 velocity = new Vector2(side * Main.rand.NextFloat(2.5f, 9f), -Main.rand.NextFloat(0.5f, 3.5f));
                int dustType = i % 3 == 0 ? DustID.Mud : DustID.JungleGrass;
                Dust debris = Dust.NewDustPerfect(ground + new Vector2(Main.rand.NextFloat(-20f, 20f), -4f), dustType, velocity, 0, default, Main.rand.NextFloat(1.1f, 1.6f));
                debris.noGravity = false;
            }
            // Spores and leaves bursting off its hide.
            for (int i = 0; i < 26; i++)
            {
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-6f, 6f), -Main.rand.NextFloat(2f, 7f));
                int dustType = i % 3 == 0 ? DustID.JungleSpore : DustID.GreenFairy;
                Dust spore = Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(24f, 16f), dustType, velocity, 40, default, Main.rand.NextFloat(0.95f, 1.4f));
                spore.noGravity = true;
            }
            // A cloud of dust rolling out from the impact.
            for (int i = 0; i < 16; i++)
            {
                Vector2 velocity = new Vector2(Main.rand.NextFloat(-3.2f, 3.2f), -Main.rand.NextFloat(0.3f, 1.6f));
                Dust haze = Dust.NewDustPerfect(ground + new Vector2(Main.rand.NextFloat(-30f, 30f), -10f), DustID.Smoke, velocity, 150, new Color(150, 170, 110), Main.rand.NextFloat(1f, 1.4f));
                haze.noGravity = true;
            }
        }

        /// <summary>True while the wyvern this segment belongs to is staggered (segments hold their fire).</summary>
        internal static bool HeadStaggered(NPC segment)
        {
            int headIndex = segment.realLife >= 0 ? segment.realLife : segment.whoAmI;
            if (headIndex < 0 || headIndex >= Main.maxNPCs)
            {
                return false;
            }
            NPC head = Main.npc[headIndex];
            return head.active && head.ModNPC is JungleWyvernHead && head.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer > 0;
        }

        public void OnStagger(NPC npc)
        {
            // A stagger chokes off the breath stream.
            breath = false;
            breathCD = 100;
            NPC.netUpdate = true;
        }

        public override bool PreAI()
        {
            tsorcRevampGlobalNPC poise = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            if (poise.StaggerTimer <= 0)
            {
                wasStaggered = false;
                return true;
            }
            // Staggered: crash to the ground and lie limp; the body drapes behind it (segments' PostAI).
            TickStaggerCrash(poise);
            wasStaggered = true;
            return false;
        }


        NPCDespawnHandler despawnHandler;
        public override void AI()
        {
            despawnHandler.TargetAndDespawn(NPC.whoAmI);

            //spawn body
            if (Main.netMode != NetmodeID.MultiplayerClient && NPC.ai[0] == 0f)
            {
                NPC.ai[2] = NPC.whoAmI;
                NPC.realLife = NPC.whoAmI;
                int num119 = NPC.whoAmI;
                for (int i = 0; i < 22; i++)
                {
                    int npcType = ModContent.NPCType<JungleWyvernBody>();
                    switch (i)
                    {
                        //2 body parts (0-1)
                        case 2: //legs
                                //4 body parts (3-6)
                        case 7: //legs etc
                        case 12:
                        case 17:
                            npcType = ModContent.NPCType<JungleWyvernLegs>();
                            break;
                        case 19:
                            npcType = ModContent.NPCType<JungleWyvernBody2>();
                            break;
                        case 20:
                            npcType = ModContent.NPCType<JungleWyvernBody3>();
                            break;
                        case 21:
                            npcType = ModContent.NPCType<JungleWyvernTail>();
                            break;
                    }
                    int num122 = NPC.NewNPC(NPC.GetSource_FromAI(), (int)(NPC.position.X + NPC.width / 2), (int)(NPC.position.Y + (float)NPC.height), npcType, NPC.whoAmI);
                    Main.npc[num122].ai[2] = NPC.whoAmI;
                    Main.npc[num122].realLife = NPC.whoAmI;
                    Main.npc[num122].ai[1] = num119;
                    Main.npc[num119].ai[0] = num122;
                    NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, num122);
                    num119 = num122;
                }
            }
            if (NPC.CountNPCS(ModContent.NPCType<JungleWyvernJuvenileHead>()) < 2)
            {
                juvenileSpawnTimer += Main.rand.Next(1, 3);
            }


            if (juvenileSpawnTimer >= 1900 && NPC.CountNPCS(ModContent.NPCType<JungleWyvernJuvenileHead>()) < 2) //1900 was 1200
            {
                if (Vector2.Distance(Main.player[NPC.target].Center, NPC.Center) > 500)
                {
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        NPC.NewNPC(NPC.GetSource_FromAI(), (int)NPC.position.X + Main.rand.Next(-20, 20), (int)NPC.position.Y + Main.rand.Next(-20, 20), ModContent.NPCType<JungleWyvernJuvenileHead>());
                    }
                    juvenileSpawnTimer = 0;
                }
            }

            if (Main.rand.NextBool(240)) //was 120
            {
                breath = true;
                Terraria.Audio.SoundEngine.PlaySound(SoundID.Item34);
                NPC.netUpdate = true;
            }

            if (breath)
            {

                float rotation = (float)Math.Atan2(NPC.Center.Y - Main.player[NPC.target].Center.Y, NPC.Center.X - Main.player[NPC.target].Center.X);
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {

                    int num54 = Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center.X + (5 * NPC.direction), NPC.Center.Y /*+ (5f * npc.direction)*/, NPC.velocity.X * 3f + (float)Main.rand.Next(-2, 2), NPC.velocity.Y * 3f + (float)Main.rand.Next(-2, 2), ModContent.ProjectileType<JungleWyvernFire>(), CursedFlamesDamage, 0f, Main.myPlayer); //cursed dragons breath
                    Main.projectile[num54].timeLeft = 20;//was 25
                    Main.projectile[num54].scale = 0.5f;

                }
                NPC.netUpdate = true;


                breathCD--;

            }

            if (breathCD <= 0)
            {
                breath = false;
                breathCD = 100;
                Terraria.Audio.SoundEngine.PlaySound(SoundID.Item34); //Item20 = flame, Item34 = flamethrower / breath
            }

            if (NPC.velocity.X < 0f)
            {
                NPC.spriteDirection = 1;
            }
            if (NPC.velocity.X > 0f)
            {
                NPC.spriteDirection = -1;
            }
            float num111 = 12f;
            float Acceleration = 0.15f;
            Vector2 vector14 = new Vector2(NPC.position.X + NPC.width * 0.5f, NPC.position.Y + NPC.height * 0.5f);
            float num113 = Main.rand.Next(-500, 500) + Main.player[NPC.target].position.X + Main.player[NPC.target].width / 2;
            float num114 = Main.rand.Next(-500, 500) + Main.player[NPC.target].position.Y + Main.player[NPC.target].height / 2;
            num113 = (int)(num113 / 16f) * 16;
            num114 = (int)(num114 / 16f) * 16;
            vector14.X = (int)(vector14.X / 16f) * 16;
            vector14.Y = (int)(vector14.Y / 16f) * 16;
            num113 -= vector14.X;
            num114 -= vector14.Y;
            float num115 = (float)Math.Sqrt(num113 * num113 + num114 * num114);
            float num116 = Math.Abs(num113);
            float num117 = Math.Abs(num114);
            float num118 = num111 / num115;
            num113 *= num118;
            num114 *= num118;
            bool flee = false;
            if (((NPC.velocity.X > 0f && num113 < 0f) || (NPC.velocity.X < 0f && num113 > 0f) || (NPC.velocity.Y > 0f && num114 < 0f) || (NPC.velocity.Y < 0f && num114 > 0f)) && Math.Abs(NPC.velocity.X) + Math.Abs(NPC.velocity.Y) > Acceleration / 2f && num115 < 300f)
            {
                flee = true;
                if (Math.Abs(NPC.velocity.X) + Math.Abs(NPC.velocity.Y) < num111)
                {
                    NPC.velocity *= 1.1f;
                }
            }
            if (NPC.position.Y > Main.player[NPC.target].position.Y || Main.player[NPC.target].dead)
            {
                flee = true;
                if (Math.Abs(NPC.velocity.X) < num111 / 2f)
                {
                    if (NPC.velocity.X == 0f)
                    {
                        NPC.velocity.X = NPC.velocity.X - (float)NPC.direction;
                    }
                    NPC.velocity.X = NPC.velocity.X * 1.1f;
                }
                else if (NPC.velocity.Y > 0f - num111)
                {
                    NPC.velocity.Y = NPC.velocity.Y - Acceleration;
                }
            }
            if (!flee)
            {
                if ((NPC.velocity.X > 0f && num113 > 0f) || (NPC.velocity.X < 0f && num113 < 0f) || (NPC.velocity.Y > 0f && num114 > 0f) || (NPC.velocity.Y < 0f && num114 < 0f))
                {
                    if (NPC.velocity.X < num113)
                    {
                        NPC.velocity.X = NPC.velocity.X + Acceleration;
                    }
                    else if (NPC.velocity.X > num113)
                    {
                        NPC.velocity.X = NPC.velocity.X - Acceleration;
                    }
                    if (NPC.velocity.Y < num114)
                    {
                        NPC.velocity.Y = NPC.velocity.Y + Acceleration;
                    }
                    else if (NPC.velocity.Y > num114)
                    {
                        NPC.velocity.Y = NPC.velocity.Y - Acceleration;
                    }
                    if ((double)Math.Abs(num114) < (double)num111 * 0.2 && ((NPC.velocity.X > 0f && num113 < 0f) || (NPC.velocity.X < 0f && num113 > 0f)))
                    {
                        if (NPC.velocity.Y > 0f)
                        {
                            NPC.velocity.Y = NPC.velocity.Y + Acceleration * 2f;
                        }
                        else
                        {
                            NPC.velocity.Y = NPC.velocity.Y - Acceleration * 2f;
                        }
                    }
                    if ((double)Math.Abs(num113) < (double)num111 * 0.2 && ((NPC.velocity.Y > 0f && num114 < 0f) || (NPC.velocity.Y < 0f && num114 > 0f)))
                    {
                        if (NPC.velocity.X > 0f)
                        {
                            NPC.velocity.X = NPC.velocity.X + Acceleration * 2f;
                        }
                        else
                        {
                            NPC.velocity.X = NPC.velocity.X - Acceleration * 2f;
                        }
                    }
                }
                else if (num116 > num117)
                {
                    if (NPC.velocity.X < num113)
                    {
                        NPC.velocity.X = NPC.velocity.X + Acceleration * 1.1f;
                    }
                    else if (NPC.velocity.X > num113)
                    {
                        NPC.velocity.X = NPC.velocity.X - Acceleration * 1.1f;
                    }
                    if ((double)(Math.Abs(NPC.velocity.X) + Math.Abs(NPC.velocity.Y)) < (double)num111 * 0.5)
                    {
                        if (NPC.velocity.Y > 0f)
                        {
                            NPC.velocity.Y = NPC.velocity.Y + Acceleration;
                        }
                        else
                        {
                            NPC.velocity.Y = NPC.velocity.Y - Acceleration;
                        }
                    }
                }
                else
                {
                    if (NPC.velocity.Y < num114)
                    {
                        NPC.velocity.Y = NPC.velocity.Y + Acceleration * 1.1f;
                    }
                    else if (NPC.velocity.Y > num114)
                    {
                        NPC.velocity.Y = NPC.velocity.Y - Acceleration * 1.1f;
                    }
                    if ((double)(Math.Abs(NPC.velocity.X) + Math.Abs(NPC.velocity.Y)) < (double)num111 * 0.5)
                    {
                        if (NPC.velocity.X > 0f)
                        {
                            NPC.velocity.X = NPC.velocity.X + Acceleration;
                        }
                        else
                        {
                            NPC.velocity.X = NPC.velocity.X - Acceleration;
                        }
                    }
                }
            }
            NPC.rotation = (float)Math.Atan2(NPC.velocity.Y, NPC.velocity.X) + 1.57f;
            if (Main.rand.NextBool(3))
            {
                int dust = Dust.NewDust(new Vector2(NPC.position.X, NPC.position.Y), NPC.width, NPC.height, 62, 0f, 0f, 100, Color.White, 2f);
                Main.dust[dust].noGravity = true;
            }
            if (NPC.life <= 0)
            {
                NPC.active = false;
            }
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            Vector2 origin = new Vector2(TextureAssets.Npc[NPC.type].Value.Width / 2, TextureAssets.Npc[NPC.type].Value.Height / Main.npcFrameCount[NPC.type] / 2);
            Color alpha = Color.White;
            SpriteEffects effects = SpriteEffects.None;
            if (NPC.spriteDirection == 1)
            {
                effects = SpriteEffects.FlipHorizontally;
            }
            spriteBatch.Draw(TextureAssets.Npc[NPC.type].Value, new Vector2(NPC.position.X - Main.screenPosition.X + NPC.width / 2 - (float)TextureAssets.Npc[NPC.type].Value.Width * NPC.scale / 2f + origin.X * NPC.scale, NPC.position.Y - Main.screenPosition.Y + (float)NPC.height - (float)TextureAssets.Npc[NPC.type].Value.Height * NPC.scale / (float)Main.npcFrameCount[NPC.type] + 4f + origin.Y * NPC.scale + 56f), NPC.frame, alpha, NPC.rotation, origin, NPC.scale, effects, 0f);
            NPC.alpha = 255;
            return true;
        }

        private static int ClosestSegment(NPC head, params int[] segmentIDs)
        {
            List<int> segmentIDList = new List<int>(segmentIDs);
            Vector2 targetPos = Main.player[head.target].Center;
            int closestSegment = head.whoAmI; //head is default, updates later
            float minDist = 1000000f; //arbitrarily large, updates later
            for (int i = 0; i < Main.npc.Length; i++)
            { //iterate through every NPC
                NPC npc = Main.npc[i];
                if (npc != null && npc.active && segmentIDList.Contains(npc.type))
                { //if the npc is part of the wyvern
                    float targetDist = (npc.Center - targetPos).Length();
                    if (targetDist < minDist)
                    { //if we're closer than the previously closer segment (or closer than 1,000,000 if it's the first iteration, so always)
                        minDist = targetDist; //update minDist. future iterations will compare against the updated value
                        closestSegment = i; //and set closestSegment to the whoAmI of the closest segment
                    }
                }
            }
            return closestSegment; //the whoAmI of the closest segment
        }

        public override bool PreKill()
        {
            for (int i = 0; i < Main.maxNPCs; i++)
            {
                if (Main.npc[i].active && Main.npc[i].type == ModContent.NPCType<NPCs.Enemies.JungleWyvernJuvenile.JungleWyvernJuvenileHead>())
                {
                    Main.npc[i].active = false;
                }
            }
            int closestSegmentID = ClosestSegment(NPC, ModContent.NPCType<JungleWyvernBody>(), ModContent.NPCType<JungleWyvernBody2>(), ModContent.NPCType<JungleWyvernBody3>(), ModContent.NPCType<JungleWyvernTail>());
            NPC.position = Main.npc[closestSegmentID].position; //teleport the head to the location of the closest segment before running npcloot
            return true;
        }

        public override bool CheckActive()
        {
            return false;
        }
        public override void BossLoot(ref string name, ref int potionType)
        {
            potionType = ItemID.GreaterHealingPotion;
        }

        public override void ModifyNPCLoot(NPCLoot npcLoot)
        {
            npcLoot.Add(ItemDropRule.BossBag(ModContent.ItemType<JungleWyvernBag>()));
            IItemDropRule notExpertCondition = new LeadingConditionRule(new Conditions.NotExpert());
            notExpertCondition.OnSuccess(ItemDropRule.Common(ItemID.Amethyst, 1, 1, 7));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ItemID.Topaz, 1, 1, 7));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ItemID.Sapphire, 1, 1, 7));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ItemID.Emerald, 1, 1, 7));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ItemID.Ruby, 1, 1, 7));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ItemID.Amber, 1, 1, 7));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ItemID.Diamond, 1, 1, 7));
            npcLoot.Add(notExpertCondition);
            npcLoot.Add(ItemDropRule.ByCondition(tsorcRevamp.tsorcItemDropRuleConditions.NonExpertFirstKillRule, ModContent.ItemType<StaminaVessel>()));
        }
        public override void ModifyHitByItem(Player player, Item item, ref NPC.HitModifiers modifiers)
        {
            modifiers.FinalDamage *= 2;
        }
    }
}
