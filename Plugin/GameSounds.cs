using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private const string SingleDieClip="single-die-roll.wav";
    private const string MultipleDiceClip="multiple-dice-roll.wav";
    private const string PokerShuffleClip="poker-shuffle.wav";
    private const string PokerDealClip="poker-deal-card.wav";
    private string? pokerSoundRoom;
    private long pokerSoundHand;
    private int pokerSoundBoardCount;

    private void PlayPokerCardSounds(string game,PokerView view,bool connected)
    {
        if(!connected)
        {
            pokerSoundRoom=null;
            return;
        }
        if(pokerSoundRoom!=game)
        {
            // Prime the current hand when joining a table already in progress.
            pokerSoundRoom=game;
            pokerSoundHand=view.Hand;
            pokerSoundBoardCount=view.Board.Length;
            return;
        }
        if(pokerSoundHand!=view.Hand)
        {
            pokerSoundHand=view.Hand;
            pokerSoundBoardCount=view.Board.Length;
            if(view.Hand==0)return;
            if(settings.PokerShuffleSound&&settings.PokerDealSound)PlayGameSound("poker-shuffle-and-deal.wav");
            else if(settings.PokerShuffleSound)PlayGameSound(PokerShuffleClip);
            else if(settings.PokerDealSound)PlayGameSound("poker-deal-hand.wav");
            return;
        }
        int dealt=view.Board.Length-pokerSoundBoardCount;
        pokerSoundBoardCount=view.Board.Length;
        if(dealt>0&&settings.PokerDealSound)
            PlayGameSound(dealt>=3?"poker-deal-flop.wav":PokerDealClip);
    }

    private void PlayDiceRollSound(int rollingDice)
    {
        if(rollingDice==1&&settings.SingleDieSound)PlayGameSound(SingleDieClip);
        else if(rollingDice>1&&settings.MultipleDiceSound)PlayGameSound(MultipleDiceClip);
    }

    private void DrawSoundSettings()
    {
        AccentText("SOUND");
        bool pokerAlarm=settings.PokerTurnAlarm;
        if(ImGui.Checkbox("Holdem turn alarm",ref pokerAlarm))
        {
            settings.PokerTurnAlarm=pokerAlarm;
            saveSettings();
        }
        ImGui.SameLine();
        if(ImGui.SmallButton("Test alarm"))PlayPokerAlarm();
        ImGui.TextDisabled("Sounds at 10 and 5 seconds on your timed poker turn.");

        bool single=settings.SingleDieSound;
        if(ImGui.Checkbox("Single die roll",ref single))
        {
            settings.SingleDieSound=single;
            saveSettings();
        }
        ImGui.SameLine();
        if(ImGui.SmallButton("Preview##single-die"))PlayGameSound(SingleDieClip);

        bool multiple=settings.MultipleDiceSound;
        if(ImGui.Checkbox("Multiple dice roll",ref multiple))
        {
            settings.MultipleDiceSound=multiple;
            saveSettings();
        }
        ImGui.SameLine();
        if(ImGui.SmallButton("Preview##multiple-dice"))PlayGameSound(MultipleDiceClip);

        bool shuffle=settings.PokerShuffleSound;
        if(ImGui.Checkbox("Poker card shuffle",ref shuffle))
        {
            settings.PokerShuffleSound=shuffle;
            saveSettings();
        }
        ImGui.SameLine();
        if(ImGui.SmallButton("Preview##poker-shuffle"))PlayGameSound(PokerShuffleClip);

        bool deal=settings.PokerDealSound;
        if(ImGui.Checkbox("Poker card deal",ref deal))
        {
            settings.PokerDealSound=deal;
            saveSettings();
        }
        ImGui.SameLine();
        if(ImGui.SmallButton("Preview##poker-deal"))PlayGameSound(PokerDealClip);
    }

    private void PlayGameSound(string filename)
    {
        if(!OperatingSystem.IsWindows())return;
        var file=Path.Combine(assetDirectory,"Sounds",filename);
        if(File.Exists(file))PlaySound(file,IntPtr.Zero,0x00020003); // Filename, asynchronous, no default sound.
    }

    [DllImport("winmm.dll",EntryPoint="PlaySoundW",CharSet=CharSet.Unicode,SetLastError=false)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySound(string sound,IntPtr module,uint flags);
}