using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Utilities;
using tsorcRevamp.Content.Projectiles.Enemy;

namespace tsorcRevamp.NPCs.Bosses.WyvernMage
{
    class WyvernMageDiscipleBody : ModNPC
    {
        private const int ContactExpertDamage = 172;
        public int Timer = -120;
        public static int[] bodyTypes;
        public const int HostileFreezeBoltDamage = 84; // Real Expert damage per hit, before defense
        public override void SetStaticDefaults()
        {
            NPCID.Sets.ImmuneToRegularBuffs[Type] = true;
            NPCID.Sets.NPCBestiaryDrawModifiers value = new NPCID.Sets.NPCBestiaryDrawModifiers()
            {
                Hide = true
            };
            NPCID.Sets.NPCBestiaryDrawOffset.Add(NPC.type, value);
        }
        public override void SetDefaults()
        {
            NPC.netAlways = true;
            NPC.npcSlots = 1;
            NPC.aiStyle = 6;
            NPC.width = 45;
            NPC.height = 45;
            NPC.knockBackResist = 0f;
            NPC.timeLeft = 750;
            ExpertDamage.Contact(NPC, ContactExpertDamage); // Real Expert damage per hit, before defense
            NPC.defense = 23;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = SoundID.NPCDeath10;
            NPC.lifeMax = 91000000;
            NPC.boss = true;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.behindTiles = true;
            NPC.value = 25000;
            bodyTypes = new int[] { ModContent.NPCType<WyvernMageDiscipleBody>(), ModContent.NPCType<WyvernMageDiscipleBody>(), ModContent.NPCType<WyvernMageDiscipleLegs>(), ModContent.NPCType<WyvernMageDiscipleBody>(),
                ModContent.NPCType<WyvernMageDiscipleBody>(), ModContent.NPCType<WyvernMageDiscipleBody>(), ModContent.NPCType<WyvernMageDiscipleBody>(), ModContent.NPCType<WyvernMageDiscipleLegs>(), ModContent.NPCType<WyvernMageDiscipleBody>(),
                ModContent.NPCType<WyvernMageDiscipleBody>(), ModContent.NPCType<WyvernMageDiscipleBody>(), ModContent.NPCType<WyvernMageDiscipleBody>(), ModContent.NPCType<WyvernMageDiscipleLegs>(), ModContent.NPCType<WyvernMageDiscipleBody>(),
                ModContent.NPCType<WyvernMageDiscipleBody>(), ModContent.NPCType<WyvernMageDiscipleBody>(), ModContent.NPCType<WyvernMageDiscipleBody>(), ModContent.NPCType<WyvernMageDiscipleLegs>(), ModContent.NPCType<WyvernMageDiscipleBody>(),
                ModContent.NPCType<WyvernMageDiscipleBody2>(), ModContent.NPCType<WyvernMageDiscipleBody3>() };

        }
        public override bool? DrawHealthBar(byte hbPosition, ref float scale, ref Vector2 position)
        {
            return false;
        }
        public override void OnHitPlayer(Player target, Player.HurtInfo hurtInfo)
        {
            target.AddBuff(BuffID.WitheredWeapon, 3 * 60, false);
            target.AddBuff(BuffID.WitheredArmor, 3 * 60, false);
        }

        public override void AI()
        {


            //Generic Worm Part Code:
            tsorcRevampGlobalNPC.AIWorm(NPC, ModContent.NPCType<WyvernMageDiscipleHead>(), bodyTypes, ModContent.NPCType<WyvernMageDiscipleTail>(), 23, -1f, 12f, 0.13f, true, false);

            Player player = Main.player[NPC.target];
            if (NPC.Distance(player.Center) < 160)
            {
                player.AddBuff(BuffID.Chilled, 60, false);
            }


            //Code unique to this body part:
            Timer++;
            if (!Main.npc[(int)NPC.ai[1]].active)
            {
                NPC.life = 0;
                OnKill();

                NPC.HitEffect(0, 10.0);
                NPC.active = false;
            }

            if (Timer >= 480)
            {
                // fire from the server/singleplayer only; every side resets Timer
                {
                    float num48 = 6f;
                    Vector2 vector8 = new Vector2(NPC.position.X + (NPC.width / 2), NPC.position.Y + (NPC.height / 2));
                    float rotation = (float)Math.Atan2(vector8.Y - (Main.player[NPC.target].position.Y + (Main.player[NPC.target].height * 0.5f)), vector8.X - (Main.player[NPC.target].position.X + (Main.player[NPC.target].width * 0.5f)));
                    rotation += Main.rand.Next(-50, 50) / 100;
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        Projectile.NewProjectile(NPC.GetSource_FromThis(), vector8.X, vector8.Y, (float)((Math.Cos(rotation) * num48) * -1), (float)((Math.Sin(rotation) * num48) * -1), ModContent.ProjectileType<HostileFreezeBolt>(), ExpertDamage.Projectile(HostileFreezeBoltDamage), 0f, Main.myPlayer);
                    }
                    Timer = 0;
                }

                //npc.netUpdate=true;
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
            spriteBatch.Draw(TextureAssets.Npc[NPC.type].Value, new Vector2(NPC.position.X - Main.screenPosition.X + (float)(NPC.width / 2) - (float)TextureAssets.Npc[NPC.type].Value.Width * NPC.scale / 2f + origin.X * NPC.scale, NPC.position.Y - Main.screenPosition.Y + (float)NPC.height - (float)TextureAssets.Npc[NPC.type].Value.Height * NPC.scale / (float)Main.npcFrameCount[NPC.type] + 4f + origin.Y * NPC.scale + 56f), NPC.frame, alpha, NPC.rotation, origin, NPC.scale, effects, 0f);
            NPC.alpha = 255;
            return true;
        }
        public override bool CheckActive()
        {
            return false;
        }
        public override void OnKill()
        {
            if (!Main.dedServ)
            {
                Vector2 vector8 = new Vector2(NPC.position.X + (NPC.width * 0.5f), NPC.position.Y + (NPC.height / 2));
                Gore.NewGore(NPC.GetSource_Death(), vector8, new Vector2((float)Main.rand.Next(-0, 1) * 0.2f, (float)Main.rand.Next(-0, 1) * 0.2f), Main.rand.Next(61, 64), 1f);
                Gore.NewGore(NPC.GetSource_Death(), vector8, new Vector2((float)Main.rand.Next(-0, 1) * 0.2f, (float)Main.rand.Next(-0, 1) * 0.2f), Main.rand.Next(61, 64), 1f);
                Gore.NewGore(NPC.GetSource_Death(), vector8, new Vector2((float)Main.rand.Next(-0, 1) * 0.2f, (float)Main.rand.Next(-0, 1) * 0.2f), Main.rand.Next(61, 64), 1f);
                Gore.NewGore(NPC.GetSource_Death(), vector8, new Vector2((float)Main.rand.Next(-0, 1) * 0.2f, (float)Main.rand.Next(-0, 1) * 0.2f), Main.rand.Next(61, 64), 1f);
            }
        }
    }
}
