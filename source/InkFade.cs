namespace GrabbySlappy;

/// <summary>You drawn faded while you draw behind yourself (the game's own fade of the model, only here: nothing sent).</summary>
internal sealed class InkFade {
    private const float Solid = 0.35f;
    private nint on;   // (who's faded now - 0: no one)

    internal unsafe void On(nint who) {
        if(on != 0 && on != who) Off();
        if(who == 0 || !ObjectAlive(who)) return;
        // (the character's own fade - the game draws its model from it every frame)
        var chara = (FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)who;
        if(chara->Alpha != Solid) chara->Alpha = Solid;
        on = who;
    }

    internal unsafe void Off() {
        var who = on;
        on = 0;
        if(who != 0 && ObjectAlive(who)) ((FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)who)->Alpha = 1f;
    }
}
