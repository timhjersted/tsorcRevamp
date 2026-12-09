using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using tsorcRevamp.Content.Projectiles.Melee.Broadswords;
using tsorcRevamp.Systems;

namespace tsorcRevamp.Content.Items.Weapons.Melee.Broadswords
{
    public class OssricsGreatsword : Greatsword
    {
        public const byte GroundSwordPerkLevel = 2;
        public const byte TripleGroundSwordPerkLevel = 3;
        public const byte AerialDancePerkLevel = 5;
        public const int GroundSwordHitsRequired = 3;
        public const int GroundSwordRangeTiles = 30;
        public const int GroundSwordTelegraphTicks = 30;
        public const int TripleGroundSwordCount = 3;
        public const int AerialDanceIntervalTicks = 30;
        public const int AerialDanceMaxHoldSeconds = 4;
        public const int AerialDanceMaxHoldTicks = AerialDanceMaxHoldSeconds * 60;
        public const int AerialDanceManaPerSword = 20;

        protected internal override Vector2 Grip => new(17f, 121f);
        protected internal override Vector2 HiltTop => new(33f, 105f);
        protected internal override Vector2 BladeHeel => new(47f, 98f);
        protected internal override Vector2 CuttingEdge => new(72f, 85f);
        protected internal override Vector2 BladeTip => new(128f, 1f);

        public override bool UsesBladeSlash => true;

        public override LocalizedText Tooltip => base.Tooltip.WithFormatArgs(ComboSteps[2].DamageMultiplier);

        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.width = 130;
            Item.height = 138;
            Item.scale = 0.65f;

            Item.damage = 58;
            Item.knockBack = 12f; // greatsword: heavy knockback (also its poise damage)

            Item.rare = ItemRarityID.Orange;
            Item.value = PriceByRarity.Orange_3;

            Item.GetGlobalItem<tsorcInstancedGlobalItem>().slashColor = Color.White;
        }

        public override bool AltFunctionUse(Player player)
        {
            if (!WeaponReinforcement.Enabled)
            {
                return false;
            }

            return WeaponReinforcement.GetDisplayedLevel(Item) >= AerialDancePerkLevel;
        }

        public override bool CanUseItem(Player player)
        {
            if (player.ownedProjectileCounts[ModContent.ProjectileType<OssricsSwordDanceController>()] > 0)
            {
                return false;
            }

            return base.CanUseItem(player);
        }

        public override bool Shoot(Player player, EntitySource_ItemUse_WithAmmo source, Vector2 position, Vector2 velocity, int type, int damage, float knockback)
        {
            if (player.altFunctionUse == 2 && WeaponReinforcement.Enabled && WeaponReinforcement.GetDisplayedLevel(Item) >= AerialDancePerkLevel)
            {
                if (player.whoAmI == Main.myPlayer)
                {
                    Projectile.NewProjectile(
                        source,
                        player.MountedCenter,
                        Vector2.Zero,
                        ModContent.ProjectileType<OssricsSwordDanceController>(),
                        damage,
                        knockback,
                        player.whoAmI);
                }

                return false;
            }

            return base.Shoot(player, source, position, velocity, type, damage, knockback);
        }

        public override void OnSwingHitNPC(Projectile swing, NPC target, int position)
        {
            if (!WeaponReinforcement.Enabled || swing.owner != Main.myPlayer)
            {
                return;
            }

            Player player = Main.player[swing.owner];
            byte displayedLevel = WeaponReinforcement.GetDisplayedLevel(player.HeldItem);
            if (displayedLevel < GroundSwordPerkLevel)
            {
                return;
            }

            OssricsGreatswordPlayer greatswordPlayer = player.GetModPlayer<OssricsGreatswordPlayer>();
            greatswordPlayer.HitCounter++;
            if (greatswordPlayer.HitCounter < GroundSwordHitsRequired)
            {
                return;
            }

            greatswordPlayer.HitCounter = 0;

            List<NPC> targets = FindHighestHpTargetsInRange(player.Center, GroundSwordRangeTiles * 16f);
            if (targets.Count == 0)
            {
                return;
            }

            int swordType = ModContent.ProjectileType<OssricsGroundSword>();
            int swordDamage = player.GetWeaponDamage(player.HeldItem);

            if (displayedLevel < TripleGroundSwordPerkLevel)
            {
                Vector2 anchor = FindGroundAnchor(targets[0]);
                Projectile.NewProjectile(
                    swing.GetSource_FromThis(),
                    anchor,
                    Vector2.Zero,
                    swordType,
                    swordDamage,
                    swing.knockBack,
                    player.whoAmI,
                    GroundSwordTelegraphTicks,
                    1f);
                return;
            }

            // At +5+, summon 3 ground swords: spread across up to 3 highest-HP foes, or form a tight 3-sword line under a lone target.
            if (targets.Count == 1)
            {
                float[] offsetsX = { -46f, 0f, 46f };
                for (int i = 0; i < TripleGroundSwordCount; i++)
                {
                    Vector2 anchor = FindGroundAnchor(targets[0], offsetsX[i]);
                    int telegraph = GroundSwordTelegraphTicks + i * 8;
                    Projectile.NewProjectile(
                        swing.GetSource_FromThis(),
                        anchor,
                        Vector2.Zero,
                        swordType,
                        swordDamage,
                        swing.knockBack,
                        player.whoAmI,
                        telegraph,
                        1f);
                }
            }
            else
            {
                for (int i = 0; i < TripleGroundSwordCount; i++)
                {
                    NPC chosenTarget = targets[i % targets.Count];
                    float offsetX = 0f;
                    if (i >= targets.Count)
                    {
                        offsetX = 36f;
                    }

                    Vector2 anchor = FindGroundAnchor(chosenTarget, offsetX);
                    int telegraph = GroundSwordTelegraphTicks + i * 6;
                    Projectile.NewProjectile(
                        swing.GetSource_FromThis(),
                        anchor,
                        Vector2.Zero,
                        swordType,
                        swordDamage,
                        swing.knockBack,
                        player.whoAmI,
                        telegraph,
                        1f);
                }
            }
        }

        private static List<NPC> FindHighestHpTargetsInRange(Vector2 origin, float rangePixels)
        {
            List<NPC> results = new List<NPC>();
            float rangeSq = rangePixels * rangePixels;

            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC candidate = Main.npc[i];
                if (!candidate.CanBeChasedBy())
                {
                    continue;
                }

                if (Vector2.DistanceSquared(origin, candidate.Center) <= rangeSq)
                {
                    results.Add(candidate);
                }
            }

            results.Sort((left, right) =>
            {
                int maxCompare = right.lifeMax.CompareTo(left.lifeMax);
                if (maxCompare != 0)
                {
                    return maxCompare;
                }

                return right.life.CompareTo(left.life);
            });

            return results;
        }

        private static Vector2 FindGroundAnchor(NPC target, float offsetX = 0f)
        {
            float worldX = target.Center.X + offsetX;
            int tileX = (int)(worldX / 16f);
            int startTileY = (int)(target.Bottom.Y / 16f);

            // Scan downward up to 16 tiles for a solid floor so the blade erupts out of the ground cleanly.
            for (int step = 0; step <= 16; step++)
            {
                int checkY = startTileY + step;
                if (!WorldGen.InWorld(tileX, checkY, 2))
                {
                    break;
                }

                Tile tile = Main.tile[tileX, checkY];
                if (tile.HasTile && (Main.tileSolid[tile.TileType] || Main.tileSolidTop[tile.TileType]))
                {
                    return new Vector2(worldX, checkY * 16f - 27f);
                }
            }

            return new Vector2(worldX, target.Bottom.Y - 27f);
        }
    }

    public class OssricsGreatswordPlayer : ModPlayer
    {
        public int HitCounter;

        public override void OnRespawn()
        {
            HitCounter = 0;
        }
    }
}
