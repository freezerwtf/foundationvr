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
            Fill(menuPage,"Worksheet",0,0,800,438,Paper);
            BookText(menuPage,"Title","Pour a footing",28,17,566,62,44,PaperInk,true);
            SheetButton(menuPage,"BACK","Shift book",620,23,151,46,()=>{menuTab=0;DrawMenuPage();});
            Fill(menuPage,"Rule",27,86,746,2,PaperInk);
            BookText(menuPage,"Measures","10 kg cement   /   40 kg ballast   /   5 L water",28,103,744,45,30,PaperInk,true);
            BookText(menuPage,"One batch","One powder measure, two scoops of sand and gravel, two doses of water.",30,155,735,46,21,Pencil);
            BookText(menuPage,"Method","Dig outside. Start the drum. Grip the handles and wheel the outlet above the cut. Turn the tilt wheel to pour.",30,207,735,72,23,PaperInk);
            BookText(menuPage,"Site timing","In this workshop the mix sets in 8 seconds and cures in 32. Inspect the footing, then drill to anchor timber or steel.",30,282,735,68,21,Pencil);
            Fill(menuPage,"Footer rule",27,354,746,1,PaperRule);
            if(CrewGuest)SheetButton(menuPage,"RETURN TO SITE","Return to site",28,371,290,53,CloseMenuUI,true);
            else{
                SheetButton(menuPage,"START POUR GUIDE",concreteGuideStep>0?"Continue practice":"Practise on site",28,371,292,53,BeginConcreteGuide,true);
                if(concreteGuideStep>0)SheetButton(menuPage,"END POUR GUIDE","Finish practice",383,371,294,53,()=>{EndConcreteGuide();CloseMenuUI();});
            }
        }
    }
}