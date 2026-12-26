using System.Security.Cryptography;
namespace Poolshark.Core;

public enum PokerGame { Holdem, Draw, FiveStud, SevenStud }
public static class CardDeck
{
    public static int Limit(this PokerGame game)=>game switch {PokerGame.Draw=>6,PokerGame.Holdem=>10,_=>8};
    public static string Title(this PokerGame game)=>game switch {
        PokerGame.Draw=>"Five Card Draw",PokerGame.FiveStud=>"Five Card Stud",PokerGame.SevenStud=>"Seven Card Stud",_=>"Texas Hold'em"};
    public static int[] Shuffle(int packs=1)
    {
        int[] deck=Enumerable.Range(0,52*packs).Select(i=>i%52).ToArray();
        for(int i=deck.Length-1;i>0;i--){int j=RandomNumberGenerator.GetInt32(i+1);(deck[i],deck[j])=(deck[j],deck[i]);}
        return deck;
    }
}
