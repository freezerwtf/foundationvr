using System.IO;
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
            UiButton(menuPage,"RESUME",268,155,264,49,CloseMenuUI,true,display:"Resume");
            UiButton(menuPage,"ONLINE",268,213,264,49,OpenCrew,display:"Online room");
            UiButton(menuPage,"OPTIONS",268,271,264,49,()=>{menuTab=3;DrawMenuPage();},display:"Settings");
            UiButton(menuPage,"MAIN MENU",268,329,264,49,ReturnToTitle,display:"Save and return");
        }

        void DrawTitleSlots()
        {
            Fill(menuPage,"Slot background",-500,-300,1800,1100,UiInk);
            Label(menuPage,"Slot heading",choosingNew?"New world":"Load world",38,25,540,68,43,UiCream,FontStyle.Bold);
            UiButton(menuPage,"BACK",650,34,120,46,()=>{menuTab=0;DrawMenuPage();},display:"Back");
            for(int i=0;i<3;i++){
                int slot=i; bool exists=File.Exists(SlotPath(i));
                string label="World "+(i+1)+"  -  "+(exists?"Saved":"Empty");
                UiButton(menuPage,"SLOT "+(i+1),40,125+i*85,620,65,()=>OpenTitleSlot(slot),display:label);
            }
            Label(menuPage,"Slot help",choosingNew?"Choose an empty slot. Existing saves are kept.":"Choose a saved world.",40,402,680,32,18,UiMute);
        }

        void OpenTitleSlot(int slot)
        {
            string path=SlotPath(slot);
            if(choosingNew){
                if(File.Exists(path)){AlertMenu("Choose an empty slot to keep the existing save.");return;}
                ResetWorkshop();SelectSlot(slot);unreadableSlot=restoredBackup=false;
                if(!TrySaveWorkshop()){AlertMenu(notice);return;}
            }else if(!ReadWorkshop(slot,false)){AlertMenu(notice);return;}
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
