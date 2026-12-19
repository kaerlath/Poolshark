using System.Security.Cryptography;

namespace Poolshark.Core;

// The catalog uses stable, append-only skin indexes and named effect IDs.
public sealed record BoardDiceStyle(int Skin=0,string Pips="static",string Texture="static")
{
    public BoardDiceStyle Validated()=>new(
        Skin is >=0 and <20?Skin:0,
        Pips is "bounce" or "chase" or "happy-six" or "random" or "constellation" or "magnetic" or "fireflies" or "domino"?Pips:"static",
        Texture is "shimmer" or "pulse" or "random" or "elemental" or "critical"?Texture:"static");
}

public sealed record BoardDiceRoll(int Seat,long Revision,uint Seed,BoardDiceStyle Style,int[] Faces);

public sealed partial class BoardGame
{
    private void RecordDiceRoll(int seat,BoardMove move,int[] faces)
    {
        // Appearance and animation randomness never determine gameplay results.
        var seedBytes=RandomNumberGenerator.GetBytes(sizeof(uint));
        lastDiceRoll=new(seat,actionRevision+1,BitConverter.ToUInt32(seedBytes),
            (move.DiceStyle??new BoardDiceStyle()).Validated(),faces.ToArray());
    }
}