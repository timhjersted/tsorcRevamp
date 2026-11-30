using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;

namespace tsorcRevamp.Gores
{
    ///<summary>
    ///Dark-gray smoke gores kicked up by Gravelord Nito's Overhead Cleave slam cloud (see NitoSlamCloud).
    ///Reuses the mod's Cloud Gore 1/2/3 sheets via Texture override and tints them through GetAlpha,
    ///mirroring ChaosImpactCloud without adding new texture assets.
    ///</summary>
    public abstract class NitoImpactCloud : ModGore
    {
        public override void SetStaticDefaults()
        {
            // Drift and thin out like smoke rather than tumbling like solid debris.
            UpdateType = Terraria.ID.GoreID.Smoke1;
        }

        public override Color? GetAlpha(Gore gore, Color lightColor)
        {
            // Dark ash-gray floor dust torn up by Nito's heavy greatsword slam; alpha fade follows vanilla's smoke schedule.
            float fade = 1f - gore.alpha / 255f;
            return new Color(58, 56, 62) * fade;
        }
    }

    public class NitoImpactCloud1 : NitoImpactCloud
    {
        public override string Texture => "tsorcRevamp/Gores/Cloud Gore 1";
    }

    public class NitoImpactCloud2 : NitoImpactCloud
    {
        public override string Texture => "tsorcRevamp/Gores/Cloud Gore 2";
    }

    public class NitoImpactCloud3 : NitoImpactCloud
    {
        public override string Texture => "tsorcRevamp/Gores/Cloud Gore 3";
    }

    ///<summary>
    ///Black smoke puffed out of Barrowlord Ossric on arrival and death. Behaves like real smoke: shoots out,
    ///slows hard under drag, rises and swells as it thins, with a little turbulent wobble; never rotates.
    ///Ignores tiles. Lives exactly one play of its 6-frame sheet, so it ends on its last frame. With 0.96
    ///drag over that 48-tick life the outward travel is TravelPerStartSpeed (~21.5) x the starting speed.
    ///</summary>
    public class NitoDeathSmoke : ModGore
    {
        public const float Drag = 0.96f;
        // Travel over one life: (1 - 0.96^48) / 0.04 = 21.5 px per 1 px/tick of starting speed.
        public const float TravelPerStartSpeed = 21.5f;
        public const float SpeedFor20Tiles = 320f / TravelPerStartSpeed;

        // Black smoke burst sheet: 6 frames stacked vertically, 96x96 each, chunky pixel art. Spawners multiply
        // their scale by SizeScale (a whole number, so pixels stay square-crisp) to get ~80-120px clouds.
        public const int FrameCount = 6;
        public const int FrameWidth = 96;
        public const int FrameHeight = 96;
        public const float SizeScale = 2f;

        // 8 ticks per frame keeps the puff moving briskly; the cloud dies the tick its last frame ends.
        public const int TicksPerFrame = 8;
        public const int LifeTicks = FrameCount * TicksPerFrame;

        // Buoyancy: px/tick^2 of upward push. Against 0.96 drag it settles at a ~0.6 px/tick rise.
        public const float RiseAcceleration = 0.025f;
        // Turbulence: random velocity nudge per tick, px/tick, so neighbouring puffs drift apart unevenly.
        public const float Turbulence = 0.06f;
        // Expansion: scale gained per tick, as a fraction of the current scale (~1.6x by the end of its life).
        public const float SwellPerTick = 0.01f;

        public override void OnSpawn(Gore gore, Terraria.DataStructures.IEntitySource source)
        {
            gore.timeLeft = LifeTicks;
            gore.alpha = 0;
            gore.Frame = new Terraria.DataStructures.SpriteFrame(1, FrameCount);
        }

        // Returning false skips vanilla's update, so there is no gravity and no tile collision.
        public override bool Update(Gore gore)
        {
            gore.timeLeft--;
            if (gore.timeLeft <= 0)
            {
                gore.active = false;
                return false;
            }

            // Purely visual and client-side, so Main.rand turbulence is fine here.
            gore.position += gore.velocity;
            gore.velocity *= Drag;
            gore.velocity.Y -= RiseAcceleration;
            gore.velocity += Main.rand.NextVector2Circular(Turbulence, Turbulence);

            // Swell around the cloud's centre: grow the scale, then shift the top-left position back by half
            // the growth in drawn size so the puff expands in place instead of creeping down-right.
            float scaleGain = SwellPerTick * gore.scale;
            gore.scale += scaleGain;
            gore.position -= new Vector2(FrameWidth, FrameHeight) * scaleGain * 0.5f;

            // The sheet plays through its 6 frames once over the cloud's life, TicksPerFrame each, so it
            // puffs open, curls out and breaks into wisps. The art already thins itself out, so the cloud
            // stays fully opaque and only fades across the final frame instead of washing out early.
            int ageTicks = LifeTicks - gore.timeLeft;
            int frameIndex = ageTicks / TicksPerFrame;
            if (frameIndex > FrameCount - 1)
            {
                frameIndex = FrameCount - 1;
            }
            gore.Frame.CurrentRow = (byte)frameIndex;

            int lastFrameStart = (FrameCount - 1) * TicksPerFrame;
            float lastFrameProgress = MathHelper.Clamp((ageTicks - lastFrameStart) / (float)TicksPerFrame, 0f, 1f);
            gore.alpha = (int)(255f * lastFrameProgress);
            return false;
        }

        // Full brightness regardless of lighting (he dies in a dark dungeon); the sprite's own colours are black.
        public override Color? GetAlpha(Gore gore, Color lightColor)
        {
            float fade = 1f - gore.alpha / 255f;
            return Color.White * fade;
        }
    }
}
