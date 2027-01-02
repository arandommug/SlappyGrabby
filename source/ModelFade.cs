using System;

namespace GrabbySlappy;

/// <summary>One character at a time drawn faded (the game's own fade of the model, only here: nothing sent).</summary>
internal sealed class ModelFade {
    private nint on;   // (who's faded now - 0: no one)

    /// <summary>(Every frame it's wanted) this one this solid, 1 not faded at all - whoever was before, solid again.</summary>
    internal unsafe void To(nint who, float solid) {
        if(on != 0 && on != who) Off();
        if(who == 0 || !ObjectAlive(who)) return;
        if(solid >= 0.999f) { Off(); return; }
        // (the character's own fade - the game draws its model from it every frame, so the model's own was put straight back)
        var chara = (FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)who;
        if(MathF.Abs(chara->Alpha - solid) > 0.005f) chara->Alpha = solid;
        on = who;
    }

    /// <summary>Whoever's faded, solid again.</summary>
    internal unsafe void Off() {
        var who = on;
        on = 0;
        if(who != 0 && ObjectAlive(who)) ((FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)who)->Alpha = 1f;
    }
}
