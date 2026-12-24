using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent;
using Terraria.Graphics.Shaders;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using tsorcRevamp.Content.Projectiles.Enemy.Okiku;

namespace tsorcRevamp.Content.Projectiles.Enemy
{
    class InkGeyser : ModProjectile
    {
        // ai[1] selects the caster's ink style. Sync the warmup in ai[2] for players joining mid-cast.
        internal const float KrakenInk = 1f;
        private const int WarmupTicks = 120;
        private const int Lifetime = 240;
        private ref float timer => ref Projectile.ai[2];
        private bool targetSet;
        private Vector2 targetPos;
        private static Asset<Texture2D> krakenTexture;

        public override void Load()
        {
            if (!Main.dedServ)
            {
                string path = UsefulFunctions.RefactorableFilepath(typeof(InkGeyser)) + "_Kraken";
                krakenTexture = ModContent.Request<Texture2D>(path, AssetRequestMode.ImmediateLoad);
            }
        }

        public override void Unload()
        {
            krakenTexture = null;
        }

        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(PoisonSmog));

        public override void SetDefaults()
        {
            Projectile.width = 80;
            Projectile.height = 80;
            Projectile.timeLeft = Lifetime;
            Projectile.hostile = true;
        }


        public override void AI()
        {
            if (timer < WarmupTicks)
            {
                timer++;
            }
            else if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                if (!targetSet)
                {
                    targetSet = true;
                    targetPos = Main.player[(int)Projectile.ai[0]].Center;
                }

                if (Main.GameUpdateCount % 5 == 0)
                {
                    Vector2 projVelocity = UsefulFunctions.Aim(Projectile.Center, targetPos, 12);
                    projVelocity = projVelocity.RotatedBy(Main.rand.NextFloat(-0.1f, 0.1f));
                    int jetType = ModContent.ProjectileType<InkJet>();
                    if (Projectile.ai[1] == KrakenInk)
                    {
                        jetType = ModContent.ProjectileType<KrakenInkJet>();
                    }

                    Projectile.NewProjectile(Projectile.GetSource_FromThis(), Projectile.Center, projVelocity,
                        jetType, Projectile.damage, 0, Projectile.owner);
                }
            }

            if (Main.dedServ)
            {
                return;
            }

            if (Projectile.ai[1] == KrakenInk)
            {
                // Trace the future hit radius while the ink fills in. Keep the center clear for the outgoing shots.
                ArmorShaderData ink = GameShaders.Armor.GetSecondaryShader((byte)GameShaders.Armor.GetShaderIdFromItemId(ItemID.BlackDye), Main.LocalPlayer);
                for (int i = 0; i < 5; i++)
                {
                    Vector2 offset = Main.rand.NextVector2CircularEdge(40f, 40f);
                    Vector2 drift = new Vector2(-offset.Y, offset.X) * 0.055f;
                    Dust fleck = Dust.NewDustPerfect(Projectile.Center + offset, DustID.Asphalt, drift, 0, default, 0.95f);
                    fleck.noGravity = true;
                    fleck.shader = ink;
                }

                return;
            }

            //Core swirl
            for (int j = 0; j < 6f * (timer / 120f); j++)
            {
                Vector2 dir = Main.rand.NextVector2Circular(64, 64);
                Vector2 dustPos = Projectile.Center + dir;
                Vector2 dustVel = new Vector2(5, 0).RotatedBy(dir.ToRotation() + MathHelper.Pi / 2);
                Dust thisDust = Dust.NewDustPerfect(dustPos, DustID.Asphalt, dustVel, 0, default, 1.2f);
                thisDust.noGravity = true;
                thisDust.shader = GameShaders.Armor.GetSecondaryShader((byte)GameShaders.Armor.GetShaderIdFromItemId(ItemID.BlackDye), Main.LocalPlayer);
            }
            //Edge ring
            for (int j = 0; j < 16; j++)
            {
                Vector2 dir = Main.rand.NextVector2CircularEdge(65, 65);
                Vector2 dustPos = Projectile.Center + dir;
                Vector2 dustVel = new Vector2(10, 0).RotatedBy(dir.ToRotation() + MathHelper.Pi / 2);
                int DustType = DustID.Asphalt;
                if (Main.GameUpdateCount % 5 == 0)
                {
                    DustType = DustID.CursedTorch;
                }
                Dust.NewDustPerfect(dustPos, DustType, dustVel, 0, default, 1).noGravity = true;
            }
        }

        public override bool? CanDamage() => timer >= WarmupTicks;

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            const float radius = 40f;
            Vector2 closest = Vector2.Clamp(Projectile.Center,
                new Vector2(targetHitbox.Left, targetHitbox.Top),
                new Vector2(targetHitbox.Right, targetHitbox.Bottom));
            return Vector2.DistanceSquared(Projectile.Center, closest) <= radius * radius;
        }

        public override bool PreDraw(ref Color lightColor)
        {
            bool active = timer >= WarmupTicks;
            float progress = timer / WarmupTicks;
            if (Projectile.ai[1] == KrakenInk)
            {
                Texture2D texture = krakenTexture.Value;
                int frame = (Lifetime - Projectile.timeLeft) / 3 % 12;
                Rectangle source = texture.Frame(1, 12, 0, frame);
                Vector2 origin = source.Size() * 0.5f;
                float scale = MathHelper.Lerp(0.3f, 1f, progress);
                Color tint = Color.White;
                if (!active)
                {
                    tint *= 0.45f + progress * 0.4f;
                }

                Main.EntitySpriteDraw(texture, Projectile.Center - Main.screenPosition, source, tint, 0f, origin, scale, SpriteEffects.None, 0f);
                return false;
            }

            if (active)
            {
                progress = MathHelper.Clamp(1f - Projectile.timeLeft / 120f, 0f, 1f);
            }

            EnemyVFX.DrawQuaraInkGeyser(Projectile.Center, progress, active);
            return true;
        }

        public override void OnKill(int timeLeft)
        {
            EnemyShaderBurst.Spawn(Projectile.GetSource_Death(), Projectile.Center, EnemyVFXBurstKind.QuaraInkBurst);
        }


        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            int buffLengthMod = 1;
            if (Main.expertMode)
            {
                buffLengthMod = 2;
            }
            //Ink sticks to a soaked target: Wet doubles the ink durations
            int wetMod = target.HasBuff(BuffID.Wet) ? 2 : 1;

            target.AddBuff(BuffID.BrokenArmor, 180 * wetMod / buffLengthMod, false);
            target.AddBuff(BuffID.Blackout, 600 * wetMod / buffLengthMod, false);
        }
    }

    // Keep the shared jet's collision, debuffs and death burst. The sprite carries its own wake.
    class KrakenInkJet : InkJet
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InkJet)) + "_Kraken";
        public override LocalizedText DisplayName => Language.GetText("Mods.tsorcRevamp.Projectiles.InkJet.DisplayName");

        public override void SetStaticDefaults()
        {
            Main.projFrames[Type] = 12;
        }

        public override void AI()
        {
            Projectile.rotation = Projectile.velocity.ToRotation();
            Projectile.frameCounter++;
            if (Projectile.frameCounter >= 3)
            {
                Projectile.frameCounter = 0;
                Projectile.frame = (Projectile.frame + 1) % Main.projFrames[Type];
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            // Rotate around the leading drop at (40,12) so the 16 px hitbox stays inside the 52 x 24 frame's head.
            Texture2D texture = TextureAssets.Projectile[Type].Value;
            Rectangle source = texture.Frame(1, Main.projFrames[Type], 0, Projectile.frame);
            Vector2 origin = new Vector2(40f, 12f);
            Main.EntitySpriteDraw(texture, Projectile.Center - Main.screenPosition, source, Color.White,
                Projectile.rotation, origin, Projectile.scale, SpriteEffects.None, 0f);
            return false;
        }
    }
}
