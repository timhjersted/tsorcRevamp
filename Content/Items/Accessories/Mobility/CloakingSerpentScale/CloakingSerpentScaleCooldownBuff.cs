using Terraria;
using Terraria.Localization;
using tsorcRevamp.Buffs.Debuffs;

namespace tsorcRevamp.Content.Items.Accessories.Mobility.CloakingSerpentScale
{
    // PLACEHOLDER sprite (copy of CloakingSerpentScaleBuff) — replace with bespoke art
    // Display-only cooldown icon. tsorcRevampPlayer.serpentCloakCooldownTicks is still what gates the cloak,
    // so clearing this buff early never lets the cloak re-trigger.
    public class CloakingSerpentScaleCooldownBuff : CooldownDebuff
    {
        public override bool PlaysSoundOnLastTick => false;

        public override LocalizedText Description => base.Description.WithFormatArgs(CloakingSerpentScaleItem.CloakCooldownSeconds);

        public override void SetStaticDefaults()
        {
            base.SetStaticDefaults();

            // The cooldown counter it mirrors is not saved, so the icon must not survive a reload either.
            Main.buffNoSave[Type] = true;
        }
    }
}
