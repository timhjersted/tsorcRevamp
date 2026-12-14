using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using Terraria.ModLoader.IO;
using tsorcRevamp.Content.Items.Armor.Ranged;
using tsorcRevamp.Buffs.Debuffs;
using tsorcRevamp.Content.Items.Armor.Ranged.KrakenSet;
using tsorcRevamp.Content.Items.Weapons.Melee.Flails.HeavensTear;
using tsorcRevamp.Content.Projectiles.Ranged;
using tsorcRevamp.Systems;
using tsorcRevamp.Utilities;
using MiakodaCrescent = tsorcRevamp.Content.Projectiles.Pets.MiakodaCrescent;
using MiakodaNew = tsorcRevamp.Content.Projectiles.Pets.MiakodaNew;

namespace tsorcRevamp.Content.Projectiles
{
    class tsorcGlobalProjectile : GlobalProjectile
    {
        // Moon Lord, Expert hits before defense
        private const int PhantasmalDeathrayExpertDamage = 380;
        private const int PhantasmalBoltExpertDamage = 224;
        private const int PhantasmalSphereExpertDamage = 300;
        private const int PhantasmalEyeExpertDamage = 240;

        /*
        public override bool InstancePerEntity => true;
        public float UniqueIdentifier = -1;

        public override void SendExtraAI(Projectile projectile, BitWriter bitWriter, BinaryWriter binaryWriter)
        {
            binaryWriter.Write(UniqueIdentifier);
            base.SendExtraAI(projectile, bitWriter, binaryWriter);
        }
        public override void ReceiveExtraAI(Projectile projectile, BitReader bitReader, BinaryReader binaryReader)
        {
            UniqueIdentifier = binaryReader.ReadSingle();
            base.ReceiveExtraAI(projectile, bitReader, binaryReader);
        }
        public override void SetDefaults(Projectile projectile)
        {
            if(Main.netMode != NetmodeID.MultiplayerClient)
            {
                UniqueIdentifier = UsefulFunctions.CreateUniqueIdentifier();
            }
            base.SetDefaults(projectile);
        }

        public override void OnSpawn(Projectile projectile, IEntitySource source)
        {
            if (projectile.ModProjectile is DynamicTrail) {
                if (source is EntitySource_Parent { Entity: Projectile } projParent)
                {
                    projectile.ai[1] = ((Projectile)projParent.Entity).GetGlobalProjectile<tsorcGlobalProjectile>().UniqueIdentifier;
                    projectile.netUpdate = true;
                }
                else if (source is EntitySource_Parent { Entity: NPC } NPCparent)
                {
                    projectile.ai[1] = NPCparent.Entity.whoAmI;
                    projectile.netUpdate = true;
                }
            }

            base.OnSpawn(projectile, source);
        }*/
        public override bool InstancePerEntity => true;
        public bool AppliedConqueror = false;
        public bool ModdedFlail = false;
        public bool Initialized;
        public bool IsReflectedRiposte = false;
        public int ReflectedDamage = 0;

        public int WeaponStaminaSourceItemType = -1;
        public bool WeaponStaminaSourceIsSummon;

        /// <summary>True once this projectile has landed at least one hit. Exists to tell apart two very
        /// different things that both spawn a projectile from another projectile: a vanilla "held gun"
        /// weapon's cosmetic barrel projectile spawning its actual damage bolt (the barrel never hits
        /// anything itself - Laser Machinegun, Space Gun, Chain Gun and friends all work this way, and it
        /// is the weapon's ordinary, first-class shot) versus a hit-triggered proc like Chlorophyte Arrow
        /// splitting into homing children AFTER it has already struck something. Set in OnHitNPC.</summary>
        public bool HasHitAnNpc;

        /// <summary>True when this projectile's IEntitySource was another projectile that had ALREADY
        /// landed a hit (see HasHitAnNpc) by the time it spawned this one - i.e. this is a split, chain,
        /// or on-hit proc (Chlorophyte Arrow's homing splits, for example), not the player's own weapon
        /// activation. A vanilla held-gun weapon's cosmetic barrel spawning its damage bolt does NOT set
        /// this, because the barrel itself never registers a hit - only a genuinely POST-HIT spawn does.
        /// Used by Systems/Regain to refuse credit to these: crediting them lets a single shot's delayed,
        /// self-spawned children land Regain hits seconds later and well outside any per-activation timing
        /// gate, since there genuinely is no "one swing" for a gate to bound.</summary>
        public bool SpawnedByProjectile;

        // Enemy attack attribution. Hostile projectiles generally use owner = 255, so owner cannot identify the
        // firing NPC when a player blocks a shot. Carry the source explicitly and inherit it through child shots.
        public int SourceNPCIndex = -1;
        public int SourceNPCType = -1;
        // Keep ownership after a boss dies or its NPC slot is reused. Bit 3 travels with every child shot.
        internal bool BossSource;
        public AttackDefenseTraits DefenseTraits;

        // MP hit-kill sync. A server-owned hostile projectile that kills itself on hitting a player (Kill(), timeLeft = 2,
        // penetrate hitting 0) only dies on the victim's machine: vanilla broadcasts a kill only from the owner. The victim
        // notes the hit tick here; if the projectile dies within HitKillWindowTicks, OnKill asks the server to kill it too.
        // Projectiles that pierce players never die in that window, so they keep flying everywhere, as designed.
        const uint HitKillWindowTicks = 5;
        bool hitLocalPlayer;
        uint localHitTick;

        // Per-projectile poise-damage lever, mirrors tsorcInstancedGlobalItem.WeaponPoiseMultiplier for melee weapons.
        // Multiplies the knockback-derived poise damage THIS projectile deals (see project_poise_stagger_system). Does
        // NOT affect the projectile's actual knockback/flinch — only the stagger meter. Set it from the ModProjectile's
        // own OnSpawn/AI, e.g. `Projectile.GetGlobalProjectile<tsorcGlobalProjectile>().ProjectilePoiseMultiplier = 1.5f;`.
        // Default 1f = no change.
        public float ProjectilePoiseMultiplier = 1f;

        public static void SetDefenseTraits(int projectileIndex, AttackDefenseTraits traits)
        {
            if (traits == AttackDefenseTraits.None || projectileIndex < 0 || projectileIndex >= Main.maxProjectiles)
            {
                return;
            }

            Projectile projectile = Main.projectile[projectileIndex];
            projectile.GetGlobalProjectile<tsorcGlobalProjectile>().DefenseTraits |= traits;
            projectile.netUpdate = true;
        }

        /// <summary>
        /// Treats a raised shield like a real collision for ordinary single-impact hostile projectiles. Persistent
        /// beams, fields, and deliberately piercing attacks are left alone; projectile-local Kill/PreKill effects
        /// provide the weapon-specific impact visuals.
        /// </summary>
        public static bool TryBreakOnShieldImpact(Projectile projectile)
        {
            if (projectile == null || !projectile.active || !projectile.hostile || projectile.penetrate != 1)
            {
                return false;
            }

            projectile.Kill();
            return true;
        }

        public bool TryGetSourceNPC(out NPC sourceNPC)
        {
            sourceNPC = null;
            if (SourceNPCIndex < 0 || SourceNPCIndex >= Main.maxNPCs)
            {
                return false;
            }

            NPC candidate = Main.npc[SourceNPCIndex];
            if (!candidate.active || candidate.type != SourceNPCType)
            {
                return false;
            }

            sourceNPC = candidate;
            return true;
        }

        public override void SendExtraAI(Projectile projectile, BitWriter bitWriter, BinaryWriter binaryWriter)
        {
            byte metadataFlags = 0;
            if (SourceNPCIndex >= 0)
            {
                metadataFlags |= 1;
            }
            if (DefenseTraits != AttackDefenseTraits.None)
            {
                metadataFlags |= 2;
            }

            if (IsReflectedRiposte)
            {
                metadataFlags |= 4;
            }

            if (BossSource)
            {
                metadataFlags |= 8;
            }

            binaryWriter.Write(metadataFlags);
            if ((metadataFlags & 1) != 0)
            {
                binaryWriter.Write((short)SourceNPCIndex);
                binaryWriter.Write(SourceNPCType);
            }
            if ((metadataFlags & 2) != 0)
            {
                binaryWriter.Write((ushort)DefenseTraits);
            }
            if ((metadataFlags & 4) != 0)
            {
                binaryWriter.Write((short)ReflectedDamage);
            }
        }

        public override void ReceiveExtraAI(Projectile projectile, BitReader bitReader, BinaryReader binaryReader)
        {
            byte metadataFlags = binaryReader.ReadByte();
            BossSource = (metadataFlags & 8) != 0;
            if ((metadataFlags & 1) != 0)
            {
                SourceNPCIndex = binaryReader.ReadInt16();
                SourceNPCType = binaryReader.ReadInt32();
            }
            else
            {
                SourceNPCIndex = -1;
                SourceNPCType = -1;
            }

            DefenseTraits = (metadataFlags & 2) != 0
                ? (AttackDefenseTraits)binaryReader.ReadUInt16()
                : AttackDefenseTraits.None;

            if ((metadataFlags & 4) != 0)
            {
                IsReflectedRiposte = true;
                ReflectedDamage = binaryReader.ReadInt16();
                projectile.friendly = false;
                projectile.hostile = true;
                projectile.damage = ReflectedDamage;
                projectile.penetrate = 1;
                projectile.maxPenetrate = 1;
            }
            else
            {
                IsReflectedRiposte = false;
                ReflectedDamage = 0;
            }
        }

        public override void SetDefaults(Projectile entity)
        {
            if (entity.IsMinionOrSentryRelated || ProjectileID.Sets.LightPet[entity.type] || Main.projPet[entity.type])
            {
                ProjectileID.Sets.ForcePlateDetection[entity.type] = false;
            }
            if (tsorcRevamp.WhipRanges.ContainsKey(entity.type))
            {
                entity.WhipSettings.RangeMultiplier = tsorcRevamp.WhipRanges[entity.type];
            }
        }
        public override void OnSpawn(Projectile projectile, IEntitySource source)
        {

            // Attribute enemy shots at their common spawn seam instead of configuring every enemy separately.
            // EntitySource_Parent is what NPC.GetSource_FromThis/GetSource_FromAI produce.
            if (source is EntitySource_Parent { Entity: NPC sourceNPC })
            {
                SourceNPCIndex = sourceNPC.whoAmI;
                SourceNPCType = sourceNPC.type;
                BossSource = ProgressionScaling.IsBossSource(sourceNPC);

                // A puppet's guard-pressure finisher (PuppetNPC.EnterPhase) makes everything it fires unblockable:
                // melee hitboxes, throws and spells alike, with no per-enemy code. Children inherit it below.
                // Limited to puppets: the old-AI knights tag only their finisher spear themselves.
                bool puppetFinisher = sourceNPC.ModNPC is NPCs.Invaders.PuppetNPC
                    && sourceNPC.GetGlobalNPC<NPCs.tsorcRevampGlobalNPC>().ActiveAttackBypassesShield;
                if (puppetFinisher && !projectile.friendly)
                {
                    DefenseTraits |= AttackDefenseTraits.BypassesActiveShield;
                }
            }

            // Attribute projectile and child-projectile damage to the item activation that produced it.
            if (source is EntitySource_ItemUse_WithAmmo withAmmo && withAmmo.Item != null && !withAmmo.Item.IsAir)
            {
                WeaponStaminaSourceItemType = withAmmo.Item.type;
                WeaponStaminaSourceIsSummon = withAmmo.Item.DamageType == DamageClass.Summon;
            }
            else if (source is EntitySource_ItemUse itemUse && itemUse.Item != null && !itemUse.Item.IsAir)
            {
                WeaponStaminaSourceItemType = itemUse.Item.type;
                WeaponStaminaSourceIsSummon = itemUse.Item.DamageType == DamageClass.Summon;
            }
            else if (source is EntitySource_Parent { Entity: Projectile parent }
                && parent.TryGetGlobalProjectile(out tsorcGlobalProjectile parentData))
            {
                WeaponStaminaSourceItemType = parentData.WeaponStaminaSourceItemType;
                WeaponStaminaSourceIsSummon = parentData.WeaponStaminaSourceIsSummon;
                SourceNPCIndex = parentData.SourceNPCIndex;
                SourceNPCType = parentData.SourceNPCType;
                BossSource = parentData.BossSource;
                DefenseTraits = parentData.DefenseTraits;

                // Only a parent that has ALREADY hit something counts as a proc/split (Chlorophyte Arrow).
                // A vanilla held-gun's cosmetic barrel projectile spawning its own damage bolt never hits
                // anything itself, so it fails this check and the bolt is correctly treated as the
                // weapon's ordinary shot - see HasHitAnNpc's doc comment for why this distinction matters.
                SpawnedByProjectile = parentData.HasHitAnNpc;
            }
            // Some legacy projectiles change their type during PreKill. Their children still spawn normally,
            // but the retired parent no longer has a valid per-entity GlobalProjectile instance to inherit.

            WeaponStaminaSourceIsSummon |= projectile.minion
                || projectile.sentry
                || projectile.DamageType == DamageClass.Summon;
            /*projectilesource experiments
             * if (projectile.type == ModContent.ProjectileType<Projectiles.Spears.FetidExhaust>())
            {
                projectileSource_ItemUse_WithAmmo itemSource = source as projectileSource_ItemUse_WithAmmo;

                if (itemSource != null && itemSource.Item.type == ModContent.ItemType<Items.Weapons.Melee.Spears.FetidExhaust>())
                {
                    Main.NewText("a");
                }
            }*/
            Player player = Main.player[projectile.owner];
            if (projectile.friendly)
            {
                if (projectile.type == ProjectileID.CrystalDart)
                {
                    projectile.damage = 1 + player.GetWeaponDamage(player.HeldItem);
                }
            }
            if (projectile.type == ProjectileID.Fireball && NPC.AnyNPCs(NPCID.Golem))
            {
                int extraUpdates = 2;
                projectile.extraUpdates = extraUpdates;
                projectile.timeLeft = 600 * (1 + extraUpdates);
                projectile.scale = 2f;
            }
            if (projectile.type == ProjectileID.DD2ExplosiveTrapT1Explosion && projectile.ai[0] == 1)
            {
                projectile.ArmorPenetration = 10;
                projectile.ai[0] = 0;
            }
            if (projectile.type == ProjectileID.Skull && projectile.ai[0] == 1)
            {
                projectile.velocity = (projectile.position - player.Center) / 5;
                projectile.DamageType = DamageClass.MagicSummonHybrid;
                projectile.ai[0] = 0;
            }
            if (projectile.type == ProjectileID.Muramasa && projectile.ai[0] == 1)
            {
                projectile.CritChance = (int)player.GetTotalCritChance(DamageClass.Melee) + player.HeldItem.crit;
                projectile.ai[0] = 0;
            }
            if (projectile.type == ProjectileID.Flamelash && projectile.ai[0] == 1)
            {
                projectile.DamageType = DamageClass.SummonMeleeSpeed;
                player.GetModPlayer<tsorcRevampPlayer>().DragoonLashFireBreathTimer = 0;
                projectile.ai[0] = 0;
            }
            if (projectile.type == ProjectileID.RainbowRodBullet && projectile.ai[0] == 1)
            {
                projectile.DamageType = DamageClass.SummonMeleeSpeed;
                player.GetModPlayer<tsorcRevampPlayer>().SupremeDragoonLashFireBreathTimer = 0;
                projectile.ai[0] = 0;
            }
            if (projectile.type == ProjectileID.ScytheWhipProj && projectile.ai[0] == 1)
            {
                projectile.localNPCImmunity[(int)projectile.ai[1]] = -1;
                projectile.ai[0] = 0;
                projectile.ai[1] = 0;
            }
            if (projectile.type == ProjectileID.HoundiusShootiusFireball)
            {
                projectile.penetrate = 2;
                projectile.usesLocalNPCImmunity = true;
                projectile.localNPCHitCooldown = -1;
            }
            if (projectile.type == ProjectileID.CoolWhipProj && projectile.ai[0] == 1)
            {
                projectile.ai[0] = 0;
                projectile.ArmorPenetration = 30;
            }
        }
        /// <summary>
        /// Stamped into ai[2] by an enemy that fires a vanilla projectile which is `friendly` by default.
        ///
        /// `hostile`/`friendly`/`tileCollide` are NOT part of the projectile sync packet, so flipping them after
        /// NewProjectile only ever reaches the machine that spawned it — every remote client rebuilds the
        /// projectile from vanilla's own defaults and gets a harmless friendly one back. ai[2] IS synced, so a
        /// marker there lets every peer re-derive the flags identically in PreAI below.
        /// </summary>
        public const float HostileVanillaMarker = 74211f;

        public override bool PreAI(Projectile projectile)
        {
            // Re-derived every tick rather than on spawn: a client creates the projectile from the packet, so
            // this is the only place the flags can be corrected on that machine.
            if (projectile.ai[2] == HostileVanillaMarker)
            {
                projectile.hostile = true;
                projectile.friendly = false;
                projectile.tileCollide = false;
            }

            if (IsReflectedRiposte)
            {
                projectile.hostile = true;
                projectile.friendly = false;
                projectile.damage = ReflectedDamage;
            }

            if (projectile.owner < Main.maxPlayers && Main.player[projectile.owner].active)
            {
                Player player = Main.player[projectile.owner];
                tsorcRevampPlayer modPlayer = player.GetModPlayer<tsorcRevampPlayer>();
                
                if (projectile.type == ProjectileID.Flames)
                {
                    if (projectile.ai[0] == 1)
                    {
                        projectile.DamageType = DamageClass.Melee;
                        projectile.ai[0] = 0;
                    }
                }
                
                if (projectile.type == ProjectileID.PurificationPowder)
                {
                    projectile.usesIDStaticNPCImmunity = true;
                    projectile.idStaticNPCHitCooldown = 8;
                }
                if (projectile.type == ProjectileID.RainbowCrystalExplosion)
                {
                    projectile.usesLocalNPCImmunity = true;
                    projectile.localNPCHitCooldown = 60;
                }

                if (projectile.type == ProjectileID.UnholyArrow || projectile.type == ProjectileID.JestersArrow)
                {
                    projectile.usesLocalNPCImmunity = true;
                    projectile.localNPCHitCooldown = 60;
                }

                if (projectile.type == ProjectileID.Bee)
                {
                    projectile.usesIDStaticNPCImmunity = true;
                    projectile.idStaticNPCHitCooldown = 15;
                }

                if (projectile.type == ProjectileID.GiantBee)
                {
                    projectile.usesIDStaticNPCImmunity = true;
                    projectile.idStaticNPCHitCooldown = 15;
                }

                if (modPlayer.WaspPower & projectile.type == ProjectileID.HornetStinger)
                {
                    projectile.penetrate = 6;
                    projectile.usesLocalNPCImmunity = true;
                    projectile.localNPCHitCooldown = 20;
                    projectile.extraUpdates = 5;
                }

                else if (!modPlayer.WaspPower & projectile.type == ProjectileID.HornetStinger)
                {
                    projectile.penetrate = 1;
                    projectile.usesLocalNPCImmunity = true;
                    projectile.localNPCHitCooldown = 20;
                }

                if (projectile.type == ProjectileID.BloodArrow)
                {
                    projectile.tileCollide = false;
                    projectile.ai[2]++;
                    if (projectile.ai[2] > 180)
                    {
                        projectile.Kill();
                    }
                }

                if (projectile.type == ProjectileID.Skull)
                {
                    projectile.tileCollide = false;
                }

                if (projectile.type == ProjectileID.MagicMissile)
                {
                    projectile.tileCollide = false;
                }

                if (tsorcRevampWorld.SuperHardMode)
                {

                    if (projectile.type == ProjectileID.GoldenShowerHostile)
                    {
                        projectile.tileCollide = false;
                    }

                    if (projectile.type == ProjectileID.FrostBlastHostile)
                    {
                        projectile.tileCollide = false;
                    }

                    if (projectile.type == ProjectileID.DemonSickle)
                    {
                        projectile.tileCollide = false;
                    }
                }


                if (projectile.type == ProjectileID.FrostBlastFriendly)
                {
                    projectile.penetrate = 6;
                    projectile.usesIDStaticNPCImmunity = false;
                    projectile.localNPCHitCooldown = -1;
                    projectile.usesLocalNPCImmunity = true;
                    projectile.extraUpdates = 3;
                }

                if (projectile.owner == Main.myPlayer && !projectile.hostile && modPlayer.MiakodaCrescentBoost && !(projectile.type == (int)ModContent.ProjectileType<MiakodaCrescent>() || projectile.type == (int)ModContent.ProjectileType<ShulletBellDark>() || projectile.type == (int)ModContent.ProjectileType<ShulletBellLight>() || projectile.type == (int)ModContent.ProjectileType<Bloodsign>()))
                {
                    if (Main.rand.NextBool(2))
                    {
                        Dust dust = Dust.NewDustDirect(projectile.position, projectile.width, projectile.height, 164, projectile.velocity.X * 0f, projectile.velocity.Y * 0f, 30, default(Color), 1f);
                        dust.noGravity = false;
                    }
                }

                if (projectile.owner == Main.myPlayer && !projectile.hostile && modPlayer.MiakodaNewBoost && !(projectile.type == (int)ModContent.ProjectileType<MiakodaNew>() || projectile.type == (int)ModContent.ProjectileType<ShulletBellDark>() || projectile.type == (int)ModContent.ProjectileType<ShulletBellLight>() || projectile.type == (int)ModContent.ProjectileType<Bloodsign>()))
                {
                    if (Main.rand.NextBool(2))
                    {
                        Dust dust = Dust.NewDustDirect(projectile.position, projectile.width, projectile.height, 57, projectile.velocity.X * 0f, projectile.velocity.Y * 0f, 130, default(Color), 1f);
                        dust.noGravity = true;
                    }
                }
                if (projectile.owner == Main.myPlayer && !projectile.hostile && projectile.DamageType == DamageClass.Melee)
                {
                    if (modPlayer.MagicWeapon)
                    {
                        Lighting.AddLight(projectile.position, 0.3f, 0.3f, 0.45f);
                        for (int i = 0; i < 4; i++)
                        {
                            Dust dust = Dust.NewDustDirect(projectile.position, projectile.width, projectile.height, 68, projectile.velocity.X * 0.2f, projectile.velocity.Y * 0.2f, 30, default(Color), .9f);
                            dust.noGravity = true;
                        }
                        {
                            Dust dust = Dust.NewDustDirect(projectile.position, projectile.width, projectile.height, 15, projectile.velocity.X * 0.2f, projectile.velocity.Y * 0.2f, 30, default(Color), .9f);
                            dust.noGravity = true;
                        }
                    }

                    if (modPlayer.GreatMagicWeapon)
                    {
                        Lighting.AddLight(projectile.position, 0.3f, 0.3f, 0.55f);
                        for (int i = 0; i < 4; i++)
                        {
                            Dust dust = Dust.NewDustDirect(projectile.position, projectile.width, projectile.height, 172, projectile.velocity.X * 0.2f, projectile.velocity.Y * 0.2f, 30, default(Color), .9f);
                            dust.noGravity = true;
                        }
                        {
                            Dust dust = Dust.NewDustDirect(projectile.position, projectile.width, projectile.height, 68, projectile.velocity.X * 0.2f, projectile.velocity.Y * 0.2f, 30, default(Color), .9f);
                            dust.noGravity = true;
                        }
                        {
                            Dust dust = Dust.NewDustDirect(projectile.position, projectile.width, projectile.height, 172, player.velocity.X * .2f, player.velocity.Y * 0.2f, 30, default(Color), 1.3f);
                            dust.noGravity = true;
                        }
                    }

                    if (modPlayer.CrystalMagicWeapon)
                    {
                        Lighting.AddLight(projectile.position, 0.3f, 0.3f, 0.55f);
                        for (int i = 0; i < 2; i++)
                        {
                            Dust dust = Dust.NewDustDirect(projectile.position, projectile.width, projectile.height, 221, projectile.velocity.X * 0.2f, projectile.velocity.Y * 0.2f, 30, default(Color), .9f);
                            dust.noGravity = true;
                        }
                        {
                            Dust dust = Dust.NewDustDirect(projectile.position, projectile.width, projectile.height, 68, projectile.velocity.X * 0.2f, projectile.velocity.Y * 0.2f, 30, default(Color), .9f);
                            dust.noGravity = true;
                        }
                        {
                            Dust dust = Dust.NewDustDirect(projectile.position, projectile.width, projectile.height, 172, player.velocity.X * .2f, player.velocity.Y * 0.2f, 30, default(Color), 1.3f);
                            dust.noGravity = true;
                        }
                    }
                }

                if (projectile.owner == Main.myPlayer && (projectile.aiStyle == ProjAIStyleID.Flail || projectile.aiStyle == ProjAIStyleID.Yoyo || projectile.GetGlobalProjectile<tsorcGlobalProjectile>().ModdedFlail
                    ) && player.GetModPlayer<tsorcRevampStaminaPlayer>().staminaResourceCurrent < 1)
                {
                    //projectile.Kill();

                    if (projectile.aiStyle == ProjAIStyleID.Yoyo)
                    {
                        projectile.ai[0] = -1; //return yoyo smoothly, dont just kill it. This took me ages to find :( (doesn't work)
                    }
                    else if (projectile.aiStyle == ProjAIStyleID.Flail || projectile.GetGlobalProjectile<tsorcGlobalProjectile>().ModdedFlail)
                    {
                        projectile.ai[1] = 1; //return flail smoothly, dont just kill it (doesn't work)
                    }
                    else projectile.Kill();
                }

                #region Attempt at allowing you to stack Lethal Tempo by grazing enemy projectiles with a melee weapon, rarely works
                /*for (int i = 0; i < Main.maxProjectiles; i++)
                {
                    Projectile other = Main.projectile[i];

                    if ((projectile.DamageType == DamageClass.Melee || projectile.DamageType == DamageClass.MeleeNoSpeed) && modPlayer.BearerOfTheCurse && projectile.Hitbox.Intersects(other.Hitbox) &&
                        i != projectile.whoAmI && other.active && !other.friendly && other.hostile && other.damage > 0 && UsefulFunctions.IsProjectileSafeToFuckWith(i) && other.type != ModContent.ProjectileType<Nothing>() && other.type != ModContent.ProjectileType<Slash>() && !AppliedLethalTempo)
                    {
                        if (modPlayer.BotCLethalTempoStacks < modPlayer.BotCLethalTempoMaxStacks - 1)
                        {
                            SoundEngine.PlaySound(new SoundStyle("tsorcRevamp/Sounds/Runeterra/Melee/LethalTempoStack") with { Volume = ModContent.GetInstance<tsorcRevampConfig>().BotCMechanicsVolume * 0.4f }, player.Center);
                        }
                        else if (modPlayer.BotCLethalTempoStacks == modPlayer.BotCLethalTempoMaxStacks - 1)
                        {
                            SoundEngine.PlaySound(new SoundStyle("tsorcRevamp/Sounds/Runeterra/Melee/LethalTempoFullyStacked") with { Volume = ModContent.GetInstance<tsorcRevampConfig>().BotCMechanicsVolume * 2f }, player.Center);
                        }
                        player.AddBuff(ModContent.BuffType<LethalTempo>(), player.GetModPlayer<tsorcRevampPlayer>().BotCLethalTempoDuration * 60);
                        AppliedLethalTempo = true;
                        other.GetGlobalProjectile<tsorcGlobalProjectile>().AppliedLethalTempo = true;
                    }
                }*/
                #endregion

            }
            if (projectile.type == ProjectileID.PhantasmalDeathray) //die
            {
                projectile.damage = ExpertDamage.Projectile(PhantasmalDeathrayExpertDamage);
            }
            if (projectile.type == ProjectileID.PhantasmalBolt) //the double shot
            {
                projectile.damage = ExpertDamage.Projectile(PhantasmalBoltExpertDamage);
            }
            if (projectile.type == ProjectileID.PhantasmalSphere) //the big circly eyes that go after you
            {
                projectile.damage = ExpertDamage.Projectile(PhantasmalSphereExpertDamage);
            }
            if (projectile.type == ProjectileID.PhantasmalEye) //the things that home in towards you and explode
            {
                projectile.damage = ExpertDamage.Projectile(PhantasmalEyeExpertDamage);
            }

            if (projectile.type == ProjectileID.PinkLaser && SourceNPCType == NPCID.Probe
                && SourceNPCIndex >= 0 && SourceNPCIndex < Main.maxNPCs)
            {
                NPC probe = Main.npc[SourceNPCIndex];
                if (probe.active && probe.type == NPCID.Probe)
                {
                    NPCs.Bosses.TheDestroyer.TheDestroyer probeState = probe.GetGlobalNPC<NPCs.Bosses.TheDestroyer.TheDestroyer>();
                    if (probeState.IsRevampProbe || probeState.IsLegacyProbe)
                    {
                        if (Main.netMode != NetmodeID.MultiplayerClient)
                        {
                            if (probeState.IsRevampProbe)
                            {
                                Projectile.NewProjectile(projectile.GetSource_FromThis(), probe.Center, projectile.velocity,
                                    ModContent.ProjectileType<Projectiles.Enemy.DestroyerHullLaser>(),
                                    ExpertDamage.Projectile(NPCs.Bosses.TheDestroyer.TheDestroyer.LaserDamage),
                                    0f, Main.myPlayer, 60f, SourceNPCIndex, -1f);
                            }
                            else
                            {
                                Projectile.NewProjectile(projectile.GetSource_FromThis(), probe.Center, projectile.velocity,
                                    ModContent.ProjectileType<Projectiles.Enemy.EnemyLingeringLaser>(), 40, 0f, Main.myPlayer, -2f, SourceNPCIndex);
                            }
                        }

                        projectile.Kill();
                        return false;
                    }
                }
            }


            if (projectile.type == ProjectileID.DD2SquireSonicBoom && projectile.ai[2] != 0)
            {
                projectile.rotation = projectile.velocity.ToRotation() + MathHelper.PiOver2;
                for (int i = 0; i < 5; i++)
                {
                    Dust dust = Dust.NewDustDirect(projectile.position, projectile.width, projectile.height, 156, 0, 0, 0, default(Color), 1f);
                    dust.noGravity = true;
                }
            }


            return true;
        }

        public override void PostAI(Projectile projectile)
        {
            if (IsReflectedRiposte)
            {
                projectile.friendly = false;
                projectile.hostile = true;
                projectile.damage = ReflectedDamage;
            }


        }
        public const int TrimarangFrostburnChance = 2; // NextBool(2) = 1 in 2
        public const int TrimarangFrostburnSeconds = 3;

        public override void OnHitNPC(Projectile projectile, NPC target, NPC.HitInfo hit, int damageDone)
        {
            // Marks this projectile as having actually landed a hit - see HasHitAnNpc's doc comment.
            // Must be set before anything below can early-return, so it is first.
            HasHitAnNpc = true;

            // Trimarang is crafted from the Ice Boomerang but lost its Frostburn; same proc as the Ice Boomerang's (113):
            // 50% chance, 3 seconds.
            if (projectile.type == ProjectileID.Trimarang && Main.rand.NextBool(TrimarangFrostburnChance))
            {
                target.AddBuff(BuffID.Frostburn, TrimarangFrostburnSeconds * 60);
            }

            Player player = Main.player[projectile.owner];
            tsorcRevampPlayer modPlayer = player.GetModPlayer<tsorcRevampPlayer>();

            if (projectile.owner == Main.myPlayer
                && projectile.friendly
                && !projectile.hostile
                && modPlayer.UsesWeaponStamina)
            {
                tsorcRevampStaminaPlayer staminaPlayer = player.GetModPlayer<tsorcRevampStaminaPlayer>();
                // Minion damage must NOT feed the summoning staff's measured damage-per-use. The output EMA
                // banks everything a weapon deals between activations, and a minion keeps dealing damage for
                // as long as it's alive — so a staff summoned once and left running would record minutes of
                // minion output as the cost of a single cast, pinning it at the relativePower clamp forever.
                // Excluding it lets the staff fall back to its own damage value, so a summon is priced like
                // the single deliberate action it is. Minions still pay their own way just below.
                // Friendly-puppet (Soul Mimic) projectiles are excluded for the same reason as minions:
                // they are not the player's own output, and the puppet's damage derives from this EMA.
                bool fromFriendlyPuppet = projectile.GetGlobalProjectile<NPCs.FriendlyPuppets.MirrorPuppetProjectile>().FromMirrorPuppet;

                if (WeaponStaminaSourceItemType > 0 && !WeaponStaminaSourceIsSummon && !fromFriendlyPuppet)
                {
                    staminaPlayer.RecordWeaponOutputDamage(WeaponStaminaSourceItemType, damageDone);
                }

                // Step flail stamina drain up to 0.4/frame for 0.5s when a flail (or Heaven's Tear's rain) lands a hit.
                bool isFlailHit = projectile.aiStyle == ProjAIStyleID.Flail
                    || projectile.type == ProjectileID.Anchor
                    || ModdedFlail
                    || (projectile.type == ProjectileID.RainFriendly
                        && player.ownedProjectileCounts[ModContent.ProjectileType<HeavensTearBall>()] > 0);

                if (isFlailHit && !fromFriendlyPuppet)
                {
                    staminaPlayer.flailActiveHitTimer = tsorcRevampStaminaPlayer.FlailActiveHitWindowTicks;
                }
                // DISABLED: minions no longer drain stamina. A minion is "cast once, damage forever", so a
                // per-damage drain is an uncontrollable tax — it scales with how long a fight runs and how many
                // minions are out, neither of which the player is actively choosing moment to moment. The
                // summoner's stamina cost now lives entirely on the inputs they control: the staff cast and
                // whip swings. Re-enable by uncommenting if minions should nibble stamina again.
                //if (WeaponStaminaSourceIsSummon)
                //{
                //    staminaPlayer.SpendStaminaForSummonDamage(damageDone);
                //}
            }

            if (projectile.owner == Main.myPlayer && !projectile.hostile && modPlayer.MiakodaCrescentBoost && projectile.type != (int)ModContent.ProjectileType<MiakodaCrescent>())
            {
                target.AddBuff(ModContent.BuffType<Buffs.CrescentMoonlight>(), 3 * 60); // Adds the ExampleJavelin debuff for a very small DoT
            }

            if (projectile.owner == Main.myPlayer && !projectile.hostile && modPlayer.MiakodaNewBoost && projectile.type != (int)ModContent.ProjectileType<MiakodaNew>())
            {
                target.AddBuff(BuffID.Midas, 5 * 60);
            }

            if (projectile.owner == Main.myPlayer && (modPlayer.MagicWeapon || modPlayer.GreatMagicWeapon) && projectile.DamageType == DamageClass.Melee)
            {
                Terraria.Audio.SoundEngine.PlaySound(SoundID.NPCHit44 with { Volume = 0.3f }, target.position);
            }
            if (projectile.owner == Main.myPlayer && modPlayer.CrystalMagicWeapon && projectile.DamageType == DamageClass.Melee)
            {
                Terraria.Audio.SoundEngine.PlaySound(SoundID.Item27 with { Volume = 0.3f }, target.position);
            }

            if ((projectile.type == ProjectileID.MonkStaffT3 || projectile.type == ProjectileID.DD2BetsyArrow || (projectile.type == ProjectileID.DD2SquireSonicBoom && projectile.ai[2] == 0)) && tsorcRevampWorld.isHellkiteDragonDead)
            {
                target.AddBuff(BuffID.BetsysCurse, 4 * 60);
            }

            if (projectile.type == ProjectileID.ApprenticeStaffT3Shot && tsorcRevampWorld.isHellkiteDragonDead)
            {
                target.AddBuff(BuffID.Daybreak, 4 * 60);
            }

            if ((projectile.type == ProjectileID.LaserMachinegunLaser || projectile.type == ProjectileID.ElectrosphereMissile || projectile.type == ProjectileID.ChargedBlasterOrb || projectile.type == ProjectileID.ChargedBlasterLaser || projectile.type == ProjectileID.UFOLaser) && NPC.downedMartians)
            {
                target.AddBuff(ModContent.BuffType<Buffs.ElectrocutedBuff3>(), 4 * 60);
            }

            if (projectile.friendly && projectile.owner >= 0)
            {
                if ((player.HeldItem.type == ItemID.ElectrosphereLauncher || player.HeldItem.type == ItemID.Xenopopper || player.HeldItem.type == ItemID.InfluxWaver) && NPC.downedMartians)
                {
                    target.AddBuff(ModContent.BuffType<Buffs.ElectrocutedBuff3>(), 4 * 60);
                }
            }


        }
        public override void ModifyHitNPC(Projectile projectile, NPC target, ref NPC.HitModifiers modifiers)
        {
            Player player = Main.player[projectile.owner];
            if (!Main.hardMode && (projectile.type == ProjectileID.StarCloakStar || projectile.type == ProjectileID.StarVeilStar || projectile.type == ProjectileID.BeeCloakStar || projectile.type == ProjectileID.ManaCloakStar))
            {
                modifiers.FinalDamage *= 0.1f;
            }
            if (tsorcRevampWorld.NewSlain != null)
            {
                if (projectile.type == ProjectileID.EmpressBlade & !tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<NPCs.Bosses.SuperHardMode.Artorias>())))
                {
                    modifiers.FinalDamage *= 0.76f;
                }
                else if (projectile.type == ProjectileID.EmpressBlade & !tsorcRevampWorld.NewSlain.ContainsKey(new NPCDefinition(ModContent.NPCType<NPCs.Bosses.SuperHardMode.Chaos>())))
                {
                    modifiers.FinalDamage *= 0.89f;
                }
            }
        }

        public override void ModifyHitPlayer(Projectile projectile, Player target, ref Player.HurtModifiers modifiers)
        {
            var modPlayer = target.GetModPlayer<tsorcRevampPlayer>();

            if (modPlayer.magicDefense > 0 && projectile.DamageType == DamageClass.Magic)
            {
                // Directly reduce damage before resistances are applied
                modifiers.SourceDamage.Flat -= modPlayer.magicDefense;
            }

            if (IsReflectedRiposte)
            {
                projectile.damage = ReflectedDamage;
            }

        }

        public override void OnHitPlayer(Projectile projectile, Player target, Player.HurtInfo info)
        {
            // Runs on the victim's machine. Only a server-owned projectile needs the kill relayed (see HitKillWindowTicks).
            bool victimIsMe = target.whoAmI == Main.myPlayer;
            bool ownedByServer = projectile.owner != Main.myPlayer;
            if (Main.netMode == NetmodeID.MultiplayerClient && projectile.hostile && victimIsMe && ownedByServer)
            {
                hitLocalPlayer = true;
                localHitTick = Main.GameUpdateCount;
            }

            if (IsReflectedRiposte)
            {
                projectile.penetrate = 1;
                if (Main.netMode != NetmodeID.Server)
                {
                    SoundEngine.PlaySound(SoundID.Item10 with { Volume = 0.8f }, projectile.Center);
                    for (int i = 0; i < 15; i++)
                    {
                        Dust.NewDust(projectile.position, projectile.width, projectile.height, DustID.GoldFlame, 0f, 0f, 100, default, 1.2f);
                    }
                }
                projectile.Kill();
            }

            // SourceNPCType is synced with each projectile (including inherited child shots).
            // Shared projectile classes only build Blight when fired by the Blight boss.
            if (projectile.hostile && info.Damage > 0
                && SourceNPCType == ModContent.NPCType<NPCs.Bosses.SuperHardMode.Blight>())
                BlightBuildup.Apply(target);

            // Every shot Seath fires builds Frost (Frozen Saw, Frost Blast, Ice Storm + icicles, Frost Wave, Crystal Shards).
            // Most are shared with other bosses, so key off the synced SourceNPCType. His breath is excluded: it already builds
            // 1 per tick inside the stream (FrozenDragonsBreath.AI). Runs on the hit player's machine; FrostBuildup.Apply
            // reports the gain to the server, which owns the meter.
            bool firedBySeath = SourceNPCType == ModContent.NPCType<NPCs.Bosses.SuperHardMode.Seath.SeathTheScalelessHead>();
            bool isBreath = projectile.type == ModContent.ProjectileType<Enemy.FrozenDragonsBreath>()
                || projectile.type == ModContent.ProjectileType<Enemy.Seath.SeathCrystalBreath>();

            if (projectile.hostile && info.Damage > 0 && firedBySeath && !isBreath)
            {
                FrostBuildup.Apply(target, NPCs.Bosses.SuperHardMode.Seath.SeathTheScalelessHead.FrostBuildupPerHit);
            }

            // Every damaging ice hit from the Ice Gigas or its Frozen Echo / Mirror statues builds Frost. Children inherit
            // SourceNPCType, so hailstone and pillar shards count too. GigasIceShard is shared with Quara and the Cleric;
            // the source check keeps those unaffected. Runs on the hit player's machine; Apply reports to the server.
            bool firedByIceGigas = SourceNPCType == ModContent.NPCType<NPCs.Bosses.Gigas.IceGigas>()
                || SourceNPCType == ModContent.NPCType<NPCs.Bosses.Gigas.FrozenGigasStatue>();

            if (projectile.hostile && info.Damage > 0 && firedByIceGigas)
            {
                FrostBuildup.Apply(target, NPCs.Bosses.Gigas.IceGigas.FrostBuildupPerHit);
            }

            // Every shot Plantera fires builds Miasma, keyed off the synced SourceNPCType.
            if (projectile.hostile && info.Damage > 0 && SourceNPCType == NPCID.Plantera)
            {
                int miasmaBuildup = PlanteraSeedMiasmaBuildup;

                if (projectile.type == ProjectileID.PoisonSeedPlantera)
                {
                    miasmaBuildup = PlanteraPoisonSeedMiasmaBuildup;
                }
                else if (projectile.type == ProjectileID.ThornBall)
                {
                    miasmaBuildup = PlanteraThornBallMiasmaBuildup;
                }
                else if (projectile.type == ModContent.ProjectileType<NPCs.Bosses.Plantera.MiasmaBreathPuff>())
                {
                    miasmaBuildup = PlanteraBreathMiasmaBuildup;
                }

                MiasmaBuildup.Apply(target, miasmaBuildup);
            }

            // Basilisk "Poison Lob": vanilla DrakinShot is shared with Ancient Demons/knights, so only lobs whose synced
            // SourceNPCType is a Basilisk add Acid Venom (on top of vanilla's own 5s Withered Weapon).
            bool isDrakinShot = projectile.type == ProjectileID.DD2DrakinShot;
            bool firedByBasilisk = SourceNPCType == ModContent.NPCType<NPCs.Enemies.Basilisk.BasiliskShifter>()
                || SourceNPCType == ModContent.NPCType<NPCs.Enemies.Basilisk.BasiliskHunter>();

            if (isDrakinShot && firedByBasilisk && info.Damage > 0)
            {
                target.AddBuff(BuffID.Venom, BasiliskLobAcidVenomTicks, false);
            }

            // Abyss Lurker's death Lost Soul: vanilla LostSoulHostile is shared, so key it off the synced SourceNPCType
            // (EntitySource_Death is an EntitySource_Parent, so OnSpawn records the lurker) like every other lurker hit.
            bool isLostSoul = projectile.type == ProjectileID.LostSoulHostile;
            bool firedByAbyssLurker = SourceNPCType == ModContent.NPCType<NPCs.Enemies.SuperHardMode.AbyssLurker>();

            if (isLostSoul && firedByAbyssLurker && info.Damage > 0)
            {
                target.AddBuff(ModContent.BuffType<AbyssInferno>(), NPCs.Enemies.SuperHardMode.AbyssLurker.AbyssInfernoTicks, false);
                target.AddBuff(ModContent.BuffType<Abyss>(), NPCs.Enemies.SuperHardMode.AbyssLurker.AbyssDebuffTicks, false);
            }
        }

        public const int BasiliskLobAcidVenomTicks = 3 * 60;

        // Miasma buildup per Plantera projectile hit. Seed is also the fallback for any other Plantera shot.
        public const int PlanteraSeedMiasmaBuildup = 8;
        public const int PlanteraPoisonSeedMiasmaBuildup = 10;
        public const int PlanteraThornBallMiasmaBuildup = 15;
        // Breath puffs pierce, so i-frames cap this at ~3 hits per 2s breath for anyone standing in it.
        public const int PlanteraBreathMiasmaBuildup = 10;

        public override bool PreKill(Projectile projectile, int timeLeft)
        {
            if (IsReflectedRiposte)
            {
                return false;
            }

            if (projectile.type == ProjectileID.SandBallFalling && projectile.velocity.X != 0)
            {
                return false;
            }
            else
            {
                return true;
            }
            /*if (projectile.type == ProjectileID.TowerDamageBolt)
            {
                if (NPC.AnyNPCs(NPCID.LunarTowerVortex))
                {
                    Main.NewText("Tower existtttttttttttttttttttt.");
                    
                }
                else
                {
                    Main.NewText("Tower gone gone gone gone gone.");
                }
                if (Main.projectile[ProjectileID.TowerDamageBolt].active)
                {
                    Main.NewText("Bolt exist.");
                }
                if ((int)projectile.ai[0] == -1)
                {
                    Main.NewText("Because target none");
                }
                if (!Main.npc[(int)projectile.ai[0]].active)
                {
                    Main.NewText("Because tower inactive");
                }
                Main.NewText("TowerDamageBolt killed");
            }
            return true;*/
        }


        public override void OnKill(Projectile projectile, int timeLeft)
        {
            // Died just after hitting me: ask the server to kill its copy so nobody else sees it keep flying. A redundant request
            // (the server already killed it, e.g. both hit the same tile) finds nothing and is ignored.
            bool diedFromLocalHit = hitLocalPlayer && Main.GameUpdateCount - localHitTick <= HitKillWindowTicks;
            if (Main.netMode == NetmodeID.MultiplayerClient && diedFromLocalHit)
            {
                ModPacket packet = Mod.GetPacket();
                packet.Write(tsorcPacketID.RequestKillHitProjectile);
                packet.Write((byte)projectile.owner);
                packet.Write((short)projectile.identity);
                packet.Write(projectile.type);
                packet.Send();
            }

            if (projectile.type == ProjectileID.Fireball && NPC.AnyNPCs(NPCID.Golem))
            {
                int Difficulty = 1 + (Main.expertMode ? 1 : 0) + (Main.masterMode ? 1 : 0);
                Vector2 Vel = Main.rand.NextVector2CircularEdge(20, 20);
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    Projectile.NewProjectileDirect(projectile.GetSource_FromThis(), projectile.Center, projectile.velocity + Vel, ProjectileID.GreekFire1, projectile.damage / 2, projectile.knockBack / 2, Main.myPlayer);
                    Projectile.NewProjectileDirect(projectile.GetSource_FromThis(), projectile.Center, projectile.velocity - Vel, ProjectileID.GreekFire2, projectile.damage / 2, projectile.knockBack / 2, Main.myPlayer);
                    Projectile.NewProjectileDirect(projectile.GetSource_FromThis(), projectile.Center, projectile.velocity - Vel, ProjectileID.GreekFire3, projectile.damage / 2, projectile.knockBack / 2, Main.myPlayer);
                }
            }

            if (projectile.type == ProjectileID.DD2SquireSonicBoom && projectile.ai[2] != 0)
            {
                projectile.rotation = projectile.velocity.ToRotation() + MathHelper.PiOver2;
                for (int i = 0; i < 30; i++)
                {
                    Dust dust = Dust.NewDustDirect(new Vector2(projectile.position.X - 50, projectile.position.Y - 50), 100, 100, 156, 0, 0, 0, default(Color), 1f);
                    dust.noGravity = true;
                    dust.velocity.Y *= Main.rand.NextFloat(-3f, 3f);
                    dust.velocity.X *= Main.rand.NextFloat(-3f, 3f);
                }
            }

            base.OnKill(projectile, timeLeft);
        }

        public override bool PreDraw(Projectile projectile, ref Color lightColor)
        {
            if ((DefenseTraits & AttackDefenseTraits.BypassesActiveShield) != 0
                && !projectile.hide && projectile.alpha < 255)
            {
                Texture2D texture = Terraria.GameContent.TextureAssets.Projectile[projectile.type].Value;
                int frameCount = Math.Max(1, Main.projFrames[projectile.type]);
                int frame = Math.Clamp(projectile.frame, 0, frameCount - 1);
                Rectangle sourceRectangle = texture.Frame(1, frameCount, 0, frame);
                Vector2 drawPosition = projectile.Center - Main.screenPosition + new Vector2(0f, projectile.gfxOffY);
                AttackTelegraphDraw.DrawUnblockableWeaponAura(
                    Main.spriteBatch, texture, drawPosition, sourceRectangle, projectile.rotation,
                    sourceRectangle.Size() * 0.5f, projectile.scale);
                lightColor = Color.Lerp(lightColor, new Color(255, 70, 70), 0.7f);
                Lighting.AddLight(projectile.Center, Color.Red.ToVector3() * 0.55f);
            }

            if (projectile.type == ProjectileID.DD2SquireSonicBoom && projectile.ai[2] != 0)
            {
                Texture2D texture = (Texture2D)Terraria.GameContent.TextureAssets.Projectile[projectile.type];
                Main.EntitySpriteDraw(texture, projectile.Center - Main.screenPosition, null, Color.LightCyan, projectile.rotation, texture.Size() / 2f, projectile.scale, SpriteEffects.None, 0);
                return false;
            }

            return base.PreDraw(projectile, ref lightColor);
        }

    }
}
