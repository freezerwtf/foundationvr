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
                CaptureTitleBackdrop();
                worldCameraMask=view.cullingMask;
                worldCameraClear=view.clearFlags;
                worldCameraColor=view.backgroundColor;
                view.cullingMask=1<<31;
                view.clearFlags=CameraClearFlags.SolidColor;
                view.backgroundColor=new Color(.045f,.06f,.065f);
            }else{
                view.cullingMask=worldCameraMask;
                view.clearFlags=worldCameraClear;
                view.backgroundColor=worldCameraColor;
            }
        }

        void DrawTitle()
        {
            var backdrop=UiRect(menuPage,"Title workshop backdrop",-500,-300,1800,1100).gameObject.AddComponent<RawImage>();
            backdrop.texture=titleBackdropTexture;backdrop.raycastTarget=false;
            Fill(menuPage,"Full view shade",-500,-300,1800,1100,new Color32(14,19,20,125));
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

            UiButton(menuPage,"ONLINE",268,233,264,43,OpenCrew,display:"Online room");
            UiButton(menuPage,"OPTIONS",268,282,264,43,()=>{menuTab=3;DrawMenuPage();},display:"Settings");
            UiButton(menuPage,"MAIN MENU",268,331,264,43,ReturnToTitle,display:"Save and return");
        }

        void DrawMaterials()
        {
            Fill(menuPage,"Spawn panel",0,0,800,438,UiInk);
            Label(menuPage,"Spawn heading","Spawn Items",24,14,545,51,34,UiCream,FontStyle.Bold);
            UiButton(menuPage,"CLOSE",655,20,116,42,CloseSpawnPalette,display:"Close");
            string[] names={"Wood","Metal","Brick","Drywall","Cement","Nails","Water","Screws","Gravel","Stake","Sheet metal","Paint"};
            int displayed=0;
            for(int i=0;i<names.Length;i++){
                if(CrewGuest && !CrewMaterialAllowed(i,0))continue;
                if(i==4 && !Resources.Load<GameObject>("WorkshopModels/cement_bag/Mesh"))continue;
                if(i==6 && !Resources.Load<GameObject>("WorkshopModels/watering_can_metal_01/Mesh"))continue;
                if((i==8 || i==11) && !Resources.Load<GameObject>("WorkshopModels/concrete_bucket/Mesh"))continue;
                int index=i;
                UiButton(menuPage,"MATERIAL "+i,25,72+(displayed++)*24,190,22,()=>{showSpawnTools=false;SelectSpawnMaterial(index,0);DrawMenuPage();},!showSpawnTools && spawnSelected && materialKind==i,display:names[i]);
            }
            if(!CrewGuest)UiButton(menuPage,"TOOLS",25,373,190,38,()=>{showSpawnTools=true;spawnSelected=false;ClearSpawnGhost();DrawMenuPage();},showSpawnTools,display:"Tools");
            Label(menuPage,"Category",showSpawnTools?"Tools":names[materialKind],244,80,480,38,25,UiCream,FontStyle.Bold);
            if(showSpawnTools){
                if(!CrewGuest){
                    int slot=0;
                    foreach(var kind in PaletteToolKinds){
                        if(!tools.Any(t=>t && t.PaletteManaged && t.Tool==kind))continue;
                        var selected=kind;int x=244+(slot%3)*169,y=124+(slot/3)*47;slot++;
                        string label=kind==ToolKind.UtilityKnife?"Utility knife":kind==ToolKind.HandSaw?"Hand saw":kind==ToolKind.ConcreteBucket?"Concrete bucket":kind==ToolKind.NailGun?"Nailer":kind==ToolKind.Welder?"Welding torch":kind.ToString();
                        string id=kind==ToolKind.UtilityKnife?"TOOL UTILITY KNIFE":"TOOL "+kind.ToString().ToUpperInvariant();
                        UiButton(menuPage,id,x,y,155,40,()=>{SelectSpawnTool(selected);DrawMenuPage();},spawnSelected && spawnGhostIsTool && spawnGhostTool==kind,display:label);
                    }
                }else Label(menuPage,"Tool note","The host places the shared tools.",244,150,510,48,18,UiMute);
            }else if(materialKind<2 || materialKind==10 || materialKind==11){
                string[] sizes=materialKind==11?new[]{"Linen","Workshop green","Oxide red"}:materialKind==10?new[]{"0.65 x 0.45 m","1.2 x 0.6 m","1.8 x 0.9 m"}:new[]{"0.6 m","1.2 m","1.6 m"};
                for(int i=0;i<sizes.Length;i++){
                    int index=i;
                    UiButton(menuPage,"LENGTH "+i,244+i*163,139,150,72,()=>{SelectSpawnMaterial(materialKind,index);DrawMenuPage();},spawnSelected && materialVariant==i,display:sizes[i]);
                }
            }else{
                string size=materialKind==2?"Standard brick":materialKind==3?"1.2 x 0.6 m sheet":materialKind==4?"10 kg cement bag":materialKind==5?"One loose nail":materialKind==6?"Watering can - 10 L":materialKind==7?"One loose screw":materialKind==8?"Bucket - two gravel measures":"Wooden survey stake";
                UiButton(menuPage,"ITEM",244,139,340,72,()=>{SelectSpawnMaterial(materialKind,0);DrawMenuPage();},spawnSelected,display:size);
            }
            Label(menuPage,"Placement hint",spawnSelected?(CrewGuest?"Aim at a level surface. The host checks placement.":"Point at a clear, level surface and press trigger."):"Select an item, then aim at the world.",244,318,520,42,17,UiMute);
            Label(menuPage,"Cancel hint","A / M closes without placing",244,370,500,35,16,UiMute);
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
