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

        void DrawTitle()
        {
            if(!introComplete){DrawStudioIntro();return;}
            if(hardwareXR && !titleFitConfirmed){DrawHeight();return;}
            var backdrop=UiRect(menuPage,"Title workshop backdrop",-500,-300,1800,1100).gameObject.AddComponent<RawImage>();
            backdrop.texture=titleBackdropTexture;backdrop.raycastTarget=false;backdrop.enabled=!hardwareXR;
            Fill(menuPage,"Full view shade",-500,-300,1800,1100,new Color32(14,19,20,(byte)(hardwareXR?15:125)));
            Fill(menuPage,"Title gradient",-500,-300,1000,1100,new Color32(14,19,20,205));
            Label(menuPage,"Title","FOUNDATION",-180,35,650,86,65,UiCream,FontStyle.Bold);
            Label(menuPage,"Subtitle","BUILD YOUR OWN WORLD",-177,124,600,40,19,UiMute);
            UiButton(menuPage,"NEW WORLD",-177,181,390,51,()=>{choosingNew=true;menuTab=20;DrawMenuPage();},true,display:"New World");
            UiButton(menuPage,"LOAD WORLD",-177,240,390,51,()=>{choosingNew=false;menuTab=20;DrawMenuPage();},display:"Load World");
            UiButton(menuPage,"ONLINE",-177,299,390,51,OpenCrew,display:"Join online");
            UiButton(menuPage,"OPTIONS",-177,358,390,51,()=>{menuTab=3;DrawMenuPage();},display:"Settings");
            UiButton(menuPage,"EXIT",-177,417,390,40,Application.Quit,display:"Exit");
            Label(menuPage,"Version","v"+Application.version,-177,458,270,27,16,UiMute);
        }

        void DrawPause()
        {
            Fill(menuPage,"Pause panel",245,50,310,374,new Color32(25,29,30,245));
            Label(menuPage,"Pause heading","Paused",268,92,260,52,32,UiCream,FontStyle.Bold);
            UiButton(menuPage,"RESUME",268,135,264,43,CloseMenuUI,true,display:"Resume");

            UiButton(menuPage,"FOOTING GUIDE",268,184,264,43,()=>{menuTab=11;DrawMenuPage();},display:"Mixer guide");
            UiButton(menuPage,"ONLINE",268,233,264,43,OpenCrew,display:"Online room");
            UiButton(menuPage,"OPTIONS",268,282,264,43,()=>{menuTab=3;DrawMenuPage();},display:"Settings");
            UiButton(menuPage,"MAIN MENU",268,331,264,43,ReturnToTitle,display:"Save and return");
        }

        int spawnCategory;
        static readonly string[] SpawnGroups={"Wood","Metal","Bricks & Blocks","Concrete","Drywall","Tools","Props","Other"};
        static readonly int[][] SpawnGroupItems={new[]{0,12,13},new[]{1,10,14},new[]{2},new[]{4,6,8},new[]{3,15},new int[0],new[]{9},new[]{5,7,11}};
        void SelectSpawnCategory(int category)
        {
            spawnCategory=category;showSpawnTools=category==5;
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
                if(CrewGuest && (category==5 || !SpawnGroupItems[category].Any(i=>CrewMaterialAllowed(i,0))))continue;
                int selected=category;
                UiButton(menuPage,category==5?"TOOLS":"CATEGORY "+category,20,65+category*43,190,38,
                    ()=>SelectSpawnCategory(selected),spawnCategory==category,display:SpawnGroups[category]);
            }
            string[] names={"Timber board","Steel bar","Brick","Plasterboard","Cement powder","Nail","Watering can","Screw","Gravel bucket","Survey stake","Sheet metal","Paint","Timber stud","Timber post","Flat steel bar","Mixing plaster"};
            Label(menuPage,"Category",SpawnGroups[spawnCategory],239,57,520,40,24,UiCream,FontStyle.Bold);
            if(showSpawnTools){
                int slot=0;
                foreach(var kind in PaletteToolKinds){
                    if(CrewGuest || !tools.Any(t=>t && t.PaletteManaged && t.Tool==kind))continue;
                    var selected=kind;int x=238+(slot%3)*181,y=102+(slot/3)*53;slot++;
                    string label=kind==ToolKind.UtilityKnife?"Utility knife":kind==ToolKind.HandSaw?"Hand saw":kind==ToolKind.ConcreteBucket?"Concrete bucket":kind==ToolKind.NailGun?"Nail gun":kind==ToolKind.Welder?"Welding torch":kind.ToString();
                    string id=kind==ToolKind.UtilityKnife?"TOOL UTILITY KNIFE":"TOOL "+kind.ToString().ToUpperInvariant();
                    UiButton(menuPage,id,x,y,169,45,()=>{SelectSpawnTool(selected);DrawMenuPage();},spawnSelected && spawnGhostIsTool && spawnGhostTool==kind,display:label);
                }
            }else{
                int card=0;
                foreach(int kind in SpawnGroupItems[spawnCategory]){
                    if(CrewGuest && !CrewMaterialAllowed(kind,0))continue;
                    if(!ResolveSpawnSelection(kind,0,out _,out _))continue;
                    int selected=kind;
                    UiButton(menuPage,"MATERIAL "+kind,238+card++*181,102,169,93,
                        ()=>{SelectSpawnMaterial(selected,0);DrawMenuPage();},spawnSelected && materialKind==kind,display:names[kind]);
                }
                if(spawnSelected && (materialKind<=1 || (materialKind>=10 && materialKind<15))){
                    string[] options=materialKind==11?new[]{"Linen","Workshop green","Oxide red"}:materialKind==10?
                        new[]{"0.65 × 0.45 m","1.2 × 0.6 m","1.8 × 0.9 m"}:new[]{"0.6 m","1.2 m","1.6 m"};
                    Label(menuPage,"Options title",materialKind==11?"Colour":"Size",239,218,520,36,21,UiCream,FontStyle.Bold);
                    for(int i=0;i<options.Length;i++){
                        int variant=i;
                        UiButton(menuPage,"LENGTH "+i,238+i*181,264,169,52,()=>{SelectSpawnMaterial(materialKind,variant);DrawMenuPage();},
                            materialVariant==i,display:options[i]);
                    }
                }
            }
            if(spawnCategory==4)Label(menuPage,"Plaster help","Scoop plaster with the trowel; stroke a broad board face.",238,233,540,68,18,UiMute);
            Label(menuPage,"Placement hint",spawnSelected?"Aim the ray and press trigger to place.":"Select an item to preview it.",238,354,540,40,18,UiCream);
            Label(menuPage,"Cancel hint","Close with A or the Close button.",238,396,540,31,16,UiMute);
        }
        void DrawTitleSlots()
        {
            Fill(menuPage,"Slot background",-500,-300,1800,1100,UiInk);
            Label(menuPage,"Slot heading",choosingNew?"New world":"Load world",38,25,540,68,43,UiCream,FontStyle.Bold);
            UiButton(menuPage,"BACK",650,34,120,46,()=>{menuTab=0;DrawMenuPage();},display:"Back");
            for(int i=0;i<3;i++){
                int slot=i; bool exists=File.Exists(SlotPath(i));
                bool hasBackup=File.Exists(SlotPath(i)+".bak");
                string label="World "+(i+1)+"  -  "+(exists?"Saved":hasBackup?"Backup available":"Empty");
                UiButton(menuPage,"SLOT "+(i+1),40,125+i*85,490,65,()=>OpenTitleSlot(slot),display:label);
                if(!choosingNew && hasBackup)
                    UiButton(menuPage,"BACKUP "+(i+1),545,125+i*85,190,65,()=>OpenTitleSlot(slot,true),display:"Load backup");
            }
            Label(menuPage,"Slot help",choosingNew?"Choose an empty slot. Existing saves are kept.":"Choose a saved world.",40,402,680,32,18,UiMute);
        }

        void OpenTitleSlot(int slot,bool backup=false)
        {
            string path=SlotPath(slot);
            if(choosingNew){
                if(File.Exists(path) || File.Exists(path+".bak")){AlertMenu("Choose an empty slot to keep the existing save and backup.");return;}
                ResetWorkshop();SelectSlot(slot);unreadableSlot=restoredBackup=false;
                if(!TrySaveWorkshop()){AlertMenu(notice);return;}
            }else if(!ReadWorkshop(slot,backup)){AlertMenu(notice);return;}
            orderAccepted=false;showOrderInField=false;tutorialPaused=true;
            atTitle=false;ShowTitleScene(false);CloseMenuUI();noticeUntil=0;
        }

        void ReturnToTitle()
        {
            if(CrewGuest)CloseCrew(true);
            else if(!TrySaveWorkshop()){AlertMenu(notice);return;}
            if(Hosting)CloseCrew(false);
            atTitle=true;ShowTitleScene(true);menuTab=0;DrawMenuPage();PlaceMenuUI();
        }
    }
}
