using UnityEngine;
using UnityEngine.UI;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int WorkshopTutorialPage=31;
        bool workshopPracticeActive;
        int workshopPracticeLesson;
        static readonly string[] PracticeInputs={"move","jump","spawn","pause","grab","drill-reverse"};
        static readonly string[] PracticeTitles={"Move and look","Jump","Open the spawn menu","Open Pause","Pick up a tool","Reverse the drill"};
        static readonly string[] QuestPractice={"Move the LEFT thumbstick.","Click the RIGHT thumbstick.","Press A on the right controller.","Press X on the left controller.","Aim your hand at a tool and squeeze Grip.","Hold the drill and press B (right hand) or Y (left hand)."};
        static readonly string[] DesktopPractice={"Press W, A, S or D.","Press Space.","Press M.","Press Esc.","Point at a tool and press E.","Hold the drill and press R."};
        static readonly (string Title,string Body,string Figure)[] WorkshopManual={
            ("Movement and menus","Left stick walks; right stick turns. Click left stick to crouch and right stick to jump. X opens Pause. A opens or closes Spawn. On PC: WASD, C, Space, Esc and M.","X  /  A"),
            ("Spawn and stack","Pick a category, item and any size. Aim the ghost at a clear surface and pull the right trigger. A valid piece can be placed on top of existing material.","GHOST"),
            ("Grip and carry","Reach for the tool or material and squeeze Grip. Hold timber where it balances. Release gently if you want to place it rather than throw it.","GRIP"),
            ("Hammer and nail","Place a nail point-first against your stock. Strike the head; draw back between hits. Use the hammer claw to pull an installed nail.","NAIL"),
            ("Drill and screws","Set a loose screw against your stock. Seat the bit in the head and hold Trigger. Press B (right hand) or Y (left hand) while holding the drill to switch between drive and reverse.","DRIVE / REV"),
            ("Screwdriver and brackets","Put a screw in a bracket hole, seat the screwdriver and turn it. Secure both flanges to join the pieces. The bracket lines up timber before it is fastened.","90 DEG"),
            ("Hand saw","Grab the handle with the blade pointing forwards. Rest the teeth against the wood and saw back and forth, keeping the blade aligned with the cut.","PUSH / PULL"),
            ("Pencil and eraser","Touch the pencil tip to wood. A closed pencil circle helps line up a loose nail or screw, but is optional. Rub over a mark with the eraser to remove it.","MARK"),
            ("Shovel, gravel and stakes","Scoop with the blade through the dirt, then tip it into a hole or pile. Scoop loose piles again to reuse them. Lay out a rectangle with stakes for a neater excavation.","SCOOP"),
            ("Bricklaying","Load the brick tool from the mortar pail, hold it near a brick and pull Trigger to coat it. Lay the next brick while the mortar is dark and wet; it lightens as it sets.","MORTAR"),
            ("Plasterboard and knife","Extend the blade before scoring the face of plasterboard or carving timber. Retract it when done. For plaster, load the plastering float and stroke it across the broad board face.","BLADE"),
            ("Welder","Hold Trigger with the tip against metal and move it to lay a bead. Hold steady where two pieces touch to join them.","SEAM"),
            ("Paint","Dip the paintbrush bristles in a paint container. Brush the object to apply the colour. Reload the brush when it runs dry.","BRUSH"),
            ("Ladder and toolbelt","Grip a rung and climb hand over hand. Aim at the top section and pull trigger to extend or retract it. If you have the toolbelt, release a tool near your hip to store it and grip the same slot to retrieve it.","BELT"),
            ("Tape and angle grinder","Aim and pull Trigger to mark a start point. Aim at a second spot and pull Trigger to measure. Hold Trigger with the disc against any metal face to grind. Hold the disc across loose stock to cut it.","TOOLS"),
            ("Saving","In your own world, choose Pause, then Save to name one of ten slots. If you want automatic saves, choose a target slot in Autosave. Tutorial practice never changes your save slots.","SAVE"),
        };
        int manualPage;
        void OpenWorkshopTutorial()
        {
            manualPage=HasFoundationPremium?Mathf.Clamp(PlayerPrefs.GetInt(WorkshopGuideLastKey,0),0,WorkshopManual.Length-1):0;
            menuTab=WorkshopTutorialPage; DrawMenuPage();
        }
        void DrawWorkshopTutorial()
        {
            Fill(menuPage,"Tutorial page",0,0,800,438,UiInk);
            var row=WorkshopManual[manualPage];
            if(HasFoundationPremium && PlayerPrefs.GetInt(WorkshopGuideLastKey,-1)!=manualPage){
                PlayerPrefs.SetInt(WorkshopGuideLastKey,manualPage);PlayerPrefs.Save();
            }
            Label(menuPage,"Title","Workshop Tutorial",25,15,610,52,36,UiCream,FontStyle.Bold);
            UiButton(menuPage,"BACK",649,22,125,40,()=>{menuTab=0;DrawMenuPage();},display:"Back");
            Fill(menuPage,"Lesson panel",26,83,746,249,UiSurface);
            Label(menuPage,"Page number",$"TOOL & CONTROL GUIDE   /   {manualPage+1:D2} OF {WorkshopManual.Length:D2}",46,97,524,28,14,UiGold,FontStyle.Bold);
            Label(menuPage,"Lesson title",row.Title,46,128,465,47,28,UiCream,FontStyle.Bold);
            Label(menuPage,"Lesson description",row.Body,46,184,458,115,22,UiCream,FontStyle.Normal,TextAnchor.UpperLeft);
            var diagram=UiRect(menuPage,"Lesson illustration",526,116,223,172);
            DrawPracticeIllustration(diagram,row.Figure,manualPage);
            if(manualPage>0)UiButton(menuPage,"PREVIOUS LESSON",26,348,134,43,()=>{manualPage--;DrawMenuPage();},display:"Previous");
            if(manualPage+1<WorkshopManual.Length)UiButton(menuPage,"NEXT LESSON",170,348,134,43,()=>{manualPage++;DrawMenuPage();},display:"Next");
            if(HasFoundationPremium)UiButton(menuPage,"PIN LESSON",315,348,143,43,()=>TogglePinnedTutorial(manualPage),display:IsTutorialPinned(manualPage)?"Unpin lesson":"Pin lesson");
            if(atTitle)UiButton(menuPage,"BEGIN PRACTICE",469,348,303,43,BeginWorkshopPractice,true,display:"Try the controls");
            if(atTitle)Label(menuPage,"Safe practice","Practice opens an offline workshop and does not use a save slot.",29,404,735,27,16,UiMute);
        }

        void DrawPracticeIllustration(RectTransform d,string legend,int lesson)
        {
            Fill(d,"Illustration background",0,0,223,172,UiInk);
            Fill(d,"Illustration frame",12,12,199,148,UiLine);
            Fill(d,"Illustration inner",13,13,197,146,UiInk);
            void Block(float x,float y,float w,float h,Color c)=>Fill(d,"Diagram shape",x,y,w,h,c);
            void Stroke(float x,float y,float x2,float y2,float thick,Color color) {
                float dx=x2-x, dy=y2-y;
                var line=Fill(d,"Diagram line",x,y,Mathf.Sqrt(dx*dx+dy*dy),thick,color).rectTransform;
                line.localEulerAngles=new Vector3(0,0,-Mathf.Atan2(dy,dx)*Mathf.Rad2Deg);
            }
            switch(lesson){
                case 0: case 2:
                    Block(63,37,97,64,UiLine); Block(71,45,81,48,UiSurface);
                    Block(82,62,21,21,UiGreen);Block(119,59,19,19,UiGold);
                    Stroke(78,92,62,118,7,UiMute);Stroke(148,92,163,118,7,UiMute);
                    break;
                case 8: case 13:
                    Stroke(73,110,141,37,8,UiGold); Stroke(64,102,130,29,8,UiMute);
                    if(lesson==13)for(int j=0;j<4;j++)Stroke(68+j*15,99-j*16,82+j*15,107-j*16,5,UiGreen);
                    else Block(57,94,27,20,UiMute);
                    break;
                case 1: case 9: case 10: case 15:
                    Block(49,63,124,48,UiRaised);
                    Block(56,56,112,8,UiGold);Block(60,74,102,5,UiMute);
                    Block(68,87,85,4,UiGreen);
                    break;
                default:
                    Stroke(142,67,171,67,5,UiMute);
                    Block(68,48,76,35,UiGold);
                    Stroke(104,76,87,109,17,UiMute);
                    Stroke(44,112,176,112,3,UiGreen);
                    break;
            }
            Label(d,"Figure label",legend,15,123,193,30,16,UiCream,FontStyle.Bold,TextAnchor.MiddleCenter);
        }
        void BeginWorkshopPractice()
        {
            if(!RequireCrewProfileForTitleWorld())return;
            workshopPracticeLesson=0;workshopPracticeActive=true;StartNewWorld();ShowWorkshopPracticeStatus();
        }
        void RecordWorkshopPractice(string action)
        {
            if(!workshopPracticeActive || workshopPracticeLesson>=PracticeInputs.Length
               || PracticeInputs[workshopPracticeLesson]!=action)return;
            ++workshopPracticeLesson;ShowWorkshopPracticeStatus();
        }
        string WorkshopPracticeHint()
        {
            if(workshopPracticeLesson>=PracticeTitles.Length)return "Practice complete. Keep exploring or return to the main menu from Pause.";
            int i=workshopPracticeLesson;
            return $"PRACTICE {i+1}/{PracticeTitles.Length}: {PracticeTitles[i]}\n"+(hardwareXR?QuestPractice[i]:DesktopPractice[i]);
        }
        void ShowWorkshopPracticeStatus()
        {
            if(!workshopPracticeActive)return;
            OutputStatus(WorkshopPracticeHint());
        }
    }
}