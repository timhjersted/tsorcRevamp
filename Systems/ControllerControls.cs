using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameContent.UI.Chat;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;
using Terraria.UI.Chat;
using Terraria.UI.Gamepad;
using tsorcRevamp.Content.Items.Accessories.Defensive.Rings.WolfRing;
using tsorcRevamp.Content.Items.Accessories.Mobility;
using tsorcRevamp.Content.Items.Accessories.Mobility.Wings;
using tsorcRevamp.Systems.CeruleanFlask;
using tsorcRevamp.Systems.EstusFlask;
using tsorcRevamp.UI;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.Systems
{
    // The Souls-style controller layout: button preset, D-pad inventory rows, the quick item on X, and the hold-Back wheel.
    // All of it is input for the local player. The item use, slot and held-item changes it causes sync the normal way.
    public class ControllerControls : ModSystem
    {
        internal const string NextHotbarTrigger = "tsorcRevamp/Next Hotbar Item";
        internal const string PreviousHotbarTrigger = "tsorcRevamp/Previous Hotbar Item";
        private const string NextSecondSlotTrigger = "tsorcRevamp/Next 2nd Slot Item";
        private const string NextQuickItemTrigger = "tsorcRevamp/Next Quick Item";
        internal const string UseQuickItemTrigger = "tsorcRevamp/Use Quick Item";
        internal const string ActionWheelTrigger = "tsorcRevamp/Action Wheel";
        private const string OpenSettingsTrigger = "tsorcRevamp/Open Settings";

        public static ModKeybind NextHotbarKey;
        public static ModKeybind PreviousHotbarKey;
        public static ModKeybind NextSecondSlotKey;
        public static ModKeybind NextQuickItemKey;
        public static ModKeybind UseQuickItemKey;
        public static ModKeybind ActionWheelKey;
        public static ModKeybind OpenSettingsKey;

        // Action -> button while playing. Button names are XNA's Buttons enum names, which is how vanilla stores them.
        internal static readonly (string Trigger, string Button)[] GameplayPreset =
        {
            ("MouseLeft", "RightShoulder"),
            ("MouseRight", "RightTrigger"),
            ("tsorcRevamp/2nd Slot", "LeftShoulder"),
            ("Grapple", "LeftTrigger"),
            (NextHotbarTrigger, "DPadRight"),
            (PreviousHotbarTrigger, "DPadLeft"),
            (NextSecondSlotTrigger, "DPadUp"),
            (NextQuickItemTrigger, "DPadDown"),
            ("Jump", "A"),
            ("tsorcRevamp/Dodge Roll", "B"),
            (UseQuickItemTrigger, "X"),
            ("QuickMana", "Y"),
            ("LockOn", "RightStick"),
            ("tsorcRevamp/Special Ability", "LeftStick"),
            ("tsorcRevamp/Witchking Scream", "LeftStick"),
            ("tsorcRevamp/Krakens Cast", "LeftStick"),
            ("tsorcRevamp/Shunpo", "LeftStick"),
            ("Inventory", "Start"),
            (ActionWheelTrigger, "Back")
        };

        // NameKey is the label under UI.ControllerWheel, Trigger is the action it presses, IconItem lends its icon.
        private static (string NameKey, string Trigger, int IconItem)[] wheelEntries;

        private const int WheelOpenTicks = 12;
        private const float WheelStickDeadzone = 0.5f;

        private static int wheelHeldTicks;
        private static int wheelSelection = -1;
        private static bool ignorePageTriggers;
        private static InputMode lastInputMode;

        private static string GameplayBackupPath => Path.Combine(
            Main.SavePath, "ModConfigs", "tsorcRevampData", "controller-gameplay-backup-v1.json");

        private static string MenuBackupPath => Path.Combine(
            Main.SavePath, "ModConfigs", "tsorcRevampData", "controller-menu-backup-v1.json");

        public override void Load()
        {
            // "None" never matches a pressed key, so these stay unbound until the preset or the player binds them.
            NextHotbarKey = KeybindLoader.RegisterKeybind(Mod, "Next Hotbar Item", "None");
            PreviousHotbarKey = KeybindLoader.RegisterKeybind(Mod, "Previous Hotbar Item", "None");
            NextSecondSlotKey = KeybindLoader.RegisterKeybind(Mod, "Next 2nd Slot Item", "None");
            NextQuickItemKey = KeybindLoader.RegisterKeybind(Mod, "Next Quick Item", "None");
            UseQuickItemKey = KeybindLoader.RegisterKeybind(Mod, "Use Quick Item", "None");
            ActionWheelKey = KeybindLoader.RegisterKeybind(Mod, "Action Wheel", "None");
            OpenSettingsKey = KeybindLoader.RegisterKeybind(Mod, "Open Settings", "None");
        }

        public override void PostSetupContent()
        {
            wheelEntries = new (string, string, int)[]
            {
                ("Mount", "QuickMount", ItemID.SlimySaddle),
                ("QuickBuff", "QuickBuff", ItemID.IronskinPotion),
                ("Storage", "tsorcRevamp/Open Storage", ItemID.PiggyBank),
                ("Loadout", "Loadout1", ItemID.Mannequin),
                ("SmartCursor", "SmartCursor", ItemID.LaserRuler),
                ("MapStyle", "MapStyle", ItemID.TrifoldMap),
                ("WolfRing", "tsorcRevamp/Wolf Ring", ModContent.ItemType<WolfRingItem>()),
                ("DragoonBoots", "tsorcRevamp/Dragoon Boots", ModContent.ItemType<DragoonBoots>()),
                ("WingsOfSeath", "tsorcRevamp/Wings of Seath speed toggle", ModContent.ItemType<WingsOfSeath>()),
                ("ReflectionShift", "tsorcRevamp/Reflection Shift", ModContent.ItemType<ReflectionShift>())
            };
        }

        public override void Unload()
        {
            NextHotbarKey = null;
            PreviousHotbarKey = null;
            NextSecondSlotKey = null;
            NextQuickItemKey = null;
            UseQuickItemKey = null;
            ActionWheelKey = null;
            OpenSettingsKey = null;
            wheelEntries = null;
        }

        // Turns the layout on, after backing up every controller binding, or puts the backed-up bindings back.
        internal static bool TrySetLayout(bool enabled)
        {
            if (Main.dedServ || PlayerInput.Profiles == null)
            {
                return false;
            }

            if (!enabled)
            {
                bool gameplayRestored = tsorcRevamp.RestoreControlBindings(InputMode.XBoxGamepad, GameplayBackupPath);
                bool menuRestored = tsorcRevamp.RestoreControlBindings(InputMode.XBoxGamepadUI, MenuBackupPath);
                return gameplayRestored && menuRestored;
            }

            bool backedUp = tsorcRevamp.CaptureControlBindings(InputMode.XBoxGamepad, null, GameplayBackupPath)
                && tsorcRevamp.CaptureControlBindings(InputMode.XBoxGamepadUI, null, MenuBackupPath);
            if (!backedUp)
            {
                return false;
            }

            foreach (PlayerInputProfile profile in PlayerInput.Profiles.Values)
            {
                if (profile.InputModes.TryGetValue(InputMode.XBoxGamepad, out KeyConfiguration gameplay))
                {
                    // Free the preset's buttons from every action first, so no button does two unrelated things.
                    foreach (List<string> boundButtons in gameplay.KeyStatus.Values)
                    {
                        foreach ((string trigger, string button) in GameplayPreset)
                        {
                            boundButtons.Remove(button);
                        }
                    }

                    foreach ((string trigger, string button) in GameplayPreset)
                    {
                        gameplay.KeyStatus[trigger] = new List<string> { button };
                    }
                }

                // Menus keep vanilla's buttons, except Start opens Settings instead of the map.
                if (profile.InputModes.TryGetValue(InputMode.XBoxGamepadUI, out KeyConfiguration menu))
                {
                    foreach (List<string> boundButtons in menu.KeyStatus.Values)
                    {
                        boundButtons.Remove("Start");
                    }

                    menu.KeyStatus[OpenSettingsTrigger] = new List<string> { "Start" };
                }
            }

            ControllerLayoutOffer.MarkAnswered();
            return PlayerInput.Save();
        }

        // Runs right after the game reads the controller and before players or menus act on it, so a trigger set here
        // behaves exactly like a real button press this tick.
        public override void PostUpdateInput()
        {
            if (Main.dedServ)
            {
                return;
            }

            if (Main.gameMenu)
            {
                wheelHeldTicks = 0;
                lastInputMode = PlayerInput.CurrentInputMode;
                return;
            }

            TriggersSet current = PlayerInput.Triggers.Current;
            TriggersSet justPressed = PlayerInput.Triggers.JustPressed;

            if (ModContent.GetInstance<tsorcRevampControlsConfig>().ControllerLayout)
            {
                ReleaseButtonsOnModeChange(current, justPressed);
            }
            lastInputMode = PlayerInput.CurrentInputMode;

            bool typing = Main.drawingPlayerChat || Main.editSign || Main.editChest || Main.blockInput;
            if (typing)
            {
                wheelHeldTicks = 0;
                return;
            }

            // Start: the first press opens the inventory, and pressing it again there swaps to Settings.
            if (OpenSettingsKey.JustPressed)
            {
                if (Main.ingameOptionsWindow)
                {
                    IngameOptions.Close();
                }
                else if (Main.playerInventory)
                {
                    IngameOptions.Open();
                }
            }

            // With Estus picked, the quick item button simply is Quick Heal (a potion outside Souls Mode).
            bool estusPicked = Main.LocalPlayer.GetModPlayer<ControllerPlayer>().FindQuickItemSlot() == -1;
            if (UseQuickItemKey.Current && estusPicked)
            {
                current.QuickHeal = true;
            }

            UpdateWheel(current, justPressed);
        }

        // A button still held from opening or closing a menu means something else in the new mode: B closes the inventory
        // but rolls in play. Lock such buttons until they are let go. Vanilla can't lock L2/R2, hence the page flag.
        private static void ReleaseButtonsOnModeChange(TriggersSet current, TriggersSet justPressed)
        {
            bool enteredPlay = lastInputMode == InputMode.XBoxGamepadUI && PlayerInput.CurrentInputMode == InputMode.XBoxGamepad;
            bool enteredMenu = lastInputMode == InputMode.XBoxGamepad && PlayerInput.CurrentInputMode == InputMode.XBoxGamepadUI;

            if (enteredPlay)
            {
                foreach ((string trigger, string button) in GameplayPreset)
                {
                    bool isAnalogTrigger = button == "LeftTrigger" || button == "RightTrigger";
                    if (!isAnalogTrigger && current.KeyStatus[trigger])
                    {
                        PlayerInput.LockGamepadButtons(trigger);
                        current.KeyStatus[trigger] = false;
                        justPressed.KeyStatus[trigger] = false;
                    }
                }
            }

            if (enteredMenu)
            {
                if (current.KeyStatus[OpenSettingsTrigger])
                {
                    PlayerInput.LockGamepadButtons(OpenSettingsTrigger);
                    current.KeyStatus[OpenSettingsTrigger] = false;
                    justPressed.KeyStatus[OpenSettingsTrigger] = false;
                }

                // R2 opens chests and talks in play, and means "next page" in menus.
                ignorePageTriggers = true;
            }

            if (ignorePageTriggers)
            {
                ignorePageTriggers = current.HotbarPlus || current.HotbarMinus;
                current.HotbarPlus = false;
                current.HotbarMinus = false;
                justPressed.HotbarPlus = false;
                justPressed.HotbarMinus = false;
            }
        }

        // Tap = full map. Hold = wheel: point with the right stick, let go to press the picked action.
        private static void UpdateWheel(TriggersSet current, TriggersSet justPressed)
        {
            bool canUseWheel = !UILinkPointNavigator.Available && !Main.LocalPlayer.dead && !CutsceneSystem.FreezesPlayers;
            if (!canUseWheel)
            {
                wheelHeldTicks = 0;
                return;
            }

            if (ActionWheelKey.JustPressed)
            {
                wheelHeldTicks = 1;
                wheelSelection = -1;
                return;
            }

            // Zero means this press started in a menu or was cancelled, so it does nothing until pressed again.
            if (wheelHeldTicks == 0)
            {
                return;
            }

            if (ActionWheelKey.Current)
            {
                wheelHeldTicks++;

                Vector2 stick = PlayerInput.GamepadThumbstickRight;
                if (wheelHeldTicks >= WheelOpenTicks && stick.Length() > WheelStickDeadzone)
                {
                    // Entry 0 sits at the top and the rest run clockwise. Half a step of offset centres each entry's sector.
                    float step = MathHelper.TwoPi / wheelEntries.Length;
                    float angleFromTop = stick.ToRotation() + MathHelper.PiOver2 + step / 2f;
                    float wrappedAngle = (angleFromTop + MathHelper.TwoPi) % MathHelper.TwoPi;
                    int newSelection = (int)(wrappedAngle / step) % wheelEntries.Length;

                    if (newSelection != wheelSelection)
                    {
                        wheelSelection = newSelection;
                        SoundEngine.PlaySound(SoundID.MenuTick);
                    }
                }
                return;
            }

            // Released this tick.
            string pressedTrigger = null;
            if (wheelHeldTicks < WheelOpenTicks)
            {
                pressedTrigger = "MapFull";
            }
            else if (wheelSelection != -1)
            {
                pressedTrigger = wheelEntries[wheelSelection].Trigger;

                if (wheelEntries[wheelSelection].NameKey == "Loadout")
                {
                    int nextLoadout = (Main.LocalPlayer.CurrentLoadoutIndex + 1) % Main.LocalPlayer.Loadouts.Length;
                    pressedTrigger = "Loadout" + (nextLoadout + 1);
                }
            }
            wheelHeldTicks = 0;

            if (pressedTrigger != null)
            {
                current.KeyStatus[pressedTrigger] = true;
                justPressed.KeyStatus[pressedTrigger] = true;
            }
        }

        public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
        {
            int mouseTextIndex = layers.FindIndex(layer => layer.Name.Equals("Vanilla: Mouse Text"));
            if (mouseTextIndex == -1)
            {
                return;
            }

            layers.Insert(mouseTextIndex, new LegacyGameInterfaceLayer(
                "tsorcRevamp: Controller Controls",
                delegate
                {
                    bool canDraw = PlayerInput.UsingGamepad && !Main.LocalPlayer.dead && !Main.mapFullscreen;
                    if (!canDraw)
                    {
                        return true;
                    }

                    if (Main.playerInventory)
                    {
                        // Mark the rows the D-pad reads, in the margin left of vanilla's slots (20 px in, 0.85 scale).
                        const float RowPitch = 56f * 0.85f;
                        Vector2 rowGlyph = new Vector2(1f, 33f);

                        DrawGlyph(Main.spriteBatch, NextHotbarTrigger, rowGlyph, 0.7f);
                        DrawGlyph(Main.spriteBatch, NextSecondSlotTrigger, rowGlyph + new Vector2(0f, RowPitch), 0.7f);
                        DrawGlyph(Main.spriteBatch, NextQuickItemTrigger, rowGlyph + new Vector2(0f, RowPitch * 2f), 0.7f);
                        return true;
                    }

                    if (UseQuickItemKey.GetAssignedKeys(InputMode.XBoxGamepad).Count > 0)
                    {
                        DrawQuickItem(Main.spriteBatch);
                    }

                    if (wheelHeldTicks >= WheelOpenTicks)
                    {
                        DrawWheel(Main.spriteBatch);
                    }
                    return true;
                },
                InterfaceScaleType.UI));
        }

        // The quick item button's current item, in a slot just left of the flasks.
        private static void DrawQuickItem(SpriteBatch spriteBatch)
        {
            const float SlotScale = 0.85f;

            tsorcRevampConfig config = ModContent.GetInstance<tsorcRevampConfig>();
            int flasksLeft = Main.screenWidth - Math.Max(config.EstusFlaskPosX, config.CeruleanFlaskPosX);
            Texture2D slotTexture = TextureAssets.InventoryBack.Value;
            float slotSize = slotTexture.Width * SlotScale;
            Vector2 slotPosition = new Vector2(flasksLeft - slotSize - 12f, Main.screenHeight - config.EstusFlaskPosY);
            Vector2 slotCenter = slotPosition + new Vector2(slotSize / 2f);

            spriteBatch.Draw(slotTexture, slotPosition, null, Color.White * 0.8f, 0f, Vector2.Zero, SlotScale, SpriteEffects.None, 0f);

            int quickSlot = Main.LocalPlayer.GetModPlayer<ControllerPlayer>().FindQuickItemSlot();
            if (quickSlot == -1)
            {
                Texture2D flaskTexture = ModContent.Request<Texture2D>(UsefulFunctions.RefactorableFilepath(typeof(EstusFlaskUI)) + "_full").Value;
                float flaskScale = 34f / Math.Max(flaskTexture.Width, flaskTexture.Height);
                spriteBatch.Draw(flaskTexture, slotCenter, null, Color.White, 0f, flaskTexture.Size() / 2f, flaskScale, SpriteEffects.None, 0f);
            }
            else
            {
                Item quickItem = Main.LocalPlayer.inventory[quickSlot];
                ItemSlot.DrawItemIcon(quickItem, ItemSlot.Context.InventoryItem, spriteBatch, slotCenter, SlotScale, 32f, Color.White);

                if (quickItem.stack > 1)
                {
                    Utils.DrawBorderString(spriteBatch, quickItem.stack.ToString(), slotPosition + new Vector2(8f, slotSize - 20f), Color.White, 0.75f);
                }
            }

            DrawGlyph(spriteBatch, UseQuickItemTrigger, slotPosition + new Vector2(slotSize - 16f, -8f), 0.8f);
        }

        private static void DrawWheel(SpriteBatch spriteBatch)
        {
            const float WheelRadius = 150f;

            Vector2 wheelCenter = new Vector2(Main.screenWidth, Main.screenHeight) / 2f;

            for (int i = 0; i < wheelEntries.Length; i++)
            {
                float angle = MathHelper.TwoPi * i / wheelEntries.Length - MathHelper.PiOver2;
                Vector2 entryCenter = wheelCenter + angle.ToRotationVector2() * WheelRadius;
                Texture2D backTexture = TextureAssets.InventoryBack.Value;
                float scale = 1f;

                if (i == wheelSelection)
                {
                    backTexture = TextureAssets.InventoryBack14.Value;
                    scale = 1.2f;
                }

                spriteBatch.Draw(backTexture, entryCenter, null, Color.White * 0.9f, 0f, backTexture.Size() / 2f, scale, SpriteEffects.None, 0f);
                ItemSlot.DrawItemIcon(ContentSamples.ItemsByType[wheelEntries[i].IconItem], ItemSlot.Context.InventoryItem, spriteBatch, entryCenter, scale, 32f, Color.White);
            }

            string label = LangUtils.GetTextValue("UI.ControllerWheel.Hint");
            if (wheelSelection != -1)
            {
                label = LangUtils.GetTextValue("UI.ControllerWheel." + wheelEntries[wheelSelection].NameKey);
            }
            Utils.DrawBorderString(spriteBatch, label, wheelCenter, Color.White, 1f, 0.5f, 0.5f);
        }

        // Draws the controller button bound to an action in play. Glyph tags ignore text scale, so vanilla's shared
        // GlyphsScale is changed for this one draw and put back.
        private static void DrawGlyph(SpriteBatch spriteBatch, string trigger, Vector2 position, float scale)
        {
            string glyphTag = PlayerInput.GenerateInputTags_Gamepad(trigger);
            if (glyphTag == "")
            {
                return;
            }

            float oldScale = GlyphTagHandler.GlyphsScale;
            GlyphTagHandler.GlyphsScale = scale;
            ChatManager.DrawColorCodedStringWithShadow(spriteBatch, FontAssets.MouseText.Value, glyphTag, position, Color.White, 0f, Vector2.Zero, Vector2.One);
            GlyphTagHandler.GlyphsScale = oldScale;
        }
    }

    // The player's side of the layout: which quick item is picked, and the D-pad row changes.
    public class ControllerPlayer : ModPlayer
    {
        // Row 1 is the hotbar (slots 0-9), row 2 feeds the 2nd slot, row 3 holds quick items.
        private const int RowLength = 10;
        private const int SecondSlotRowStart = 10;
        private const int QuickItemRowStart = 20;

        private const int EstusHoldTicks = 20;
        private const int QuickUseBufferTicks = 20;

        // Item type picked for the quick item button, and the slot it was last seen in. 0 and -1 = Estus.
        private int quickItemType;
        private int quickItemSlot = -1;

        // The row 3 slot being used right now, or -1. While set, that slot is the held item.
        private int activeQuickSlot = -1;

        private int cycleHeldTicks;
        private int quickUseBuffer;
        private int lastSecondSlotRowIndex = -1;

        public override void OnEnterWorld()
        {
            quickItemType = 0;
            quickItemSlot = -1;
            activeQuickSlot = -1;
            cycleHeldTicks = 0;
            quickUseBuffer = 0;
            lastSecondSlotRowIndex = -1;
        }

        // Where the picked item is now: its last slot, or elsewhere in row 3 if it was moved.
        // -1 = Estus, which is also the answer once the item has run out.
        public int FindQuickItemSlot()
        {
            if (quickItemType == 0)
            {
                return -1;
            }

            if (Player.inventory[quickItemSlot].type == quickItemType)
            {
                return quickItemSlot;
            }

            for (int i = QuickItemRowStart; i < QuickItemRowStart + RowLength; i++)
            {
                if (Player.inventory[i].type == quickItemType)
                {
                    return i;
                }
            }
            return -1;
        }

        // Runs after input is read and before the held item is chosen and used.
        public override void SetControls()
        {
            if (Player.whoAmI != Main.myPlayer)
            {
                return;
            }

            // A quick item is used once. Hold back the attack button until vanilla hands the weapon back, or holding R1
            // would keep using up the stack.
            if (activeQuickSlot != -1)
            {
                if (Player.selectedItem == activeQuickSlot)
                {
                    Player.controlUseItem = false;
                }
                else
                {
                    activeQuickSlot = -1;
                }
            }

            // Once the item runs out or leaves row 3 the button stays on Estus, even if more are picked up.
            quickItemSlot = FindQuickItemSlot();
            if (quickItemSlot == -1)
            {
                quickItemType = 0;
            }

            // Slot 58 is an item on the mouse cursor.
            bool canAct = !Main.playerInventory && !Main.drawingPlayerChat && !Main.mapFullscreen && !Player.dead && !Player.CCed
                && Player.selectedItem != 58 && !CutsceneSystem.Freezes(Player);
            if (!canAct)
            {
                cycleHeldTicks = 0;
                quickUseBuffer = 0;
                return;
            }

            tsorcRevampPlayer modPlayer = Player.GetModPlayer<tsorcRevampPlayer>();
            tsorcRevampActiveShieldPlayer shieldPlayer = Player.GetModPlayer<tsorcRevampActiveShieldPlayer>();
            bool slotBusy = shieldPlayer.usingSecondSlotItem || activeQuickSlot != -1;

            // Left / Right: previous or next filled hotbar slot, wrapping at the ends.
            int hotbarStep = ControllerControls.NextHotbarKey.JustPressed.ToInt() - ControllerControls.PreviousHotbarKey.JustPressed.ToInt();
            if (hotbarStep != 0 && !slotBusy)
            {
                // nonTorch is vanilla's "switch to this slot when the swing ends". Step from it so quick taps add up.
                int startSlot = Player.selectedItem;
                if (Player.nonTorch != -1)
                {
                    startSlot = Player.nonTorch;
                }

                for (int i = 1; i < RowLength; i++)
                {
                    int candidateSlot = (startSlot + hotbarStep * i + RowLength * i) % RowLength;
                    if (!Player.inventory[candidateSlot].IsAir)
                    {
                        Player.DpadRadial.ChangeSelection(-1);
                        Player.CircularRadial.ChangeSelection(-1);
                        Player.nonTorch = candidateSlot;
                        Player.selectItemOnNextUse = true;
                        SoundEngine.PlaySound(SoundID.MenuTick);
                        break;
                    }
                }
            }

            // Up: trade the 2nd slot's item with the next row 2 item that fits it. Stepping on from the last traded index
            // visits every item in turn, because each trade leaves the old item where the new one was.
            bool canTradeSecondSlot = modPlayer.SoulsMode && tsorcRevampActiveShieldPlayer.RevampActive && !slotBusy && !shieldPlayer.isBlocking;
            if (ControllerControls.NextSecondSlotKey.JustPressed && canTradeSecondSlot)
            {
                for (int i = 1; i <= RowLength; i++)
                {
                    int rowIndex = (lastSecondSlotRowIndex + i) % RowLength;
                    int inventorySlot = SecondSlotRowStart + rowIndex;
                    Item candidate = Player.inventory[inventorySlot];
                    if (candidate.IsAir || !tsorcRevampPlayer.RightClickSlotCondition(candidate))
                    {
                        continue;
                    }

                    Player.inventory[inventorySlot] = modPlayer.RightClickSlot.Item;
                    modPlayer.RightClickSlot.Item = candidate;
                    lastSecondSlotRowIndex = rowIndex;
                    SoundEngine.PlaySound(SoundID.Grab);
                    break;
                }
            }

            // Down: a tap moves to the next quick item when released, a hold goes back to Estus.
            if (ControllerControls.NextQuickItemKey.JustPressed)
            {
                cycleHeldTicks = 1;
            }
            else if (cycleHeldTicks > 0 && ControllerControls.NextQuickItemKey.Current)
            {
                cycleHeldTicks++;
                if (cycleHeldTicks >= EstusHoldTicks)
                {
                    quickItemType = 0;
                    quickItemSlot = -1;
                    cycleHeldTicks = 0;
                    SoundEngine.PlaySound(SoundID.MenuTick);
                }
            }
            else if (cycleHeldTicks > 0)
            {
                cycleHeldTicks = 0;

                int firstSlot = QuickItemRowStart;
                if (quickItemSlot != -1)
                {
                    firstSlot = quickItemSlot + 1;
                }

                // If nothing is left further along the row, the cycle comes back round to Estus.
                int previousType = quickItemType;
                quickItemType = 0;
                quickItemSlot = -1;

                for (int i = firstSlot; i < QuickItemRowStart + RowLength; i++)
                {
                    Item candidate = Player.inventory[i];
                    if (candidate.IsAir || candidate.type == previousType)
                    {
                        continue;
                    }

                    // Only things that work without aiming: potions, food, mirrors, summoning items.
                    bool isUsable = candidate.useStyle != ItemUseStyleID.None && !candidate.accessory && candidate.damage <= 0;
                    bool isTool = candidate.pick > 0 || candidate.axe > 0 || candidate.hammer > 0 || candidate.fishingPole > 0 || candidate.mech;
                    bool isPlaceable = candidate.createTile >= 0 || candidate.createWall > 0 || candidate.tileWand >= 0;
                    if (isUsable && !isTool && !isPlaceable)
                    {
                        quickItemType = candidate.type;
                        quickItemSlot = i;
                        break;
                    }
                }
                SoundEngine.PlaySound(SoundID.MenuTick);
            }

            // X. With Estus picked, ControllerControls.PostUpdateInput has already turned the press into Quick Heal.
            if (quickItemSlot == -1)
            {
                quickUseBuffer = 0;
                return;
            }

            if (ControllerControls.UseQuickItemKey.JustPressed && activeQuickSlot == -1)
            {
                quickUseBuffer = QuickUseBufferTicks;
            }
            if (quickUseBuffer == 0)
            {
                return;
            }
            quickUseBuffer--;

            // A press during a swing or roll waits up to the buffer time for it to finish.
            bool drinking = Player.GetModPlayer<EstusFlaskPlayer>().IsDrinking || Player.GetModPlayer<CeruleanFlaskPlayer>().IsDrinking;
            bool handsFree = Player.itemAnimation == 0 && Player.ItemTimeIsZero && Player.reuseDelay == 0;
            if (!handsFree || slotBusy || drinking || modPlayer.isDodging || shieldPlayer.isBlocking)
            {
                // Let an auto-swinging weapon stop, otherwise the hands are never free while R1 is held.
                if (!shieldPlayer.usingSecondSlotItem)
                {
                    Player.controlUseItem = false;
                }
                return;
            }

            // Hold the row 3 slot for one use. Vanilla's auto-select return (nonTorch) puts the weapon back afterwards.
            if (Player.nonTorch == -1)
            {
                Player.nonTorch = Player.selectedItem;
            }
            Player.selectedItem = quickItemSlot;
            Player.selectItemOnNextUse = false;
            Player.controlUseItem = true;
            Player.releaseUseItem = true;
            activeQuickSlot = quickItemSlot;
            quickUseBuffer = 0;
        }
    }
}
