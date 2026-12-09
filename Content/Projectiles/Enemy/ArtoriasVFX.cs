using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.ModLoader;

namespace tsorcRevamp.Content.Projectiles.Enemy
{
    internal static class ArtoriasVFX
    {
        const string EffectRoot = "tsorcRevamp/Effects/";
        const string NoiseRoot = "tsorcRevamp/Textures/Noise/";

        static Asset<Effect> boundaryEffect;
        static Asset<Effect> swordSwipeEffect;
        static Asset<Effect> impactEffect;
        static Asset<Effect> impactCoreEffect;
        static Asset<Effect> eruptionEffect;
        static Asset<Effect> projectileEffect;
        static Asset<Effect> boomerangEffect;
        static Asset<Effect> boomerangOrbitEffect;
        static Asset<Effect> boomerangTrailEffect;
        static Asset<Effect> tendrilEffect;
        static Asset<Effect> tendrilReachEffect;
        static Asset<Effect> tendrilHandEffect;
        static Asset<Effect> mantleEffect;
        static Asset<Effect> purpleFireEffect;
        static Asset<Effect> floorFireEffect;
        static Asset<Effect> homingVolleyEffect;
        static Asset<Effect> nebulaCrescentEffect;

        static Asset<Texture2D> smoothNoise;
        static Asset<Texture2D> brokenNoise;
        static Asset<Texture2D> circleGradient;
        static Asset<Texture2D> radialGlow;
        static Asset<Texture2D> cracks;
        static Asset<Texture2D> windstreak;
        static Asset<Texture2D> tendrilCoreMask;
        static Asset<Texture2D> smoke;
        static Asset<Texture2D> roundSmoke;
        static Asset<Texture2D> aura;
        static Asset<Texture2D> spiral;
        static Asset<Texture2D> flare;
        static Asset<Texture2D> abyssFog;
        static Asset<Texture2D> turbulentNoise;
        static Asset<Texture2D> marbleNoise;
        static Asset<Texture2D> slashFibers;
        static Asset<Texture2D> particleFire1;
        static Asset<Texture2D> particleFire2;
        static Asset<Texture2D> particleFlame1;
        static Asset<Texture2D> particleFlame3;
        static Asset<Texture2D> particleTrace3;

        static readonly Color VoidBlack = new(7, 5, 15);
        static readonly Color AbyssIndigo = new(53, 36, 111);
        static readonly Color AbyssViolet = new(112, 62, 164);
        static readonly Color KnightSilver = new(205, 224, 235);
        static readonly Color DangerMagenta = new(226, 64, 162);
        static readonly float[] ImpaleTendrilAngles =
        {
            -2.82f, -1.88f, -0.92f, 0.18f, 1.25f
        };

        static void LoadAssets()
        {
            boundaryEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasAbyssBoundary", AssetRequestMode.ImmediateLoad);
            swordSwipeEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasSwordSwipe", AssetRequestMode.ImmediateLoad);
            impactEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasAbyssImpact", AssetRequestMode.ImmediateLoad);
            impactCoreEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasAbyssImpactCore", AssetRequestMode.ImmediateLoad);
            eruptionEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasAbyssEruption", AssetRequestMode.ImmediateLoad);
            projectileEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasAbyssProjectile", AssetRequestMode.ImmediateLoad);
            boomerangEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasBoomerang", AssetRequestMode.ImmediateLoad);
            boomerangOrbitEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasBoomerangOrbit", AssetRequestMode.ImmediateLoad);
            boomerangTrailEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasBoomerangTrail", AssetRequestMode.ImmediateLoad);
            tendrilEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasAbyssTendril", AssetRequestMode.ImmediateLoad);
            tendrilReachEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasAbyssTendrilReach", AssetRequestMode.ImmediateLoad);
            tendrilHandEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasAbyssHand", AssetRequestMode.ImmediateLoad);
            mantleEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasAbyssMantle", AssetRequestMode.ImmediateLoad);
            purpleFireEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasPurpleFire", AssetRequestMode.ImmediateLoad);
            floorFireEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasFloorFire", AssetRequestMode.ImmediateLoad);
            homingVolleyEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasHomingVolley", AssetRequestMode.ImmediateLoad);
            nebulaCrescentEffect ??= ModContent.Request<Effect>(EffectRoot + "ArtoriasNebulaCrescent", AssetRequestMode.ImmediateLoad);

            smoothNoise ??= ModContent.Request<Texture2D>(NoiseRoot + "T_VFX_NoiseF1", AssetRequestMode.ImmediateLoad);
            brokenNoise ??= ModContent.Request<Texture2D>(NoiseRoot + "T_VFX_Noise41", AssetRequestMode.ImmediateLoad);
            circleGradient ??= ModContent.Request<Texture2D>(NoiseRoot + "T_Gradient_circle22", AssetRequestMode.ImmediateLoad);
            radialGlow ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Particles/circle_05_a", AssetRequestMode.ImmediateLoad);
            cracks ??= ModContent.Request<Texture2D>(NoiseRoot + "T_Cracks336", AssetRequestMode.ImmediateLoad);
            windstreak ??= ModContent.Request<Texture2D>(NoiseRoot + "T_Windstreak3", AssetRequestMode.ImmediateLoad);
            tendrilCoreMask ??= ModContent.Request<Texture2D>(NoiseRoot + "T_Wave66", AssetRequestMode.ImmediateLoad);
            smoke ??= ModContent.Request<Texture2D>(NoiseRoot + "T_smoke_b7", AssetRequestMode.ImmediateLoad);
            roundSmoke ??= ModContent.Request<Texture2D>(NoiseRoot + "T_VFX_RoundSmoke71", AssetRequestMode.ImmediateLoad);
            aura ??= ModContent.Request<Texture2D>(NoiseRoot + "T_Aurax44", AssetRequestMode.ImmediateLoad);
            spiral ??= ModContent.Request<Texture2D>(NoiseRoot + "T_VFX_Spiral07", AssetRequestMode.ImmediateLoad);
            flare ??= ModContent.Request<Texture2D>(NoiseRoot + "T_VFX_Flare_666", AssetRequestMode.ImmediateLoad);
            abyssFog ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/AbyssFog", AssetRequestMode.ImmediateLoad);
            turbulentNoise ??= ModContent.Request<Texture2D>(NoiseRoot + "TurbulentNoise", AssetRequestMode.ImmediateLoad);
            marbleNoise ??= ModContent.Request<Texture2D>(NoiseRoot + "T_MarbleNoise_tiled", AssetRequestMode.ImmediateLoad);
            slashFibers ??= ModContent.Request<Texture2D>(NoiseRoot + "Vein_04-512x512", AssetRequestMode.ImmediateLoad);
            particleFire1 ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Particles/fire_01_a", AssetRequestMode.ImmediateLoad);
            particleFire2 ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Particles/fire_02_a", AssetRequestMode.ImmediateLoad);
            particleFlame1 ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Particles/flame_01_a", AssetRequestMode.ImmediateLoad);
            particleFlame3 ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Particles/flame_03_a", AssetRequestMode.ImmediateLoad);
            particleTrace3 ??= ModContent.Request<Texture2D>("tsorcRevamp/Textures/Particles/trace_03_a", AssetRequestMode.ImmediateLoad);
        }

        internal static void DrawBoundary(Vector2 center, float radius, float halfWidth, float opacity, bool warning)
        {
            LoadAssets();
            // Extend well beyond the 800px arena so the forbidden side reads as a continuous
            // abyss field rather than a detached tire-shaped strip. The bright inner seam still
            // follows the exact lethal ring center and 40px half-width.
            float outerReach = System.Math.Max(radius + 1600f, 2400f);
            Vector2 size = Vector2.One * outerReach * 2f;
            if (!warning)
            {
                Draw(boundaryEffect, "ArtoriasAbyssBoundaryShroud", turbulentNoise, turbulentNoise,
                    center, size, 0f, new Color(1, 0, 5), new Color(42, 10, 70),
                    new Color(128, 40, 164), opacity,
                    0f, radius, halfWidth, BlendState.AlphaBlend);
            }

            Draw(boundaryEffect, "ArtoriasAbyssBoundaryEdge", turbulentNoise, turbulentNoise,
                center, size, 0f, new Color(9, 2, 20), warning ? DangerMagenta : new Color(142, 34, 190),
                warning ? new Color(255, 94, 190) : new Color(226, 106, 238), warning ? opacity * 0.72f : opacity * 0.82f,
                warning ? 1f : 0f, radius, halfWidth, BlendState.Additive);
        }

        internal static void DrawDetonation(Vector2 center, float radius, float progress, float opacity, bool active,
            float rotation = 0f)
        {
            EnemyVFX.DrawVoidExplosion(center, radius, progress, opacity, active,
                new Color(5, 1, 14), new Color(86, 20, 146),
                new Color(226, 52, 166), new Color(246, 232, 255), rotation: rotation);
        }

        internal static void DrawImpactBlast(Vector2 center, float radius, float progress, float opacity)
        {
            LoadAssets();
            float bloom = MathHelper.SmoothStep(0f, 1f,
                MathHelper.Clamp(progress / 0.30f, 0f, 1f));
            float pulse = 0.96f + 0.04f * (float)System.Math.Sin(
                Main.GlobalTimeWrappedHourly * 11f);
            Vector2 exactSize = Vector2.One * radius * 2f;

            // The subdued full-radius layer is present from the first hostile frame. Brighter
            // inner layers expand through it, so the move reads as an explosion without drawing
            // a geometric ring around its circular collision volume.
            // 4px blocks: the blast quad is ~450px of soft smoke, where 2-3px filters are too fine to read (previewed).
            const float BlastPixelBlock = 4f;
            Draw(impactEffect, "ArtoriasAbyssImpactBody", roundSmoke, brokenNoise,
                center, exactSize * pulse, 0f, VoidBlack, new Color(48, 20, 88), KnightSilver,
                opacity * 0.52f, progress, 1f, 1f, BlendState.AlphaBlend, pixelBlockSize: BlastPixelBlock);
            Draw(impactEffect, "ArtoriasAbyssImpactBody", smoke, brokenNoise,
                center - new Vector2(0f, 3f),
                exactSize * MathHelper.Lerp(0.68f, 1.04f, bloom), -0.16f,
                VoidBlack, AbyssViolet, KnightSilver,
                opacity * 0.68f, progress, 1f, 1f, BlendState.AlphaBlend, pixelBlockSize: BlastPixelBlock);
            Draw(impactCoreEffect, "ArtoriasAbyssImpactCore", roundSmoke, brokenNoise,
                center, exactSize * MathHelper.Lerp(0.38f, 0.82f, bloom), 0.10f,
                VoidBlack, AbyssViolet, DangerMagenta,
                opacity * 0.72f, progress, 1f, 1f, BlendState.Additive, pixelBlockSize: BlastPixelBlock);
            Draw(impactCoreEffect, "ArtoriasAbyssImpactCore", flare, brokenNoise,
                center, exactSize * MathHelper.Lerp(0.24f, 0.70f, bloom), -0.08f,
                VoidBlack, DangerMagenta, KnightSilver,
                opacity * MathHelper.Lerp(1f, 0.56f, progress),
                progress, 1f, 1f, BlendState.Additive, pixelBlockSize: BlastPixelBlock);
        }

        internal static void DrawGroundRift(Vector2 center, Vector2 size, float progress, float opacity)
        {
            LoadAssets();
            // 2x2 gameplay-pixel filter, like the AbyssShard portal in the same .fx.
            Draw(eruptionEffect, "ArtoriasGroundRift", cracks, brokenNoise,
                center, size, 0f, VoidBlack, AbyssViolet, KnightSilver, opacity,
                progress, 1f, 1f, BlendState.Additive, pixelBlockSize: 2f);
        }

        internal static void DrawEruption(Vector2 center, Vector2 size, float progress, float opacity)
        {
            LoadAssets();
            // 4px blocks: the eruption is a smooth glowing column (160-420px tall at Jump Slash / Pillar size), and a 2px
            // filter on smooth gradients that large renders indistinguishable from unfiltered (previewed).
            Draw(eruptionEffect, "ArtoriasAbyssEruption", smoke, brokenNoise,
                center, size, 0f, VoidBlack, AbyssViolet, KnightSilver, opacity,
                progress, 1f, 1f, BlendState.Additive, pixelBlockSize: 4f);
        }

        internal static void DrawCrescent(Vector2 center, float rotation, Vector2 size, bool returning, float opacity)
        {
            LoadAssets();
            Color mid = returning ? DangerMagenta : AbyssViolet;
            Draw(projectileEffect, "ArtoriasCrescent", circleGradient, brokenNoise,
                center, size, rotation, VoidBlack, mid, KnightSilver, opacity,
                0f, returning ? 1f : 0f, returning ? -1f : 1f, BlendState.Additive);
        }

        internal static void DrawSwordSwipe(Vector2 center, float rotation, Vector2 size,
            float progress, float opacity)
        {
            DrawSwordSwipe(center, rotation, size, progress, opacity, new Color(8, 2, 20), new Color(102, 32, 176), new Color(232, 68, 198));
        }

        /// <summary>The same sword swipe in another palette: dark = body shadow, mid = heat band, core = the edge.</summary>
        internal static void DrawSwordSwipe(Vector2 center, float rotation, Vector2 size,
            float progress, float opacity, Color darkColor, Color midColor, Color coreColor)
        {
            LoadAssets();
            // 2px blocks, not the 5px default: that is the block size the arc was tuned at in the
            // offline preview (AbyssSlashArcV2), and the shader's PixelateShaderUV reads it via
            // PixelGrid.
            Draw(swordSwipeEffect, "ArtoriasSwordSwipe", marbleNoise, slashFibers,
                center, size, rotation, darkColor, midColor,
                coreColor, opacity, progress, 1f, 1f,
                BlendState.AlphaBlend, fullTexture: true, pixelBlockSize: 2f);
        }

        internal static void DrawOrb(Vector2 center, Vector2 size, float rotation,
            float stateIntensity, float opacity)
        {
            LoadAssets();
            Draw(projectileEffect, "ArtoriasOrb", spiral, brokenNoise,
                center, size, rotation, VoidBlack, AbyssViolet, KnightSilver, opacity,
                0f, stateIntensity, 1f, BlendState.Additive);
        }

        internal static void DrawAbyssShardPortal(Vector2 center, Vector2 size, float progress,
            float opacity, float phase)
        {
            LoadAssets();
            Draw(eruptionEffect, "ArtoriasAbyssShardPortal", smoothNoise, turbulentNoise,
                center, size, 0f, new Color(5, 1, 14), new Color(92, 26, 154),
                new Color(242, 226, 255), opacity, progress, 1f, phase,
                BlendState.AlphaBlend, fullTexture: true, pixelBlockSize: 2f);
        }

        internal static void DrawHomingVolleyOrb(Vector2 center, Vector2 size, float rotation,
            float stateIntensity, float opacity)
        {
            LoadAssets();
            Draw(homingVolleyEffect, "ArtoriasHomingVolleyOrb", marbleNoise, turbulentNoise,
                center, size, rotation, new Color(5, 1, 14), new Color(122, 28, 186),
                new Color(224, 176, 246), opacity, stateIntensity, stateIntensity, 1f,
                BlendState.AlphaBlend, fullTexture: true, pixelBlockSize: 2f);
        }

        internal static void DrawProjectileTrail(Vector2 center, float rotation, Vector2 size,
            float stateIntensity, float opacity)
        {
            LoadAssets();
            Draw(projectileEffect, "ArtoriasProjectileTrail", windstreak, smoothNoise,
                center, size, rotation, VoidBlack, AbyssViolet, KnightSilver, opacity,
                0f, stateIntensity, 1f, BlendState.Additive);
        }

        internal static void DrawTransitionFlash(Vector2 center, Vector2 size, float progress, float opacity)
        {
            LoadAssets();
            Draw(projectileEffect, "ArtoriasTurnFlash", flare, brokenNoise,
                center, size, 0f, VoidBlack, DangerMagenta, KnightSilver, opacity,
                progress, 1f, 1f, BlendState.Additive);
        }

        internal static void DrawTravelingPurpleFire(Vector2 center, Vector2 size,
            float direction, float progress, float opacity)
        {
            LoadAssets();
            float time = Main.GlobalTimeWrappedHourly;
            float sway = (float)System.Math.Sin(time * 5.8f + center.X * 0.018f) * 0.10f;
            Color shadow = new(10, 2, 22);
            Color violet = new(112, 28, 190);
            Color magenta = new(224, 44, 190);
            Color hot = new(232, 196, 255);

            Draw(purpleFireEffect, "ArtoriasPurpleFireBody", particleFire2, turbulentNoise,
                center - new Vector2(direction * 5f, 4f), size * new Vector2(1.22f, 1.10f),
                sway * direction, shadow, violet, magenta, opacity * 0.76f,
                progress, 1f, direction, BlendState.AlphaBlend, fullTexture: true);
            Draw(purpleFireEffect, "ArtoriasPurpleFireBody", particleFire1, turbulentNoise,
                center + new Vector2(direction * 3f, 1f), size,
                -sway * 0.72f, shadow, magenta, hot, opacity * 0.62f,
                progress, 1f, -direction, BlendState.AlphaBlend, fullTexture: true);
            Draw(purpleFireEffect, "ArtoriasPurpleFireCore", particleFlame3, turbulentNoise,
                center - new Vector2(direction * 2f, 2f), size * new Vector2(0.68f, 0.92f),
                sway * 0.55f, shadow, magenta, hot, opacity * 0.86f,
                progress, 1f, direction, BlendState.Additive, fullTexture: true);
            Draw(purpleFireEffect, "ArtoriasPurpleFireCore", particleFlame1, turbulentNoise,
                center + new Vector2(direction * 4f, 5f), size * new Vector2(0.48f, 0.70f),
                -sway * 0.35f, shadow, new Color(174, 58, 230), hot, opacity * 0.58f,
                progress, 1f, -direction, BlendState.Additive, fullTexture: true);
        }

        internal static void DrawHomingFlameWisp(Vector2 center, Vector2 direction,
            float intensity, float opacity, float width, float length)
        {
            LoadAssets();
            direction = direction.SafeNormalize(Vector2.UnitX);
            float rotation = direction.ToRotation() - MathHelper.PiOver2;
            Draw(homingVolleyEffect, "ArtoriasHomingVolleyWake", smoothNoise, turbulentNoise,
                center, new Vector2(width, length), rotation,
                new Color(4, 1, 12), new Color(112, 24, 180), new Color(224, 164, 246),
                opacity, intensity, intensity, 1f,
                BlendState.AlphaBlend, fullTexture: true, pixelBlockSize: 2f);
        }

        internal static void DrawFloorFlame(Texture2D texture, Rectangle frame,
            Vector2 center, Vector2 size, float direction, float progress,
            float opacity, float seed)
        {
            LoadAssets();
            DrawBoomerang(floorFireEffect, "ArtoriasFloorFire", texture, frame,
                turbulentNoise.Value, center, size, 0f,
                new Color(11, 2, 24), new Color(132, 26, 206),
                new Color(244, 116, 226), opacity, progress, 1f,
                direction, seed, SamplerState.LinearClamp,
                direction < 0f ? SpriteEffects.FlipHorizontally : SpriteEffects.None);
        }

        internal static void DrawBoomerangCore(Texture2D texture, Rectangle frame,
            Vector2 center, float rotation, Vector2 size, bool returning,
            float curveDirection, float opacity, bool aura)
        {
            LoadAssets();
            Color mid = returning ? new Color(232, 54, 186) : new Color(152, 72, 242);
            DrawBoomerang(boomerangEffect, "ArtoriasBoomerangCore", texture, frame, brokenNoise.Value,
                center, size, rotation, new Color(30, 6, 58), mid, new Color(242, 234, 255),
                opacity, 0f, returning ? 1f : 0f, curveDirection, aura ? 0f : 1f,
                aura ? SamplerState.LinearClamp : SamplerState.PointClamp);
        }

        // Spiral Fan's spinning crescent: the AbyssSlash sprite through a 2px-pixelated premultiplied
        // technique instead of DrawBoomerangCore's crisp additive pass (which Boomerang Crescent still
        // uses). The frame is padded 8 texels left AND right (symmetric, so the spin pivot stays the
        // frame centre) because the sprite touches x=165 of its 170px frame, and the one-block glow
        // past that edge needs room inside the quad. NOT padded vertically: that would sample the
        // neighbouring sheet frames and draw their glow as stray specks; the sprite has 8-18 empty rows.
        /// <summary>Spiral Fan's spinning blade: a procedural crescent of churning abyss nebula (ArtoriasNebulaCrescent.fx),
        /// opening toward +x before <paramref name="rotation"/>. <paramref name="phase"/> (0..1) offsets its noise so a
        /// ring of crescents never shows the same pattern. Premultiplied, 2px pixel filter.</summary>
        internal static void DrawNebulaCrescent(Vector2 center, float rotation, float size, float phase, float opacity)
        {
            LoadAssets();
            // The full TurbulentNoise texture is the quad, so the shader's coords are already 0..1 across it.
            Draw(nebulaCrescentEffect, "ArtoriasNebulaCrescent", turbulentNoise, smoothNoise,
                center, new Vector2(size, size), rotation, VoidBlack, new Color(138, 52, 226),
                new Color(226, 196, 255), opacity, 0f, 1f, phase, BlendState.AlphaBlend,
                fullTexture: true, pixelBlockSize: 2f);
        }

        // Two passes: a solid pixelated underlay (fixes "too translucent" - pure additive can never
        // occlude, vfx-shader-tips §43), then the original crisp additive spiral on top at reduced
        // opacity so the counter-rotating arms stay readable instead of melting into the solid body.
        // Approved via the offline preview harness (boomerang_swirl FOCUS, "Option D"). Shared by
        // both consumers of this method - the Boomerang Crescent throw and Spiral Fan's ring-burst.
        // pixelBlockSize > 0 (Spiral Fan only) also snaps the crisp additive pass to that pixel grid
        // (the *Pixelated technique), and the solid underlay to the same block size, so every layer
        // of the fan projectile matches the 2px nebula crescent. 0 = the original look.
        internal static void DrawBoomerangOrbit(Vector2 center, Vector2 size, float rotation,
            bool returning, float curveDirection, float opacity, float pixelBlockSize = 0f)
        {
            LoadAssets();
            bool pixelated = pixelBlockSize > 0f;
            float solidBlockSize = pixelated ? pixelBlockSize : 4f;
            Color mid = returning ? new Color(232, 44, 174) : new Color(138, 54, 232);
            Color dark = new Color(4, 1, 12);
            Color core = new Color(210, 196, 255);
            DrawBoomerang(boomerangOrbitEffect, "ArtoriasBoomerangOrbitSolid", spiral.Value, spiral.Value.Bounds,
                brokenNoise.Value, center, size, rotation, dark, mid, core, opacity,
                0f, returning ? 1f : 0f, curveDirection, 0f, SamplerState.LinearWrap,
                blendState: BlendState.AlphaBlend, pixelBlockSize: solidBlockSize);
            DrawBoomerang(boomerangOrbitEffect,
                pixelated ? "ArtoriasBoomerangOrbitPixelated" : "ArtoriasBoomerangOrbit",
                spiral.Value, spiral.Value.Bounds,
                brokenNoise.Value, center, size, rotation, dark, mid, core, opacity * 0.65f,
                0f, returning ? 1f : 0f, curveDirection, 0f, SamplerState.LinearWrap,
                pixelBlockSize: solidBlockSize);
        }

        internal static void DrawBoomerangRibbon(Vector2 center, float rotation, Vector2 size,
            bool returning, float curveDirection, float opacity, float pixelBlockSize = 0f)
        {
            LoadAssets();
            bool pixelated = pixelBlockSize > 0f;
            float solidBlockSize = pixelated ? pixelBlockSize : 4f;
            Color mid = returning ? new Color(222, 42, 180) : new Color(126, 50, 218);
            Color dark = new Color(3, 1, 10);
            Color core = new Color(196, 180, 255);
            DrawBoomerang(boomerangTrailEffect, "ArtoriasBoomerangRibbonSolid", windstreak.Value, windstreak.Value.Bounds,
                brokenNoise.Value, center, size, rotation, dark, mid, core, opacity,
                0f, returning ? 1f : 0f, curveDirection, 0f, SamplerState.LinearWrap,
                blendState: BlendState.AlphaBlend, pixelBlockSize: solidBlockSize);
            DrawBoomerang(boomerangTrailEffect,
                pixelated ? "ArtoriasBoomerangRibbonPixelated" : "ArtoriasBoomerangRibbon",
                windstreak.Value, windstreak.Value.Bounds,
                brokenNoise.Value, center, size, rotation, dark, mid, core, opacity * 0.65f,
                0f, returning ? 1f : 0f, curveDirection, 0f, SamplerState.LinearWrap,
                pixelBlockSize: solidBlockSize);
        }

        internal static void DrawBoomerangPulse(Vector2 center, Vector2 size, float progress,
            float opacity, float pixelBlockSize = 0f)
        {
            LoadAssets();
            bool pixelated = pixelBlockSize > 0f;
            // The turn cue is an expanding magenta vortex rather than another generic white flare.
            DrawBoomerang(boomerangOrbitEffect,
                pixelated ? "ArtoriasBoomerangOrbitPixelated" : "ArtoriasBoomerangOrbit",
                spiral.Value, spiral.Value.Bounds,
                brokenNoise.Value, center, size, 0f, new Color(4, 1, 12),
                new Color(220, 38, 166), new Color(238, 226, 255), opacity * (1f - progress),
                progress, 1f, 1f, 0f, SamplerState.LinearClamp,
                pixelBlockSize: pixelated ? pixelBlockSize : 4f);
        }

        internal static void DrawBoomerangCharge(Vector2 bladeTip, Vector2 bladeDirection,
            float progress, float opacity)
        {
            LoadAssets();
            bladeDirection = bladeDirection.SafeNormalize(Vector2.UnitY);
            float rotation = bladeDirection.ToRotation();
            float pulse = 0.92f + 0.08f * (float)System.Math.Sin(
                Main.GlobalTimeWrappedHourly * 8.0f + progress * 5.0f);
            float gathered = MathHelper.SmoothStep(0f, 1f, progress);
            float turn = progress * 2.2f;

            // Counter-rotating torn wisps collect around the blade tip. Neither orbit contains
            // an opaque backing quad, so the telegraph remains attached to the weapon silhouette.
            DrawBoomerangOrbit(bladeTip,
                Vector2.One * MathHelper.Lerp(48f, 86f, gathered) * pulse,
                rotation + turn, returning: false, curveDirection: 1f,
                opacity: opacity * MathHelper.Lerp(0.48f, 0.96f, gathered));
            DrawBoomerangOrbit(bladeTip - bladeDirection * 6f,
                Vector2.One * MathHelper.Lerp(34f, 58f, gathered),
                rotation - turn * 0.72f, returning: true, curveDirection: -1f,
                opacity: opacity * MathHelper.Lerp(0.30f, 0.68f, gathered));
            DrawBoomerangRibbon(bladeTip - bladeDirection * 24f,
                rotation + MathHelper.PiOver2,
                new Vector2(MathHelper.Lerp(28f, 42f, gathered),
                    MathHelper.Lerp(62f, 104f, gathered)),
                returning: false, curveDirection: 1f,
                opacity: opacity * MathHelper.Lerp(0.40f, 0.88f, gathered));
        }

        internal static void DrawTendril(Vector2 start, Vector2 end, float tension, float opacity, bool hostileTip)
        {
            LoadAssets();
            Vector2 delta = end - start;
            float length = delta.Length();
            if (length < 2f)
                return;

            float rotation = delta.ToRotation();
            // Tendril Reach alone uses the copied 2x2-pixel shader family. The original
            // ArtoriasAbyssTendril asset remains available to its impale consumers and as a
            // smooth backup if this attack needs to be switched back independently.
            Draw(tendrilReachEffect, "ArtoriasTendrilReachShadow", abyssFog, brokenNoise,
                Vector2.Lerp(start, end, 0.5f), new Vector2(length, 76f), rotation,
                VoidBlack, AbyssIndigo, KnightSilver, opacity * 0.86f, tension,
                tension, 1f, BlendState.AlphaBlend, fullTexture: true, pixelBlockSize: 2f);
            Draw(tendrilReachEffect, "ArtoriasTendrilReachCore", tendrilCoreMask, brokenNoise,
                Vector2.Lerp(start, end, 0.5f), new Vector2(length, 46f), rotation,
                VoidBlack, AbyssViolet, KnightSilver, opacity, tension,
                tension, 1f, BlendState.Additive, fullTexture: true, pixelBlockSize: 2f);

            Draw(tendrilReachEffect, "ArtoriasTendrilReachTip", aura, brokenNoise,
                end, hostileTip ? new Vector2(62f, 54f) : new Vector2(46f, 38f), rotation,
                VoidBlack, hostileTip ? DangerMagenta : AbyssViolet, KnightSilver,
                hostileTip ? 0.94f : 0.50f, tension, hostileTip ? 1f : 0f, 1f,
                BlendState.Additive, fullTexture: true, pixelBlockSize: 2f);
        }

        /// <summary>Soft radial halo behind the impale burst - a plain tinted draw of the existing
        /// circleGradient texture, no shader needed. The old burst alone read as "cool conceptually
        /// but practically invisible" on a dark background; this is what actually fixes that (the
        /// bigger, pixelated tendrils below help, but a small thin shape is still a small thin shape
        /// without something soft underneath it to anchor the eye).</summary>
        static void DrawImpaleGlow(Vector2 center, float radius, float opacity)
        {
            LoadAssets();
            // circle_05_a is a true radial falloff (alpha 242 at the centre, 0 before every edge). The old
            // T_Gradient_circle22 is a vertical beam that runs off its top edge, so the glow read as cut off at the top.
            Texture2D texture = radialGlow.Value;
            Main.spriteBatch.End();
            Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp,
                DepthStencilState.None, RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);
            Vector2 origin = texture.Size() * 0.5f;
            float scale = radius * 2f / texture.Width;
            Main.EntitySpriteDraw(texture, center - Main.screenPosition, null,
                DangerMagenta * opacity, 0f, origin, scale, SpriteEffects.None, 0);
            UsefulFunctions.RestartSpritebatch(ref Main.spriteBatch);
        }

        /// <param name="windDirection">The sword's actual tip direction (through the impaled
        /// target and out the far side) - the wisps stream this way, not radially.</param>
        internal static void DrawImpaleTendrils(Vector2 center, Vector2 windDirection, float raiseProgress,
            float opacity)
        {
            LoadAssets();
            float time = Main.GlobalTimeWrappedHourly;
            float pulse = 0.86f + 0.14f * (float)System.Math.Sin(time * 8.4f);

            DrawImpaleGlow(center, 170f, opacity * 0.6f);

            // Wind wisps: 4 strands streaming off the tip, longer than the radiating burst below
            // and drawn with the plain (unpixelated) tendril shader - approved as-is, soft and
            // flowing rather than blocky, so it reads as motion rather than more burst.
            float windAngle = windDirection.SafeNormalize(Vector2.UnitX).ToRotation();
            for (int i = 0; i < 4; i++)
            {
                float angle = windAngle + (i - 1.5f) * 0.20f;
                float wispLength = (150f + i * 24f) * pulse;
                Vector2 midpoint = center + angle.ToRotationVector2() * (wispLength * 0.52f);

                Draw(tendrilEffect, "ArtoriasTendrilShadow", smoothNoise, brokenNoise,
                    midpoint, new Vector2(wispLength, 30f), angle,
                    VoidBlack, AbyssIndigo, KnightSilver,
                    opacity * 0.5f, raiseProgress, 0.74f, 1f,
                    BlendState.AlphaBlend);
                Draw(tendrilEffect, "ArtoriasTendrilCore", windstreak, brokenNoise,
                    midpoint, new Vector2(wispLength, 20f), angle,
                    VoidBlack, DangerMagenta, KnightSilver,
                    opacity * 0.68f, raiseProgress, 0.86f, 1f,
                    BlendState.Additive);
            }

            // Radiating burst: doubled reach/width from the old shipped scale, and switched onto the
            // Pixelated techniques (ArtoriasAbyssTendril.fx) so it matches the chunky Gwyn/Nito-family
            // look instead of reading as a soft, easily-lost smear next to the wisps above.
            for (int i = 0; i < ImpaleTendrilAngles.Length; i++)
            {
                float angle = ImpaleTendrilAngles[i]
                    + (float)System.Math.Sin(time * (3.2f + i * 0.17f) + i * 1.7f) * 0.18f;
                float length = (34f + i * 4f) * 2f * pulse * MathHelper.Lerp(0.82f, 1.08f, raiseProgress);
                Vector2 midpoint = center + angle.ToRotationVector2() * (length * 0.52f);

                Draw(tendrilEffect, "ArtoriasTendrilShadowPixelated", smoothNoise, brokenNoise,
                    midpoint, new Vector2(length, 52f), angle,
                    VoidBlack, AbyssIndigo, KnightSilver,
                    opacity * 0.62f, raiseProgress, 0.74f, 1f,
                    BlendState.AlphaBlend);
                Draw(tendrilEffect, "ArtoriasTendrilCorePixelated", windstreak, brokenNoise,
                    midpoint, new Vector2(length, 34f), angle,
                    VoidBlack, DangerMagenta, KnightSilver,
                    opacity * 0.80f, raiseProgress, 0.86f, 1f,
                    BlendState.Additive);
            }
        }

        internal static void DrawTendrilHand(Vector2 center, Vector2 size, float progress,
            bool active, float opacity)
        {
            LoadAssets();
            Draw(tendrilHandEffect, "ArtoriasAbyssHandShadow", aura, brokenNoise,
                center, size, 0f, VoidBlack, AbyssIndigo, KnightSilver,
                opacity, progress, active ? 1f : 0f, 1f, BlendState.AlphaBlend);
            Draw(tendrilHandEffect, "ArtoriasAbyssHandCore", aura, brokenNoise,
                center, size * 0.82f, 0f, VoidBlack, DangerMagenta, KnightSilver,
                opacity, progress, active ? 1f : 0f, 1f, BlendState.Additive);
        }

        internal static void DrawMantle(Vector2 center, Vector2 size, float opacity, float intensity, float flowDirection)
        {
            DrawMantle(center, size, opacity, intensity, flowDirection, VoidBlack, AbyssIndigo, AbyssViolet, KnightSilver);
        }

        internal static void DrawMantle(Vector2 center, Vector2 size, float opacity, float intensity, float flowDirection,
            Color shadowColor, Color bodyColor, Color edgeColor, Color highlightColor, bool fullTexture = false, float padding = 0f)
        {
            LoadAssets();
            // Give the smoke room to fade. The shader reads padding through Progress to keep the core at its original size.
            Vector2 paddedSize = size * (1f + padding);
            Draw(mantleEffect, "ArtoriasMantleBody", roundSmoke, brokenNoise,
                center, paddedSize, 0f, shadowColor, bodyColor, highlightColor,
                opacity, padding, intensity, flowDirection, BlendState.AlphaBlend, fullTexture: fullTexture);
            Draw(mantleEffect, "ArtoriasMantleEdge", aura, brokenNoise,
                center, paddedSize, 0f, shadowColor, edgeColor, highlightColor,
                opacity, padding, intensity, flowDirection, BlendState.Additive, fullTexture: fullTexture);
        }

        static void Draw(Asset<Effect> effectAsset, string techniqueName,
            Asset<Texture2D> primaryAsset, Asset<Texture2D> detailAsset,
            Vector2 worldCenter, Vector2 drawSize, float rotation,
            Color darkColor, Color midColor, Color coreColor,
            float opacity, float progress, float active, float direction, BlendState blendState,
            bool fullTexture = false, float pixelBlockSize = 5f)
        {
            Texture2D primary = primaryAsset.Value;
            Texture2D detail = detailAsset.Value;
            int sourceWidth = fullTexture ? primary.Width : System.Math.Clamp((int)drawSize.X, 1, primary.Width);
            int sourceHeight = fullTexture ? primary.Height : System.Math.Clamp((int)drawSize.Y, 1, primary.Height);
            Rectangle source = new(0, 0, sourceWidth, sourceHeight);
            Vector2 actualSize = source.Size();
            Vector2 scale = drawSize / actualSize;

            Main.spriteBatch.End();
            Main.spriteBatch.Begin(SpriteSortMode.Immediate, blendState, SamplerState.LinearWrap,
                DepthStencilState.None, RasterizerState.CullNone, null, Main.GameViewMatrix.TransformationMatrix);

            GraphicsDevice graphicsDevice = Main.instance.GraphicsDevice;
            Texture previousTexture = graphicsDevice.Textures[1];
            SamplerState previousSampler = graphicsDevice.SamplerStates[1];
            Effect effect = effectAsset.Value;

            try
            {
                graphicsDevice.Textures[1] = detail;
                graphicsDevice.SamplerStates[1] = SamplerState.LinearWrap;
                effect.CurrentTechnique = effect.Techniques[techniqueName];
                effect.Parameters["DarkColor"]?.SetValue(darkColor.ToVector3());
                effect.Parameters["MidColor"]?.SetValue(midColor.ToVector3());
                effect.Parameters["CoreColor"]?.SetValue(coreColor.ToVector3());
                effect.Parameters["Opacity"]?.SetValue(opacity);
                effect.Parameters["Time"]?.SetValue(Main.GlobalTimeWrappedHourly);
                effect.Parameters["Progress"]?.SetValue(progress);
                effect.Parameters["Active"]?.SetValue(active);
                effect.Parameters["Direction"]?.SetValue(direction);
                effect.Parameters["DrawSize"]?.SetValue(actualSize);
                effect.Parameters["PrimaryTextureSize"]?.SetValue(primary.Size());
                effect.Parameters["WorldDrawSize"]?.SetValue(drawSize);
                // Only consumed by techniques that declare PixelGrid (ArtoriasAbyssTendril's
                // impale-burst variants, ArtoriasPurpleFire, and ArtoriasHomingVolley) - a no-op
                // ?.SetValue for every technique that doesn't. Default 5px matches the impale burst
                // (ArtoriasImpaleV6); callers pass their own approved block size otherwise (see
                // vfx-shader-tips §51f - the same block size reads very differently depending on how
                // much contrast the underlying shape has, so this isn't one-size-fits-all).
                Vector2 pixelBlocks = Vector2.Max(drawSize / pixelBlockSize, Vector2.One);
                effect.Parameters["PixelGrid"]?.SetValue(
                    new Vector4(pixelBlocks.X, pixelBlocks.Y, 1f / pixelBlocks.X, 1f / pixelBlocks.Y));
                effect.CurrentTechnique.Passes[0].Apply();

                Main.EntitySpriteDraw(primary, worldCenter - Main.screenPosition, source, Color.White,
                    rotation, actualSize * 0.5f, scale, SpriteEffects.None, 0f);
            }
            finally
            {
                graphicsDevice.Textures[1] = previousTexture;
                graphicsDevice.SamplerStates[1] = previousSampler;
                UsefulFunctions.RestartSpritebatch(ref Main.spriteBatch);
            }
        }

        static void DrawBoomerang(Asset<Effect> effectAsset, string techniqueName,
            Texture2D primary, Rectangle source,
            Texture2D detail, Vector2 worldCenter, Vector2 drawSize, float rotation,
            Color darkColor, Color midColor, Color coreColor, float opacity,
            float progress, float active, float direction, float layer,
            SamplerState primarySampler, SpriteEffects spriteEffects = SpriteEffects.None,
            BlendState blendState = null, float pixelBlockSize = 4f)
        {
            blendState ??= BlendState.Additive;
            Vector2 actualSize = source.Size();
            Vector2 scale = drawSize / actualSize;
            Vector2 textureSize = primary.Size();
            Vector2 frameUVOrigin = new Vector2(source.X, source.Y) / textureSize;
            Vector2 frameUVScale = source.Size() / textureSize;

            Main.spriteBatch.End();
            Main.spriteBatch.Begin(SpriteSortMode.Immediate, blendState, primarySampler,
                DepthStencilState.None, RasterizerState.CullNone, null,
                Main.GameViewMatrix.TransformationMatrix);

            GraphicsDevice graphicsDevice = Main.instance.GraphicsDevice;
            Texture previousTexture = graphicsDevice.Textures[1];
            SamplerState previousSampler = graphicsDevice.SamplerStates[1];
            Effect effect = effectAsset.Value;

            try
            {
                graphicsDevice.Textures[1] = detail;
                graphicsDevice.SamplerStates[1] = SamplerState.LinearWrap;
                effect.CurrentTechnique = effect.Techniques[techniqueName];
                effect.Parameters["DarkColor"]?.SetValue(darkColor.ToVector3());
                effect.Parameters["MidColor"]?.SetValue(midColor.ToVector3());
                effect.Parameters["CoreColor"]?.SetValue(coreColor.ToVector3());
                effect.Parameters["Opacity"]?.SetValue(opacity);
                effect.Parameters["Time"]?.SetValue(Main.GlobalTimeWrappedHourly);
                effect.Parameters["Progress"]?.SetValue(progress);
                effect.Parameters["Active"]?.SetValue(active);
                effect.Parameters["Direction"]?.SetValue(direction);
                effect.Parameters["Layer"]?.SetValue(layer);
                effect.Parameters["FrameUVOrigin"]?.SetValue(frameUVOrigin);
                effect.Parameters["FrameUVScale"]?.SetValue(frameUVScale);
                // Only consumed by the *Solid techniques (ArtoriasBoomerangOrbit/RibbonSolid) and
                // ArtoriasFanCrescentPixelated - a no-op ?.SetValue for every other technique here.
                Vector2 pixelBlocks = Vector2.Max(drawSize / pixelBlockSize, Vector2.One);
                effect.Parameters["PixelGrid"]?.SetValue(
                    new Vector4(pixelBlocks.X, pixelBlocks.Y, 1f / pixelBlocks.X, 1f / pixelBlocks.Y));
                // One pixel block in atlas UV, for ArtoriasFanCrescentPixelated's neighbour samples.
                // Divided here because ps_2_0 has no preshader.
                Vector2 frameBlockStep = frameUVScale / pixelBlocks;
                effect.Parameters["FrameBlockStep"]?.SetValue(frameBlockStep);
                effect.CurrentTechnique.Passes[0].Apply();

                Main.EntitySpriteDraw(primary, worldCenter - Main.screenPosition, source,
                    Color.White, rotation, actualSize * 0.5f, scale, spriteEffects, 0f);
            }
            finally
            {
                graphicsDevice.Textures[1] = previousTexture;
                graphicsDevice.SamplerStates[1] = previousSampler;
                UsefulFunctions.RestartSpritebatch(ref Main.spriteBatch);
            }
        }
    }
}
