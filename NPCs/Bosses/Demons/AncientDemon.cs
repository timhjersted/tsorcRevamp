using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.IO;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items;
using tsorcRevamp.Content.Items.Materials;
using tsorcRevamp.Content.Items.Materials.Souls;
using tsorcRevamp.Content.Items.Potions;
using tsorcRevamp.Content.Projectiles.Enemy.DemonFamily;
using tsorcRevamp.NPCs.Bosses;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.Demons
{
    // Ancient Demon of the Abyss — SHM boss, tier 3 of the demon family (shared AI in NPCs/Bosses/Demons/DemonBase.cs). It has no random
    // spawns in the normal world: map events place it. In the Primordial Age a wild one (Wild) wanders underground.
    // Element: bright red flame with black smoke; every hit adds a Destined Death stack (max 12) and refreshes Abyss 30s.
    // Signatures:
    //   Doom Orb       (bag x1) darkness gathers over the horns → a harmless orb drifts 10 tiles above the player and
    //                  fires three rounds of 4 straight bolts, glinting 20t per bolt, with 120t quiet flank relocations.
    //                  It lives 10s longer while the demon keeps attacking; max one alive.
    //   Death's Grasp  (phase 2, bag x1) red far palm → low committed leap → lift to the mouth → two150-damage bites → downward throw.
    [AutoloadBossHead]
    [LegacyName("AncientDemonOfTheAbyss")]
    class AncientDemon : DemonBase
    {
        // Doom Orb: 60t tell → orb at the horns → 30t recovery. The orb's own timeline is in DemonDoomOrb.
        const int OrbTellTicks = 60;
        const int OrbRecoveryTicks = 30;
        const float OrbMaxRange = 800f;
        const float OrbSpawnHeight = 48f; // px above the horns

        // Death's Grasp now uses the shared far-hand leap/capture/150x2 bite timeline in DemonBase.

        int orbBoltDamage;

        protected override DemonTier Tier => DemonTier.Ancient;

        public override void SetStaticDefaults()
        {
            base.SetStaticDefaults();
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.CursedInferno] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Ichor] = true;
        }

        public override void SetDefaults()
        {
            NPC.boss = true;
            NPC.npcSlots = 7;
            NPC.width = 50;
            NPC.height = 120;
            EnemyDamage.SetContact(NPC, 220); // weapon hits only: ModifyCollisionData keeps the body harmless
            NPC.defense = 70;
            NPC.lifeMax = 300000; // the Expert total
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = SoundID.NPCDeath5;
            NPC.value = 500000; // Dark Souls on Expert = value / 10 = 50000, first kill only (a boss)
            // A boss earns no banner kills. The banner item stays for worlds that have one.
            // Banner = NPC.type;
            // BannerItem = ModContent.ItemType<Banners.AncientDemonOfTheAbyssBanner>();
            SetSharedDefaults();
            despawnHandler = new NPCDespawnHandler(LangUtils.GetTextValue("NPCs.AncientDemon.DespawnHandler"), Color.Red, DustID.RedTorch);
        }

        // A quarter of the boss value, like the wild Hellkite Drake: a boss pays souls once per world, a wild one on every kill.
        const float WildSoulValue = 125000f;

        /// <summary>
        /// Spawned naturally in the Primordial Age: the same fight, but an ordinary enemy. It despawns when left behind, does not count
        /// as a living boss (which would stop every other spawn), and its death is not a boss kill. Server-decided, synced.
        /// </summary>
        public bool Wild;

        public override void OnSpawn(IEntitySource source)
        {
            if (source is EntitySource_SpawnNPC && tsorcRevampWorld.PrimordialAge)
            {
                Wild = true;
                ApplyWildState();
                NPC.netUpdate = true;
            }
        }

        void ApplyWildState()
        {
            NPC.boss = false;
            NPC.value = WildSoulValue;
        }

        protected override void SendSignatureState(BinaryWriter writer)
        {
            writer.Write(Wild);
        }

        protected override void ReceiveSignatureState(BinaryReader reader)
        {
            Wild = reader.ReadBoolean();
            if (Wild)
            {
                ApplyWildState();
            }
        }

        protected override void InitializeStats()
        {
            breathDamage = 220;
            lobDamage = 288;
            punisherDamage = 280;
            orbBoltDamage = 200;
        }

        protected override void AddSignatureCards(List<DemonAttack> cards, bool isPhaseTwo)
        {
            cards.Add(DemonAttack.DoomOrb);

            if (isPhaseTwo)
            {
                cards.Add(DemonAttack.DeathsGrasp);
            }
        }

        protected override bool IsSignatureOpen(DemonAttack attack, float distance, bool lineOfSight)
        {
            if (attack == DemonAttack.DoomOrb)
            {
                return distance <= OrbMaxRange && !HasLiveOrb();
            }

            if (attack == DemonAttack.DeathsGrasp)
            {
                Player target = Main.player[NPC.target];
                // The independent sentry still allows ordinary attacks, but cannot shoot a victim pinned in this grab.
                return CanStartDemonGrab(target, lineOfSight) && !HasLiveOrb();
            }

            return false;
        }

        // Server-only. One Doom Orb per demon: DemonDoomOrb.ai[1] is the owner's whoAmI.
        bool HasLiveOrb()
        {
            int orbType = ModContent.ProjectileType<DemonDoomOrb>();

            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                Projectile projectile = Main.projectile[i];
                if (projectile.active && projectile.type == orbType && (int)projectile.ai[1] == NPC.whoAmI)
                {
                    return true;
                }
            }

            return false;
        }

        protected override void TickSignature(Player target)
        {
            if (State == DemonAttack.DoomOrb)
            {
                TickDoomOrb(target);
                return;
            }

            if (State == DemonAttack.DeathsGrasp)
            {
                TickDemonGrab(target);
                return;
            }

            EndAttack();
        }

        void TickDoomOrb(Player target)
        {
            Vector2 orbSpot = CastHand - new Vector2(0f, OrbSpawnHeight);

            // Tell: black smoke and red embers drawn into a point above the horns, body flushing red.
            if (AttackTimer <= OrbTellTicks)
            {
                Poise.AttackCommitted = true;
                NPC.velocity.X *= 0.85f;
                FaceTowards(target.Center.X);

                if (AttackTimer == 1)
                {
                    PlaySound(SoundID.Item103 with { Volume = 0.7f, Pitch = -0.5f });
                }

                float progress = AttackTimer / (float)OrbTellTicks;
                bodyFlash = progress * 0.5f;

                // Wraith (black) motes from 80px in to 6px, every tick; one RedTorch ember in three.
                if (!Main.dedServ)
                {
                    float radius = MathHelper.Lerp(80f, 6f, progress);
                    Vector2 offset = Main.rand.NextVector2CircularEdge(radius, radius);
                    Dust mote = Dust.NewDustPerfect(orbSpot + offset, DustID.Wraith, -offset * 0.08f, 60, default, MathHelper.Lerp(1.2f, 2f, progress));
                    mote.noGravity = true;

                    if (Main.rand.NextBool(3))
                    {
                        Dust ember = Dust.NewDustPerfect(orbSpot + offset * 0.6f, DustID.RedTorch, -offset * 0.06f, 40, default, 1.4f);
                        ember.noGravity = true;
                    }

                    Lighting.AddLight(orbSpot, DemonElement.LightColor(Tier) * progress);
                }

                if (AttackTimer == OrbTellTicks)
                {
                    PlaySound(SoundID.Item74 with { Volume = 0.6f, Pitch = -0.6f });

                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), orbSpot, Vector2.Zero, ModContent.ProjectileType<DemonDoomOrb>(), EnemyDamage.Projectile(orbBoltDamage), 0f, Main.myPlayer, NPC.target, NPC.whoAmI);
                    }
                }

                return;
            }

            NPC.velocity.X *= 0.9f;

            if (AttackTimer >= OrbTellTicks + OrbRecoveryTicks)
            {
                EndAttack();
            }
        }

        public override void BossLoot(ref string name, ref int potionType)
        {
            potionType = ItemID.SuperHealingPotion;
        }

        public override void ModifyNPCLoot(NPCLoot npcLoot)
        {
            npcLoot.Add(new CommonDrop(ModContent.ItemType<StrengthPotion>(), 100, 10, 10, 40));
            npcLoot.Add(new CommonDrop(ModContent.ItemType<FlameOfTheAbyss>(), 1, 2, 4));
            npcLoot.Add(new CommonDrop(ModContent.ItemType<CursedSoul>(), 1, 5, 10));
            npcLoot.Add(ItemDropRule.Common(ModContent.ItemType<Humanity>(), 1, 1, 2));
        }
    }
}
