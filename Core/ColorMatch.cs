using System.Security.Cryptography;

namespace Poolshark.Core;

public enum ColorCardKind { Number, Skip, Reverse, DrawTwo, Shift, Burst }
public sealed record ColorCard(int Id,int Color,ColorCardKind Kind,int Number=0)
{
    public bool Wild=>Color<0;
}
public sealed record ColorMatchView(ColorCard Top,int Color,int Direction,int Deck,int[] HandCounts,
    ColorCard[]? Hand,int[]? Playable,int? DrawnCard,ColorCard? Previous=null);

public sealed partial class BoardGame
{
    private List<ColorCard>[] colorHands=[];
    private readonly List<ColorCard> drawPile=[];
    private readonly List<ColorCard> discards=[];
    private int activeColor, direction=1, drawnCard=-1, emptyPasses;
    public const string GemsTitle="Gems";
    public static string ColorName(int color)=>color switch
    {0=>"Ruby",1=>"Amber",2=>"Jade",3=>"Indigo",_=>"Wild"};

    private void InitializeColorMatch()
    {
        colorHands=Enumerable.Range(0,seats).Select(_=>new List<ColorCard>()).ToArray();
        int next=0;
        for(int color=0;color<4;color++)
        {
            for(int number=1;number<=8;number++)
                for(int copy=0;copy<2;copy++)drawPile.Add(new(next++,color,ColorCardKind.Number,number));
            foreach(var kind in new[]{ColorCardKind.Skip,ColorCardKind.Reverse,ColorCardKind.DrawTwo})
                for(int copy=0;copy<2;copy++)drawPile.Add(new(next++,color,kind));
        }
        for(int i=0;i<4;i++)
        {
            drawPile.Add(new(next++,-1,ColorCardKind.Shift));
            drawPile.Add(new(next++,-1,ColorCardKind.Burst));
        }
        Shuffle(drawPile);
        for(int round=0;round<7;round++)
            for(int player=0;player<seats;player++)colorHands[player].Add(DrawColor()!);
        int index=drawPile.FindLastIndex(c=>c.Kind==ColorCardKind.Number);
        var first=drawPile[index];
        drawPile.RemoveAt(index);discards.Add(first);activeColor=first.Color;
    }

    private static void Shuffle(List<ColorCard> cards)
    {
        for(int i=cards.Count-1;i>0;i--)
        {
            int j=RandomNumberGenerator.GetInt32(i+1);
            (cards[i],cards[j])=(cards[j],cards[i]);
        }
    }

    private ColorCard? DrawColor()
    {
        if(drawPile.Count==0&&discards.Count>1)
        {
            drawPile.AddRange(discards.Take(discards.Count-1));
            discards.RemoveRange(0,discards.Count-1);
            Shuffle(drawPile);
        }
        if(drawPile.Count==0)return null;
        var card=drawPile[^1];drawPile.RemoveAt(drawPile.Count-1);return card;
    }

    private void AdvanceTurn()
    {
        do {turn=(turn+direction+seats)%seats;}while(!Active(turn));
    }

    private bool ColorLegal(ColorCard card)
    {
        if(card.Kind==ColorCardKind.Burst)return true;
        if(drawnCard>=0&&card.Id!=drawnCard)return false;
        var top=discards[^1];
        return card.Wild||card.Color==activeColor||
            (card.Kind==ColorCardKind.Number&&top.Kind==ColorCardKind.Number?card.Number==top.Number:
                card.Kind!=ColorCardKind.Number&&card.Kind==top.Kind);
    }

    private ColorMatchView GetColorView(int viewer)
    {
        bool own=Active(viewer)&&!finished;
        return new(discards[^1],activeColor,direction,drawPile.Count,colorHands.Select(h=>h.Count).ToArray(),
            own?colorHands[viewer].ToArray():null,
            own&&viewer==turn?colorHands[viewer].Where(ColorLegal).Select(c=>c.Id).ToArray():null,
            own&&viewer==turn&&drawnCard>=0?drawnCard:null,discards.Count>1?discards[^2]:null);
    }

    private bool ApplyColor(BoardMove move,out string error)
    {
        error="Choose a card that matches the color or symbol.";
        var hand=colorHands[turn];
        if(move.Kind=="draw"&&drawnCard<0)
        {
            var next=DrawColor();
            if(next is not null)
            {
                hand.Add(next);drawnCard=next.Id;emptyPasses=0;
                message=$"Seat {turn+1} drew a card.";
                if(ColorLegal(next)||hand.Any(card=>card.Kind==ColorCardKind.Burst))return true;
            }
            else
            {
                emptyPasses++;
                if(emptyPasses>=conceded.Count(x=>!x))
                {
                    int least=Enumerable.Range(0,seats).Where(Active).Min(i=>colorHands[i].Count);
                    for(int i=0;i<seats;i++)if(Active(i)&&colorHands[i].Count==least)scores[i]=1;
                    finished=true;message="The deck ran out. Fewest cards wins.";return true;
                }
            }
            drawnCard=-1;AdvanceTurn();return true;
        }
        if(move.Kind=="pass"&&drawnCard>=0){drawnCard=-1;AdvanceTurn();return true;}
        if(move.Kind!="play")return false;
        var card=hand.Find(c=>c.Id==move.Value);
        if(card is null||!ColorLegal(card)||card.Wild&&move.Color is <0 or >3)return false;
        hand.Remove(card);discards.Add(card);activeColor=card.Wild?move.Color:card.Color;
        int playedBy=turn;
        message=$"Seat {playedBy+1} played {(card.Kind==ColorCardKind.Number?card.Number:card.Kind.ToString())}.";
        drawnCard=-1;emptyPasses=0;
        if(hand.Count==0){scores[playedBy]=1;finished=true;return true;}
        if(hand.Count==1&&!move.LastCall)
        {
            if(DrawColor() is { } penalty)hand.Add(penalty);
            message+=" Missed the last-card call.";
        }
        if(card.Kind==ColorCardKind.Reverse)direction=-direction;
        AdvanceTurn();
        int penaltyCount=card.Kind switch {ColorCardKind.DrawTwo=>2,ColorCardKind.Burst=>4,_=>0};
        if(penaltyCount>0)
        {
            for(int i=0;i<penaltyCount;i++)if(DrawColor() is { } penalty)colorHands[turn].Add(penalty);
            AdvanceTurn();
        }
        else if(card.Kind==ColorCardKind.Skip||card.Kind==ColorCardKind.Reverse&&conceded.Count(x=>!x)==2)AdvanceTurn();
        return true;
    }
}
