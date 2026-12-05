using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        int worldCameraMask;
        CameraClearFlags worldCameraClear;
        Color worldCameraColor;
        bool titleSceneShowing;
        void ShowTitleScene(bool show)
        {
            if(show){
                if(!titleSceneShowing){
                    worldCameraMask=view.cullingMask;
                    worldCameraClear=view.clearFlags;
                    worldCameraColor=view.backgroundColor;
                    titleSceneShowing=true;
                }
                // The start screen is its own stationary space. Do not render the
                // loaded world, floor, avatar, hands or action HUD behind its menu.
                ShowStationaryTitleBackdrop(true);
                view.cullingMask=StationaryTitleMask;
                view.clearFlags=RenderSettings.skybox?CameraClearFlags.Skybox:CameraClearFlags.SolidColor;
                view.backgroundColor=new Color(.34f,.43f,.48f);
                walkingVelocity=Vector3.zero;verticalVelocity=0;virtualCrouchOffset=0;
                roomHeadKnown=false;ResetMovementActions(true);
                if(teleportAiming)HandleTeleport(false,rightAim,false);
                if(suit)suit.gameObject.SetActive(false);
                rightGlove?.SetVisible(false);leftGlove?.SetVisible(false);
            }else if(titleSceneShowing){
                titleSceneShowing=false;
                ShowStationaryTitleBackdrop(false);
                view.cullingMask=worldCameraMask;
                view.clearFlags=worldCameraClear;
                view.backgroundColor=worldCameraColor;
            }
        }
        void DrawTitle()
        {
            if(hardwareXR && !titleFitConfirmed){DrawHeight();return;}
            if(EnsureCrewProfileOnTitle())return;
            // The real workshop vignette fills the background; keep only the central menu card opaque.
            Fill(menuPage,"Start frame",62,14,676,423,UiLine);
            Fill(menuPage,"Start panel",63,15,674,421,UiInk);
            Fill(menuPage,"Accent",91,43,36,3,UiGold);
            Label(menuPage,"Studio","FREEZER.WTF  /  WORKSHOP SANDBOX",139,30,555,30,14,UiGold,FontStyle.Bold);
            Label(menuPage,"Title","FOUNDATION",90,60,622,74,61,UiCream,FontStyle.Bold);
            Label(menuPage,"Subtitle","Build what you want, how you want.",92,130,565,35,20,UiMute);
            Fill(menuPage,"Rule",90,176,619,1,UiLine);
            UiButton(menuPage,"NEW WORLD",91,192,306,58,StartNewWorld,true,display:"New World");
            UiButton(menuPage,"LOAD WORLD",410,192,297,58,()=>OpenSlotPage(false),display:"Load World");
            UiButton(menuPage,"ONLINE",91,263,306,51,OpenCrew,display:"Join World");
            UiButton(menuPage,"TUTORIAL",410,263,297,51,OpenWorkshopTutorial,display:"Tutorial");
            UiButton(menuPage,"OPTIONS",91,328,199,47,()=>{menuTab=3;DrawMenuPage();},display:"Settings");
            UiButton(menuPage,"UPDATE LOGS",299,328,199,47,OpenUpdateHistory,display:"Update Logs");
            UiButton(menuPage,"ADD-ONS",507,328,200,47,OpenFoundationShop,display:"Add-ons");
            Label(menuPage,"Version","v"+Application.version,92,393,227,25,15,UiMute);
            UiButton(menuPage,"EXIT",587,388,120,34,Application.Quit,compact:true,display:"Exit");
        }

        void DrawPause()
        {
            Fill(menuPage,"Pause frame",135,12,530,414,UiLine);
            Fill(menuPage,"Pause panel",137,14,526,410,UiInk);
            Label(menuPage,"Pause heading",workshopPracticeActive?"PRACTICE":"PAUSED",156,23,330,48,32,UiCream,FontStyle.Bold);
            Label(menuPage,"Game version","v"+Application.version,548,30,94,31,14,UiMute,FontStyle.Normal,TextAnchor.MiddleRight);
            Fill(menuPage,"Session card",153,79,494,83,UiSurface);
            if(workshopPracticeActive){
                Label(menuPage,"Practice hint",WorkshopPracticeHint(),168,91,465,58,17,UiCream);
            }else{
                Label(menuPage,"Code label","JOIN CODE",168,88,263,24,13,UiGold,FontStyle.Bold);
                Label(menuPage,"Code value",CrewJoinCodeLabel,168,113,270,34,25,UiCream,FontStyle.Bold);
                if(CanRegenerateCrewJoinCode)UiButton(menuPage,"ROTATE CODE",449,104,181,38,RegenerateCrewJoinCode,display:"Regenerate code");
            }
            UiButton(menuPage,"RESUME",153,173,494,45,CloseMenuUI,true,display:"Resume");
            UiButton(menuPage,"OPTIONS",153,229,240,36,()=>{menuTab=3;DrawMenuPage();},display:"Settings");
            UiButton(menuPage,"ONLINE",407,229,240,36,workshopPracticeActive?OpenWorkshopTutorial:OpenPlayers,display:workshopPracticeActive?"Tutorial":"Players");
            if(!CrewGuest && !workshopPracticeActive){
                UiButton(menuPage,"SAVE WORLD",153,273,240,35,()=>OpenSlotPage(true),display:"Save");
                UiButton(menuPage,"AUTOSAVE",407,273,240,35,DrawAutosavePage,display:autosaveSlot<0?"Autosave: Off":"Autosave: Slot "+(autosaveSlot+1));
            }
            UiButton(menuPage,"BUG REPORT",153,316,240,35,OpenBugReport,display:"Report a bug");
            if(!CrewGuest)UiButton(menuPage,"WORKSHOP UTILITIES",407,316,240,35,OpenWorkshopUtilities,display:"Workshop tools");
            UiButton(menuPage,"MAIN MENU",153,369,494,38,workshopPracticeActive?ReturnToTitle:ShowLeaveWorld,display:"Return to Main Menu");
        }

        int spawnCategory;
        const int PlusWorkshopCategory=7, VehicleCategory=8;
        static readonly string[] SpawnGroups={"Wood","Metal","Bricks & blocks","Drywall","Tools","Props","Other","Plus stock","Vehicles"};
        static readonly int[][] SpawnGroupItems={new[]{0,12,13,16,26},new[]{1,10,14,18,20,22},new[]{2,17,19},new[]{3,15},new int[0],new[]{8,EmptyBucketMaterialId,SandBucketMaterialId,WaterBucketMaterialId,DirtBucketMaterialId,9,21,ConeMaterialId,BarrierMaterialId,ScaffoldMaterialId},new[]{5,7,11},new[]{32,33,34},new[]{24,25}};
        void SelectSpawnCategory(int category)
        {
            if(category==PlusWorkshopCategory && !HasThisWorkshopMaterialAccess)return;
            spawnCategory=category;showSpawnTools=category==4;
            materialQuantity=1;spawnSelected=false;ClearSpawnGhost();DrawMenuPage();
        }
        void DrawMaterials()
        {
            Fill(menuPage,"Spawn border",0,0,800,438,new Color32(91,138,153,245));
            Fill(menuPage,"Spawn panel",2,2,796,434,UiInk);
            Fill(menuPage,"Category rail",12,60,206,361,new Color32(24,31,42,255));
            Fill(menuPage,"Catalogue divider",223,65,1,349,new Color32(81,113,140,180));
            Label(menuPage,"Spawn heading","Spawn Items",20,9,545,46,30,UiCream,FontStyle.Bold);
            UiButton(menuPage,"CLOSE",681,13,98,36,CloseSpawnPalette,display:"Close");
            if(DrawFoundationPlusQuickDrawer())return;
            int tabRow=0;
            for(int category=0;category<SpawnGroups.Length;category++){
                if(category==PlusWorkshopCategory && !HasThisWorkshopMaterialAccess)continue;
                if(category==VehicleCategory && !SpawnGroupItems[category].Any(i=>SpawnOptionCount(i)>0))continue;
                if(CrewGuest && category!=4 && !SpawnGroupItems[category].Any(i=>CrewMaterialAllowed(i,0)))continue;
                int selected=category;
                SpawnRailTab(category==4?"TOOLS":"CATEGORY "+category,69+tabRow++*37,SpawnGroups[category],spawnCategory==category,()=>SelectSpawnCategory(selected));
            }
            Label(menuPage,"Category",SpawnGroups[spawnCategory],239,57,520,40,24,UiCream,FontStyle.Bold);
            if(showSpawnTools){
                int slot=0;
                foreach(var kind in PaletteToolKinds){
                    if(!PaletteToolAt(kind,0))continue;
                    var selected=kind;int x=238+(slot%4)*136,y=102+(slot/4)*52;slot++;
                    string label=kind==ToolKind.UtilityKnife?"Utility knife":kind==ToolKind.HandSaw?"Hand saw":kind==ToolKind.Welder?"Welding torch":kind==ToolKind.BrickTrowel?"Brick trowel":kind==ToolKind.MeasuringTape?"Measuring tape":kind==ToolKind.AngleGrinder?"Angle grinder":kind==ToolKind.PlasteringFloat?"Plastering float":kind==ToolKind.SpiritLevel?"Spirit level":kind.ToString();
                    string id=kind==ToolKind.UtilityKnife?"TOOL UTILITY KNIFE":"TOOL "+kind.ToString().ToUpperInvariant();
                    UiButton(menuPage,id,x,y,129,46,()=>{SelectSpawnTool(selected);DrawMenuPage();},spawnSelected && spawnGhostIsTool && spawnGhostTool==kind,display:label);
                }
            }else{
                int card=0;
                foreach(int kind in SpawnGroupItems[spawnCategory]){
                    if(CrewGuest && !CrewMaterialAllowed(kind,0))continue;
                    if(!CanUseWorkshopStock(kind) || !ResolveSpawnSelection(kind,0,out _,out _))continue;
                    int selected=kind;
                    UiButton(menuPage,"MATERIAL "+kind,238+(card%3)*181,102+(card++/3)*66,169,59,
                        ()=>{SelectSpawnMaterial(selected,0);DrawMenuPage();},spawnSelected && materialKind==kind,display:ExpandedSpawnLabel(kind));
                }
                if(spawnSelected)DrawPlacementSelectors();
            }
            if(spawnCategory==PlusWorkshopCategory && CrewGuest && !spawnSelected)
                Label(menuPage,"Shared stock help","Your host shares these materials in this world.",238,230,540,65,18,UiMute);
            if(spawnCategory==3 && !spawnSelected)Label(menuPage,"Plaster help","Load the plastering float, then stroke the broad face of the board.",238,233,540,68,18,UiMute);
            Label(menuPage,"Placement hint",spawnSelected?"Aim the beam and press trigger to place.":"Select an item to preview it.",238,366,540,39,18,UiCream);
            Label(menuPage,"Cancel hint","Close with A or the Close button.",238,405,540,27,16,UiMute);
        }
        void SpawnRailTab(string id,int y,string label,bool selected,Action activate)
        {
            const int width=190,height=32;
            var frame=UiRect(menuPage,id,20,y,width,height);
            Color tint=selected?new Color32(27,100,156,255):new Color32(32,42,55,255);
            Color hover=selected?new Color32(43,129,186,255):new Color32(56,79,101,255);
            Fill(frame,"Tab outline",0,0,width,height,selected?new Color32(83,193,246,255):UiLine);
            var plate=Fill(frame,"Tab plate",1,1,width-2,height-2,tint);
            Fill(frame,"Tab indicator",1,1,selected?4:2,height-2,selected?new Color32(112,219,255,255):new Color32(87,109,130,255));
            Label(frame,"Tab title",label,12,0,width-18,height,17,UiCream,FontStyle.Bold);
            RegisterUiButton(frame,id,width,height,activate,plate,tint,hover,true);
        }
        void DrawPlacementSelectors()
        {
            Fill(menuPage,"Placement rule",238,298,531,1,UiLine);
            var options=ExpandedSpawnOptions(materialKind);
            Label(menuPage,"Options title",materialKind==11?"Colour":materialKind is 0 or 1 or 12 or 13 or 14 or 20 or 21?"Length":"Size",239,301,225,21,15,UiMute,FontStyle.Bold);
            Label(menuPage,"Quantity title","Quantity",548,301,221,21,15,UiMute,FontStyle.Bold);
            int variant=Mathf.Clamp(materialVariant,0,Mathf.Max(0,options.Length-1));
            if(variant>0)UiButton(menuPage,"SIZE MINUS",238,324,42,39,()=>{SelectSpawnMaterial(materialKind,variant-1);DrawMenuPage();},display:"-");
            Label(menuPage,"Selected size",options.Length>0?options[variant]:"Standard",282,324,197,39,17,UiCream,FontStyle.Bold,TextAnchor.MiddleCenter);
            if(variant+1<options.Length)UiButton(menuPage,"SIZE PLUS",481,324,42,39,()=>{SelectSpawnMaterial(materialKind,variant+1);DrawMenuPage();},display:"+");
            if(materialQuantity>1)UiButton(menuPage,"QUANTITY MINUS",548,324,42,39,()=>ChangePlacementQuantity(-1),display:"-");
            Label(menuPage,"Selected quantity",materialQuantity.ToString(),592,324,126,39,20,UiCream,FontStyle.Bold,TextAnchor.MiddleCenter);
            if(materialQuantity<PaletteBatchLimit(spawnGhostStock))UiButton(menuPage,"QUANTITY PLUS",720,324,42,39,()=>ChangePlacementQuantity(1),display:"+");
        }
        void ChangePlacementQuantity(int delta)
        {
            materialQuantity=Mathf.Clamp(materialQuantity+delta,1,PaletteBatchLimit(spawnGhostStock));
            SelectSpawnMaterial(materialKind,materialVariant);DrawMenuPage();
        }
        void ReturnToTitle()
        {
            ExitWorkshopVehicle();
            if(CrewGuest)CloseCrew(true);
            workshopPracticeActive=false;
            ClearWorldAutosave();
            if(Hosting)CloseCrew(false);
            ResetMovementActions(true);
            atTitle=true;ShowTitleScene(true);workMenu.gameObject.SetActive(!hardwareXR||poseReady);menuNeedsPose=true;menuTab=0;DrawMenuPage();PlaceMenuUI();
        }
    }
}
