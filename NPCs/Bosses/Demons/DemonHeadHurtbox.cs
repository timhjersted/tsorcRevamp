using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Projectiles;

namespace tsorcRevamp.NPCs.Bosses.Demons
{
    // Independent incoming-hit surface; realLife forwards health and kill credit to the moving demon.
    // Intentional invisible texture sharing: the owner's articulated Head remains the only picture.
    internal sealed class DemonHeadHurtbox : ModNPC
    {
        public override string Texture => UsefulFunctions.RefactorableFilepath(typeof(InvisibleNothingProj));

        public override void SetStaticDefaults()
        {
            NPCID.Sets.NPCBestiaryDrawOffset.Add(Type, new NPCID.Sets.NPCBestiaryDrawModifiers { Hide = true });
        }

        public override void SetDefaults()
        {
            NPC.width = 2;
            NPC.height = 2;
            NPC.lifeMax = 1000;
            NPC.damage = 0;
            NPC.defense = 0;
            NPC.npcSlots = 0f;
            NPC.value = 0f;
            NPC.aiStyle = -1;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.knockBackResist = 0f;
            NPC.hide = true;
            NPC.ShowNameOnHover = false;
            NPC.dontCountMe = true;
            NPC.netAlways = true;
            NPC.HitSound = null;
            NPC.DeathSound = null;
        }

        internal DemonBase Owner
        {
            get
            {
                int index = (int)NPC.ai[0];
                if (index < 0 || index >= Main.maxNPCs)
                {
                    return null;
                }

                NPC parent = Main.npc[index];
                if (!parent.active || parent.type != (int)NPC.ai[1])
                {
                    return null;
                }

                return parent.ModNPC as DemonBase;
            }
        }

        public override void AI()
        {
            DemonBase owner = Owner;
            if (owner == null || owner.IsDying)
            {
                NPC.dontTakeDamage = true;
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    NPC.active = false;
                    NPC.netUpdate = true;
                }

                return;
            }

            NPC parent = owner.NPC;
            Rectangle bounds = owner.HeadHurtbox;
            NPC.position = bounds.TopLeft();
            NPC.width = Math.Max(1, bounds.Width);
            NPC.height = Math.Max(1, bounds.Height);
            NPC.velocity = Vector2.Zero;
            NPC.realLife = parent.whoAmI;
            NPC.lifeMax = parent.lifeMax;
            NPC.life = Math.Max(1, parent.life);
            NPC.defense = parent.defense;
            NPC.HitSound = parent.HitSound;
            NPC.dontTakeDamage = parent.dontTakeDamage || bounds.IsEmpty;
            NPC.immortal = parent.immortal;
            NPC.timeLeft = 750;
            owner.HeadHurtboxIndex = NPC.whoAmI;

            // Head-applied debuffs belong to the shared body. Clearing the proxy prevents duplicate damage-over-time ticks.
            for (int index = 0; index < NPC.buffType.Length; index++)
            {
                if (NPC.buffType[index] > 0 && NPC.buffTime[index] > 0)
                {
                    parent.AddBuff(NPC.buffType[index], NPC.buffTime[index]);
                    NPC.buffType[index] = 0;
                    NPC.buffTime[index] = 0;
                }
            }

            Array.Copy(parent.buffImmune, NPC.buffImmune, parent.buffImmune.Length);
        }

        public override bool? CanBeHitByProjectile(Projectile projectile)
        {
            DemonBase owner = Owner;
            if (owner == null || owner.IsDying || owner.NPC.dontTakeDamage)
            {
                return false;
            }

            int parent = owner.NPC.whoAmI;
            if (projectile.usesLocalNPCImmunity && projectile.localNPCImmunity[parent] != 0)
            {
                return false;
            }

            if (projectile.usesIDStaticNPCImmunity && Projectile.perIDStaticNPCImmunity[projectile.type][parent] > Main.GameUpdateCount)
            {
                return false;
            }

            if (!projectile.usesLocalNPCImmunity && !projectile.usesIDStaticNPCImmunity
                && projectile.owner >= 0 && projectile.owner < Main.maxPlayers && owner.NPC.immune[projectile.owner] > 0)
            {
                return false;
            }

            return owner.CanBeHitByProjectile(projectile);
        }

        public override bool? CanBeHitByItem(Player player, Item item)
        {
            DemonBase owner = Owner;
            if (owner == null || owner.IsDying || owner.NPC.dontTakeDamage || owner.NPC.immune[player.whoAmI] > 0)
            {
                return false;
            }

            return owner.CanBeHitByItem(player, item);
        }

        public override void OnHitByProjectile(Projectile projectile, NPC.HitInfo hit, int damageDone)
        {
            DemonBase owner = Owner;
            if (owner == null)
            {
                return;
            }

            int parent = owner.NPC.whoAmI;
            if (projectile.usesLocalNPCImmunity)
            {
                projectile.localNPCImmunity[parent] = projectile.localNPCImmunity[NPC.whoAmI];
            }

            if (projectile.usesIDStaticNPCImmunity)
            {
                Projectile.perIDStaticNPCImmunity[projectile.type][parent] = Projectile.perIDStaticNPCImmunity[projectile.type][NPC.whoAmI];
            }

            if (projectile.owner >= 0 && projectile.owner < Main.maxPlayers)
            {
                owner.NPC.immune[projectile.owner] = Math.Max(owner.NPC.immune[projectile.owner], NPC.immune[projectile.owner]);
            }

            owner.OnHitByProjectile(projectile, hit, damageDone);
        }

        public override void OnHitByItem(Player player, Item item, NPC.HitInfo hit, int damageDone)
        {
            DemonBase owner = Owner;
            if (owner != null)
            {
                owner.NPC.immune[player.whoAmI] = Math.Max(owner.NPC.immune[player.whoAmI], NPC.immune[player.whoAmI]);
                owner.OnHitByItem(player, item, hit, damageDone);
            }
        }

        public override bool CheckDead()
        {
            NPC.life = 1;
            return false;
        }

        public override bool CheckActive()
        {
            return false;
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot)
        {
            return false;
        }

        public override bool? DrawHealthBar(byte position, ref float scale, ref Vector2 center)
        {
            return false;
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPosition, Color drawColor)
        {
            return false;
        }
    }
}
