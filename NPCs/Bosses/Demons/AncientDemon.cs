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
    //                  fires 4 straight bolts, each glinting 20t first, then implodes. Max one alive.
    //   Death's Grasp  (phase 2, bag x1) fire pools at its feet → a low red-black wave crawls along the floor to where the
    //                  player stood (jump it), simmers 30t, then erupts into a 12-tile column (leave the spot).
    [AutoloadBossHead]
    [LegacyName("AncientDemonOfTheAbyss")]
    class AncientDemon : DemonBase
    {
        // Doom Orb: 60t tell → orb at the horns → 30t recovery. The orb's own timeline is in DemonDoomOrb.
        const int OrbTellTicks = 60;
        const int OrbRecoveryTicks = 30;
        const float OrbMaxRange = 800f;
        const float OrbSpawnHeight = 48f; // px above the horns

        // Death's Grasp: 40t tell → wave → 40t recovery. Locked crawl distance 48..640px; only on the player's own floor.
        const int GraspTellTicks = 40;
        const int GraspRecoveryTicks = 40;
        const float GraspMinDistance = 48f;
        const float GraspMaxRange = 640f;
        const float GraspMaxFloorStep = 96f; // player's feet within 6 tiles of its own

        int orbBoltDamage;
        int graspDamage;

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
            NPC.damage = 110;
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
            breathDamage = 70;
            lobDamage = 72;
            punisherDamage = 85;
            orbBoltDamage = 75;
            graspDamage = 80;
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
                bool targetGrounded = target.velocity.Y == 0f;
                float floorStep = System.Math.Abs(target.Bottom.Y - NPC.Bottom.Y);
                bool sameFloor = floorStep <= GraspMaxFloorStep;
                return lineOfSight && distance <= GraspMaxRange && targetGrounded && sameFloor;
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
                TickDeathsGrasp(target);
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
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), orbSpot, Vector2.Zero, ModContent.ProjectileType<DemonDoomOrb>(), orbBoltDamage, 0f, Main.myPlayer, NPC.target, NPC.whoAmI);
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

        void TickDeathsGrasp(Player target)
        {
            // Tell: red fire and black smoke pool outward along the floor at its feet; growl at tick 1.
            if (AttackTimer <= GraspTellTicks)
            {
                Poise.AttackCommitted = true;
                NPC.velocity.X *= 0.8f;
                FaceTowards(target.Center.X);

                if (AttackTimer == 1)
                {
                    PlaySound(new SoundStyle("tsorcRevamp/Sounds/DarkSouls/low-dragon-growl") with { Volume = 0.7f, Pitch = -0.4f });
                }

                float progress = AttackTimer / (float)GraspTellTicks;
                bodyFlash = progress * 0.45f;

                if (!Main.dedServ)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        float spreadX = Main.rand.NextFloat(-1f, 1f) * MathHelper.Lerp(20f, 70f, progress);
                        Vector2 spot = NPC.Bottom + new Vector2(spreadX, -2f);
                        Dust pool = Dust.NewDustPerfect(spot, DustID.RedTorch, new Vector2(spreadX * 0.03f, -Main.rand.NextFloat(0.3f, 1.5f)), 40, default, 1.6f);
                        pool.noGravity = true;
                    }

                    if (Main.rand.NextBool(2))
                    {
                        DemonElement.SpawnAccent(Tier, NPC.BottomLeft - new Vector2(20f, 8f), NPC.width + 40, 8, new Vector2(0f, -1f), 1.4f);
                    }
                }

                // Release: lock the crawl toward where the player stands now. Server-only spawn; the wave carries the lock.
                if (AttackTimer == GraspTellTicks)
                {
                    PlaySound(SoundID.Item74 with { Volume = 0.7f, Pitch = -0.5f });

                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        float deltaX = target.Center.X - NPC.Center.X;
                        float direction = 1f;
                        if (deltaX < 0f)
                        {
                            direction = -1f;
                        }

                        float crawlDistance = MathHelper.Clamp(System.Math.Abs(deltaX), GraspMinDistance, GraspMaxRange);
                        // The hand projects onto the existing floor plane; a raised palm must not spawn a floating wave.
                        Vector2 spawn = new Vector2(CastHand.X, NPC.Bottom.Y - 12f);
                        Projectile.NewProjectile(NPC.GetSource_FromAI(), spawn, Vector2.Zero, ModContent.ProjectileType<DemonGraspWave>(), graspDamage, 0f, Main.myPlayer, direction, crawlDistance);
                    }
                }

                return;
            }

            NPC.velocity.X *= 0.9f;

            if (AttackTimer >= GraspTellTicks + GraspRecoveryTicks)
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
