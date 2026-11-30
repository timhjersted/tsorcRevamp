namespace tsorcRevamp.Gores
{
    ///<summary>
    ///Pale smoke puffed out of Spirit of Khaios on death (Gores/Smoke.png, the same 6-frame 96x96 layout as
    ///Barrowlord Ossric's black death smoke). Reuses NitoDeathSmoke's drag, rise, swell, one-sheet life and fade, so the
    ///travel maths (TravelPerStartSpeed) carries over unchanged.
    ///</summary>
    public class KhaiosDeathSmoke : NitoDeathSmoke
    {
        public override string Texture => "tsorcRevamp/Gores/Smoke";
    }
}
