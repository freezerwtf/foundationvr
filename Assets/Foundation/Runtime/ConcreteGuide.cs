using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        int concreteGuideStep;
        string guideFooting;
        void EndConcreteGuide(){concreteGuideStep=0;guideFooting=null;}
        void BeginConcreteGuide()
        {
            if(CrewGuest){CloseMenuUI();Tell("Return to your own workshop for guided practice.");return;}
            if(concreteGuideStep==0)concreteGuideStep=1;
            tutorialPaused=tutorial>=0;showOrderInField=false;CloseMenuUI();
            noticeUntil=0;
        }
        string ConcreteGuideHint()
        {
            if(concreteGuideStep==1)return "Footing lesson - Take the shovel. Dig one hole in the dirt outside.";
            if(concreteGuideStep==2){
                if(readyCharges>0)return "Grip the mixer handles and walk. Put the outlet over the hole. Use the tilt wheel.";
                if(MixerRunning)return "The drum is mixing. Keep it upright until the batch is ready.";
                if(CorrectRatio(cementScoops,aggregateScoops,waterMeasures))return "The measures are balanced. Press the motor switch.";
                int target=Mathf.Max(1,Mathf.Max(cementScoops,(Mathf.Max(aggregateScoops,waterMeasures)+1)/2));
                if(cementScoops<target)return "Use the grey powder in the mixer's left hopper for a 10 kg cement measure.";
                if(aggregateScoops<target*2)return "Use the coarse ballast in the middle hopper. Two measures per cement bag.";
                return "Use the water jug twice per cement measure. Each dose is 2.5 L.";
            }
            if(concreteGuideStep==3){
                if(pouredFootings.TryGetValue(guideFooting,out var footing) && footing.Age<CureSeconds)
                    return "Use the footing with an empty hand to read the remaining cure time.";
                return "Use the pale, cured footing to inspect the surface before building.";
            }
            if(concreteGuideStep==4)return "Rest timber or steel on the footing. Use the drill on exposed concrete beside its base.";
            return "";
        }
        void DrawFootingGuide()
        {
            Fill(menuPage,"Mixer guide frame",0,0,800,438,new Color32(67,77,76,255));
            Fill(menuPage,"Mixer guide surface",2,2,796,434,UiInk);
            Label(menuPage,"Guide eyebrow","FOUNDATION  /  WORKSHOP GUIDE",28,15,590,26,14,UiGold,FontStyle.Bold);
            Label(menuPage,"Title","Use the cement mixer",27,39,609,60,39,UiCream,FontStyle.Bold);
            UiButton(menuPage,"BACK",650,30,121,43,()=>{menuTab=0;DrawMenuPage();},display:"Back");
            Fill(menuPage,"Recipe plate",27,106,746,42,UiRaised);
            Label(menuPage,"Measures","ONE BATCH: 10 kg cement  /  40 kg ballast  /  5 L water",41,109,718,36,20,UiCream,FontStyle.Bold);
            void StepCard(int row,string heading,string first,string second)
            {
                int y=156+row*65;
                Fill(menuPage,"Step panel",27,y,746,61,UiSurface);
                Label(menuPage,"Step number",(row+1).ToString("00"),40,y+6,40,39,22,UiGold,FontStyle.Bold);
                Label(menuPage,"Step heading",heading,91,y+3,161,47,19,UiCream,FontStyle.Bold);
                Label(menuPage,"Step instruction",first,250,y+4,507,24,16,UiCream);
                Label(menuPage,"Step detail",second,250,y+29,507,25,16,UiMute);
            }
            StepCard(0,"Load the drum","Tip one cement bag and a full gravel bucket into the mouth.","Add 5 L from the watering can: two 2.5 L doses.");
            StepCard(1,"Start and roll","Push the motor switch with an empty hand. Mix for 5 s.","Grip the rear handle and walk to wheel the mixer.");
            StepCard(2,"Pour and cure","Grip the side wheel and pull down. Tip over a hole or bucket.","Concrete sets in 8 s and cures in 32 s of play.");
            if(CrewGuest)
                Label(menuPage,"Guest footer","Ask your host to load and pour the mixer.",28,372,718,37,17,UiMute);
            else
                Label(menuPage,"Bucket footer","Hold a bucket upright at the spout, then tip it to pour or scoop with a trowel.",28,372,742,39,16,UiMute);
        }
    }
}