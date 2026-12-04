using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int WorkshopUtilityPage=34;
        int workshopUtilityMode, workshopMeasurePage;
        bool workshopImperialHistory;
        const string WorkshopMeasurementKey="Foundation.Plus.Measurements";
        const string WorkshopTutorialPinsKey="Foundation.Plus.PinGuide", WorkshopGuideLastKey="Foundation.Plus.LastGuide";
        string workshopUtilityFeedback="";
        void ExportWorkshopMeasurements()
        {
            if(!HasFoundationPremium)return;
            var records=GetWorkshopMeasureHistory().lengths;
            if(records.Count==0)return;
            try{
                string path=System.IO.Path.Combine(Application.persistentDataPath,"Foundation-Measurements.txt");
                var lines=new List<string>{"Foundation measurements (newest first)",""};
                for(int i=0;i<records.Count;i++){
                    float m=records[i];lines.Add((i+1)+": "+m.ToString("0.000",CultureInfo.InvariantCulture)+" m / "+(m/.0254f).ToString("0.0",CultureInfo.InvariantCulture)+" in.");
                }
                System.IO.File.WriteAllLines(path,lines);
                workshopUtilityFeedback="Saved privately to Foundation-Measurements.txt on this device.";
            }catch(System.IO.IOException){workshopUtilityFeedback="The export could not be saved.";}
            catch(UnauthorizedAccessException){workshopUtilityFeedback="The export could not be saved.";}
            DrawMenuPage();
        }

        [Serializable] sealed class WorkshopMeasurementHistory {
            public List<float> lengths=new();
        }
        WorkshopMeasurementHistory workshopMeasureHistory;
        void RecordWorkshopMeasurement(float metres)
        {
            if(!HasFoundationPremium || metres<=0 || metres>5.01f || float.IsNaN(metres))return;
            var record=GetWorkshopMeasureHistory();
            record.lengths.Insert(0,metres);
            if(record.lengths.Count>30)record.lengths.RemoveRange(30,record.lengths.Count-30);
            PlayerPrefs.SetString(WorkshopMeasurementKey,JsonUtility.ToJson(record));PlayerPrefs.Save();
        }
        WorkshopMeasurementHistory GetWorkshopMeasureHistory()
        {
            if(workshopMeasureHistory!=null)return workshopMeasureHistory;
            var saved=PlayerPrefs.GetString(WorkshopMeasurementKey,"");
            try{if(saved.Length>0 && saved.Length<4096)workshopMeasureHistory=JsonUtility.FromJson<WorkshopMeasurementHistory>(saved);}
            catch(ArgumentException){ }
            if(workshopMeasureHistory==null || workshopMeasureHistory.lengths==null || workshopMeasureHistory.lengths.Count>30)
                workshopMeasureHistory=new WorkshopMeasurementHistory();
            workshopMeasureHistory.lengths.RemoveAll(x=>float.IsNaN(x)||x<=0||x>5.01f);
            return workshopMeasureHistory;
        }
        int TutorialPinMask=>PlayerPrefs.GetInt(WorkshopTutorialPinsKey,0);
        bool IsTutorialPinned(int page)=>page>=0 && page<WorkshopManual.Length && (TutorialPinMask&(1<<page))!=0;
        void OpenPinnedLesson(int page){manualPage=page;menuTab=WorkshopTutorialPage;DrawMenuPage();}
        void TogglePinnedTutorial(int page)
        {
            if(!HasFoundationPremium || page<0 || page>=WorkshopManual.Length)return;
            PlayerPrefs.SetInt(WorkshopTutorialPinsKey,TutorialPinMask^(1<<page));PlayerPrefs.Save();DrawMenuPage();
        }
        void OpenWorkshopUtilities(){workshopUtilityMode=0;menuTab=WorkshopUtilityPage;DrawMenuPage();}
        void SetWorkshopUtilityMode(int section){workshopUtilityMode=section;workshopMeasurePage=0;DrawMenuPage();}
        void DrawWorkshopUtilities()
        {
            Fill(menuPage,"Utility background",0,0,800,438,UiInk);
            var title=workshopUtilityMode switch{1=>"Toolbelt",2=>"Measurement History",3=>"Pinned Tutorials",_=>"Workshop Tools"};
            Label(menuPage,"Utility heading",title,27,16,615,48,35,UiCream,FontStyle.Bold);
            UiButton(menuPage,"BACK",657,21,115,40,()=>{if(workshopUtilityMode!=0)SetWorkshopUtilityMode(0);else{menuTab=0;DrawMenuPage();}},display:"Back");
            Fill(menuPage,"Utility rule",27,73,746,1,UiLine);
            if(workshopUtilityMode==1){
                if(!HasFoundationPremium){SetWorkshopUtilityMode(0);return;}
                Label(menuPage,"Belt fit","Choose the side that fits you. Swapping slots does not drop any tools.",28,86,741,51,20,UiMute);
                UiButton(menuPage,"BELT FIT",29,145,740,45,CycleExpandedBeltPosition,display:"Belt position: "+ExpandedBeltPositionLabel);
                for(int i=0;i<4;i++)Label(menuPage,"Belt slot "+i,(i+1)+". "+ExpandedBeltSlotLabel(i),30+i%2*375,211+i/2*47,365,38,20,UiCream);
                UiButton(menuPage,"SWAP BELT LEFT",29,321,358,47,()=>SwapExpandedBeltSide(0),display:"Swap left slots");
                UiButton(menuPage,"SWAP BELT RIGHT",411,321,358,47,()=>SwapExpandedBeltSide(1),display:"Swap right slots");
                return;
            }
            if(workshopUtilityMode==2){
                if(!HasFoundationPremium){SetWorkshopUtilityMode(0);return;}
                var records=GetWorkshopMeasureHistory().lengths;
                if(records.Count==0)Label(menuPage,"No measurements","Measure an object with the tape to see it here.",29,144,739,71,23,UiMute);
                for(int i=0;i<5 && i+workshopMeasurePage*5<records.Count;i++){
                    int n=i+workshopMeasurePage*5;float m=records[n];
                    string value=workshopImperialHistory?(m/.0254f).ToString("0.0",CultureInfo.InvariantCulture)+" in.":m.ToString("0.000",CultureInfo.InvariantCulture)+" m";
                    Label(menuPage,"Reading "+n,(n+1)+".  "+value,43,101+i*40,729,36,21,UiCream);
                }
                UiButton(menuPage,"UNITS",29,367,180,45,()=>{workshopImperialHistory=!workshopImperialHistory;DrawMenuPage();},display:workshopImperialHistory?"Show metres":"Show inches");
                if(workshopMeasurePage>0)UiButton(menuPage,"OLDER PAGE BACK",225,367,183,45,()=>{workshopMeasurePage--;DrawMenuPage();},display:"Newer");
                if((workshopMeasurePage+1)*5<records.Count)UiButton(menuPage,"OLDER PAGE FORWARD",421,367,155,45,()=>{workshopMeasurePage++;DrawMenuPage();},display:"Older");
                if(records.Count>1){
                    float diff=Mathf.Abs(records[0]-records[1]);
                    string display=workshopImperialHistory?(diff/.0254f).ToString("0.0",CultureInfo.InvariantCulture)+" in.":diff.ToString("0.000",CultureInfo.InvariantCulture)+" m";
                    Label(menuPage,"Recent difference","Difference between last two: "+display,43,306,720,34,19,UiGold);
                }
                if(records.Count>0)UiButton(menuPage,"EXPORT MEASUREMENTS",590,367,183,45,ExportWorkshopMeasurements,display:"Export locally");
                if(workshopUtilityFeedback.Length>0)Label(menuPage,"Export status",workshopUtilityFeedback,30,414,742,19,14,UiMute);
                return;
            }
            if(workshopUtilityMode==3){
                var pinned=new List<int>();
                for(int i=0;i<WorkshopManual.Length;i++)if(IsTutorialPinned(i))pinned.Add(i);
                if(pinned.Count==0)Label(menuPage,"No pins","Open Tutorial and use Pin Lesson on a page to see it here.",29,144,739,71,23,UiMute);
                for(int i=0;i<6 && i+workshopMeasurePage*6<pinned.Count;i++){
                    int n=pinned[i+workshopMeasurePage*6];
                    UiButton(menuPage,"PINNED GUIDE "+n,29,91+i*42,739,38,()=>OpenPinnedLesson(n),display:WorkshopManual[n].Title);
                }
                if(workshopMeasurePage>0)UiButton(menuPage,"PINNED PREVIOUS",29,367,183,45,()=>{workshopMeasurePage--;DrawMenuPage();},display:"Previous");
                if((workshopMeasurePage+1)*6<pinned.Count)UiButton(menuPage,"PINNED NEXT",225,367,183,45,()=>{workshopMeasurePage++;DrawMenuPage();},display:"Next");
                return;
            }
            if(!CrewGuest)UiButton(menuPage,"REMOVE ITEM",28,90,744,56,StartDeletePlacement,display:"Remove a placed item");
            if(HasFoundationPremium){
                Label(menuPage,"Plus header","FOUNDATION PLUS",29,172,710,30,16,UiGold,FontStyle.Bold);
                UiButton(menuPage,"TOOLBELT",29,215,359,50,()=>SetWorkshopUtilityMode(1),display:"Toolbelt setup");
                UiButton(menuPage,"BLUEPRINTS",413,215,359,50,OpenBlueprintLibrary,display:"Blueprints");
                UiButton(menuPage,"MEASUREMENT HISTORY",29,277,359,50,()=>SetWorkshopUtilityMode(2),display:"Measurement history");
                UiButton(menuPage,"PINNED LESSONS",413,277,359,50,()=>SetWorkshopUtilityMode(3),display:"Pinned tutorials");
            }else Label(menuPage,"Utilities note","Remove loose items you placed. Aim again and confirm to remove.",29,166,738,55,20,UiMute);
        }
    }
}