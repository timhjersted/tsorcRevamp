using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;
using Terraria.UI;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.Systems.EstusFlask
{
    internal class EstusFlaskUI : UIState
    {
        // For this bar we'll be using a frame texture and then a gradient inside bar, as it's one of the more simpler approaches while still looking decent.
        // Once this is all set up make sure to go and do the required stuff for most UI's in the Mod class.
        private UIElement area;
        public static bool Visible = true;

        public static tsorcRevampConfig ConfigInstance = ModContent.GetInstance<tsorcRevampConfig>();
        public static Vector2 DrawPos = new Vector2(ConfigInstance.EstusFlaskPosX, ConfigInstance.EstusFlaskPosY);

        public override void OnInitialize()
        {
            // Create a UIElement for all the elements to sit on top of, this simplifies the numbers as nested elements can be positioned relative to the top left corner of this element. 
            // UIElement is invisible and has no padding. You can use a UIPanel if you wish for a background.
            area = new UIElement();
            area.Left.Set(-(ConfigInstance.EstusFlaskPosX), 1f); // Place the resource bar to the left of the hearts.
            area.Top.Set(-(ConfigInstance.EstusFlaskPosY), 1f); // Placing it just a bit below the top of the screen.
            area.Width.Set(160, 0f); // We will be placing the following 2 UIElements within this 182x60 area.
            area.Height.Set(40, 0f);

            Append(area);
        }

        Texture2D textureFull;
        Texture2D textureEmpty;
        Texture2D textureCharges;
        public override void Draw(SpriteBatch spriteBatch)
        {
            // This prevents drawing unless we are in Souls mode (Unkindled or Bearer of the Curse)
            if (!Main.LocalPlayer.GetModPlayer<tsorcRevampPlayer>().SoulsMode)
            {
                return;
            }

            Player player = Main.LocalPlayer;
            var estusPlayer = Main.LocalPlayer.GetModPlayer<EstusFlaskPlayer>();

            if (player.whoAmI == Main.myPlayer && !Main.gameMenu)
            {
                int chargesFrameCount = 12; // Changed from 7 to 12
                int chargesCurrent = estusPlayer.EstusChargesCurrent;
                int chargesMax = estusPlayer.EstusChargesMax;
                float chargesPercentage = (float)chargesCurrent / chargesMax;
                chargesPercentage = Utils.Clamp(chargesPercentage, 0f, 1f); // Clamping it to 0-1f so it doesn't go over that.

                UsefulFunctions.EnsureLoaded(ref textureFull, UsefulFunctions.RefactorableFilepath( typeof(EstusFlaskUI)) + "_full");
                UsefulFunctions.EnsureLoaded(ref textureEmpty, UsefulFunctions.RefactorableFilepath( typeof(EstusFlaskUI)) + "_empty");
                UsefulFunctions.EnsureLoaded(ref textureCharges, UsefulFunctions.RefactorableFilepath( typeof(EstusFlaskUI)) + "_charges");

                int frameHeight = textureCharges.Height / chargesFrameCount;
                int drawFrame = (int)(frameHeight * estusPlayer.EstusChargesCurrent); // Correct calculation of drawFrame
                Rectangle sourceRectangle = new Rectangle(0, drawFrame, textureCharges.Width, frameHeight);
                Color numbercolor;
                if (estusPlayer.EstusChargesCurrent == 0)
                {
                    numbercolor = Color.LightPink;
                }
                else
                {
                    numbercolor = Color.White;
                }

                const float spriteScale = 0.721f; // 3% bigger (original 0.7f * 1.03)
                int scaledWidth = (int)(textureFull.Width * spriteScale);
                int scaledHeight = (int)(textureFull.Height * spriteScale);

                int cropAmount = (int)(textureFull.Height * (1 - chargesPercentage));
                Rectangle flaskBounds = new Rectangle(Main.screenWidth - ConfigInstance.EstusFlaskPosX + 4, Main.screenHeight - ConfigInstance.EstusFlaskPosY, scaledWidth, scaledHeight);
                Main.spriteBatch.Draw(textureEmpty, flaskBounds, Color.White);
                //Main.spriteBatch.Draw(textureCharges, new Vector2(Main.screenWidth - ConfigInstance.EstusFlaskPosX + 4, Main.screenHeight - ConfigInstance.EstusFlaskPosY - 40), sourceRectangle, numbercolor, 0, new Vector2(0, 0), 1.0f, SpriteEffects.None, 1);
                //The line above displayed the original number of charges left but became a duplicate with the new draw code below

                // the cropped texture is shorter, so its Y position needs to be offset by the height difference (scaled to match the shrunk sprite)
                Rectangle overlaySourceRectangle = new Rectangle(0, cropAmount, textureFull.Width, textureFull.Height - cropAmount);
                Main.spriteBatch.Draw(textureFull, new Vector2(Main.screenWidth - ConfigInstance.EstusFlaskPosX + 4, Main.screenHeight - ConfigInstance.EstusFlaskPosY + cropAmount * spriteScale), overlaySourceRectangle, numbercolor, 0, new Vector2(0, 0), spriteScale, SpriteEffects.None, 1);

                // Draw the number next to the sprite (new)
                Vector2 numberPosition = new Vector2(Main.screenWidth - ConfigInstance.EstusFlaskPosX + scaledWidth + 8, Main.screenHeight - ConfigInstance.EstusFlaskPosY + (scaledHeight / 2) - 10);
                Utils.DrawBorderString(spriteBatch, estusPlayer.EstusChargesCurrent.ToString(), numberPosition, numbercolor, 1f);

                // Hovering the flask names its key. Reads the live Quick Heal binding each frame, so a rebind shows at once.
                bool hoveringFlask = flaskBounds.Contains(Main.MouseScreen.ToPoint());

                if (hoveringFlask)
                {
                    string quickHealKey = tsorcRevampSystems.GetKeyboardBindingText("QuickHeal");
                    Main.instance.MouseText(LangUtils.GetTextValue("UI.QuickHealHover", quickHealKey));
                }
            }
            base.Draw(spriteBatch);
        }

        public override void Update(GameTime gameTime)
        {
            if (!Main.LocalPlayer.GetModPlayer<tsorcRevampPlayer>().SoulsMode)
            {
                return;
            }

            if ((-area.Left.Pixels) != ConfigInstance.EstusFlaskPosX)
            {
                area.Left.Pixels = -ConfigInstance.EstusFlaskPosX;
            }

            if ((-area.Top.Pixels) != ConfigInstance.EstusFlaskPosY)
            {
                area.Top.Pixels = -ConfigInstance.EstusFlaskPosY;
            }
        }
    }
}



