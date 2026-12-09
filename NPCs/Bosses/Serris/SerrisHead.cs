using Microsoft.Xna.Framework;
using System;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.Serris
{
    [AutoloadBossHead]
    class SerrisHead : ModNPC
    {
        public override void SetStaticDefaults()
        {
            Main.npcFrameCount[NPC.type] = 3;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
        }
        public override void SetDefaults()
        {
            NPC.netAlways = true;
            NPC.npcSlots = 5;
            NPC.width = 38;
            NPC.height = 70;
            NPC.aiStyle = 6;
            NPC.timeLeft = 22750;
            EnemyDamage.SetContact(NPC, DamageContactIdle);
            NPC.defense = 999999;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = SoundID.NPCDeath5;
            NPC.lavaImmune = true;
            NPC.knockBackResist = 0;
            NPC.lifeMax = 6000;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.behindTiles = true;
            NPC.boss = true;
            Music = 12;
            NPC.value = 0;

            //If one already exists, don't add text to the others despawnhandler (so it doesn't show duplicate messages if you die)
            if (NPC.CountNPCS(ModContent.NPCType<NPCs.Bosses.Serris.SerrisHead>()) > 1)
            {
                despawnHandler = new NPCDespawnHandler(DustID.Firework_Blue);
            }
            else
            {
                despawnHandler = new NPCDespawnHandler(LangUtils.GetTextValue("NPCs.SerrisHead.DespawnHandler"), Color.Cyan, DustID.Firework_Blue);
            }
        }
        // Real Expert damage per hit, before defense. No poise: every hit already costs it a 1000-life chunk and
        // triggers its invulnerable speed boost (PoiseExcluded), so a stagger would only fight that reaction.
        const int DamageContactIdle = 52;
        const int DamageContact = 80;
        const int DamageContactBoosted = 110;
        const int distortionDamage = 180;


        bool tailSpawned = false;
        bool speedBoost = false;
        bool timeLock = false;
        int SoundDelay = 0;
        int srs = 0;
        int Previous = 0;
        public static int[] bodyTypes = new int[] { ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>(), ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>(), ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>(), ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>(), ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>(), ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>(), ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>(), ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>(), ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>(), ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>(), ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>(), ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>(), ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>(), ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>() };
        int projCooldown = 0;
        int nextSegment;
        NPCDespawnHandler despawnHandler;
        public override void AI()
        {
            despawnHandler.TargetAndDespawn(NPC.whoAmI);

            if (!Main.npc[nextSegment].active)
            {
                tailSpawned = false;
            }

            if (Math.Abs(NPC.position.Y - Main.player[NPC.target].position.Y) > 1800 || Math.Abs(NPC.position.Y - Main.player[NPC.target].position.Y) > 3200)
            {
                float angle = Main.rand.Next(0, 360);
                NPC.position.X = Main.player[NPC.target].position.X + (100 * (float)Math.Cos(angle) * 16);
                NPC.position.Y = Main.player[NPC.target].position.Y + (100 * (float)Math.Sin(angle) * 16);
            }

            if ((NPC.life % 1000) != 0 && NPC.life > 1)
            {
                NPC.life -= NPC.life % 1000;
                if (NPC.life <= 0)
                {
                    NPC.life = 1;
                }

                timeLock = false;
                NPC.ai[0] = 2;
                Terraria.Audio.SoundEngine.PlaySound(SoundID.Zombie40, NPC.Center);
                NPC.netUpdate = true;
            }

            if (NPC.velocity.X < 0f)
            {
                NPC.spriteDirection = -1;
            }
            if (NPC.velocity.X > 0f)
            {
                NPC.spriteDirection = 1;
            }

            int maxBoostedSpeed = 10;
            int maxNormalSpeed = 7;
            if (speedBoost)
            {
                NPC.velocity = Vector2.Clamp(NPC.velocity, new Vector2(-maxBoostedSpeed, -maxBoostedSpeed), new Vector2(maxBoostedSpeed, maxBoostedSpeed));
            }
            else
            {
                NPC.velocity = Vector2.Clamp(NPC.velocity, new Vector2(-maxNormalSpeed, -maxNormalSpeed), new Vector2(maxNormalSpeed, maxNormalSpeed));
            }


            NPC.ai[0]++;
            if (NPC.ai[0] <= 1 || NPC.ai[0] >= 400)
            {
                speedBoost = false;
                timeLock = true;
                SoundDelay = 0;
                NPC.dontTakeDamage = false;
                EnemyDamage.SetContact(NPC, DamageContact);
                Main.npc[srs].damage = EnemyDamage.ScaleContact(DamageContact);

                if (!tailSpawned)
                {
                    Previous = NPC.whoAmI;
                    for (int i = 0; i < 15; i++)
                    {
                        if (i >= 0 && i < 14)
                        {
                            srs = NPC.NewNPC(NPC.GetSource_FromAI(), (int)NPC.position.X + (NPC.width / 2), (int)NPC.position.Y + (NPC.height / 2), ModContent.NPCType<NPCs.Bosses.Serris.SerrisBody>(), NPC.whoAmI);
                        }
                        else
                        {
                            srs = NPC.NewNPC(NPC.GetSource_FromAI(), (int)NPC.position.X + (NPC.width / 2), (int)NPC.position.Y + (NPC.height / 2), ModContent.NPCType<NPCs.Bosses.Serris.SerrisTail>(), NPC.whoAmI);
                        }
                        if (i == 0)
                        {
                            nextSegment = NPC.whoAmI;
                        }
                        Main.npc[srs].realLife = NPC.whoAmI;
                        Main.npc[srs].ai[2] = (float)NPC.whoAmI;
                        Main.npc[srs].ai[1] = (float)Previous;
                        Main.npc[Previous].ai[0] = (float)srs;
                        NetMessage.SendData(23, -1, -1, null, srs, 0f, 0f, 0f, 0);
                        Previous = srs;
                    }
                    tailSpawned = true;
                }
            }
            else if (NPC.ai[0] >= 2)
            {
                NPC.dontTakeDamage = true;
                NPC.position += NPC.velocity * 1.5f;
                speedBoost = true;
                SoundDelay++;
                EnemyDamage.SetContact(NPC, DamageContactBoosted);
                Main.npc[srs].damage = EnemyDamage.ScaleContact(DamageContactBoosted);
                if (SoundDelay > 14)
                {
                    Terraria.Audio.SoundEngine.PlaySound(new Terraria.Audio.SoundStyle("tsorcRevamp/Sounds/Custom/SpeedBooster") with { Volume = 1f }, NPC.Center);
                    SoundDelay = 0;
                }
            }
            if (timeLock)
            {
                NPC.ai[0] = 0;
            }

            if (projCooldown > 0)
            {
                projCooldown--;
            }
            else
            {
                //If this isn't the only one left, fire at lower speed to prevent spamming the player to death
                if (NPC.CountNPCS(ModContent.NPCType<NPCs.Bosses.Serris.SerrisHead>()) > 1)
                {
                    projCooldown = 250;
                }
                else
                {
                    projCooldown = 100;
                }
                float speed = 9f;
                Vector2 vector8 = new Vector2(NPC.position.X + (NPC.width * 0.5f), NPC.position.Y + (NPC.height / 2));
                float distanceFactor = Vector2.Distance(vector8, Main.player[NPC.target].position) / speed;
                float speedX = ((Main.player[NPC.target].position.X + (Main.player[NPC.target].width * 0.5f)) - vector8.X) / distanceFactor;
                float speedY = ((Main.player[NPC.target].position.Y + (Main.player[NPC.target].height * 0.5f)) - vector8.Y) / distanceFactor;
                float angle = (float)Math.Atan2(speedY, speedX);
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    Projectile.NewProjectile(NPC.GetSource_FromThis(), vector8.X, vector8.Y, speedX, speedY, ModContent.ProjectileType<GravityDistortion>(), EnemyDamage.Projectile(distortionDamage), 0f, Main.myPlayer, 0, speed);
                    Terraria.Audio.SoundEngine.PlaySound(SoundID.Item91 with { Volume = 0.7f, Pitch = -0.8f }, NPC.Center);
                }
            }

        }

        public override bool CheckActive()
        {
            return false;
        }
        public override void OnKill()
        {
            Vector2 vector8 = new Vector2(NPC.position.X + (NPC.width * 0.5f), NPC.position.Y + (NPC.height / 2));
            Main.npc[srs].active = false;
            Main.npc[Previous].active = false;
            if (!(NPC.CountNPCS(ModContent.NPCType<NPCs.Bosses.Serris.SerrisHead>()) > 1))
            {
                UsefulFunctions.BroadcastText(LangUtils.GetTextValue("NPCs.SerrisHead.Transform"), Color.Cyan);
                NPC.NewNPC(NPC.GetSource_FromAI(), (int)(NPC.position.X + (float)(NPC.width / 2)), (int)(NPC.position.Y + (float)NPC.height), ModContent.NPCType<NPCs.Bosses.Serris.SerrisX>(), 0);
            }
            if (!Main.dedServ)
            {
                Gore.NewGore(NPC.GetSource_Death(), vector8, new Vector2((float)Main.rand.Next(-30, 31) * 0.2f, (float)Main.rand.Next(-30, 31) * 0.2f), Mod.Find<ModGore>("Serris Gore 1").Type, 1f);
            }
        }

        public override bool PreKill()
        {
            NPC.boss = false;
            return base.PreKill();
        }
        public override void FindFrame(int currentFrame)
        {
            int num = 1;
            if (!Main.dedServ)
            {
                num = TextureAssets.Npc[NPC.type].Value.Height / Main.npcFrameCount[NPC.type];
            }
            NPC.frameCounter += 1.0;
            if (speedBoost)
            {
                if (NPC.frameCounter >= 0 && NPC.frameCounter < 15)
                {
                    NPC.frame.Y = num;
                }
                if (NPC.frameCounter >= 15 && NPC.frameCounter < 30)
                {
                    NPC.frame.Y = num * 2;
                }
                if (NPC.frameCounter >= 30)
                {
                    NPC.frameCounter = 0;
                }
            }
            else
            {
                NPC.frame.Y = 0;
                NPC.frameCounter = 0;
            }
        }
    }
}