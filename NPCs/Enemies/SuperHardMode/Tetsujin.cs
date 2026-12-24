using Microsoft.Xna.Framework;
using System.IO;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Ammo;
using tsorcRevamp.Content.Items.Materials;
using tsorcRevamp.Content.Projectiles.Enemy;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Enemies.SuperHardMode
{
    class Tetsujin : ModNPC, IDebugAttackLabel
    {
        public override void SetStaticDefaults()
        {
            Main.npcFrameCount[NPC.type] = 2;
        }
        public override void SetDefaults()
        {
            NPC.npcSlots = 5;
            NPC.width = 42;
            NPC.height = 42;
            NPC.aiStyle = -1; // was 22: vanilla's wraith movement ran on top of this AI()
            ExpertDamage.Contact(NPC, ContactExpertDamage);
            NPC.defense = 70; //190
            NPC.lavaImmune = true; ;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = new Terraria.Audio.SoundStyle("tsorcRevamp/Sounds/NPCKilled/Gaibon_Roar");
            NPC.lifeMax = 3400; //was 35k a long time ago
            NPC.scale = 1f;
            NPC.knockBackResist = 0f;
            NPC.noGravity = true;
            NPC.noTileCollide = false;
            NPC.value = 12000; // 1875
            Banner = NPC.type;
            BannerItem = ModContent.ItemType<Banners.TetsujinBanner>();
        }

        // Real Expert hits, before defense and world progression.
        const int ContactExpertDamage = 166;
        const int LaserShotExpertDamage = 88;
        const int SweepBeamExpertDamage = 80;
        const int BreathExpertDamage = 80;

        // Hover band and speed for FloaterAI (px, px/tick).
        const float HoverMin = 200f;
        const float HoverMax = 340f;
        const float HoverTopSpeed = 4f;
        const float HoverAcceleration = 0.08f;

        const float LaserRange = 940f;

        // Laser shots: 4 seconds of use, then 3 seconds off. In use it fires 5 shots, 3 ticks apart, every second.
        const int LaserUseTicks = 240;
        const int LaserCooldownTicks = 180;
        const int LaserBurstInterval = 60;
        const int LaserBurstShots = 5;
        const int LaserShotInterval = 3;
        const float LaserShotSpeed = 17f;

        const int SweepBeamInterval = 240;

        const int BreathTicks = 30;
        const int BreathChance = 800; // 1 in this many per tick, with a clear shot
        const float BreathSpeed = 25f;

        // Ticks left in each. Synced; every machine counts them down, only the server starts them.
        int laserUseTimer;
        int laserCooldownTimer;
        int breathTimer;

        readonly FloaterAI.FloaterState floatState = new FloaterAI.FloaterState();

        public string DebugAttackLabel
        {
            get
            {
                if (breathTimer > 0)
                {
                    return "Dragon's Breath";
                }

                if (laserUseTimer > 0)
                {
                    return "Laser Shots";
                }

                if (laserCooldownTimer > 0)
                {
                    return "Hover (laser cooldown)";
                }

                return "Hover";
            }
        }

        // The flying A* treats platforms as open air, so the body has to pass through them too.
        public override bool? CanFallThroughPlatforms()
        {
            return true;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(laserUseTimer);
            writer.Write(laserCooldownTimer);
            writer.Write(breathTimer);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            laserUseTimer = reader.ReadInt32();
            laserCooldownTimer = reader.ReadInt32();
            breathTimer = reader.ReadInt32();
        }

        public override void AI()
        {
            bool isServer = Main.netMode != NetmodeID.MultiplayerClient;

            NPC.TargetClosest(false);
            Player target = Main.player[NPC.target];

            if (!NPC.HasValidTarget)
            {
                // Nobody left to fight: drift up and away.
                laserUseTimer = 0;
                breathTimer = 0;
                NPC.velocity *= 0.95f;
                NPC.velocity.Y -= 0.05f;
                NPC.EncourageDespawn(10);
                return;
            }

            // Face the target. 12px deadzone: hovering straight above it must not flip the sprite back and forth.
            float targetOffsetX = target.Center.X - NPC.Center.X;
            if (targetOffsetX > 12f)
            {
                NPC.direction = 1;
            }
            else if (targetOffsetX < -12f || NPC.direction == 0)
            {
                NPC.direction = -1;
            }

            // Movement
            bool lineOfSight = FloaterAI.RunLargeBody(NPC, target, floatState, HoverTopSpeed, HoverAcceleration, HoverMin, HoverMax);
            bool inRange = NPC.Distance(target.Center) < LaserRange;
            bool clearShot = lineOfSight && inRange;

            // Laser shots. The 4 seconds keep running if the target breaks line of sight, so hiding never banks shots.
            if (laserUseTimer > 0)
            {
                int burstTick = (LaserUseTicks - laserUseTimer) % LaserBurstInterval;
                bool shotTick = burstTick < LaserBurstShots * LaserShotInterval && burstTick % LaserShotInterval == 0;

                if (shotTick && clearShot)
                {
                    if (isServer)
                    {
                        Vector2 spread = new Vector2(Main.rand.Next(-20, 21), Main.rand.Next(-20, 21));
                        Vector2 shotVelocity = UsefulFunctions.Aim(NPC.Center, target.Center + spread, LaserShotSpeed);
                        int shotIndex = Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, shotVelocity, ModContent.ProjectileType<TetsujinLaser>(), ExpertDamage.Projectile(LaserShotExpertDamage), 0f, Main.myPlayer);
                        Main.projectile[shotIndex].timeLeft = 650;
                        Main.projectile[shotIndex].aiStyle = 23;
                    }

                    SoundEngine.PlaySound(SoundID.Item12 with { Volume = 0.8f }, NPC.Center);
                }

                laserUseTimer--;
                if (laserUseTimer == 0)
                {
                    laserCooldownTimer = LaserCooldownTicks;
                }
            }
            else if (laserCooldownTimer > 0)
            {
                laserCooldownTimer--;
            }
            else if (isServer && clearShot)
            {
                laserUseTimer = LaserUseTicks;
                NPC.netUpdate = true;
            }

            // Dragon's Breath
            if (breathTimer > 0)
            {
                // First and last tick. The timer is synced at its full value, so clients hear the start too.
                if (breathTimer == BreathTicks || breathTimer == 1)
                {
                    SoundEngine.PlaySound(SoundID.Item20, NPC.Center);
                }

                if (isServer && lineOfSight)
                {
                    Vector2 breathVelocity = UsefulFunctions.Aim(NPC.Center, target.Center, BreathSpeed);
                    int breathIndex = Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, breathVelocity, ModContent.ProjectileType<DragonsBreath>(), ExpertDamage.Projectile(BreathExpertDamage), 0f, Main.myPlayer);
                    Main.projectile[breathIndex].timeLeft = 40;
                }

                breathTimer--;
            }
            else if (isServer && lineOfSight && Main.rand.NextBool(BreathChance))
            {
                breathTimer = BreathTicks;
                NPC.netUpdate = true;
            }

            // Sweeping red beam: its own timer, separate from the laser shots.
            if (isServer && inRange && Main.GameUpdateCount % SweepBeamInterval == 0)
            {
                Vector2 beamDirection = UsefulFunctions.Aim(NPC.Center, target.Center, 1f);
                Projectile.NewProjectile(NPC.GetSource_FromThis(), NPC.Center, beamDirection, ModContent.ProjectileType<EnemyRedLaser>(), ExpertDamage.Projectile(SweepBeamExpertDamage), 0f, Main.myPlayer, NPC.target, NPC.whoAmI);
            }

            // Thruster exhaust while climbing, on the side away from the way it faces.
            if (!Main.dedServ && NPC.velocity.Y < 0f)
            {
                float exhaustX = 15f;
                if (NPC.direction == 1)
                {
                    exhaustX = -26f;
                }

                Vector2 exhaustPosition = NPC.Center + new Vector2(exhaustX, -22f);
                int dustIndex = Dust.NewDust(exhaustPosition, NPC.width / 8, NPC.height / 2, DustID.MagicMirror, NPC.velocity.X, NPC.velocity.Y + 6f, 150, Color.Blue, 1f);
                Main.dust[dustIndex].noGravity = false;
            }
        }

        public override void FindFrame(int frameHeight)
        {
            if (!Main.dedServ)
            {
                int frameSize = 1;
                frameSize = TextureAssets.Npc[NPC.type].Value.Height / Main.npcFrameCount[NPC.type];
                // Face the target, not the drift: it backs away and sidesteps while shooting.
                NPC.spriteDirection = NPC.direction;

                if (NPC.velocity.Y < 0)
                {
                    NPC.frameCounter++;
                }
                if (NPC.frameCounter >= 12.0)
                {
                    NPC.frame.Y = NPC.frame.Y + frameSize;
                    NPC.frameCounter = 0.0;
                }
                if (NPC.frame.Y >= TextureAssets.Npc[NPC.type].Value.Height)
                {
                    NPC.frame.Y = 0;
                }
            }
        }
        #region Debuffs
        public override void OnHitPlayer(Player target, Player.HurtInfo hurtInfo)
        {

            if (Main.rand.NextBool(2))
            {
                target.AddBuff(BuffID.OnFire, 10 * 60, false);
            }

            if (Main.rand.NextBool(4))
            {

                target.AddBuff(BuffID.BrokenArmor, 10 * 60, false);
                //player.AddBuff(23, 120, false); //cursed

            }

            //if (Main.rand.NextBool(10) && player.statLifeMax > 20) 

            //{

            //			Main.NewText("You have been cursed!");
            //	player.statLifeMax -= 20;
            //}
        }
        #endregion
        //-------------------------------------------------------------------

        #region Glowing Eye Effect 
        //public override void PostDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        //{
        //broken for now
        //			int spriteWidth=npc.frame.Width; //use same number as ini Main.npcFrameCount[npc.type]
        //			int spriteHeight = Main.npcTexture[Config.npcDefs.byName[npc.name].type].Height / Main.npcFrameCount[npc.type];

        //			int spritePosDifX = (int)(npc.frame.Width / 2);
        //			int spritePosDifY = npc.frame.Height; // was npc.frame.Height - 4;

        //			int frame = npc.frame.Y / spriteHeight;

        //			int offsetX = (int)(npc.position.X + (npc.width / 2) - Main.screenPosition.X - spritePosDifX + 0.5f);
        //			int offsetY = (int)(npc.position.Y + npc.height - Main.screenPosition.Y - spritePosDifY);

        //			SpriteEffects flop = SpriteEffects.None;
        //			if(npc.spriteDirection == 1){
        //				flop = SpriteEffects.FlipHorizontally;
        //			}


        //				//Glowing Eye Effect
        //				for(int i=0;i>-1;i--)
        //				{
        //					//draw 3 levels of trail
        //					int alphaVal=255-(0*i); //255-(1*i);
        //					Color modifiedColour = new Color((int)(alphaVal),(int)(alphaVal),(int)(alphaVal),alphaVal);
        //					spriteBatch.Draw(Main.goreTexture[Config.goreID["Tetsujin Glow"]],
        //						new Rectangle((int)(offsetX), (int)(offsetY), spriteWidth, spriteHeight),
        //						new Rectangle(0,npc.frame.Height * frame, spriteWidth, spriteHeight),
        //						modifiedColour,
        //						0,  //Just add this here I think
        //						new Vector2(0,0),
        //						flop,
        //						0);  
        //				}	
        //}
        #endregion
        //-------------------------------------------------------------------
        #region gore
        public override void OnKill()
        {
            if (!Main.dedServ)
            {
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Tetsujin Gore 1").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Tetsujin Gore 2").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Tetsujin Gore 3").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Tetsujin Gore 3").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Tetsujin Gore 2").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Tetsujin Gore 3").Type, 0.9f);
                Gore.NewGore(NPC.GetSource_Death(), NPC.position, NPC.velocity, Mod.Find<ModGore>("Tetsujin Gore 3").Type, 0.9f);
            }
        }
        #endregion

        public override void ModifyNPCLoot(NPCLoot npcLoot)
        {
            npcLoot.Add(ItemDropRule.Common(ModContent.ItemType<TeslaBolt>(), 1, 200, 230));
            npcLoot.Add(ItemDropRule.Common(ModContent.ItemType<DestructionElement>()));
        }
    }
}
