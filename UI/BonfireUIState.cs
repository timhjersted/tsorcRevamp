using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using System.Collections.Generic;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;
using tsorcRevamp.Content.Projectiles.Pets;
using tsorcRevamp.Systems;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.UI
{
    class BonfireUIState : UIState
    {
        public tsorcDragableUIPanel BonfireUI;
        //public tsorcUIHoverTextButton ButtonSetSpawn;
        //public tsorcUIHoverTextButton ButtonPiggyBank;
        //public tsorcUIHoverTextButton ButtonSafe;
        //public tsorcUIHoverTextButton ButtonClose;

        public static bool Visible = false;

        tsorcUIHoverTextButton ButtonSetSpawn;
        tsorcUIHoverTextButton ButtonPiggyBank;
        tsorcUIHoverTextButton ButtonSafe;
        tsorcUIHoverTextButton ButtonTravel;
        tsorcUIHoverTextButton ButtonReinforce;
        private bool reinforceButtonAttached;

        public override void OnInitialize()
        {
            // Here we define our container UIElement. In DragableUIPanel.cs, you can see that DragableUIPanel is a UIPanel with a couple added features.
            BonfireUI = new tsorcDragableUIPanel();
            BonfireUI.SetPadding(0);
            // We need to place this UIElement in relation to its Parent. Later we will be calling `base.Append(BonfireUI);`. 
            // This means that this class, BonfireUIState, will be our Parent. Since BonfireUIState is a UIState, the Left and Top are relative to the top left of the screen.
            BonfireUI.Left.Set((Main.screenWidth - 256) / 2, 0f);
            BonfireUI.Top.Set((Main.screenHeight + 120) / 2, 0f);
            BonfireUI.Width.Set(256f, 0f);
            BonfireUI.Height.Set(64f, 0f);
            BonfireUI.BackgroundColor = new Color(35, 20, 20);

            // Next, we create another UIElement that we will place. Since we will be calling `BonfireUI.Append(ButtonSetSpawn);`, Left and Top are relative to the top left of the BonfireUI UIElement. 
            // By properly nesting UIElements, we can position things relatively to each other easily.
            Asset<Texture2D> buttonSetSpawnTexture = ModContent.Request<Texture2D>("tsorcRevamp/UI/ButtonSetSpawn");
            ButtonSetSpawn = new tsorcUIHoverTextButton(buttonSetSpawnTexture, "Set Spawn");
            ButtonSetSpawn.Left.Set(10, 0f);
            ButtonSetSpawn.Top.Set(10, 0f);
            ButtonSetSpawn.Width.Set(44, 0f);
            ButtonSetSpawn.Height.Set(44, 0f);
            // UIHoverImageButton doesn't do anything when Clicked. Here we assign a method that we'd like to be called when the button is clicked.
            ButtonSetSpawn.OnLeftClick += new MouseEvent(ButtonSetSpawnClicked);
            BonfireUI.Append(ButtonSetSpawn);

            Asset<Texture2D> buttonPiggyBankTexture = ModContent.Request<Texture2D>("tsorcRevamp/UI/ButtonPiggyBank");
            ButtonPiggyBank = new tsorcUIHoverTextButton(buttonPiggyBankTexture, "Access Piggy Bank");
            ButtonPiggyBank.Left.Set(58, 0f);
            ButtonPiggyBank.Top.Set(10, 0f);
            ButtonPiggyBank.Width.Set(44, 0f);
            ButtonPiggyBank.Height.Set(44, 0f);
            ButtonPiggyBank.OnLeftClick += new MouseEvent(ButtonPiggyBankClicked);
            BonfireUI.Append(ButtonPiggyBank);

            Asset<Texture2D> buttonSafeTexture = ModContent.Request<Texture2D>("tsorcRevamp/UI/ButtonSafe");
            ButtonSafe = new tsorcUIHoverTextButton(buttonSafeTexture, "Access Safe");
            ButtonSafe.Left.Set(106, 0f);
            ButtonSafe.Top.Set(10, 0f);
            ButtonSafe.Width.Set(44, 0f);
            ButtonSafe.Height.Set(44, 0f);
            ButtonSafe.OnLeftClick += new MouseEvent(ButtonSafeClicked);
            BonfireUI.Append(ButtonSafe);

            Asset<Texture2D> buttonTravelTexture = ModContent.Request<Texture2D>("tsorcRevamp/UI/ButtonTravel");
            ButtonTravel = new tsorcUIHoverTextButton(buttonTravelTexture, "Travel");
            ButtonTravel.Left.Set(154, 0f);
            ButtonTravel.Top.Set(10, 0f);
            ButtonTravel.Width.Set(44, 0f);
            ButtonTravel.Height.Set(44, 0f);
            ButtonTravel.OnLeftClick += new MouseEvent(ButtonTravelClicked);
            BonfireUI.Append(ButtonTravel);

            Asset<Texture2D> buttonReinforceTexture = ModContent.Request<Texture2D>("tsorcRevamp/UI/ButtonReinforce");
            ButtonReinforce = new tsorcUIHoverTextButton(buttonReinforceTexture, "Reinforce Weapon");
            ButtonReinforce.Left.Set(202, 0f);
            ButtonReinforce.Top.Set(10, 0f);
            ButtonReinforce.Width.Set(44, 0f);
            ButtonReinforce.Height.Set(44, 0f);
            ButtonReinforce.OnLeftClick += new MouseEvent(ButtonReinforceClicked);
            BonfireUI.Append(ButtonReinforce);
            reinforceButtonAttached = true;

            Append(BonfireUI);

            // As a recap, ExampleUI is a UIState, meaning it covers the whole screen. We attach BonfireUI to ExampleUI some distance from the top left corner.
            // We then place ButtonSetSpawn, closeButton, and moneyDiplay onto BonfireUI so we can easily place these UIElements relative to BonfireUI.
            // Since BonfireUI will move, this proper organization will move ButtonSetSpawn, closeButton, and moneyDiplay properly when BonfireUI moves.
        }

        public override void Update(GameTime gameTime)
        {
            ButtonSetSpawn.HoverText = LangUtils.GetTextValue("UI.SpawnSetHoverText");
            ButtonPiggyBank.HoverText = LangUtils.GetTextValue("UI.AccessPiggyBank");
            ButtonSafe.HoverText = LangUtils.GetTextValue("UI.AccessSafe");
            ButtonTravel.HoverText = LangUtils.GetTextValue("UI.BonfireTravel");
            ButtonReinforce.HoverText = LangUtils.GetTextValue("UI.BonfireReinforce");

            bool reinforcementEnabled = WeaponReinforcement.Enabled;
            if (reinforcementEnabled && !reinforceButtonAttached)
            {
                BonfireUI.Append(ButtonReinforce);
                BonfireUI.Width.Set(256f, 0f);
                reinforceButtonAttached = true;
            }
            else if (!reinforcementEnabled && reinforceButtonAttached)
            {
                ButtonReinforce.Remove();
                BonfireUI.Width.Set(208f, 0f);
                reinforceButtonAttached = false;
            }

            base.Update(gameTime);
        }

        // This menu's buttons for stick navigation, in order. See GamepadMenus.
        internal void AddGamepadButtons(List<Rectangle> buttons)
        {
            foreach (UIElement button in BonfireUI.Children)
            {
                buttons.Add(button.GetDimensions().ToRectangle());
            }
        }

        private void ButtonReinforceClicked(UIMouseEvent evt, UIElement listeningElement)
        {
            WeaponReinforcementUIState.Toggle();
        }

        // Shortcut to the fullscreen map, where bonfire warping happens. The warp itself is gated in
        // tsorcRevampSystems.PostDrawFullscreenMap, so pressing the map key at a bonfire works the same.
        private void ButtonTravelClicked(UIMouseEvent evt, UIElement listeningElement)
        {
            Main.LocalPlayer.TryOpeningFullscreenMap();
        }

        private void ButtonSetSpawnClicked(UIMouseEvent evt, UIElement listeningElement)
        {
            Player player = Main.LocalPlayer;
            Terraria.Audio.SoundEngine.PlaySound(SoundID.MenuTick, player.Center);
            int spawnX = (int)((player.position.X + player.width / 2.0) / 16.0);
            int spawnY = (int)((player.position.Y + player.height) / 16.0);

            //Main.NewText("spawnX is " + spawnX + ", spawnY is " + spawnY);
            //Main.NewText("Player.SpawnX is " + player.SpawnX + ", Player.SpawnY is " + player.SpawnY);

            if (player.SpawnX != spawnX && player.SpawnY != spawnY)
            {
                player.ChangeSpawn(spawnX, spawnY);
                player.FindSpawn();
                if (Main.netMode != NetmodeID.Server)
                {
                    Main.NewText(LangUtils.GetTextValue("UI.SpawnSet"), 255, 240, 20);
                }
            }
            else
            {
                player.RemoveSpawn();
                if (Main.netMode != NetmodeID.Server)
                {
                    Main.NewText(LangUtils.GetTextValue("UI.SpawnRemoved"), 150, 140, 0);
                }
            }
        }

        private void ButtonPiggyBankClicked(UIMouseEvent evt, UIElement listeningElement)
        {
            Player player = Main.LocalPlayer;
            //Tile tile = Main.tile

            // A mouse player right-clicks the bank that appears. A controller can't point at it with this menu open.
            if (PlayerInput.UsingGamepadUI)
            {
                BonfireProjectiles.OpenDirectly(ModContent.ProjectileType<PiggyBankProjectile>(), player, new Vector2(player.position.X - 48, player.position.Y));
                return;
            }

            Terraria.Audio.SoundEngine.PlaySound(SoundID.Item59);

            bool anyBanks = false;
            foreach (Projectile projectile in Main.projectile)
            {
                if (projectile.active && projectile.type == ModContent.ProjectileType<PiggyBankProjectile>() && projectile.owner == player.whoAmI)
                {
                    //kill any active when the button is pressed again
                    anyBanks = true;
                    projectile.active = false;
                    player.chest = -1;
                    break;
                }
                /*if (projectile.active && projectile.type == ModContent.ProjectileType<Projectiles.Pets.SafeProjectile>() && projectile.owner == player.whoAmI) {
                    //kill safes when spawning a piggy bank
                    projectile.active = false;
                    player.chest = -1;
                }*/

            }
            if (!anyBanks)
            { //only spawn a safe if there is no existing safe
                //Main.playerInventory = true; //force open inventory
                Projectile.NewProjectile(new EntitySource_Misc("Bonfire"), new Vector2(player.position.X - 48, player.position.Y), Vector2.Zero, ModContent.ProjectileType<PiggyBankProjectile>(), 0, 0, player.whoAmI);
                Recipe.FindRecipes();
            }
        }
        private void ButtonSafeClicked(UIMouseEvent evt, UIElement listeningElement)
        {
            bool anySafes = false;
            Player player = Main.player[Main.myPlayer];

            if (PlayerInput.UsingGamepadUI)
            {
                BonfireProjectiles.OpenDirectly(ModContent.ProjectileType<SafeProjectile>(), player, new Vector2(player.position.X + 64, player.position.Y));
                return;
            }

            Terraria.Audio.SoundEngine.PlaySound(SoundID.MenuOpen, player.Center);

            foreach (Projectile projectile in Main.projectile)
            {
                if (projectile.active && projectile.type == ModContent.ProjectileType<SafeProjectile>() && projectile.owner == player.whoAmI)
                {
                    anySafes = true;
                    projectile.active = false;
                    player.chest = -1;
                    break;
                }
                /*if (projectile.active && projectile.type == ModContent.ProjectileType<Projectiles.Pets.PiggyBankProjectile>() && projectile.owner == player.whoAmI) {
                    projectile.active = false;
                    player.chest = -1;
                }*/
            }
            if (!anySafes)
            {
                //Main.playerInventory = true;
                Projectile.NewProjectile(new EntitySource_Misc("Bonfire"), new Vector2(player.position.X + 64, player.position.Y), Vector2.Zero, ModContent.ProjectileType<SafeProjectile>(), 0, 0, player.whoAmI);
                Recipe.FindRecipes();
            }
        }
    }
}