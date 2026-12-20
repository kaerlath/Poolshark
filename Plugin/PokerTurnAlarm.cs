using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private (string Relay,string Room,long Hand,PokerStreet Street,int Seat)? pokerAlarmTurn;
    private int pokerAlarmStage;

    private void TickPokerTurnAlarm(long now)
    {
        var view=online.Frame?.Poker;
        int seat=online.Seat;
        if(!settings.PokerTurnAlarm||!online.Connected||view is null||seat<0||
           seat!=view.Actor||view.Street==PokerStreet.Complete||view.Hole is not {Length:2})
        {
            pokerAlarmTurn=null;
            pokerAlarmStage=0;
            return;
        }

        var turn=(url,room,view.Hand,view.Street,seat);
        int? seconds=PokerPlaySeconds(view,true,now);
        if(pokerAlarmTurn!=turn||seconds>10)
        {
            pokerAlarmTurn=turn;
            pokerAlarmStage=0;
        }
        int stage=seconds is >0 and <=5?2:seconds is >0 and <=10?1:0;
        if(stage<=pokerAlarmStage)return;
        pokerAlarmStage=stage;
        PlayPokerAlarm();
    }

    private void PlayPokerAlarm()=>PlayGameSound("poker-turn.wav");
}
