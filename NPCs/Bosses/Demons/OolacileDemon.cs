using Microsoft.Xna.Framework;
using System.Collections.Generic;
using Terraria;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.Content.Items.Accessories.Magic.Bands;
using tsorcRevamp.Content.Items.BossBags;
using tsorcRevamp.Content.Items.Potions;
using tsorcRevamp.Content.Projectiles.Enemy.DemonFamily;
using tsorcRevamp.Utilities;

namespace tsorcRevamp.NPCs.Bosses.Demons
{
    // Oolacile Demon — early pre-HM boss, tier 1 of the demon family (shared AI in DemonBase.cs).
    // Element: orange torch fire, On Fire. Signature: Spirit Ring — the Desert Spirit's ghost-skull sorcery (DemonSpiritSkull),
    // green-dripping and +50 Poison buildup per hit. Its punisher also throws one homing skull instead of a fireball.
    [AutoloadBossHead]
    [LegacyName("AncientOolacileDemon")]
    class OolacileDemon : DemonBase
    {
        // Spirit Ring: 50t violet converge onto the body → a hoop of 8 skulls opens out of the hand and drifts after the player,
        // turning over like a coin (circle → flat → circle) until it fades → phase 2 only, a second, wider hoop 40t later that is
        // flat while the first is round → 40t recovery.
        const int RingTellTicks = 50;
        const int RingSecondTick = RingTellTicks + DemonSpiritSkull.SecondRingDelay;
        const int RingRecoveryTicks = 40;
        const int RingSkulls = 8;
        const float RingMaxRange = 640f;
        const float RingSecondRotation = MathHelper.Pi / 8f; // 22.5°
        const float PunisherSkullSpeed = 8f;
        const float PunisherSkullGravity = 1.06f;

        int ringDamage;

        // Server-only: the first ring's rotation, so the second can sit in its gaps. Only the server spawns, so no sync.
        float ringRotation;

        protected override DemonTier Tier => DemonTier.Oolacile;

        public override void SetDefaults()
        {
            NPC.width = 50;
            NPC.height = 120;
            EnemyDamage.SetContact(NPC, 92); // weapon hits only: ModifyCollisionData keeps the body harmless
            NPC.defense = 8;
            NPC.lifeMax = 4800;
            NPC.HitSound = SoundID.NPCHit1;
            NPC.DeathSound = SoundID.NPCDeath5;
            NPC.value = 60000;
            NPC.boss = true;
            NPC.rarity = 7;
            SetSharedDefaults();
            despawnHandler = new NPCDespawnHandler(LangUtils.GetTextValue("NPCs.OolacileDemon.DespawnHandler"), Color.OrangeRed, DustID.Torch);
        }

        public override void ApplyDifficultyAndPlayerScaling(int numPlayers, float balance, float bossAdjustment)
        {
        }

        // Real Expert damage per hit, before defense (same whether or not the Eye of Cthulhu is down).
        protected override void InitializeStats()
        {
            breathDamage = 52;
            lobDamage = 52;
            punisherDamage = 56;
            ringDamage = 68;
            thrownWeaponDamage = 92; // the same 92 as its own swings
        }

        protected override void AddSignatureCards(List<DemonAttack> cards, bool isPhaseTwo)
        {
            cards.Add(DemonAttack.SpiritRing);

            if (isPhaseTwo)
            {
                cards.Add(DemonAttack.SpiritRing);
            }
        }

        protected override bool IsSignatureOpen(DemonAttack attack, float distance, bool lineOfSight)
        {
            if (attack == DemonAttack.SpiritRing)
            {
                return lineOfSight && distance <= RingMaxRange;
            }

            return false;
        }

        protected override void TickSignature(Player target)
        {
            if (State == DemonAttack.SpiritRing)
            {
                TickSpiritRing(target);
                return;
            }

            EndAttack();
        }

        void TickSpiritRing(Player target)
        {
            int lastRingTick = RingTellTicks;
            if (phaseTwo)
            {
                lastRingTick = RingSecondTick;
            }

            // Tell: violet sorcery spirals in onto the body, which flashes violet.
            if (AttackTimer <= RingTellTicks)
            {
                Poise.AttackCommitted = true;
                NPC.velocity.X *= 0.85f;
                FaceTowards(target.Center.X);

                if (AttackTimer == 1)
                {
                    PlaySound(SoundID.Item103 with { Volume = 0.6f, Pitch = -0.2f });
                }

                float progress = AttackTimer / (float)RingTellTicks;

                // Shadowflame (27, violet) and GreenTorch poison motes (matching the skulls) drawn in from 90px to 10px around the body.
                if (!Main.dedServ)
                {
                    float radius = MathHelper.Lerp(90f, 10f, progress);

                    for (int i = 0; i < 3; i++)
                    {
                        Vector2 offset = Main.rand.NextVector2CircularEdge(radius, radius * 1.3f);
                        int dustType = DustID.Shadowflame;
                        if (i == 2)
                        {
                            dustType = DustID.GreenTorch;
                        }

                        Dust mote = Dust.NewDustPerfect(CastHand + offset, dustType, -offset * 0.07f, 40, default, MathHelper.Lerp(0.9f, 1.6f, progress));
                        mote.noGravity = true;
                    }

                    Lighting.AddLight(CastHand, 0.4f * progress, 0.1f * progress, 0.5f * progress);
                }

                bodyFlash = progress * 0.5f;
                bodyFlashTint = Color.MediumPurple;
            }

            bool firstRing = AttackTimer == RingTellTicks;
            bool secondRing = phaseTwo && AttackTimer == RingSecondTick;

            if (firstRing || secondRing)
            {
                PlaySound(SoundID.Item20 with { Volume = 0.6f, Pitch = -0.5f });

                // Release: a violet ring of motes bursting outward with the skulls.
                if (!Main.dedServ)
                {
                    for (int i = 0; i < 30; i++)
                    {
                        Vector2 burstVelocity = Main.rand.NextVector2CircularEdge(6f, 6f);
                        Dust burst = Dust.NewDustPerfect(CastHand, DustID.Shadowflame, burstVelocity, 40, default, 1.8f);
                        burst.noGravity = true;
                    }
                }

                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    int ringNumber = 1;
                    if (firstRing)
                    {
                        ringRotation = Main.rand.NextFloat(MathHelper.TwoPi);
                    }
                    else
                    {
                        ringRotation += RingSecondRotation;
                        ringNumber = 2;
                    }

                    FireSpiritRing(ringNumber);
                }

                return;
            }

            // Between the two rings it stays armored; after the last one, the recovery has none.
            if (AttackTimer < lastRingTick)
            {
                Poise.AttackCommitted = true;
                NPC.velocity.X *= 0.85f;
                return;
            }

            NPC.velocity.X *= 0.9f;

            if (AttackTimer >= lastRingTick + RingRecoveryTicks)
            {
                EndAttack();
            }
        }

        // Server-only. One hoop of skulls from the hand. ai[0] = the target the hoop follows, ai[1] = this skull's slot angle,
        // ai[2] = which hoop (see DemonSpiritSkull). They leave the hand together, so they start with no velocity of their own.
        void FireSpiritRing(int ringNumber)
        {
            float angleStep = MathHelper.TwoPi / RingSkulls;

            for (int i = 0; i < RingSkulls; i++)
            {
                float slotAngle = ringRotation + i * angleStep;
                Projectile.NewProjectile(NPC.GetSource_FromAI(), CastHand, Vector2.Zero, ModContent.ProjectileType<DemonSpiritSkull>(), EnemyDamage.Projectile(ringDamage), 0f, Main.myPlayer, NPC.target, slotAngle, ringNumber);
            }
        }

        // The punisher is a ghost-skull too, lobbed high from the horns (the legacy "player running away" shot).
        protected override void FirePunisher(Player target)
        {
            Vector2 origin = CastHand;
            Vector2 velocity = UsefulFunctions.BallisticTrajectory(origin, target.Center, PunisherSkullSpeed, PunisherSkullGravity, true, true);
            Projectile.NewProjectile(NPC.GetSource_FromAI(), origin, velocity, ModContent.ProjectileType<DemonSpiritSkull>(), EnemyDamage.Projectile(punisherDamage), 7f, Main.myPlayer, NPC.target);
        }

        public override void BossLoot(ref string name, ref int potionType)
        {
            potionType = ItemID.GreaterHealingPotion;
        }

        public override void ModifyNPCLoot(NPCLoot npcLoot)
        {
            // A wild Primordial one drops no boss loot (souls only).
            LeadingConditionRule bossLoot = new LeadingConditionRule(new NotWildDemonCondition());
            bossLoot.OnSuccess(ItemDropRule.BossBag(ModContent.ItemType<OolacileDemonBag>()));

            IItemDropRule notExpertCondition = new LeadingConditionRule(new Conditions.NotExpert());
            notExpertCondition.OnSuccess(ItemDropRule.Common(ModContent.ItemType<BandOfCosmicPower>()));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ModContent.ItemType<PermanentShinePotion>()));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ModContent.ItemType<PermanentNightOwlPotion>()));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ItemID.CloudinaBalloon));
            notExpertCondition.OnSuccess(ItemDropRule.Common(ModContent.ItemType<ShockwavePotion>(), 1, 1, 3));
            bossLoot.OnSuccess(notExpertCondition);
            npcLoot.Add(bossLoot);
        }
    }
}
