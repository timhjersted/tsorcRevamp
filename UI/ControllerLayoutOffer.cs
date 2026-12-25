using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameContent.UI.Chat;
using Terraria.GameContent.UI.Elements;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;
using Terraria.UI.Chat;
using tsorcRevamp.Systems;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.UI
{
    // The one-time pop-up that offers the Souls controller layout to a player using a controller without it.
    // Everything here is local to this player's machine: it changes their button bindings and their own config.
    public class ControllerLayoutOffer : ModSystem
    {
        // Two calm seconds before it opens, and half a second before it accepts a press.
        private const int CalmTicksToOpen = 120;
        private const int TicksBeforeInput = 30;
        private const float EnemyDistance = 60f * 16f;

        private static UserInterface offerInterface;
        private static bool answered;
        private static int calmTicks;
        private static int openTicks;

        // Stays false until A is let go, so a jump held while it opens can't press a button.
        private static bool acceptsInput;

        internal static bool Visible => offerInterface?.CurrentState != null;

        // A file rather than a config option, so there is no confusing extra toggle in the settings.
        private static string AnsweredMarkerPath => Path.Combine(
            Main.SavePath, "ModConfigs", "tsorcRevampData", "controller-layout-offer-answered.txt");

        public override void Load()
        {
            if (Main.dedServ)
            {
                return;
            }

            offerInterface = new UserInterface();
            answered = File.Exists(AnsweredMarkerPath);
        }

        public override void Unload()
        {
            offerInterface = null;
        }

        public override void OnWorldUnload()
        {
            offerInterface?.SetState(null);
            calmTicks = 0;
        }

        // Also called when the layout is turned on from the settings: that player knows about it already.
        internal static void MarkAnswered()
        {
            answered = true;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(AnsweredMarkerPath));
                File.WriteAllText(AnsweredMarkerPath, "1");
            }
            catch (Exception exception)
            {
                // Harmless: it is asked once more after a restart.
                ModContent.GetInstance<tsorcRevamp>().Logger.Warn("Could not save the controller layout answer: " + exception);
            }
        }

        public override void UpdateUI(GameTime gameTime)
        {
            if (offerInterface == null || Main.gameMenu || (answered && !Visible))
            {
                return;
            }

            tsorcRevampControlsConfig config = ModContent.GetInstance<tsorcRevampControlsConfig>();
            Player player = Main.LocalPlayer;

            bool otherWindowOpen = Main.playerInventory || Main.mapFullscreen || Main.ingameOptionsWindow || Main.inFancyUI
                || Main.hairWindow || Main.clothesWindow || Main.drawingPlayerChat || BonfireUIState.Visible
                || player.talkNPC != -1 || player.sign != -1 || player.chest != -1;
            bool calm = !config.ControllerLayout && !player.dead && !otherWindowOpen;

            // The game keeps running behind it and the stick stops moving the player, so never cover a fight.
            if (calm)
            {
                foreach (NPC npc in Main.ActiveNPCs)
                {
                    bool isEnemy = !npc.friendly && npc.damage > 0;
                    if (isEnemy && npc.Distance(player.Center) < EnemyDistance)
                    {
                        calm = false;
                        break;
                    }
                }
            }

            if (!calm)
            {
                // Closed without an answer, so it comes back at the next calm moment.
                offerInterface.SetState(null);
                calmTicks = 0;
                return;
            }

            if (!Visible)
            {
                bool canOpen = PlayerInput.UsingGamepad && player.velocity.Y == 0f;
                if (!canOpen)
                {
                    calmTicks = 0;
                    return;
                }

                calmTicks++;
                if (calmTicks < CalmTicksToOpen)
                {
                    return;
                }

                // A new window each time, so it is built in the current language.
                openTicks = 0;
                acceptsInput = false;
                offerInterface.SetState(new ControllerLayoutOfferUIState());
                SoundEngine.PlaySound(SoundID.MenuOpen);
                return;
            }

            openTicks++;
            if (openTicks >= TicksBeforeInput && !Main.mouseLeft)
            {
                acceptsInput = true;
            }
            if (acceptsInput)
            {
                offerInterface.Update(gameTime);
            }
        }

        public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
        {
            int mouseTextIndex = layers.FindIndex(layer => layer.Name.Equals("Vanilla: Mouse Text"));
            if (!Visible || mouseTextIndex == -1)
            {
                return;
            }

            layers.Insert(mouseTextIndex, new LegacyGameInterfaceLayer(
                "tsorcRevamp: Controller Layout Offer",
                delegate
                {
                    offerInterface.Draw(Main.spriteBatch, new GameTime());
                    return true;
                },
                InterfaceScaleType.UI)
            );
        }

        internal static void AddGamepadButtons(List<Rectangle> buttons)
        {
            ((ControllerLayoutOfferUIState)offerInterface.CurrentState).AddGamepadButtons(buttons);
        }

        // The layout button, the keep button, and B, which means keep.
        internal static void Answer(bool useLayout)
        {
            if (!Visible || !acceptsInput)
            {
                return;
            }

            offerInterface.SetState(null);
            MarkAnswered();

            string messageKey = "UI.ControllerOffer.Kept";
            Color messageColor = Color.LightGray;

            if (useLayout)
            {
                // OnChanged is what the settings screen runs: it backs up the old buttons, and turns the option
                // back off if that fails.
                tsorcRevampControlsConfig config = ModContent.GetInstance<tsorcRevampControlsConfig>();
                config.ControllerLayout = true;
                config.OnChanged();

                if (config.ControllerLayout)
                {
                    tsorcRevamp.SaveConfigToDisk(config);
                    messageKey = "UI.ControllerOffer.Applied";
                    messageColor = Color.LightGreen;
                }
                else
                {
                    messageKey = "UI.ControllerOffer.Failed";
                    messageColor = Color.Orange;
                }
            }

            SoundEngine.PlaySound(SoundID.MenuClose);
            Main.NewText(LangUtils.GetTextValue(messageKey), messageColor);
        }
    }

    // The window itself. Its size comes from the measured text, so longer translations still fit.
    internal class ControllerLayoutOfferUIState : UIState
    {
        private const float Padding = 20f;
        private const float RowHeight = 32f;
        private const float RowsTop = 78f;
        private const float ColumnGap = 36f;
        private const float ButtonHeight = 40f;
        private const float ButtonGap = 16f;

        // The label under UI.ControllerOffer and the layout's action, or two actions for a pair of buttons.
        private static readonly (string LabelKey, string Trigger, string SecondTrigger)[] LeftColumn =
        {
            ("MainAttack", "MouseLeft", null),
            ("SecondAttack", "MouseRight", null),
            ("SecondSlot", "tsorcRevamp/2nd Slot", null),
            ("Grapple", "Grapple", null),
            ("SwitchItem", ControllerControls.PreviousHotbarTrigger, ControllerControls.NextHotbarTrigger)
        };

        private static readonly (string LabelKey, string Trigger, string SecondTrigger)[] RightColumn =
        {
            ("Jump", "Jump", null),
            ("DodgeRoll", "tsorcRevamp/Dodge Roll", null),
            ("QuickItem", ControllerControls.UseQuickItemTrigger, null),
            ("QuickMana", "QuickMana", null),
            ("Wheel", ControllerControls.ActionWheelTrigger, null)
        };

        private readonly List<string> leftRows = new List<string>();
        private readonly List<string> rightRows = new List<string>();
        private float leftColumnWidth;
        private string title;
        private string subtitle;

        private UIPanel panel;
        private UIPanel useButton;
        private UIPanel keepButton;

        public override void OnInitialize()
        {
            title = LangUtils.GetTextValue("UI.ControllerOffer.Title");
            subtitle = LangUtils.GetTextValue("UI.ControllerOffer.Subtitle");

            leftColumnWidth = BuildRows(LeftColumn, leftRows);
            float rightColumnWidth = BuildRows(RightColumn, rightRows);

            float titleWidth = FontAssets.MouseText.Value.MeasureString(title).X * 1.2f;
            float subtitleWidth = FontAssets.MouseText.Value.MeasureString(subtitle).X * 0.9f;
            float contentWidth = leftColumnWidth + ColumnGap + rightColumnWidth;
            contentWidth = Math.Max(contentWidth, Math.Max(titleWidth, subtitleWidth));

            float buttonsTop = RowsTop + LeftColumn.Length * RowHeight + 14f;

            panel = new UIPanel();
            panel.SetPadding(0f);
            panel.Width.Set(contentWidth + Padding * 2f, 0f);
            panel.Height.Set(buttonsTop + ButtonHeight + Padding, 0f);
            panel.HAlign = 0.5f;
            panel.VAlign = 0.3f;
            panel.BackgroundColor = new Color(36, 22, 22, 238);
            panel.BorderColor = new Color(112, 74, 52, 240);
            Append(panel);

            float buttonWidth = (contentWidth - ButtonGap) / 2f;
            useButton = AddButton("UI.ControllerOffer.Use", Padding, buttonsTop, buttonWidth);
            useButton.OnLeftClick += (evt, element) => ControllerLayoutOffer.Answer(useLayout: true);

            keepButton = AddButton("UI.ControllerOffer.Keep", Padding + buttonWidth + ButtonGap, buttonsTop, buttonWidth);
            keepButton.OnLeftClick += (evt, element) => ControllerLayoutOffer.Answer(useLayout: false);
        }

        // Fills rows with "button icon + label" lines and returns the widest one's width in pixels. The buttons are read
        // from the layout itself, so this list can't disagree with what gets applied.
        private static float BuildRows((string LabelKey, string Trigger, string SecondTrigger)[] column, List<string> rows)
        {
            float widest = 0f;

            foreach ((string labelKey, string trigger, string secondTrigger) in column)
            {
                string firstIcon = "";
                string secondIcon = "";

                foreach ((string presetTrigger, string button) in ControllerControls.GameplayPreset)
                {
                    if (presetTrigger == trigger)
                    {
                        firstIcon = GlyphTagHandler.GenerateTag(button);
                    }
                    else if (presetTrigger == secondTrigger)
                    {
                        secondIcon = GlyphTagHandler.GenerateTag(button);
                    }
                }

                string row = firstIcon + secondIcon + "  " + LangUtils.GetTextValue("UI.ControllerOffer." + labelKey);
                rows.Add(row);

                float rowWidth = ChatManager.GetStringSize(FontAssets.MouseText.Value, row, Vector2.One).X;
                widest = Math.Max(widest, rowWidth);
            }

            return widest;
        }

        private UIPanel AddButton(string labelKey, float left, float top, float width)
        {
            UIPanel button = new UIPanel();
            button.SetPadding(0f);
            button.Left.Set(left, 0f);
            button.Top.Set(top, 0f);
            button.Width.Set(width, 0f);
            button.Height.Set(ButtonHeight, 0f);
            button.OnMouseOver += (evt, element) => SoundEngine.PlaySound(SoundID.MenuTick);

            UIText label = new UIText(LangUtils.GetTextValue(labelKey));
            label.HAlign = 0.5f;
            label.VAlign = 0.5f;
            label.IgnoresMouseInteraction = true;
            button.Append(label);

            panel.Append(button);
            return button;
        }

        // This menu's buttons for stick navigation, in order. See GamepadMenus.
        internal void AddGamepadButtons(List<Rectangle> buttons)
        {
            buttons.Add(useButton.GetDimensions().ToRectangle());
            buttons.Add(keepButton.GetDimensions().ToRectangle());
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            foreach (UIPanel button in new[] { useButton, keepButton })
            {
                button.BackgroundColor = new Color(74, 34, 34, 230);
                button.BorderColor = new Color(138, 86, 66, 240);

                if (button.IsMouseHovering)
                {
                    button.BackgroundColor = new Color(122, 58, 44, 240);
                    button.BorderColor = new Color(242, 206, 128);
                }
            }

            if (panel.ContainsPoint(Main.MouseScreen))
            {
                Main.LocalPlayer.mouseInterface = true;
            }
        }

        // Text goes on after the children, because the panel is one of them and would cover it.
        protected override void DrawChildren(SpriteBatch spriteBatch)
        {
            base.DrawChildren(spriteBatch);

            Vector2 corner = panel.GetDimensions().Position() + new Vector2(Padding, 0f);
            ChatManager.DrawColorCodedStringWithShadow(spriteBatch, FontAssets.MouseText.Value, title,
                corner + new Vector2(0f, 14f), new Color(242, 206, 128), 0f, Vector2.Zero, new Vector2(1.2f));
            ChatManager.DrawColorCodedStringWithShadow(spriteBatch, FontAssets.MouseText.Value, subtitle,
                corner + new Vector2(0f, 46f), Color.LightGray, 0f, Vector2.Zero, new Vector2(0.9f));

            float oldGlyphScale = GlyphTagHandler.GlyphsScale;
            GlyphTagHandler.GlyphsScale = 1f;

            // Both columns have the same number of rows.
            for (int i = 0; i < leftRows.Count; i++)
            {
                Vector2 leftPosition = corner + new Vector2(0f, RowsTop + i * RowHeight);
                Vector2 rightPosition = leftPosition + new Vector2(leftColumnWidth + ColumnGap, 0f);
                ChatManager.DrawColorCodedStringWithShadow(spriteBatch, FontAssets.MouseText.Value, leftRows[i], leftPosition, Color.White, 0f, Vector2.Zero, Vector2.One);
                ChatManager.DrawColorCodedStringWithShadow(spriteBatch, FontAssets.MouseText.Value, rightRows[i], rightPosition, Color.White, 0f, Vector2.Zero, Vector2.One);
            }

            GlyphTagHandler.GlyphsScale = oldGlyphScale;
        }
    }
}
