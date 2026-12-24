using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using tsorcRevamp.NPCs.Enemies;
using tsorcRevamp.NPCs.Enemies.Basilisk;
using tsorcRevamp.NPCs.Enemies.Dworc;
using tsorcRevamp.NPCs.Enemies.GhostFighter;
using tsorcRevamp.NPCs.Enemies.JungleWyvernJuvenile;
using tsorcRevamp.NPCs.Enemies.ParasyticWorm;
using tsorcRevamp.NPCs.Enemies.SuperHardMode;
using tsorcRevamp.NPCs.Enemies.SuperHardMode.SerpentOfTheAbyss;
using tsorcRevamp.NPCs.Invaders;
using tsorcRevamp.NPCs.Enemies.Archer;
using tsorcRevamp.NPCs.Bosses.Gigas;
using tsorcRevamp.NPCs.Enemies.Hollow;
using tsorcRevamp.NPCs.Enemies.Knight;
using tsorcRevamp.NPCs.Enemies.Lothric;
using tsorcRevamp.NPCs.Bosses.Demons;

namespace tsorcRevamp.NPCs
{
    /// <summary>
    /// The material an enemy sheds when struck. This is visual flavour only; never use it for a
    /// mechanical tell because blood dust is replaced when the player's gore setting is off.
    /// </summary>
    internal enum EnemyImpactMaterial
    {
        None,
        Blood,
        Bone,
        Ghost,
        Shade,
        Stone,
        Ice,
        Wood,
        Fungus,
        Jelly,
        Fairy,
        Wisp
    }

    /// <summary>
    /// The dusts one material sheds. Body carries the spray cone and the slice streak, Spark the fast
    /// leading-edge spatter, Heavy the slow layer that outlives the rest (falling chunks, or billowing
    /// haze for floating materials).
    /// </summary>
    internal sealed class EnemyImpactStyle
    {
        public int BodyDust;
        public Color BodyTint;
        public int SparkDust;
        public Color SparkTint;
        public int HeavyDust;
        public Color HeavyTint;

        // Spirits, shades and wisps ignore gravity and drift; their heavy layer billows (fadeIn growth) instead of falling.
        public bool Floats;

        // Dark heavy layers must not feed the lighting engine, or black haze brightens the room.
        public bool HeavyNoLight;
    }

    /// <summary>
    /// Shared, data-driven hit and death dust for mod enemies. This catalogue is deliberately
    /// independent of tsorcRevamp's Human/Undead/etc. gameplay lists: those lists drive unrelated
    /// spawning and AI behaviour, so adding an entry here must never change how an NPC plays.
    /// </summary>
    internal static class EnemyImpactVFX
    {
        // ── Directional burst tuning (shared with player hits) ──
        // Mote counts at intensity 1.0. The slice always gets its base count so even a scratch reads as a cut.
        const int BurstSprayCount = 26;
        const int BurstSpatterCount = 14;
        const int BurstHeavyCount = 7;
        const int BurstSliceBaseCount = 16;
        const int BurstSliceCountPerIntensity = 14;

        // Slice streak length in pixels for a player-sized body: base + extra per intensity.
        const float BurstSliceBaseLength = 34f;
        const float BurstSliceLengthPerIntensity = 16f;

        // Average half-extent of the 20x42 player hitbox, (10 + 21) / 2. Other bodies scale the spray width, slice
        // length and slice count by their own half-extent against this, clamped to 0.8x-2x.
        const float PlayerBodyRadius = 15.5f;
        const float MinimumBodyScale = 0.8f;
        const float MaximumBodyScale = 2f;

        // A projectile slower than this (px/tick) is a hitbox, not a bullet: the blow reads projectile -> target.
        const float MinimumBulletSpeed = 3f;

        // Upward lift on the hit direction so gravity-bound dust arcs before falling instead of hugging the floor.
        const float UpwardLift = 0.25f;

        // ── Enemy hit intensity ──
        // 0.4 on a chip hit, +2.5 per full max life lost, +0.25 on a crit, capped at 1.5.
        const float EnemyMinimumIntensity = 0.4f;
        const float EnemyIntensityPerMaxLife = 2.5f;
        const float EnemyCritIntensityBonus = 0.25f;
        const float EnemyMaximumIntensity = 1.5f;

        // Rapid multihit weapons would otherwise drain the shared dust budget: one burst per NPC every 3 ticks.
        // The killing blow always bursts.
        const int HitDustCooldownTicks = 3;

        // ── Splatter fatigue ──
        // Repeat hits shrink the burst so rapid-fire and multihit weapons get one big first splash, then smaller
        // follow-ups. Each burst is scaled by 1 - 0.75 x fatigue (floor 25%), then adds 0.35 fatigue (cap 1).
        // Fatigue drains linearly, a full 1.0 in 40 ticks, so a ~0.67s pause brings back the full burst.
        const float FatigueShrink = 0.75f;
        const float FatiguePerBurst = 0.35f;
        const float FatigueRecoveryTicks = 40f;

        // A fatigued slice keeps 60% of its length at the 25% floor, so a repeat hit still reads as a (shorter) cut.
        const float FatiguedSliceMinimumLength = 0.6f;

        // Radial death burst before the body-size multiplier (1x-1.6x). Floating materials get extra because
        // their motes are fainter and shorter-lived.
        const int StandardDeathDust = 24;
        const int FloatingDeathDustBonus = 6;

        static readonly Dictionary<EnemyImpactMaterial, EnemyImpactStyle> Styles = new()
        {
            [EnemyImpactMaterial.Blood] = new EnemyImpactStyle
            {
                BodyDust = DustID.Blood,
                SparkDust = DustID.Blood,
                HeavyDust = DustID.Blood,
                HeavyTint = new Color(150, 45, 45),
            },
            [EnemyImpactMaterial.Bone] = new EnemyImpactStyle
            {
                BodyDust = DustID.Bone,
                SparkDust = DustID.Bone,
                HeavyDust = DustID.Bone,
                HeavyTint = new Color(170, 160, 140),
            },
            [EnemyImpactMaterial.Ghost] = new EnemyImpactStyle
            {
                BodyDust = DustID.TintableDustLighted,
                BodyTint = new Color(225, 235, 255),
                SparkDust = DustID.WhiteTorch,
                HeavyDust = DustID.Smoke,
                HeavyTint = new Color(210, 215, 230),
                Floats = true,
            },
            [EnemyImpactMaterial.Shade] = new EnemyImpactStyle
            {
                BodyDust = DustID.Shadowflame,
                SparkDust = DustID.PurpleTorch,
                HeavyDust = DustID.Smoke,
                HeavyTint = new Color(55, 25, 85),
                Floats = true,
                HeavyNoLight = true,
            },
            [EnemyImpactMaterial.Stone] = new EnemyImpactStyle
            {
                BodyDust = DustID.Stone,
                BodyTint = new Color(132, 132, 142),
                SparkDust = DustID.Stone,
                HeavyDust = DustID.Stone,
                HeavyTint = new Color(95, 95, 105),
            },
            [EnemyImpactMaterial.Ice] = new EnemyImpactStyle
            {
                BodyDust = DustID.BlueCrystalShard,
                SparkDust = DustID.Frost,
                HeavyDust = DustID.Ice,
            },
            [EnemyImpactMaterial.Wood] = new EnemyImpactStyle
            {
                BodyDust = DustID.WoodFurniture,
                SparkDust = DustID.Grass,
                HeavyDust = DustID.WoodFurniture,
                HeavyTint = new Color(140, 105, 75),
            },
            [EnemyImpactMaterial.Fungus] = new EnemyImpactStyle
            {
                BodyDust = DustID.Hive,
                SparkDust = DustID.GlowingMushroom,
                HeavyDust = DustID.Hive,
                HeavyTint = new Color(150, 110, 60),
            },
            [EnemyImpactMaterial.Jelly] = new EnemyImpactStyle
            {
                BodyDust = DustID.Water_Corruption,
                SparkDust = DustID.Shadowflame,
                HeavyDust = DustID.Water_Corruption,
                HeavyTint = new Color(110, 80, 130),
            },
            [EnemyImpactMaterial.Fairy] = new EnemyImpactStyle
            {
                BodyDust = DustID.HallowSpray,
                SparkDust = DustID.AncientLight,
                SparkTint = new Color(255, 190, 240),
                HeavyDust = DustID.HallowSpray,
                Floats = true,
            },
            [EnemyImpactMaterial.Wisp] = new EnemyImpactStyle
            {
                BodyDust = DustID.TreasureSparkle,
                SparkDust = DustID.AncientLight,
                SparkTint = new Color(255, 230, 150),
                HeavyDust = DustID.Smoke,
                HeavyTint = new Color(200, 170, 90),
                Floats = true,
            },
        };

        internal static EnemyImpactStyle BloodStyle => Styles[EnemyImpactMaterial.Blood];

        // Every non-puppet hostile ModNPC that needs a default impact material belongs here. This
        // gives future additions one obvious, type-safe place to declare their body material.
        static readonly Dictionary<int, EnemyImpactMaterial> ImpactProfiles = new()
        {
            // Humanoids, grounded undead and living creatures. Every PuppetNPC not listed here also bleeds (TryGetMaterial).
            [ModContent.NPCType<AbyssLurker>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<AncientDemon>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Archdeacon>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Assassin>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<BasiliskHunter>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<BasiliskShifter>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<BasiliskWalker>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<BlackKnight>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Byakhee>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Caliche>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<CloudBat>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<CorruptedHornet>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<CosmicCrystalLizard>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<CrystalKnight>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<DarkBloodKnight>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<DarkKnight>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<DarkrootImp>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<DarkrootSentry>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<DemonLordApocalypse>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<DemonWheel>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<DungeonMage>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Dunlending>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<DworcAbysswalker>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<DworcAlchemist>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<DworcFleshhunter>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<DworcVenomsniper>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<DworcVoodooShaman>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Eland>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<ElementalNecromancer>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<EvilEye>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<FeralBeast>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<FirebombHollow>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<FirebombHollowOriginal>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<FireLurker>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Gigas>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<GreatBlackKnight>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<HollowSoldier>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<HollowSoldierOriginal>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<HollowSpearman>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<HollowSpearmanOriginal>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<HollowWarrior>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<HollowWarriorOriginal>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Hydra>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<JungleWyvernJuvenileBody>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<JungleWyvernJuvenileBody2>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<JungleWyvernJuvenileBody3>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<JungleWyvernJuvenileHead>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<JungleWyvernJuvenileLegs>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<JungleWyvernJuvenileTail>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Locust>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<LothricBlackKnight>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<LothricBlackKnightOriginal>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<LothricKnight>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<LothricKnightOriginal>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<LothricSpearKnight>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<LothricSpearKnightOriginal>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<ManHunter>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<ManOfWar>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Mantassin>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<MarilithSeeker>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<MinotaurMage>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<MountedSandsprog>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<MountedSandsprogMage>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<MushroomCreature>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<MutantToad>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Necromancer>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<OolacileAcolyte>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<ParasyticWormBody>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<ParasyticWormHead>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<ParasyticWormTail>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Plaguesmith>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<QuaraClutchCrab>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<QuaraHydromancer>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<QuaraPincher>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<RedCloudHunter>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<RedKnight>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<RingedKnight>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<RingedKnightOriginal>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<RoyalKnight>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Sahagin>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Sandsprog>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<SandsprogMage>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<SerpentOfTheAbyssBody>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<SerpentOfTheAbyssHead>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<SerpentOfTheAbyssTail>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<ShadowMage>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<SnowOwl>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Tetsujin>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<TibianAmazon>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<TibianValkyrie>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Tonberry>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<UndeadCaster>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<VampireBat>()] = EnemyImpactMaterial.Blood,
            [ModContent.NPCType<Warlock>()] = EnemyImpactMaterial.Blood,

            // Skeletons shed bone chips, never blood.
            [ModContent.NPCType<BoneChaplain>()] = EnemyImpactMaterial.Bone,
            [ModContent.NPCType<SkeletonPuppet>()] = EnemyImpactMaterial.Bone,
            [ModContent.NPCType<SkeletonWarrior>()] = EnemyImpactMaterial.Bone,

            // Incorporeal spirits: pale white haze that drifts along the blow, never red blood.
            [ModContent.NPCType<ArmoredWraith>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<BarrowWight>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<BarrowWightNemesis>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<BarrowWightPhantom>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<CrazedDemonSpirit>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<DemonElemental>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<DemonSpirit>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<DreadWraith>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<GhostOfAHollowWarrior>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<GhostOfAHollowWarriorOriginal>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<GhostOfTheDarkmoonKnight>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<GhostOfTheDrowned>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<GhostOfTheDrownedOriginal>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<GhostOfTheForgottenKnight>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<GhostOfTheForgottenWarrior>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<HumanityPhantom>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<MarilithSpiritTwin>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<SpiritOfKhaios>()] = EnemyImpactMaterial.Ghost,
            [ModContent.NPCType<WaterSpirit>()] = EnemyImpactMaterial.Ghost,

            // Shadow magic and illusions: violet shadowflame with dark haze.
            [ModContent.NPCType<AttraidiesIllusion>()] = EnemyImpactMaterial.Shade,
            [ModContent.NPCType<CorruptedElemental>()] = EnemyImpactMaterial.Shade,
            [ModContent.NPCType<Elemental>()] = EnemyImpactMaterial.Shade,
            [ModContent.NPCType<ShadowNinjaShade>()] = EnemyImpactMaterial.Shade,
            [ModContent.NPCType<ShamanSpirit>()] = EnemyImpactMaterial.Shade,
            [ModContent.NPCType<SpellboundGhoul>()] = EnemyImpactMaterial.Shade,

            // Mineral life gets a dense grey, gravity-affected stone spray instead of blood.
            [ModContent.NPCType<StoneGolem>()] = EnemyImpactMaterial.Stone,

            // Frozen bone sheds blue ice chips: falling crystal-shard dust, lit so it reads in dark caves.
            [ModContent.NPCType<IceGigas>()] = EnemyImpactMaterial.Ice,
            [ModContent.NPCType<IceSkeleton>()] = EnemyImpactMaterial.Ice,

            // Living wood: splinters with a few green leaf flecks.
            [ModContent.NPCType<AbandonedStump>()] = EnemyImpactMaterial.Wood,
            [ModContent.NPCType<JungleSentree>()] = EnemyImpactMaterial.Wood,
            [ModContent.NPCType<ResentfulSeedling>()] = EnemyImpactMaterial.Wood,

            // Fungal bodies: amber spore pulp with a glowing-mushroom fleck.
            [ModContent.NPCType<LivingShroomThief>()] = EnemyImpactMaterial.Fungus,

            // Jellyfish: dark corruption-water splash.
            [ModContent.NPCType<ObsidianJellyfish>()] = EnemyImpactMaterial.Jelly,

            // Fairy critters: pink hallow spray that floats.
            [ModContent.NPCType<Parasprite>()] = EnemyImpactMaterial.Fairy,

            // Wisps: golden sparkle that floats.
            [ModContent.NPCType<Willowisp>()] = EnemyImpactMaterial.Wisp,

            // Technical NPCs and projectiles implemented as NPCs: no flesh to strike.
            [ModContent.NPCType<DestroyerLaserProbe>()] = EnemyImpactMaterial.None,
            [ModContent.NPCType<FrozenGigasStatue>()] = EnemyImpactMaterial.None,
            [ModContent.NPCType<GaibonFireball>()] = EnemyImpactMaterial.None,
            [ModContent.NPCType<KhaiosTransitionOrb>()] = EnemyImpactMaterial.None,
            [ModContent.NPCType<PinwheelFireball>()] = EnemyImpactMaterial.None,
            [ModContent.NPCType<PrimeLaserProbe>()] = EnemyImpactMaterial.None,
        };

        // Hit and death dust for one struck NPC. Runs in HitEffect on every client (never the server).
        internal static void Spawn(NPC npc, NPC.HitInfo hit, tsorcRevampGlobalNPC globalNPC)
        {
            if (!TryGetMaterial(npc, out EnemyImpactMaterial material))
            {
                return;
            }

            EnemyImpactStyle style = Styles[material];
            bool died = npc.life <= 0;
            int tick = (int)Main.GameUpdateCount;
            Vector2 halfSize = new Vector2(npc.width * 0.5f, npc.height * 0.5f);

            // ── Death burst ──
            // A radial spray of the material. A segmented creature bursts on body-piece hits, but only its
            // independent head gets this, so one death doesn't become a shower from every linked segment.
            if (died && npc.realLife < 0)
            {
                float sizeMultiplier = MathHelper.Clamp((npc.width + npc.height) / 80f, 1f, 1.6f);
                int deathCount = (int)(StandardDeathDust * sizeMultiplier);
                if (style.Floats)
                {
                    deathCount += FloatingDeathDustBonus;
                }

                for (int i = 0; i < deathCount; i++)
                {
                    Vector2 position = npc.Center + Main.rand.NextVector2Circular(halfSize.X * 0.72f, halfSize.Y * 0.6f);
                    Vector2 velocity = Main.rand.NextVector2Unit() * Main.rand.NextFloat(1.6f, 5.8f) + npc.velocity * 0.16f;

                    // Every third mote is a small fast spark so the burst has a bright edge.
                    bool spark = i % 3 == 0;
                    Dust mote;
                    if (spark)
                    {
                        mote = Dust.NewDustPerfect(position, style.SparkDust, velocity * 1.4f, 0, style.SparkTint, Main.rand.NextFloat(0.5f, 0.9f));
                    }
                    else
                    {
                        mote = Dust.NewDustPerfect(position, style.BodyDust, velocity, Main.rand.Next(0, 50), style.BodyTint, Main.rand.NextFloat(0.75f, 1.25f));
                    }
                    mote.noGravity = style.Floats;
                }
            }

            // ── Directional hit burst ──
            // The killing blow always gets one; other hits are throttled per NPC.
            int ticksSinceLastBurst = tick - globalNPC.LastEnemyImpactVFXTick;
            bool coolingDown = ticksSinceLastBurst < HitDustCooldownTicks;
            if (coolingDown && !died)
            {
                return;
            }

            // Splatter fatigue: drain what recovered since the last burst, shrink this burst by what's left, then
            // add this burst's share. The killing blow ignores fatigue and always bursts at full size.
            float recovered = ticksSinceLastBurst / FatigueRecoveryTicks;
            float fatigue = MathHelper.Clamp(globalNPC.EnemyImpactFatigue - recovered, 0f, 1f);

            float repeatScale = 1f - FatigueShrink * fatigue;
            if (died)
            {
                repeatScale = 1f;
            }

            globalNPC.EnemyImpactFatigue = Math.Min(fatigue + FatiguePerBurst, 1f);
            globalNPC.LastEnemyImpactVFXTick = tick;

            // The exact blow is only known on the attacker's machine: ModifyHitByItem/Projectile record it on the
            // same tick, just before StrikeNPC calls HitEffect. Everyone else falls back to vanilla's +-1 direction.
            Vector2 hitVector = Vector2.Zero;
            bool recordedThisTick = globalNPC.LastImpactHitVectorTick == tick;
            if (recordedThisTick)
            {
                hitVector = globalNPC.LastImpactHitVector;
            }

            if (hitVector == Vector2.Zero && hit.HitDirection != 0)
            {
                hitVector = new Vector2(hit.HitDirection, 0f);
            }

            float damageFraction = 0f;
            if (npc.lifeMax > 0)
            {
                damageFraction = (float)hit.Damage / npc.lifeMax;
            }

            float intensity = EnemyMinimumIntensity + damageFraction * EnemyIntensityPerMaxLife;
            if (hit.Crit)
            {
                intensity += EnemyCritIntensityBonus;
            }
            intensity = MathHelper.Clamp(intensity, EnemyMinimumIntensity, EnemyMaximumIntensity);

            SpawnDirectionalBurst(npc.Center, hitVector, halfSize, intensity, repeatScale, style);
        }

        // The direction a projectile struck in. Fast projectiles carry the burst along their flight path; slow or
        // stationary ones (swing hitboxes, hazards) push it away from their centre. Shared by enemy and player hits.
        internal static Vector2 GetProjectileHitVector(Projectile projectile, Vector2 targetCenter)
        {
            float speed = projectile.velocity.Length();
            if (speed > MinimumBulletSpeed)
            {
                return projectile.velocity;
            }

            return targetCenter - projectile.Center;
        }

        // A directional burst of one material, thrown out the far side of a body along the blow, plus a "slice"
        // streak across the body. hitVector need not be normalised; Zero means "no direction" and bursts upward in
        // a wide cone. intensity 0.4-1.5 scales the mote counts; halfSize is the body's half width/height.
        // repeatScale 0.25-1 (splatter fatigue; 1 for a fresh hit) multiplies every count and shortens the slice.
        internal static void SpawnDirectionalBurst(Vector2 center, Vector2 hitVector, Vector2 halfSize, float intensity, float repeatScale, EnemyImpactStyle style)
        {
            bool directional = hitVector != Vector2.Zero;
            float coneHalfAngle = 0.45f;
            if (!directional)
            {
                hitVector = -Vector2.UnitY;
                coneHalfAngle = 1.1f;
            }

            Vector2 forward = hitVector.SafeNormalize(-Vector2.UnitY);
            forward.Y -= UpwardLift;
            forward = forward.SafeNormalize(-Vector2.UnitY);
            Vector2 sideways = new Vector2(-forward.Y, forward.X);

            // Body size against the player's: a bigger enemy gets a wider spray and a longer, denser slice.
            float bodyRadius = (halfSize.X + halfSize.Y) * 0.5f;
            float bodyScale = MathHelper.Clamp(bodyRadius / PlayerBodyRadius, MinimumBodyScale, MaximumBodyScale);
            float bodySpread = 10f * bodyScale;

            // Floating materials coast on noGravity dust, which loses ~8% speed a tick, so they start a little slower.
            float speedScale = 1f;
            if (style.Floats)
            {
                speedScale = 0.75f;
            }

            // ── Layer 1: spray cone (body) ──
            // Mid-size motes thrown along the blow. Gravity ON for solid materials so they arc and rain down.
            // Scale 0.95-1.45 (max 1.74 with jitter), speed 3.5-9.
            int sprayCount = (int)Math.Round(BurstSprayCount * intensity * repeatScale);
            for (int i = 0; i < sprayCount; i++)
            {
                Vector2 sprayDirection = forward.RotatedBy(Main.rand.NextFloat(-coneHalfAngle, coneHalfAngle));
                float speed = Main.rand.NextFloat(3.5f, 9f) * speedScale;
                Vector2 spawnPosition = center + forward * Main.rand.NextFloat(0f, bodySpread) + sideways * Main.rand.NextFloat(-bodySpread, bodySpread);

                Dust spray = Dust.NewDustPerfect(spawnPosition, style.BodyDust, sprayDirection * speed, Main.rand.Next(0, 40), style.BodyTint, Main.rand.NextFloat(0.95f, 1.45f));
                spray.noGravity = style.Floats;
            }

            // ── Layer 2: slice streak ──
            // A thin, tightly packed line across the body along the cut axis (blow direction +-20 deg). Speed grows
            // toward the leading end, so the line stretches out along the blow like a slash trail before it dissolves.
            // noGravity keeps the line straight; for solid materials every third mote drips.
            Vector2 cutAxis;
            if (directional)
            {
                cutAxis = forward.RotatedBy(Main.rand.NextFloat(-0.35f, 0.35f));
            }
            else
            {
                cutAxis = Vector2.UnitX.RotatedBy(Main.rand.NextFloat(-0.6f, 0.6f));
            }
            Vector2 cutNormal = new Vector2(-cutAxis.Y, cutAxis.X);

            // Map repeatScale from its floor (1 - FatigueShrink) .. 1 onto FatiguedSliceMinimumLength .. 1.
            float repeatFloor = 1f - FatigueShrink;
            float freshness = (repeatScale - repeatFloor) / FatigueShrink;
            float sliceLengthScale = MathHelper.Lerp(FatiguedSliceMinimumLength, 1f, freshness);
            float sliceLength = (BurstSliceBaseLength + BurstSliceLengthPerIntensity * intensity) * bodyScale * sliceLengthScale;
            int sliceCount = (int)Math.Round((BurstSliceBaseCount + BurstSliceCountPerIntensity * intensity) * bodyScale * repeatScale);
            sliceCount = Math.Max(sliceCount, 1);
            for (int i = 0; i < sliceCount; i++)
            {
                // progress 0 = trailing end (entry side), 1 = leading end (exit side). Jittered within its slot.
                float progress = (i + Main.rand.NextFloat()) / sliceCount;
                float alongCut = (progress - 0.45f) * sliceLength;
                Vector2 spawnPosition = center + cutAxis * alongCut + cutNormal * Main.rand.NextFloat(-1.5f, 1.5f);

                float streakSpeed = (1.5f + progress * 5f) * speedScale;
                Vector2 streakVelocity = cutAxis * streakSpeed + cutNormal * Main.rand.NextFloat(-0.3f, 0.3f);

                Dust slice = Dust.NewDustPerfect(spawnPosition, style.BodyDust, streakVelocity, 0, style.BodyTint, Main.rand.NextFloat(0.85f, 1.25f));
                slice.noGravity = true;

                bool drip = i % 3 == 0 && !style.Floats;
                if (drip)
                {
                    slice.noGravity = false;
                    slice.velocity *= 0.5f;
                }
            }

            // ── Layer 3: fast spatter (foreground) ──
            // Small, fastest motes in a tight cone: the sharp leading edge of the spray. Scale 0.5-0.85, speed 9-14.
            int spatterCount = (int)Math.Round(BurstSpatterCount * intensity * repeatScale);
            for (int i = 0; i < spatterCount; i++)
            {
                Vector2 spatterDirection = forward.RotatedBy(Main.rand.NextFloat(-coneHalfAngle * 0.55f, coneHalfAngle * 0.55f));
                float speed = Main.rand.NextFloat(9f, 14f) * speedScale;
                Vector2 spawnPosition = center + sideways * Main.rand.NextFloat(-bodySpread * 0.6f, bodySpread * 0.6f);

                Dust spatter = Dust.NewDustPerfect(spawnPosition, style.SparkDust, spatterDirection * speed, 0, style.SparkTint, Main.rand.NextFloat(0.5f, 0.85f));
                spatter.noGravity = style.Floats;
            }

            // ── Layer 4: heavy (background) ──
            // Outlives the rest so the effect doesn't end on a hard cut. Solid materials: slow, larger, darker chunks
            // that pop up and fall (scale 1.2-1.6, max 1.92 with jitter). Floating materials: haze that spawns small
            // and billows up to 1.3-1.7 (fadeIn is a grow-to-scale target) while drifting along the blow.
            int heavyCount = (int)Math.Round(BurstHeavyCount * intensity * repeatScale);
            for (int i = 0; i < heavyCount; i++)
            {
                Vector2 spawnPosition = center + new Vector2(Main.rand.NextFloat(-0.8f, 0.8f) * bodySpread, Main.rand.NextFloat(-1.2f, 0.8f) * bodySpread);

                if (style.Floats)
                {
                    Vector2 driftVelocity = forward * Main.rand.NextFloat(0.6f, 1.8f) + Main.rand.NextVector2Circular(0.4f, 0.4f);
                    Dust haze = Dust.NewDustPerfect(spawnPosition, style.HeavyDust, driftVelocity, 90, style.HeavyTint, Main.rand.NextFloat(0.55f, 0.8f));
                    haze.fadeIn = Main.rand.NextFloat(1.3f, 1.7f);
                    haze.noGravity = true;
                    haze.noLight = style.HeavyNoLight;
                }
                else
                {
                    Vector2 dropVelocity = forward * Main.rand.NextFloat(0.8f, 2.5f) + new Vector2(Main.rand.NextFloat(-0.8f, 0.8f), Main.rand.NextFloat(-2.6f, -1f));
                    Dust drop = Dust.NewDustPerfect(spawnPosition, style.HeavyDust, dropVelocity, 20, style.HeavyTint, Main.rand.NextFloat(1.2f, 1.6f));
                    drop.noGravity = false;
                    drop.noLight = style.HeavyNoLight;
                }
            }
        }

        static bool TryGetMaterial(NPC npc, out EnemyImpactMaterial material)
        {
            material = default;

            if (npc.friendly)
            {
                return false;
            }

            if (ImpactProfiles.TryGetValue(npc.type, out material))
            {
                return material != EnemyImpactMaterial.None;
            }

            // A PuppetNPC is always an embodied humanoid. This covers every present and future
            // derived puppet without needing to remember a second registration entry.
            if (npc.ModNPC is PuppetNPC)
            {
                material = EnemyImpactMaterial.Blood;
                return true;
            }

            return false;
        }
    }
}
