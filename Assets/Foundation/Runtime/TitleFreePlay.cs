using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        int worldCameraMask;
        CameraClearFlags worldCameraClear;
        Color worldCameraColor;
        RenderTexture titleBackdropTexture;
        Camera titleBackdropCamera;

        void CaptureTitleBackdrop()
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
            if(!titleBackdropTexture){
                titleBackdropTexture=new RenderTexture(1024,576,24,RenderTextureFormat.ARGB32){name="Title workshop view"};
                titleBackdropTexture.Create();
            }
            if(!titleBackdropCamera){
                var holder=new GameObject("Title backdrop camera");
                titleBackdropCamera=holder.AddComponent<Camera>();
                titleBackdropCamera.enabled=false;
                titleBackdropCamera.stereoTargetEye=StereoTargetEyeMask.None;
                titleBackdropCamera.cullingMask=~((1<<5)|(1<<31));
                titleBackdropCamera.clearFlags=CameraClearFlags.Skybox;
                titleBackdropCamera.fieldOfView=55;
                titleBackdropCamera.nearClipPlane=.05f;titleBackdropCamera.farClipPlane=100;
                holder.transform.SetPositionAndRotation(new Vector3(0,1.62f,-4.3f),Quaternion.LookRotation(new Vector3(0,-.025f,1)));
            }
            var body=walker.GetComponentsInChildren<Renderer>(true);
            var states=new bool[body.Length];
            for(int i=0;i<body.Length;i++){states[i]=body[i].enabled;body[i].enabled=false;}
            try{
                titleBackdropCamera.targetTexture=titleBackdropTexture;
                titleBackdropCamera.Render();
            }finally{
                titleBackdropCamera.targetTexture=null;
                for(int i=0;i<body.Length;i++)if(body[i])body[i].enabled=states[i];
            }
        }

        void ShowTitleScene(bool show)
        {
            if(show){
                if(!hardwareXR)CaptureTitleBackdrop();
                worldCameraMask=view.cullingMask;
                worldCameraClear=view.clearFlags;
                worldCameraColor=view.backgroundColor;
                view.cullingMask=hardwareXR?(worldCameraMask|(1<<31)):((1<<31)|(1<<30));
                view.clearFlags=hardwareXR?worldCameraClear:CameraClearFlags.SolidColor;
                view.backgroundColor=hardwareXR?worldCameraColor:new Color(.045f,.06f,.065f);
            }else{
                view.cullingMask=worldCameraMask;
                view.clearFlags=worldCameraClear;
                view.backgroundColor=worldCameraColor;
            }
        }

        void TitleOption(string key,string caption,float y,System.Action action,bool primary=false)
        {
            const float x=-173,width=292,height=42;
            var frame=UiRect(menuPage,key,x,y,width,height);
            var idle=primary?(Color)UiGold:new Color(0,0,0,0);
            var over=primary?(Color)UiBright:new Color(.07f,.09f,.095f,.71f);
            var plate=Fill(frame,"Title option",0,0,width,height,idle);
            Label(frame,"Caption",caption,14,0,width-24,height,22,primary?UiInk:UiCream,FontStyle.Bold,TextAnchor.MiddleLeft);
            RegisterUiButton(frame,key,width,height,action,plate,idle,over,true);
        }
        void DrawTitle()
        {
            if(!introComplete){DrawStudioIntro();return;}
            if(hardwareXR && !titleFitConfirmed){DrawHeight();return;}
            var backdrop=UiRect(menuPage,"Title workshop backdrop",-500,-310,1800,1100).gameObject.AddComponent<RawImage>();
            backdrop.texture=titleBackdropTexture;backdrop.raycastTarget=false;backdrop.enabled=!hardwareXR;
            Fill(menuPage,"Full view shade",-500,-310,1800,1100,new Color32(14,18,19,(byte)(hardwareXR?18:97)));
            Fill(menuPage,"Title backing",-500,-310,695,1100,new Color32(20,17,14,137));
            Label(menuPage,"Title","FOUNDATION",-173,47,625,72,57,UiCream,FontStyle.Bold);
            TitleOption("NEW WORLD","New World",140,StartNewWorld,true);
            TitleOption("LOAD WORLD","Load World",187,()=>OpenSlotPage(false));
            TitleOption("ONLINE","Join World",234,OpenCrew);
            TitleOption("OPTIONS","Settings",281,()=>{menuTab=3;DrawMenuPage();});
            TitleOption("EXIT","Exit",328,Application.Quit);
            Label(menuPage,"Version","v"+Application.version,-173,451,275,25,15,UiMute);
        }

        void DrawPause()
        {
            Fill(menuPage,"Pause panel",202,27,396,386,new Color32(23,27,32,248));
            Label(menuPage,"Pause heading","PAUSED",220,47,360,46,30,UiCream,FontStyle.Bold,TextAnchor.MiddleCenter);
            Fill(menuPage,"Join code border",225,99,350,72,new Color32(110,117,120,255));
            Fill(menuPage,"Join code field",227,101,346,68,new Color32(27,32,37,255));
            Label(menuPage,"Code label","JOIN CODE",233,102,333,27,13,UiMute,FontStyle.Bold,TextAnchor.MiddleCenter);
            Label(menuPage,"Code value",relayHost&&!string.IsNullOrEmpty(crewCode)?crewCode:Hosting?"Creating room":"No online room",230,126,340,38,21,UiCream,FontStyle.Bold,TextAnchor.MiddleCenter);
            if(relayHost && !string.IsNullOrEmpty(crewCode))
                UiButton(menuPage,"ROTATE CODE",367,175,207,29,()=>RelayModerate("rotate"),compact:true,display:"Regenerate code");
            UiButton(menuPage,"RESUME",225,206,350,32,CloseMenuUI,true,display:"Resume");
            UiButton(menuPage,"ONLINE",225,239,350,32,OpenCrew,display:Hosting||CrewGuest?"Players":"Host or join a world");
            UiButton(menuPage,"OPTIONS",225,272,170,32,()=>{menuTab=3;DrawMenuPage();},display:"Settings");
            if(!CrewGuest){
                UiButton(menuPage,"SAVE WORLD",405,272,170,32,()=>OpenSlotPage(true),display:"Save");
                UiButton(menuPage,"AUTOSAVE",225,306,350,32,DrawAutosavePage,display:autosaveSlot<0?"Autosave: Off":"Autosave: Slot "+(autosaveSlot+1));
            }
            UiButton(menuPage,"MAIN MENU",225,344,350,35,ShowLeaveWorld,display:"Return to Main Menu");
        }

        int spawnCategory;
        static readonly string[] SpawnGroups={"Wood","Metal","Bricks","Drywall","Tools","Props","Other"};
        static readonly int[][] SpawnGroupItems={new[]{0,12,13,16},new[]{1,10,14,18},new[]{2,17},new[]{3,15},new int[0],new[]{8,9},new[]{5,7,11}};
        void SelectSpawnCategory(int category)
        {
            spawnCategory=category;showSpawnTools=category==4;
            spawnSelected=false;ClearSpawnGhost();DrawMenuPage();
        }
        void DrawMaterials()
        {
            Fill(menuPage,"Spawn border",0,0,800,438,new Color32(91,138,153,245));
            Fill(menuPage,"Spawn panel",2,2,796,434,UiInk);
            Fill(menuPage,"Category rail",12,60,206,361,new Color32(27,30,31,255));
            Label(menuPage,"Spawn heading","Spawn Items",20,9,545,46,30,UiCream,FontStyle.Bold);
            UiButton(menuPage,"CLOSE",681,13,98,36,CloseSpawnPalette,display:"Close");
            for(int category=0;category<SpawnGroups.Length;category++){
                if(CrewGuest && (category==4 || !SpawnGroupItems[category].Any(i=>CrewMaterialAllowed(i,0))))continue;
                int selected=category;
                UiButton(menuPage,category==4?"TOOLS":"CATEGORY "+category,20,65+category*43,190,38,
                    ()=>SelectSpawnCategory(selected),spawnCategory==category,display:SpawnGroups[category]);
            }
            string[] names={"Timber board","Steel bar","Brick","Plasterboard","Cement powder","Nail","Watering can","Screw","Gravel bucket","Survey stake","Sheet metal","Paint","Timber stud","Timber post","Flat steel bar","Mixing plaster","Plywood sheet","Mortar pail","90° angle bracket"};
            Label(menuPage,"Category",SpawnGroups[spawnCategory],239,57,520,40,24,UiCream,FontStyle.Bold);
            if(showSpawnTools){
                int slot=0;
                foreach(var kind in PaletteToolKinds){
                    if(CrewGuest || !tools.Any(t=>t && t.PaletteManaged && t.Tool==kind))continue;
                    var selected=kind;int x=238+(slot%3)*181,y=102+(slot/3)*48;slot++;
                    string label=kind==ToolKind.UtilityKnife?"Utility knife":kind==ToolKind.HandSaw?"Hand saw":kind==ToolKind.Welder?"Welding torch":kind==ToolKind.BrickTrowel?"Brick trowel":kind==ToolKind.PlasteringFloat?"Plastering float":kind.ToString();
                    string id=kind==ToolKind.UtilityKnife?"TOOL UTILITY KNIFE":"TOOL "+kind.ToString().ToUpperInvariant();
                    UiButton(menuPage,id,x,y,169,45,()=>{SelectSpawnTool(selected);DrawMenuPage();},spawnSelected && spawnGhostIsTool && spawnGhostTool==kind,display:label);
                }
            }else{
                int card=0;
                foreach(int kind in SpawnGroupItems[spawnCategory]){
                    if(CrewGuest && !CrewMaterialAllowed(kind,0))continue;
                    if(!ResolveSpawnSelection(kind,0,out _,out _))continue;
                    int selected=kind;
                    UiButton(menuPage,"MATERIAL "+kind,238+(card%3)*181,102+(card++/3)*66,169,59,
                        ()=>{SelectSpawnMaterial(selected,0);DrawMenuPage();},spawnSelected && materialKind==kind,display:names[kind]);
                }
                if(spawnSelected && (materialKind<=1 || materialKind==5 || (materialKind>=10 && materialKind<15))){
                    string[] options=materialKind==5?new[]{"65 mm","100 mm","140 mm"}:materialKind==11?new[]{"Linen","Workshop green","Oxide red"}:materialKind==10?
                        new[]{"0.65 × 0.45 m","1.2 × 0.6 m","1.8 × 0.9 m"}:new[]{"0.6 m","1.2 m","1.6 m"};
                    Label(menuPage,"Options title",materialKind==11?"Colour":"Size",239,218,520,36,21,UiCream,FontStyle.Bold);
                    for(int i=0;i<options.Length;i++){
                        int variant=i;
                        UiButton(menuPage,"LENGTH "+i,238+i*181,264,169,52,()=>{SelectSpawnMaterial(materialKind,variant);DrawMenuPage();},
                            materialVariant==i,display:options[i]);
                    }
                }
            }
            if(spawnCategory==3)Label(menuPage,"Plaster help","Load the plastering float, then stroke the broad face of the board.",238,233,540,68,18,UiMute);
            Label(menuPage,"Placement hint",spawnSelected?"Aim the ray and press trigger to place.":"Select an item to preview it.",238,354,540,40,18,UiCream);
            Label(menuPage,"Cancel hint","Close with A or the Close button.",238,396,540,31,16,UiMute);
        }
        void ReturnToTitle()
        {
            if(CrewGuest)CloseCrew(true);
            ClearWorldAutosave();
            if(Hosting)CloseCrew(false);
            ResetMovementActions(true);
            atTitle=true;ShowTitleScene(true);menuTab=0;DrawMenuPage();PlaceMenuUI();
        }
    }
}
