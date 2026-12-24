using System;

namespace tsorcRevamp
{
    // Opt in only when the NPC's body is itself the attack. Weapon traits never affect incidental contact.
    internal interface IContactDefenseTraits
    {
        AttackDefenseTraits ContactDefenseTraits { get; }
    }

    /// <summary>Describes which defensive actions an attack can bypass.</summary>
    [Flags]
    public enum AttackDefenseTraits : ushort
    {
        None = 0,
        BypassesActiveShield = 1 << 0,
        IgnoresDodgeRollIFrames = 1 << 1,
    }
}
