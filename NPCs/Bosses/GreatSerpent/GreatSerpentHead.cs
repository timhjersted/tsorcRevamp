using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent.ItemDropRules;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using Terraria.ModLoader.IO;
using tsorcRevamp.Buffs.Debuffs;
using tsorcRevamp.Content.Items.BossBags;
using tsorcRevamp.Utilities;
using tsorcRevamp.Systems;

namespace tsorcRevamp.NPCs.Bosses.GreatSerpent
{
    [AutoloadBossHead]
    class GreatSerpentHead : ModNPC, IStaggerable, IDebugAttackLabel
    {
        public override void SetStaticDefaults()
        {
            Main.npcFrameCount[NPC.type] = HeadFrameCount;
            NPCID.Sets.TrailCacheLength[NPC.type] = 5; //How many copies of shadow/trail (Leonhard convention)
            NPCID.Sets.TrailingMode[NPC.type] = 0;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.OnFire] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.OnFire3] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Daybreak] = true;
        }
        public override void SetDefaults()
        {
            NPC.netAlways = true;
            NPC.npcSlots = 6;
            //Five 76x101 poses share a small rounded rear joint. The neck is a separate visual layer;
            //PreDraw rotates the skull around that joint without changing the existing contact hitbox.
            NPC.width = 50;
            NPC.height = 64;
            DrawOffsetY = 0;
            NPC.aiStyle = -1; // fully custom AI (SerpentAI); -1 stops vanilla worm AI + its dig sound
            NPC.scale = 1f;
            NPC.knockBackResist = 0;
            NPC.timeLeft = 22500;
            NPC.damage = 0; //Contact damage is enabled per-attack in SerpentAI (bite/pounce lunge + charge on the head, stab on the tail). Body pieces are always 0.
            NPC.defense = 0; //the head is the weak point; the body pieces carry the armour (10)
            NPC.HitSound = SoundID.NPCHit13;
            NPC.DeathSound = SoundID.Item119;
            //Scale health and Dark Soul value by progression tier (SHM / HM / PHM).
            if (tsorcRevampWorld.SuperHardMode)
            {
                NPC.lifeMax = (int)(650000 * (Main.masterMode ? EnemyBalance.MasterBossLifeScale : 1f));
                NPC.value = 350000;
            }
            else if (Main.hardMode)
            {
                NPC.lifeMax = 50000;
                NPC.value = 75000;
            }
            else
            {
                NPC.lifeMax = 20000;
                NPC.value = 100000;
            }
            Music = 12;
            NPC.boss = true;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.behindTiles = true;
            NPC.hide = true;
            NPC.lavaImmune = true;
            NPC.rarity = 46;
            Color textColor = new Color(175, 75, 255);
            despawnHandler = new NPCDespawnHandler(LangUtils.GetTextValue("NPCs.GreatSerpentHead.DespawnHandler"), textColor, 174);

            //3s flop instead of the default 2s -- a boss this size reads as sturdier when it goes down.
            tsorcRevampGlobalNPC globalNPC = NPC.GetGlobalNPC<tsorcRevampGlobalNPC>();
            globalNPC.StaggerDurationTicks = 180;
            globalNPC.NavSearchRadius = 80;
        }

        NPCDespawnHandler despawnHandler;

        //Total chain length: this head + BodySegmentCount body pieces + tail. More, smaller segments = denser
        //packing = smoother curves, more length for the tail attack to move, and more body left on the ground.
        //68 since 2026-11-30 (was 48): 20 extra fat Body pieces in the middle; the thin taper pieces stay at the tail end.
        public const int BodySegmentCount = 68;
        public const int TotalSegmentCount = BodySegmentCount + 2;
        //Front pieces (head + these many body segments, counted from the head) may lift off the ground while
        //climbing. Rear pieces stay ground-snapped. See SerpentAI.
        public const int FrontFreeSegmentCount = 14;
        //The rear 50% of the body (34 body pieces + tail) rears up and curves toward the player for the tail stab
        //attack; the front 50% stays grounded as the anchor.
        public const int TailAttackSegmentCount = BodySegmentCount / 2;

        //-- Head movement (kiting) --
        //Facing is held with hysteresis (only flips once the player is clearly past a deadzone) so a player
        //sitting near the head's X can't make it jitter left/right every frame.
        public int Facing = 1;
        //CrossOver: once it reaches the player it may advance THROUGH to the far side, then attack from there,
        //instead of endlessly ramming. Never moves backwards otherwise.
        public bool CrossingOver;
        public int CrossOverCooldown;
        public int CrossOverDir;

        //Anti-stuck failsafe. If the head can't make progress (wedged on a ledge, marooned in a room above the
        //player, boxed in), it forces a terrain-respecting RunWander window for a while. Without this it can end
        //up permanently marooned, since it otherwise only ever rides the surface it's standing on. NEVER clips
        //through terrain -- a prior version of this failsafe (Unstick) did, and was removed per feedback.
        public Vector2 StuckCheckPos = Vector2.Zero;
        public int StuckTimer;
        public int StuckWanderTimer;
        //Climb budget: how many more tiles of vertical rise this climb is allowed, so it can't ascend forever
        //(that's how it ended up inside a ceiling).
        public int ClimbBudget;

        //-- SmartSerpent4AI navigation (see NPCs/SmartSerpent4AI.cs) --
        //Head-cell grid A* plan state. Lives directly on the head alongside the other nav-adjacent fields
        //(ClimbBudget/StuckTimer), per this boss's convention -- not a separate NavState object like SF4's.
        public System.Collections.Generic.List<SmartSerpent4AI.PlanStep> Plan;
        public int PlanIndex;
        public int PlanStepTimer;        //progress/timeout countdown for the current step
        public int ReplanCooldownTimer;  //min gap between graph rebuilds (SF4's ReplanCooldown convention)
        //Cells where path-following recently stalled (node tile coords) -> expiry tick; the planner penalizes routes near them.
        public System.Collections.Generic.Dictionary<(int x, int y), int> BadEdges = new System.Collections.Generic.Dictionary<(int, int), int>();
        public string LastPlanResult = "";

        //How long it's been unable to reach the player (no LOS / out of range). Drives wander, then despawn.
        public int UnreachableTimer;
        public int WanderDir = 1;

        //-- Passive wander: the state it spawns in. It ambles, rests, and never attacks until it takes damage. --
        //Provoked flips once, permanently, on the first point of damage to ANY segment (body hits reach the head's
        //life through realLife). Server/singleplayer decides it; clients follow the synced flag.
        public bool Provoked;
        //Wander = slow terrain-following amble. Halt = brake to a stop. Turn = rear the head up and swing it over the
        //neck to face back the way it came (a hose chain can't just reverse -- the body would be pushed ahead of the
        //head). Rest = lay the head down for PassiveRestTicks while the tail flicks now and then.
        public enum PassivePhase { Wander, Halt, Turn, Rest }
        public PassivePhase Passive = PassivePhase.Wander;
        public int PassiveTimer;         //ticks left in the current phase (leg length / halt cap / arc length / rest length)
        public float PassiveTurnRadius;  //px; sized at turn start from the headroom above the head
        public int PassiveFlickGapTimer; //ticks until the next rest tail flick (120-280, rolled by the authority)
        public bool PassiveStarted;      //authority-only: first-tick direction/leg roll has happened
        public int PassiveAge;           //ticks since spawn, only to give spawn-time HP scaling a grace window
        public int PassiveLifeBaseline;  //life the head spawned with; any drop below it counts as being attacked

        //Tail flick: TailFlickWanted ramps TailFlickAmount 0->1 (curl) / 1->0 (lay back down); every rear body piece
        //and the tail bend an equal share of the sweep, signed by TailFlickSign so the C always curls UPWARD.
        public bool TailFlickWanted;
        public int TailFlickTimer;       //ticks spent curled-or-curling; the authority ends the flick once it's held long enough
        public float TailFlickAmount;
        public int TailFlickSign = -1;

        //Diagnostics (Logs/tsorcRevamp-serpent.log)
        public string LastAction = "init";
        //Client-only diagnostic peaks between log samples; these do not drive AI or need network sync.
        public float DebugBodyMaxStep;
        public float DebugBodyMaxTurn;
        public int DebugBodyMaxTurnIndex;
        public int DebugBodyMaxStepIndex;
        public ulong DebugBodyMaxStepTick;

        //Repeating slither-movement sound cadence (only plays near top speed).
        public int MoveSoundTimer;

        //Tail hide/reveal: 0 = fully collapsed/invisible into the last body segment, 1 = fully out. Idles at 0;
        //ramps to 1 the instant a tail attack starts (so it "pokes out" through Coiling) and back to 0 after.
        public float TailExtend;

        public int ChargeTelegraphTimer;
        public int ChargeTimer;
        public int ChargeCooldown;
        public Vector2 ChargeDirection;

        public int RippleTimer;
        public int RippleCooldown;

        public float SwimWaveTimer;

        //-- Attack state --
        public enum AttackState
        {
            None,
            BiteTelegraph, BiteLunge, BiteRecover,
            PounceTelegraph, PounceLunge, PounceRecover,
            BreathTelegraph, BreathSweep, BreathRecover,
            SpitTelegraph, SpitCombo, SpitRecover,
            CoilTelegraph, CoilBurst, CoilRecover,
            MortarTelegraph, MortarVolley, MortarRecover,
            FissureTelegraph, FissureSlam, FissureRecover,
            MoltTelegraph, MoltErupt, MoltRecover,
            MawInhale, MawLock, MawSnap, MawRecover
        }
        public enum SerpentAttackCard
        {
            Bite,
            Pounce,
            Breath,
            Spit,
            Mortar,
            CoilBurst,
            FeintLunge,
            Fissure,
            AbyssalMolt,
            DevouringMaw
        }
        public AttackState Attack = AttackState.None;
        public int AttackTimer;          //counts down within the current attack phase
        public int AttackCooldown;       //global gap between attacks
        public float AttackAnchorY;      //head Y at telegraph start, so the arch/raise has a stable reference
        public Vector2 LungeVelocity;    //locked at lunge start (Leonhard-style: no homing, fairly dodgeable)
        public float BreathBaseAngle;
        public int SpitVariation;
        public int SpitTick;             //elapsed ticks within the spit combo
        public bool FeintToTailStab;     //below 50% HP: BiteLunge stops short of player and chains into a single fast TailStab
        public bool FissureWaveFired;    //true once FissureSlam has released its forward Destined Death ground wave
        public int MoltCooldown;
        public int MawCooldown;
        public Vector2 MawPreviousMouth;
        //Client-only deduplication of effects when a phase snapshot arrives partway through its timer.
        public AttackState LastAbyssalVisualPhase;

        public bool IsMoltAttack => Attack == AttackState.MoltTelegraph || Attack == AttackState.MoltErupt || Attack == AttackState.MoltRecover;
        public bool IsAbyssalAttack => IsMoltAttack || Attack == AttackState.MawInhale || Attack == AttackState.MawLock || Attack == AttackState.MawSnap || Attack == AttackState.MawRecover;

        //Server/singleplayer-only shuffled grab bag so every move surfaces regularly without immediate repeats.
        public AttackBag<SerpentAttackCard> AttackBag;
        public bool AttackBagPhaseTwo;

        public const int HeadFrameCount = 5;
        public const int MouthFrameTicks = 3;
        public const int MouthTransitionTicks = MouthFrameTicks * (HeadFrameCount - 1);
        public int MouthTransitionTimer;

        public bool IsLunging => Attack == AttackState.BiteLunge || Attack == AttackState.PounceLunge || Attack == AttackState.MawSnap;
        public bool IsTelegraphing =>
            Attack == AttackState.BiteTelegraph || Attack == AttackState.PounceTelegraph ||
            Attack == AttackState.BreathTelegraph || Attack == AttackState.SpitTelegraph ||
            Attack == AttackState.CoilTelegraph || Attack == AttackState.MortarTelegraph ||
            Attack == AttackState.FissureTelegraph || Attack == AttackState.MoltTelegraph ||
            Attack == AttackState.MawInhale || Attack == AttackState.MawLock;
        public bool IsMouthAttackActive =>
            Attack == AttackState.BiteTelegraph || Attack == AttackState.BiteLunge ||
            Attack == AttackState.PounceTelegraph || Attack == AttackState.PounceLunge ||
            Attack == AttackState.BreathTelegraph || Attack == AttackState.BreathSweep ||
            Attack == AttackState.SpitTelegraph || Attack == AttackState.SpitCombo ||
            Attack == AttackState.CoilTelegraph || Attack == AttackState.CoilBurst ||
            Attack == AttackState.MortarTelegraph || Attack == AttackState.MortarVolley ||
            Attack == AttackState.FissureTelegraph || Attack == AttackState.FissureSlam ||
            Attack == AttackState.MawInhale || Attack == AttackState.MawLock || Attack == AttackState.MawSnap;

        //-- AcidBody (below 50% HP): body pieces trail purple dust + acid pools while slithering --
        public int AcidBodyTimer;      //>0 = actively trailing acid
        public int AcidBodyCooldown;

        //The rear half forms one raised arch while the head holds on the ground. OverheadC has a high
        //perch; LowArch keeps the needle lower when the player is alongside the rear half. Both use
        //the same connected socket pose and return to their fixed perch between stings.
        public enum TailStabState { None, Coiling, Aiming, Stabbing, Recover, Retracting }
        public enum TailStabKind
        {
            OverheadC,
            LowArch,
            TailWhip
        }
        public TailStabState TailStab = TailStabState.None;
        public TailStabKind TailStabMode = TailStabKind.OverheadC;
        public int TailStabTimer;
        public int TailStabCooldown;
        public int TailStabCombo;       //stabs performed this cycle
        public Vector2 TailStabTarget;  //locked player pos at aim time
        public Vector2 TailStabTip;     //current driven tail-tip world pos (lerped toward the phase target)
        public Vector2 TailStabAnchor;  //junction (last grounded segment) world center = the arc's base
        public Vector2 TailStabPerchOffset; //server-chosen perch relative to the anchor; fixed between stings
        public Vector2 TailStabRestOffset;  //original tail position relative to the anchor, for a gradual return
        public bool TailStabDamaging;   //true only during the downward stab -> tail contact damage on

        //-- Predator-style hunting cloak + scripted HP-threshold ambush --
        //0 = fully visible; >0 = the alpha the WHOLE chain (every segment reads this off the head) should show.
        //Two different depths: a light cloak while hunting without line of sight, a much deeper one during the
        //scripted ambush below. See SerpentAI's IdleCloakAlpha/AmbushCloakAlpha/CloakCooldownTicks.
        public int CloakAlphaTarget;
        public int CloakTimer;    //ticks remaining in the 7s invisibility window (persists through attacks)
        public int CloakCooldown; //ticks left before the hunting cloak (not the ambush) may trigger again

        //Retreat-then-sneak-attack: at each 30%-of-max-HP step lost, vanish, sneak back in from the shadows,
        //and reveal itself right as the next attack's telegraph begins (see SerpentAI.RunAmbush).
        public enum AmbushState { None, Vanish, Reposition }
        public AmbushState Ambush = AmbushState.None;
        public int AmbushTimer;
        public int AmbushThresholdsTriggered; //how many 30% HP steps have already spent their ambush, so each fires once

        //-- Scripted death: the body stays whole, thrashes, flops, drops loot, lies limp for 6s, then fades --
        //CheckDead() intercepts the killing blow (see below); SerpentAI.RunDeathSequence plays the rest off DeathTimer.
        public bool IsDying;
        public int DeathTimer;          //ticks since the killing blow; synced, and every death phase is a window of it
        public Vector2 DeathAnchor;     //head position at the killing blow; the flail rears and sways around it
        public bool DeathLanded;        //per-machine cosmetic latch so the landing thud plays once; not synced
        //Loot has dropped and the body is just lying there: no boss flag (music, health bar), map icon or hover name.
        public bool IsCorpse => IsDying && DeathTimer > SerpentAI.DeathLootTick;

        /// <summary>DebugMode above-head readout (see IDebugAttackLabel). Reports active attack, tail stab,
        /// charge, ambush, or locomotion state.</summary>
        public string DebugAttackLabel
        {
            get
            {
                if (IsDying)
                {
                    return "Dying";
                }

                if (NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer > 0)
                {
                    return "Staggered";
                }

                if (!Provoked)
                {
                    return "Passive: " + Passive;
                }

                if (Ambush != AmbushState.None)
                {
                    return "Ambush: " + Ambush;
                }

                if (TailStab != TailStabState.None)
                {
                    return "Tail Stab (" + TailStabMode + "): " + TailStab + " #" + (TailStabCombo + 1);
                }

                if (Attack != AttackState.None)
                {
                    if (tsorcRevampWorld.SuperHardMode
                        && (Attack == AttackState.BreathTelegraph || Attack == AttackState.BreathSweep || Attack == AttackState.BreathRecover))
                    {
                        return "Destined Death " + DebugLabels.Humanize(Attack.ToString());
                    }

                    return DebugLabels.Humanize(Attack.ToString());
                }

                if (ChargeTelegraphTimer > 0)
                {
                    return "Charge Telegraph";
                }

                if (ChargeTimer > 0)
                {
                    return "Charging";
                }

                return DebugLabels.Humanize(LastAction);
            }
        }

        public override bool CheckActive()
        {
            return false;
        }

        ///<summary>
        ///Intercepts every killing blow and never lets the vanilla kill through (always returns false). The first time,
        ///it pegs life at 1, stops damage, cancels whatever attack was running, and starts SerpentAI.RunDeathSequence,
        ///which drops the loot itself through NPC.NPCLoot() when the body lands, and removes the chain once it has lain there and faded.
        ///</summary>
        public override bool CheckDead()
        {
            if (!IsDying)
            {
                IsDying = true;
                DeathTimer = 0;
                DeathAnchor = NPC.position;

                //Drop every live state so the corpse isn't posed mid-attack, cloaked, or still in a stagger slide.
                SerpentAI.OnStagger(NPC);
                CloakAlphaTarget = 0;
                CloakTimer = 0;
                Ambush = AmbushState.None;
                AcidBodyTimer = 0;
                NPC.GetGlobalNPC<tsorcRevampGlobalNPC>().StaggerTimer = 0;
                NPC.alpha = 0;
            }

            NPC.life = 1;
            NPC.dontTakeDamage = true;
            NPC.netUpdate = true;

            //A hit on a body piece copies the head's new life (now <= 0) onto that piece, and vanilla silently deletes any
            //NPC at <= 0 life on its next update. One lost link dissolves the whole body and leaves only the head, so
            //every piece is pegged back to 1 along with the head.
            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC piece = Main.npc[i];
                if (piece.active && piece.realLife == NPC.whoAmI && i != NPC.whoAmI)
                {
                    piece.life = 1;
                    piece.dontTakeDamage = true;
                    piece.netUpdate = true;
                }
            }

            return false;
        }

        public override void AI()
        {
            //A dying serpent finishes its sequence (~10s) even if every player is gone.
            if (!IsDying)
            {
                despawnHandler.TargetAndDespawn(NPC.whoAmI);
            }

            //Not a boss until it's been attacked: no boss music or health bar for a snake dozing in the sun. SetDefaults
            //leaves boss=true so spawn-time scaling treats it as one; this flips it off on the first tick and back on
            //(on every machine, from the synced flag) the moment it's provoked. Off again once it's only a corpse.
            NPC.boss = Provoked && !IsCorpse;
            NPC.ShowNameOnHover = !IsDying;

            int[] bodyTypes = SerpentAI.BuildBodyTypes();
            //Base pursuit speed above 50% HP; SerpentAI boosts closing speed further at range and much more below 50% HP.
            SerpentAI.Run(NPC, ModContent.NPCType<GreatSerpentHead>(), bodyTypes, ModContent.NPCType<GreatSerpentTail>(), TotalSegmentCount, 5.2f);

            if (!IsAbyssalAttack)
            {
                LastAbyssalVisualPhase = AttackState.None;
            }

            //Advance the synced visual clock in AI so dedicated servers and clients count the same ticks.
            //FindFrame only reads it; rendering frequency cannot alter the opening sequence.
            if (IsMouthAttackActive)
            {
                if (MouthTransitionTimer > 0)
                {
                    MouthTransitionTimer--;
                }
            }
            else
            {
                MouthTransitionTimer = 0;
            }
        }

        /// <summary>
        /// The serpent's whole decision state. SerpentAI rolls every attack, charge, cross-over, tail stab and ambush
        /// on the server; before this packet existed each machine rolled its own, so a client could animate a bite
        /// while the server breathed fire, and since contact damage resolves against the copy on the victim's own
        /// screen, the lunge that hurt you matched the real one only by coincidence.
        /// <para/>
        /// Timers ride along so a client can keep predicting a committed attack between packets. The three values
        /// locked from the player's position at a transition — LungeVelocity, BreathBaseAngle, TailStabTarget — must
        /// be sent rather than recomputed, or each machine locks a slightly different line. Derived per-tick values
        /// The tail's driven tip and fixed perch/rest offsets also travel with phase snapshots; its anchor and
        /// posed chain are reconstructed from the synced NPC segments.
        /// </summary>
        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write((byte)Attack);
            writer.Write((short)Math.Clamp(AttackTimer, short.MinValue, short.MaxValue));
            writer.Write((short)Math.Clamp(AttackCooldown, short.MinValue, short.MaxValue));
            writer.Write(AttackAnchorY);
            writer.WriteVector2(LungeVelocity);
            writer.Write(BreathBaseAngle);
            writer.Write((byte)Math.Clamp(SpitVariation, 0, byte.MaxValue));
            writer.Write((short)Math.Clamp(SpitTick, 0, short.MaxValue));
            writer.Write((byte)Math.Clamp(MouthTransitionTimer, 0, byte.MaxValue));
            writer.Write(FeintToTailStab);
            writer.Write(FissureWaveFired);
            writer.Write((short)Math.Clamp(MoltCooldown, 0, short.MaxValue));
            writer.Write((short)Math.Clamp(MawCooldown, 0, short.MaxValue));
            writer.WriteVector2(MawPreviousMouth);

            writer.Write((byte)TailStab);
            writer.Write((byte)TailStabMode);
            writer.Write((short)Math.Clamp(TailStabTimer, short.MinValue, short.MaxValue));
            writer.Write((short)Math.Clamp(TailStabCooldown, 0, short.MaxValue));
            writer.Write((byte)Math.Clamp(TailStabCombo, 0, byte.MaxValue));
            writer.WriteVector2(TailStabTarget);
            writer.WriteVector2(TailStabTip);
            writer.WriteVector2(TailStabPerchOffset);
            writer.WriteVector2(TailStabRestOffset);
            writer.Write(TailStabDamaging);
            writer.Write(TailExtend);

            writer.Write((byte)Ambush);
            writer.Write((short)Math.Clamp(AmbushTimer, short.MinValue, short.MaxValue));
            writer.Write((byte)Math.Clamp(AmbushThresholdsTriggered, 0, byte.MaxValue));
            writer.Write((short)Math.Clamp(CloakAlphaTarget, 0, short.MaxValue));
            writer.Write((short)Math.Clamp(CloakTimer, 0, short.MaxValue));
            writer.Write((short)Math.Clamp(CloakCooldown, 0, short.MaxValue));

            writer.Write((short)Math.Clamp(ChargeTelegraphTimer, 0, short.MaxValue));
            writer.Write((short)Math.Clamp(ChargeTimer, 0, short.MaxValue));
            writer.Write((short)Math.Clamp(ChargeCooldown, 0, short.MaxValue));
            writer.WriteVector2(ChargeDirection);

            writer.Write(CrossingOver);
            writer.Write((sbyte)CrossOverDir);
            writer.Write((short)Math.Clamp(CrossOverCooldown, 0, short.MaxValue));
            writer.Write((sbyte)Facing);
            writer.Write((short)Math.Clamp(StuckWanderTimer, 0, short.MaxValue));
            //Drives the give-up wander and then the despawn. Its inputs (line of sight and distance to the target)
            //differ slightly per machine, so without this a client could wander off while the server still pursues.
            writer.Write((short)Math.Clamp(UnreachableTimer, 0, short.MaxValue));

            writer.Write((short)Math.Clamp(AcidBodyTimer, 0, short.MaxValue));
            writer.Write((short)Math.Clamp(AcidBodyCooldown, 0, short.MaxValue));

            writer.Write(IsDying);
            writer.Write((short)Math.Clamp(DeathTimer, 0, short.MaxValue));
            writer.WriteVector2(DeathAnchor);

            //Passive wander. The authority rolls the leg length, direction and flick gaps; clients only run the timers.
            writer.Write(Provoked);
            writer.Write((byte)Passive);
            writer.Write((short)Math.Clamp(PassiveTimer, 0, short.MaxValue));
            writer.Write(PassiveTurnRadius);
            writer.Write((short)Math.Clamp(PassiveFlickGapTimer, 0, short.MaxValue));
            writer.Write((sbyte)WanderDir);
            writer.Write(TailFlickWanted);
            writer.Write((short)Math.Clamp(TailFlickTimer, 0, short.MaxValue));
            writer.Write(TailFlickAmount);
            writer.Write((sbyte)TailFlickSign);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            Attack = (AttackState)reader.ReadByte();
            AttackTimer = reader.ReadInt16();
            AttackCooldown = reader.ReadInt16();
            AttackAnchorY = reader.ReadSingle();
            LungeVelocity = reader.ReadVector2();
            BreathBaseAngle = reader.ReadSingle();
            SpitVariation = reader.ReadByte();
            SpitTick = reader.ReadInt16();
            MouthTransitionTimer = reader.ReadByte();
            FeintToTailStab = reader.ReadBoolean();
            FissureWaveFired = reader.ReadBoolean();
            MoltCooldown = reader.ReadInt16();
            MawCooldown = reader.ReadInt16();
            MawPreviousMouth = reader.ReadVector2();

            TailStab = (TailStabState)reader.ReadByte();
            TailStabMode = (TailStabKind)reader.ReadByte();
            TailStabTimer = reader.ReadInt16();
            TailStabCooldown = reader.ReadInt16();
            TailStabCombo = reader.ReadByte();
            TailStabTarget = reader.ReadVector2();
            TailStabTip = reader.ReadVector2();
            TailStabPerchOffset = reader.ReadVector2();
            TailStabRestOffset = reader.ReadVector2();
            TailStabDamaging = reader.ReadBoolean();
            TailExtend = reader.ReadSingle();

            Ambush = (AmbushState)reader.ReadByte();
            AmbushTimer = reader.ReadInt16();
            AmbushThresholdsTriggered = reader.ReadByte();
            CloakAlphaTarget = reader.ReadInt16();
            CloakTimer = reader.ReadInt16();
            CloakCooldown = reader.ReadInt16();

            ChargeTelegraphTimer = reader.ReadInt16();
            ChargeTimer = reader.ReadInt16();
            ChargeCooldown = reader.ReadInt16();
            ChargeDirection = reader.ReadVector2();

            CrossingOver = reader.ReadBoolean();
            CrossOverDir = reader.ReadSByte();
            CrossOverCooldown = reader.ReadInt16();
            Facing = reader.ReadSByte();
            StuckWanderTimer = reader.ReadInt16();
            UnreachableTimer = reader.ReadInt16();

            AcidBodyTimer = reader.ReadInt16();
            AcidBodyCooldown = reader.ReadInt16();

            IsDying = reader.ReadBoolean();
            DeathTimer = reader.ReadInt16();
            DeathAnchor = reader.ReadVector2();

            Provoked = reader.ReadBoolean();
            Passive = (PassivePhase)reader.ReadByte();
            PassiveTimer = reader.ReadInt16();
            PassiveTurnRadius = reader.ReadSingle();
            PassiveFlickGapTimer = reader.ReadInt16();
            WanderDir = reader.ReadSByte();
            TailFlickWanted = reader.ReadBoolean();
            TailFlickTimer = reader.ReadInt16();
            TailFlickAmount = reader.ReadSingle();
            TailFlickSign = reader.ReadSByte();
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo hurtInfo)
        {
            if (Attack == AttackState.MawSnap)
            {
                target.AddBuff(ModContent.BuffType<DestinedDeath>(), DestinedDeath.DefaultDurationTicks);
                SerpentAI.SpawnAbyssalMawBurst(SerpentAI.MouthPosition(NPC), NPC.velocity.SafeNormalize(Vector2.UnitX));
            }
            else if (Attack == AttackState.BiteLunge)
            {
                target.AddBuff(BuffID.Bleeding, 16 * 60, false);
            }
            else if (Attack == AttackState.PounceLunge)
            {
                // Keep Acid Venom at 5s real duration across Classic, Expert (2x), and Master (2.5x).
                float debuffMultiplier = Main.expertMode ? Main.GameModeInfo.DebuffTimeMultiplier : 1f;
                int venomTicks = Math.Max(1, (int)Math.Round(5f * 60f / debuffMultiplier));
                target.AddBuff(BuffID.Venom, venomTicks, false);
            }
        }

        public override bool ModifyCollisionData(Rectangle victimHitbox, ref int immunityCooldownSlot, ref MultipliableFloat damageMultiplier, ref Rectangle npcHitbox)
        {
            if (Attack != AttackState.MawSnap)
            {
                return false;
            }

            //The bite follows the visible jaws, including the motion between ticks; the ordinary head box
            //would miss the projecting snout and could tunnel past a player at the 20px/t snap speed.
            Vector2 mouth = SerpentAI.MouthPosition(NPC);
            Vector2 forward = LungeVelocity.SafeNormalize(Vector2.UnitX);
            Vector2 previousMouth = MawPreviousMouth;
            if (Vector2.DistanceSquared(previousMouth, mouth) > 96f * 96f)
            {
                previousMouth = mouth;
            }

            float collisionPoint = 0f;
            Vector2 jawRoot = mouth - forward * 30f;
            Vector2 jawTip = mouth + forward * 14f;
            bool intersects = Collision.CheckAABBvLineCollision(victimHitbox.TopLeft(), victimHitbox.Size(), jawRoot, jawTip, 26f * NPC.scale, ref collisionPoint);
            if (!intersects)
            {
                intersects = Collision.CheckAABBvLineCollision(victimHitbox.TopLeft(), victimHitbox.Size(), previousMouth, mouth, 26f * NPC.scale, ref collisionPoint);
            }

            npcHitbox = Rectangle.Empty;
            if (intersects && NPC.damage > 0)
            {
                npcHitbox = victimHitbox;
            }

            return false;
        }

        public override void FindFrame(int frameHeight)
        {
            int frame = 0;

            if (IsDying)
            {
                //Gasping through the flail and flop (jaw cycles frames 2-3-4-3, 5 ticks each), then hangs slack at frame 1.
                frame = 1;
                if (DeathTimer < SerpentAI.DeathLootTick)
                {
                    int[] gaspFrames = { 2, 3, 4, 3 };
                    frame = gaspFrames[(DeathTimer / 5) % gaspFrames.Length];
                }
            }
            else if (Attack == AttackState.MawSnap)
            {
                int snapAge = SerpentAI.MawSnapTicks - AttackTimer;
                frame = Math.Clamp(HeadFrameCount - 1 - snapAge / 4, 0, HeadFrameCount - 1);
            }
            else if (IsMouthAttackActive)
            {
                int openingFrame = HeadFrameCount - 1 - MouthTransitionTimer / MouthFrameTicks;
                frame = Math.Clamp(openingFrame, 1, HeadFrameCount - 1);
            }

            NPC.frame.Y = frameHeight * frame;
        }

        //The rounded 28px rear cap surrounds this socket in every pose. The former y=41 pivot swung
        //the wide attached collar across the body; the separate neck now bridges the two NPC centers.
        static readonly Vector2 HeadDrawOrigin = new Vector2(38f, 64f);
        const float NeckSocketOverlap = 2f;

        internal static Color SuperHardmodeGlowColor(NPC segment)
        {
            //Reuse DemonBase's additive body flash, held at 60% red for the SHM variant.
            //Scale RGB by visibility before clearing alpha so cloak, tail retract, and corpse fades still work.
            float visibility = 1f - segment.alpha / 255f;
            Color glowColor = Color.Red * (0.6f * visibility);
            glowColor.A = 0;
            return glowColor;
        }

        internal static void DrawSuperHardmodeSegmentGlow(SpriteBatch spriteBatch, NPC segment, Vector2 screenPos)
        {
            if (!tsorcRevampWorld.SuperHardMode || Main.dedServ)
            {
                return;
            }

            Texture2D texture = TextureAssets.Npc[segment.type].Value;
            Vector2 drawPosition = segment.Center - screenPos + new Vector2(0f, segment.gfxOffY);
            Vector2 origin = segment.frame.Size() * 0.5f;
            SpriteEffects effects = SpriteEffects.None;
            if (segment.spriteDirection == 1)
            {
                effects = SpriteEffects.FlipHorizontally;
            }

            Color glowColor = SuperHardmodeGlowColor(segment);
            spriteBatch.Draw(texture, drawPosition, segment.frame, glowColor, segment.rotation, origin, segment.scale, effects, 0f);
        }

        public override void DrawBehind(int index)
        {
            Main.instance.DrawCacheNPCsBehindNonSolidTiles.Add(index);
        }

        //Full custom draw (returns false): sprite echoes during the bite/pounce lunges, same convention as
        //LeonhardPhase2.PreDraw, then the real head using a pivot that stays correct under rotation.
        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            Texture2D texture = TextureAssets.Npc[NPC.type].Value;

            //Aim changes requested facing before rotation catches up, especially in raised telegraphs.
            //Use the rendered forward X instead, keeping the eye above the jaw throughout that turn.
            float renderedForwardX = (float)Math.Sin(NPC.rotation);
            SpriteEffects effects = SpriteEffects.None;
            if (renderedForwardX > 0f)
            {
                effects = SpriteEffects.FlipHorizontally;
            }
            Color headColor = NPC.GetAlpha(drawColor);

            int firstBodyIndex = (int)NPC.ai[0];
            if (firstBodyIndex >= 0 && firstBodyIndex < Main.maxNPCs)
            {
                NPC firstBody = Main.npc[firstBodyIndex];
                if (firstBody.active && firstBody.type == ModContent.NPCType<GreatSerpentBody>() && (int)firstBody.ai[1] == NPC.whoAmI)
                {
                    Vector2 neckDirection = NPC.Center - firstBody.Center;
                    float neckDistance = neckDirection.Length();

                    if (neckDistance > 0.01f)
                    {
                        //This decorative sleeve follows the actual body joint, independently of head aim.
                        //The short body-width sleeve overlaps both centers by 2px; the skull's rounded cap
                        //covers the remaining joint without a long collar projecting out behind it.
                        string neckPath = UsefulFunctions.RefactorableFilepath(typeof(GreatSerpentHead)) + "_Neck";
                        Texture2D neckTexture = ModContent.Request<Texture2D>(neckPath).Value;
                        Vector2 neckPosition = (NPC.Center + firstBody.Center) * 0.5f - screenPos;
                        float neckRotation = neckDirection.ToRotation() + MathHelper.PiOver2;
                        float neckLength = neckDistance + NeckSocketOverlap * NPC.scale * 2f;
                        Vector2 neckScale = new Vector2(NPC.scale, neckLength / neckTexture.Height);
                        Vector2 neckOrigin = new Vector2(neckTexture.Width / 2f, neckTexture.Height / 2f);
                        float neckForwardX = (float)Math.Sin(neckRotation);
                        SpriteEffects neckEffects = SpriteEffects.None;
                        if (neckForwardX > 0f)
                        {
                            neckEffects = SpriteEffects.FlipHorizontally;
                        }

                        spriteBatch.Draw(neckTexture, neckPosition, null, headColor, neckRotation, neckOrigin, neckScale, neckEffects, 0f);
                        if (tsorcRevampWorld.SuperHardMode)
                        {
                            Color neckGlowColor = SuperHardmodeGlowColor(NPC);
                            spriteBatch.Draw(neckTexture, neckPosition, null, neckGlowColor, neckRotation, neckOrigin, neckScale, neckEffects, 0f);
                        }
                    }
                }
            }

            if (IsLunging)
            {
                //When cloaked, draw a ghostly violet-white phantom afterimage trail ignoring cloak alpha so the strike
                //reads clearly in the dark (Phantom / Cloak Double-Strike synergy).
                bool cloakedLunge = CloakAlphaTarget > 0;
                Color baseColor = headColor;
                float trailOpacity = 0.6f;
                if (cloakedLunge)
                {
                    baseColor = new Color(205, 130, 255);
                    trailOpacity = 0.5f;
                }

                for (int k = 0; k < NPC.oldPos.Length; k++)
                {
                    Vector2 drawPos = NPC.oldPos[k] + new Vector2(NPC.width / 2f, NPC.height / 2f) - screenPos;
                    float trailFade = (float)(NPC.oldPos.Length - k) / NPC.oldPos.Length;
                    Color color = baseColor * trailFade * trailOpacity;
                    spriteBatch.Draw(texture, drawPos, NPC.frame, color, NPC.rotation, HeadDrawOrigin, NPC.scale, effects, 0f);
                }
            }

            spriteBatch.Draw(texture, NPC.Center - screenPos, NPC.frame, headColor, NPC.rotation, HeadDrawOrigin, NPC.scale, effects, 0f);
            if (tsorcRevampWorld.SuperHardMode)
            {
                Color headGlowColor = SuperHardmodeGlowColor(NPC);
                spriteBatch.Draw(texture, NPC.Center - screenPos, NPC.frame, headGlowColor, NPC.rotation, HeadDrawOrigin, NPC.scale, effects, 0f);
            }

            if (Attack == AttackState.MawInhale || Attack == AttackState.MawLock || Attack == AttackState.MawSnap)
            {
                float flashStrength = 0.3f;
                if (Attack == AttackState.MawLock)
                {
                    flashStrength = 0.45f + 0.15f * (float)Math.Sin(AttackTimer * 0.8f);
                }
                else if (Attack == AttackState.MawSnap)
                {
                    flashStrength = 0.65f;
                }

                Color mawFlash = new Color(255, 130, 110, 0) * flashStrength;
                spriteBatch.Draw(texture, NPC.Center - screenPos, NPC.frame, mawFlash, NPC.rotation, HeadDrawOrigin, NPC.scale, effects, 0f);
            }

            return false;
        }

        //No boss icon on the map for a corpse.
        public override void BossHeadSlot(ref int index)
        {
            if (IsCorpse)
            {
                index = -1;
            }
        }

        public override void ModifyTypeName(ref string typeName)
        {
            if (tsorcRevampWorld.SuperHardMode)
            {
                typeName = Language.GetTextValue("Mods.tsorcRevamp.NPCs.GreatSerpentHead.SHMDisplayName");
            }
        }

        public override void ModifyNPCLoot(NPCLoot npcLoot)
        {
            //SHM ("Great Abyssal Serpent"): drops OolacileSerpentBag (35,000 first-bag Dark Souls + Abyssal Fang).
            LeadingConditionRule shmRule = new LeadingConditionRule(tsorcRevamp.tsorcItemDropRuleConditions.SuperHardmodeRule);
            shmRule.OnSuccess(ItemDropRule.BossBag(ModContent.ItemType<OolacileSerpentBag>()));
            npcLoot.Add(shmRule);

            //PHM and Hardmode ("Great Serpent"): drops GreatSerpentBag (Great Serpent Souls + 3 Holy War Elixirs). The
            //first-open Dark Souls are per player (bagsOpened) and pinned to the PHM value in VanillaBossBag.GiveDarkSouls,
            //so a Hardmode kill pays out exactly like a PHM one.
            LeadingConditionRule phmRule = new LeadingConditionRule(new NonSuperHardmodeRule());
            phmRule.OnSuccess(ItemDropRule.BossBag(ModContent.ItemType<GreatSerpentBag>()));
            npcLoot.Add(phmRule);
        }

        public override void OnKill()
        {
            //Record the kill in NewSlain so the one-time PHM Dark Soul bonus only drops once.
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                NPCDefinition definition = new NPCDefinition(NPC.type);
                if (!tsorcRevampWorld.NewSlain.ContainsKey(definition))
                {
                    tsorcRevampWorld.NewSlain.Add(definition, 1);
                    if (Main.netMode == NetmodeID.Server)
                    {
                        NetMessage.SendData(MessageID.WorldData);
                    }
                }
            }
        }

        //Poise break: cancel whatever SerpentAI was mid-doing so the flop doesn't fight leftover state.
        //Also strips the cloak -- a staggered flop should always be fully visible, win or lose.
        public void OnStagger(NPC npc)
        {
            SerpentAI.OnStagger(npc);
            CloakAlphaTarget = 0;
            CloakTimer = 0;
            npc.alpha = 0;
        }
    }
}
