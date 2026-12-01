using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ObjectData;
using tsorcRevamp.Systems;

namespace tsorcRevamp.Content.Items.Materials.Ember
{
    /// <summary>
    /// Floating 2x2 animated ember pickup converted on world load from 2x2 Yellow Team Blocks (Pale Ember),
    /// 2x2 Pink Team Blocks (Radiant Ember) and 2x2 Blue Team Blocks (Astral Ember).
    /// TileFrameX encodes variant and claimed state:
    ///   0 / 18  = Pale Ember (unclaimed, white glow), or Astral Ember when TileFrameY >= AstralFrameYOffset (pink-and-cyan glow)
    ///   36 / 54 = Radiant Ember (unclaimed, pink glow)
    ///   >= 72   = Claimed (invisible and non-interactable)
    /// Astral uses frame Y rather than a new frame X so the claimed offset stays valid for vessels in existing saves.
    /// Remains invisible and non-interactable whenever WeaponReinforcement.Enabled is false.
    /// </summary>
    public class EmberVessel : ModTile
    {
        public const short PaleFrameOffset = 0;
        public const short RadiantFrameOffset = 36;
        public const short ClaimedFrameOffset = 72;
        public const short AstralFrameYOffset = 36;

        private const int FrameWidth = 48;
        private const int FrameHeight = 64;
        private const int FrameCount = 6;

        public override void SetStaticDefaults()
        {
            Main.tileFrameImportant[Type] = true;
            Main.tileNoAttach[Type] = true;
            Main.tileSolid[Type] = false;
            Main.tileLighted[Type] = true;
            Main.tileLavaDeath[Type] = false;
            Main.tileNoFail[Type] = true;

            TileObjectData.newTile.CopyFrom(TileObjectData.Style2x2);
            TileObjectData.newTile.AnchorBottom = AnchorData.Empty;
            TileObjectData.newTile.LavaDeath = false;
            TileObjectData.newTile.CoordinateHeights = new[] { 16, 16 };
            TileObjectData.addTile(Type);

            AddMapEntry(new Color(220, 215, 230));
            DustType = DustID.WhiteTorch;
        }

        private static bool IsClaimed(Tile tile)
        {
            return tile.TileFrameX >= ClaimedFrameOffset;
        }

        private static bool IsRadiant(Tile tile)
        {
            return ((tile.TileFrameX / 36) % 2) == 1;
        }

        private static bool IsAstral(Tile tile)
        {
            return tile.TileFrameY >= AstralFrameYOffset;
        }

        // Astral vessels drift between pink and cyan. 0 = fully pink, 1 = fully cyan; ~4 s per cycle, phase offset by position
        // so neighbouring vessels don't pulse in lockstep. Shared by the light and the draw so the two stay in sync.
        private static float GetAstralBlend(int i, int j)
        {
            float wave = (float)Math.Sin(Main.GlobalTimeWrappedHourly * 1.6f + i * 0.4f + j * 0.3f);
            float blend = 0.5f + 0.5f * wave;
            return blend;
        }

        public override bool CanExplode(int i, int j)
        {
            return false;
        }

        public override bool CanKillTile(int i, int j, ref bool blockDamaged)
        {
            return false;
        }

        public override void ModifyLight(int i, int j, ref float r, ref float g, ref float b)
        {
            Tile tile = Main.tile[i, j];
            if (!WeaponReinforcement.Enabled || IsClaimed(tile))
            {
                r = 0f;
                g = 0f;
                b = 0f;
                return;
            }

            if (IsAstral(tile))
            {
                float astralBlend = GetAstralBlend(i, j);
                r = MathHelper.Lerp(0.56f, 0.16f, astralBlend);
                g = MathHelper.Lerp(0.22f, 0.48f, astralBlend);
                b = MathHelper.Lerp(0.44f, 0.62f, astralBlend);
            }
            else if (IsRadiant(tile))
            {
                r = 0.56f;
                g = 0.22f;
                b = 0.44f;
            }
            else
            {
                r = 0.40f;
                g = 0.42f;
                b = 0.46f;
            }
        }

        public override void MouseOver(int i, int j)
        {
            Tile tile = Main.tile[i, j];
            if (!WeaponReinforcement.Enabled || IsClaimed(tile))
            {
                return;
            }

            Player player = Main.LocalPlayer;
            player.noThrow = 2;
            player.cursorItemIconEnabled = true;
            player.cursorItemIconID = GetRewardItemType(tile);
        }

        private static int GetRewardItemType(Tile tile)
        {
            if (IsAstral(tile))
            {
                return ModContent.ItemType<AstralEmber>();
            }

            if (IsRadiant(tile))
            {
                return ModContent.ItemType<RadiantEmber>();
            }

            return ModContent.ItemType<PaleEmber>();
        }

        public override void MouseOverFar(int i, int j)
        {
            MouseOver(i, j);
        }

        public override bool RightClick(int i, int j)
        {
            Tile tile = Main.tile[i, j];
            if (!WeaponReinforcement.Enabled || IsClaimed(tile))
            {
                return false;
            }

            bool radiant = IsRadiant(tile);
            bool astral = IsAstral(tile);

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                ModPacket packet = Mod.GetPacket();
                packet.Write(tsorcPacketID.OpenEmberVessel);
                packet.Write((short)i);
                packet.Write((short)j);
                packet.Send();
            }
            else if (!TryOpen(i, j, Main.myPlayer))
            {
                return false;
            }

            if (!Main.dedServ)
            {
                Vector2 worldCenter = new Vector2(i * 16 + 8, j * 16 + 8);

                float pitch = 0.1f;
                if (astral)
                {
                    pitch = 0.55f;
                }
                else if (radiant)
                {
                    pitch = 0.35f;
                }

                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.65f, Pitch = pitch }, worldCenter);

                // Astral bursts alternate pink and cyan motes (and a few more of them); the others use one colour.
                int dustType = radiant ? DustID.PinkTorch : DustID.WhiteTorch;
                int moteCount = astral ? 18 : 14;

                for (int k = 0; k < moteCount; k++)
                {
                    int moteDustType = dustType;

                    if (astral)
                    {
                        moteDustType = k % 2 == 0 ? DustID.PinkTorch : DustID.IceTorch;
                    }

                    Vector2 velocity = Main.rand.NextVector2Circular(3.2f, 3.2f);
                    Dust mote = Dust.NewDustPerfect(worldCenter, moteDustType, velocity, 40, default, Main.rand.NextFloat(1.0f, 1.35f));
                    mote.noGravity = true;
                }
            }

            return true;
        }

        public override bool PreDraw(int i, int j, SpriteBatch spriteBatch)
        {
            Tile tile = Main.tile[i, j];
            if (!WeaponReinforcement.Enabled || IsClaimed(tile))
            {
                return false;
            }

            int localX = (tile.TileFrameX / 18) % 2;
            int localY = (tile.TileFrameY / 18) % 2;
            if (localX != 0 || localY != 0)
            {
                return false;
            }

            Texture2D texture = TextureAssets.Tile[Type].Value;
            if (texture == null)
            {
                return false;
            }

            bool radiant = IsRadiant(tile);
            int frameIndex = (int)((Main.GameUpdateCount / 7 + i * 3 + j * 5) % FrameCount);
            Rectangle sourceRect = new Rectangle(0, frameIndex * FrameHeight, FrameWidth, FrameHeight);
            Vector2 origin = new Vector2(FrameWidth * 0.5f, FrameHeight * 0.5f);

            Vector2 offScreen = Main.drawToScreen ? Vector2.Zero : new Vector2(Main.offScreenRange);
            float bobOffset = (float)Math.Sin(Main.GlobalTimeWrappedHourly * 2.4f + i * 0.7f + j * 0.5f) * 3f;
            Vector2 drawPosition = new Vector2(i * 16 + 16, j * 16 + 12 + bobOffset) + offScreen - Main.screenPosition;

            if (IsAstral(tile))
            {
                // Pink rim, cyan heart: a wide additive pink halo and a tighter cyan one are always both visible and trade strength
                // as the blend swings. The core drifts lavender -> cyan and never reaches Radiant's pink, so the two stay distinct.
                float astralBlend = GetAstralBlend(i, j);
                Color pinkHalo = new Color(255, 115, 205, 0) * MathHelper.Lerp(0.60f, 0.35f, astralBlend);
                Color cyanHalo = new Color(90, 225, 255, 0) * MathHelper.Lerp(0.30f, 0.55f, astralBlend);
                Color astralCore = Color.Lerp(new Color(235, 205, 255, 235), new Color(185, 245, 255, 235), astralBlend);

                spriteBatch.Draw(texture, drawPosition, sourceRect, pinkHalo, 0f, origin, 1.34f, SpriteEffects.None, 0f);
                spriteBatch.Draw(texture, drawPosition, sourceRect, cyanHalo, 0f, origin, 1.14f, SpriteEffects.None, 0f);
                spriteBatch.Draw(texture, drawPosition, sourceRect, astralCore, 0f, origin, 1f, SpriteEffects.None, 0f);
                return false;
            }

            Color auraColor;
            Color coreColor;
            if (radiant)
            {
                auraColor = new Color(255, 115, 205, 0) * 0.45f;
                coreColor = new Color(255, 180, 228, 235);
            }
            else
            {
                auraColor = new Color(220, 232, 248, 0) * 0.35f;
                coreColor = new Color(240, 244, 252, 230);
            }

            // Faint additive glow halo behind the 6-frame floating flame sprite.
            spriteBatch.Draw(texture, drawPosition, sourceRect, auraColor, 0f, origin, 1.14f, SpriteEffects.None, 0f);
            spriteBatch.Draw(texture, drawPosition, sourceRect, coreColor, 0f, origin, 1f, SpriteEffects.None, 0f);
            return false;
        }

        // Server/singleplayer authority: validate tile & player distance, mark claimed, and spawn the ember reward.
        public static bool TryOpen(int i, int j, int playerIndex)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient || !WeaponReinforcement.Enabled)
            {
                return false;
            }

            if (playerIndex < 0 || playerIndex >= Main.maxPlayers
                || i < 1 || j < 1 || i >= Main.maxTilesX - 1 || j >= Main.maxTilesY - 1)
            {
                return false;
            }

            Player player = Main.player[playerIndex];
            if (!player.active || player.dead)
            {
                return false;
            }

            Vector2 tilePos = new Vector2(i * 16 + 8, j * 16 + 8);
            if (Vector2.DistanceSquared(player.Center, tilePos) > 12f * 16f * 12f * 16f)
            {
                return false;
            }

            Tile clicked = Main.tile[i, j];
            int vesselTileType = ModContent.TileType<EmberVessel>();
            if (!clicked.HasTile || clicked.TileType != vesselTileType || IsClaimed(clicked))
            {
                return false;
            }

            bool radiant = IsRadiant(clicked);
            short baseFrameX = radiant ? RadiantFrameOffset : PaleFrameOffset;
            short baseFrameY = IsAstral(clicked) ? AstralFrameYOffset : (short)0;
            int originX = i - ((clicked.TileFrameX / 18) % 2);
            int originY = j - ((clicked.TileFrameY / 18) % 2);

            for (int x = 0; x < 2; x++)
            {
                for (int y = 0; y < 2; y++)
                {
                    Tile part = Main.tile[originX + x, originY + y];
                    if (!part.HasTile || part.TileType != vesselTileType
                        || part.TileFrameX != baseFrameX + x * 18
                        || part.TileFrameY != baseFrameY + y * 18)
                    {
                        return false;
                    }
                }
            }

            for (int x = 0; x < 2; x++)
            {
                for (int y = 0; y < 2; y++)
                {
                    Main.tile[originX + x, originY + y].TileFrameX += ClaimedFrameOffset;
                }
            }

            int rewardItemType = GetRewardItemType(clicked);
            int itemIndex = Item.NewItem(
                new EntitySource_Misc("EmberVessel"),
                new Rectangle(originX * 16, originY * 16, 32, 32),
                rewardItemType);

            if (Main.netMode == NetmodeID.Server)
            {
                NetMessage.SendTileSquare(-1, originX, originY, 3);
                NetMessage.SendData(MessageID.SyncItem, number: itemIndex);
            }

            return true;
        }
    }
}
