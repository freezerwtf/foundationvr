using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        // Canvas space is pixels; the entire panel is scaled into meters.
        const float MenuWidth = 800f, MenuHeight = 502f, MenuScale = .00175f;
        static readonly Color32 UiInk = new(17, 23, 26, 255);
        static readonly Color32 UiSurface = new(29, 38, 42, 255);
        static readonly Color32 UiRaised = new(42, 53, 56, 255);
        static readonly Color32 UiLine = new(58, 69, 72, 255);
        static readonly Color32 UiCream = new(250, 244, 224, 255);
        static readonly Color32 UiMute = new(174, 187, 183, 255);
        static readonly Color32 UiGold = new(246, 183, 76, 255);
        static readonly Color32 UiBright = new(255, 207, 115, 255);
        static readonly Color32 UiGreen = new(148, 208, 177, 255);

        readonly Dictionary<SiteAction, UiHit> uiHits = new();
        readonly List<SiteAction> pageHits = new();
        readonly RaycastHit[] menuPlacementHits = new RaycastHit[16];
        RectTransform workMenu, menuPage, menuBottom, uiHud;
        Text uiHudText, menuBottomText, menuOwnershipText;
        CanvasGroup hudVisibility;
        Font uiFont,docketType,bodyType;
        Text docketStatus;
        string docketSiteLine;
        static readonly Color32 Paper=new(234,228,210,255), PaperInk=new(35,47,41,255), Pencil=new(69,79,69,255),
            PaperRule=new(167,170,149,255), Forest=new(37,68,58,255), PaperOver=new(206,211,185,255);
        SiteAction uiHover;
        int menuTab;
        bool atTitle=true, choosingNew;
        string statusText = "";
        string menuBanner = "";
        float menuBannerUntil;
        bool menuShowHud = true, menuShowRay = true;
        float menuSnapAngle = 30f;
        bool menuSmoothTurn;
        float menuMoveSpeed = 1.8f;
        sealed class UiHit
        {
            public Image Background;
            public Color Idle, Hover;
        }

        void BuildMenuUI()
        {
            if (workMenu) return;
            menuTab=0;
            EnsureUiFont();
            menuTeleportEnabled = PlayerPrefs.GetInt("Foundation.teleportEnabled",0)!=0;
            menuMoveSpeed = Mathf.Clamp(PlayerPrefs.GetFloat("Foundation.menuMoveSpeed",menuMoveSpeed),0,2.2f);
            if(!menuTeleportEnabled && menuMoveSpeed<=0)menuMoveSpeed=1.8f;
            menuSnapAngle = Mathf.Clamp(PlayerPrefs.GetFloat("Foundation.menuSnapAngle",menuSnapAngle),15f,45f);
            menuSmoothTurn=PlayerPrefs.GetInt("Foundation.smoothTurn",0)!=0;
            menuShowHud = PlayerPrefs.GetInt("Foundation.menuShowHud",1)!=0;
            menuShowRay = PlayerPrefs.GetInt("Foundation.menuShowRay",1)!=0;
            workMenu = WorldCanvas("Foundation | Workbench menu", null, MenuWidth, MenuHeight, MenuScale, 5);
            menuPage = UiRect(workMenu,"Page",0,0,800,438);
            menuBottom = UiRect(workMenu,"Status bar",2,438,796,62);
            Fill(menuBottom,"Footer fill",0,0,796,62,UiSurface);
            Fill(menuBottom,"Footer top line",0,0,796,1,UiLine);
            menuOwnershipText=Label(menuBottom, "Connection", "LOCAL SAVE  /  QUEST WORKSHOP", 22,5,370,21, 12, UiGold, FontStyle.Bold);
            menuBottomText = Label(menuBottom,"Controls or messages","",22,24,754,29,15,UiCream);
            workMenu.gameObject.SetActive(Application.platform!=RuntimePlatform.Android);
            menuNeedsPose=true;
            ShowTitleScene(true);
            PlaceMenuUI();
            DrawMenuPage();

            uiHud = WorldCanvas("Foundation | Action indicator", eyes, 568,90,.00110f, 8);
            uiHud.localPosition = new Vector3(0,-.415f,1.11f);
            hudVisibility = uiHud.gameObject.AddComponent<CanvasGroup>();
            hudVisibility.interactable = false;
            hudVisibility.blocksRaycasts = false;
            Fill(uiHud,"Readability plate",0,0,568,90,new Color32(17,23,26,222));


            uiHudText = Label(uiHud,"Status information","",18,8,532,72,20,UiCream,FontStyle.Bold);
            hudVisibility.alpha = 0;
        }

        bool IsMainMenuOpen() => workMenu && workMenu.gameObject.activeSelf;

        void ToggleMenuUI()
        {
            if (!workMenu) return;
            if(atTitle)return;
            if (IsMainMenuOpen() && Vector3.Dot(eyes.forward,(workMenu.position-eyes.position).normalized)>.45f) { CloseMenuUI(); return; }
            CloseSupply();
            workMenu.gameObject.SetActive(true);
            menuTab = 0;
            PlaceMenuUI();
            DrawMenuPage();
        }

        void CloseMenuUI()
        {
            if (!workMenu) return;
            if(atTitle){menuTab=0;DrawMenuPage();return;}
            HoverUi(null);
            workMenu.gameObject.SetActive(false);
        }

        void UpdateMenuUI()
        {
            if (!workMenu) return;
            if(hardwareXR && !poseReady)
            {
                if(IsMainMenuOpen()){workMenu.gameObject.SetActive(false);menuNeedsPose=true;}
                return;
            }
            if(menuNeedsPose)
            {
                workMenu.gameObject.SetActive(true);
                PlaceMenuUI();
                menuNeedsPose=false;
            }
            SiteAction hit = null;
            var pointer=hardwareXR && !rightTracked && leftTracked ? leftAim : rightAim;
            if (pointer)
            {
                // The same physics ray owns the visual focus and the actual action.
                var target = Aim(new Ray(pointer.position,pointer.forward));
                if (target.HasValue) hit = target.Value.collider.GetComponentInParent<SiteAction>();
            }
            HoverUi(hit);
            if (menuBottomText)
            {
                string ownership=CrewGuest?(crewEditor?"LAN GUEST  /  EDITOR":"LAN GUEST  /  VIEWER"):Hosting?"LAN HOST  /  ADMIN":"LOCAL SAVE  /  QUEST WORKSHOP";
                if(menuOwnershipText.text!=ownership)menuOwnershipText.text=ownership;
                if(docketStatus && docketStatus.gameObject.activeInHierarchy){
                    string line=Time.unscaledTime<menuBannerUntil?menuBanner:CrewGuest?(crewEditor?"Editor Â· Shared workshop":"Viewer Â· Shared workshop"):
                        unreadableSlot?"Save needs recovery":Hosting?"Hosting a local crew":docketSiteLine;
                    if(docketStatus.text!=line)docketStatus.text=line;
                }
                string caption = Time.unscaledTime < menuBannerUntil ? menuBanner :
                    hardwareXR ? "Right trigger / right index pinch to select. X / left ring pinch reopens the menu."
                    : "Look at a button and click. Press Esc to reopen this menu.";
                if (menuBottomText.text != caption) menuBottomText.text = caption;
            }
            RefreshUiHud();
        }

        void PlaceMenuUI()
        {
            if (!workMenu || !eyes) return;
            var aim = Facing(eyes.rotation);
            // Bring the Canvas closer when a wall or workbench is in front instead of spawning it behind geometry.
            var eyeCenter = eyes.position + Vector3.down * .045f;
            // Follow a modest amount of the user's pitch when the desk switch is below eye height.
            // Keep the paper vertical and world-locked once it has opened.
            var gaze=eyes.forward;
            float horizontal=Mathf.Sqrt(gaze.x*gaze.x+gaze.z*gaze.z);
            float slope=Mathf.Clamp(gaze.y/Mathf.Max(.001f,horizontal),-.54f,.20f);
            var toward=(aim+Vector3.up*slope).normalized;
            const float ordinaryDistance = 1.34f;
            float distance=ordinaryDistance;
            int count=atTitle ? 0 : Physics.RaycastNonAlloc(eyeCenter,toward,menuPlacementHits,ordinaryDistance,
                Physics.DefaultRaycastLayers & ~(1 << 5),QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var hit=menuPlacementHits[i];
                if (hit.collider==walker || hit.collider.GetComponentInParent<SiteObject>()) continue;
                distance=Mathf.Min(distance,Mathf.Max(.34f,hit.distance-.055f));
            }
            workMenu.localScale=Vector3.one*MenuScale*(distance/ordinaryDistance);
            workMenu.SetPositionAndRotation(eyeCenter + toward * distance,Quaternion.LookRotation(aim,Vector3.up));
            Physics.SyncTransforms();
        }

        void OutputStatus(string value)
        {
            statusText = string.IsNullOrWhiteSpace(value) ? "" : value.Trim();
            RefreshUiHud();
        }

        void RefreshUiHud()
        {
            if (!uiHudText || !hudVisibility) return;
            hudVisibility.alpha = menuShowHud && !IsMainMenuOpen() && statusText.Length > 0 ? 1f : 0f;
            if (uiHudText.text != statusText) uiHudText.text = statusText;
        }

        void AlertMenu(string message)
        {
            menuBanner = message;
            menuBannerUntil = Time.unscaledTime + 4.5f;
            Tell(message);
        }

        void HoverUi(SiteAction candidate)
        {
            if (uiHover == candidate) return;
            if (uiHover && uiHits.TryGetValue(uiHover,out var previous) && previous.Background)
                previous.Background.color = previous.Idle;
            uiHover = candidate;
            if (uiHover && uiHits.TryGetValue(uiHover,out var current) && current.Background)
                current.Background.color = current.Hover;
        }

        void ClearUiPage()
        {
            HoverUi(null);
            foreach (var item in pageHits) uiHits.Remove(item);
            pageHits.Clear();
            for (var i=menuPage.childCount-1;i>=0;i--)
            {
                var child=menuPage.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }

        void DrawMenuPage()
        {
            DrawMenuPageContent();
            if(workMenu){
                int layer=atTitle?31:5;
                foreach(var item in workMenu.GetComponentsInChildren<Transform>(true))item.gameObject.layer=layer;
            }
        }

        void DrawMenuPageContent()
        {
            if (!menuPage) return;
            ClearUiPage();
            docketStatus=null;
            menuBottom.gameObject.SetActive(false);
            if(menuTab==20){DrawTitleSlots();return;}

            if(menuTab==21){DrawMaterials();return;}
            if(menuTab==0){if(atTitle)DrawTitle();else DrawPause();return;}
            Fill(menuPage,"Panel back",0,0,800,438,UiInk);
            if(menuTab==9){DrawCredits();return;}
            if(menuTab==10){DrawMixerCredit();return;}
            if(menuTab==11){DrawFootingGuide();return;}
            if(menuTab==8){DrawCrew();return;}
            if(menuTab==5){DrawOrders();return;}
            if(menuTab==6){DrawWorkshops();return;}
            if(menuTab==7){DrawReloadConfirmation();return;}
            if(menuTab==4){DrawHeight();return;}
            string heading=menuTab==3?"Settings":menuTab==2?"Hand gestures":"Field guide";
            Label(menuPage,"Page heading",heading,27,20,548,58,37,UiCream,FontStyle.Bold);
            UiButton(menuPage,"CLOSE",652,26,118,44,CloseMenuUI,display:"Put away");
            var sections=new[]{"PLAY","FIELD GUIDE","GESTURES","OPTIONS","HEIGHT"};
            var names=new[]{"Shift book","Field guide","Hand gestures","Settings","Height"};
            for(int i=0;i<sections.Length;i++){
                int selected=i;
                UiButton(menuPage,sections[i],26+i*151,102,141,53,()=>{menuTab=selected;DrawMenuPage();},i==menuTab,display:names[i]);
            }
            Fill(menuPage,"Page rule",27,183,746,1,UiLine);
            switch(menuTab){
                case 1:DrawGuide();break;
                case 2:DrawGestures();break;
                default:DrawOptions();break;
            }
        }

        void DrawPlay()
        {
            const int x=30,y=4,w=414,h=489;
            var book=UiRect(menuPage,"Dispatch clipboard",x,y,w,h);
            Fill(book,"Board",0,4,w,h,new Color32(79,66,48,255));
            Fill(book,"Underleaf",6,4,w-10,h-10,new Color32(188,183,164,255));
            Fill(book,"Paper",5,0,w-13,h-12,Paper);
            Fill(book,"Clip",149,-4,113,14,new Color32(82,87,80,255));
            Fill(book,"Wire clip left",169,-13,3,12,new Color32(119,125,113,255));
            Fill(book,"Wire clip right",238,-13,3,12,new Color32(119,125,113,255));
            Fill(book,"Wire clip bend",169,-14,72,3,new Color32(119,125,113,255));
            Fill(book,"Clip catch",158,2,95,3,new Color32(173,180,164,255));
            BookText(book,"Imprint","Foundation",24,16,250,42,32,PaperInk,true);
            SheetButton(book,"CLOSE","Close",300,19,89,33,CloseMenuUI);
            Fill(book,"Ledger rule",24,61,365,2,PaperInk);
            docketSiteLine="Workshop "+(workshopSlot+1)+" Â· "+signedOrders+" of "+Orders.Length+" orders signed";
            docketStatus=BookText(book,"Site record","Workshop "+(workshopSlot+1),24,65,365,37,15,Pencil);
            if(CrewGuest){
                BookText(book,"Shared site","Crew workshop",24,115,365,60,42,PaperInk,true);
                BookText(book,"Role note",crewEditor?"Choose a crew tool to work on the host's site.":"Explore the host's site. The host can grant editing access.",24,188,365,81,23,Pencil);
                SheetButton(book,"RETURN TO SITE","Return to the site",24,297,365,51,CloseMenuUI,true);
                SheetButton(book,"LAN CREW","Crew roster",24,359,365,44,OpenCrew);
            }else{
                bool done=signedOrders==Orders.Length;
                string title=done?"Workshop certified":Orders[signedOrders];
                BookText(book,"Order",title,23,99,368,59,45,PaperInk,true);
                if(done)BookText(book,"Completion","All four inspections are signed.",25,161,360,61,21,Pencil);
                else DrawDocketDetail(book,signedOrders);
                Fill(book,"Job rule",24,233,365,1,PaperRule);
                SheetButton(book,"WORK ORDERS",done?"View work record":orderAccepted?"Inspect this job":"Open job sheet",24,244,365,49,()=>{menuTab=5;DrawMenuPage();},true);
                SheetButton(book,"TUTORIAL",tutorial>=0 && tutorial<lessons.Length?"Resume induction":"Tool induction",24,304,178,42,()=>{CloseMenuUI();StartTutorial();});
                SheetButton(book,"FREE BUILD","Free build",212,304,177,42,()=>{EndConcreteGuide();tutorialPaused=tutorial>=0;showOrderInField=false;CloseMenuUI();Tell("Free build");});
                Fill(book,"File rule",24,359,365,1,PaperRule);
                SheetButton(book,"WORKSHOPS","Saved sites",24,368,119,40,()=>{menuTab=6;DrawMenuPage();});
                SheetButton(book,"SAVE CURRENT WORLD","Save site",151,368,110,40,()=>{Save();DrawMenuPage();AlertMenu(notice);});
                SheetButton(book,"LAN CREW","LAN crew",274,368,115,40,OpenCrew);
            }
            Fill(book,"Binding rule",24,419,365,1,PaperRule);
            SheetButton(book,"OPTIONS","Settings",24,426,96,43,()=>{menuTab=3;DrawMenuPage();});
            SheetButton(book,"FOOTING GUIDE","Pour guide",136,426,111,43,()=>{menuTab=11;DrawMenuPage();});
            SheetButton(book,"HEIGHT","Height & fit",264,426,125,43,()=>{menuTab=4;DrawMenuPage();});
        }

        void DrawDocketDetail(RectTransform book,int order)
        {
            // Measured sketch of the assembly the player must deliver.
            var ink=new Color32(89,104,89,255);
            void Rule(float x,float y,float w,float h)=>Fill(book,"Pencil rule",x,y,w,h,ink);
            void Outline(float x,float y,float w,float h){
                Rule(x,y,w,1.6f);Rule(x,y+h,w,1.6f);Rule(x,y,1.6f,h);Rule(x+w,y,1.6f,h);
            }
            switch(order){
                case 0:
                    Outline(28,170,150,18);
                    Rule(80,166,2,27);Rule(28,202,150,1.5f);Rule(28,198,1.5f,8);Rule(178,198,1.5f,8);
                    BookText(book,"Rail size","350â€“750 mm",198,160,187,33,22,PaperInk);
                    BookText(book,"Joint detail","Marked & fastened",198,194,192,28,17,Pencil);
                    break;
                case 1:
                    Outline(28,166,75,15);Outline(103,166,76,15);Rule(100,163,5,21);
                    BookText(book,"Weld size","1.75 m minimum",196,157,190,39,20,PaperInk);
                    BookText(book,"Weld detail","Two lengths, welded",196,191,190,32,17,Pencil);
                    break;
                case 2:
                    for(int i=0;i<3;i++)Outline(28+i*51,171,48,23);
                    BookText(book,"Joint count","3 bricks",198,157,190,39,22,PaperInk);
                    BookText(book,"Brick detail","One connected course",198,190,190,34,17,Pencil);
                    break;
                default:
                    Outline(28,169,28,28);Outline(92,169,28,28);Outline(155,169,28,28);
                    BookText(book,"Pad spacing","600 mm spacing",198,156,190,39,20,PaperInk);
                    BookText(book,"Footing detail","Three excavations",198,190,190,34,17,Pencil);
                    break;
            }
        }

        Text BookText(RectTransform sheet,string id,string value,float x,float y,float w,float h,int size,Color ink,bool serif=false)
        {
            var text=Label(sheet,id,value,x,y,w,h,size,ink);
            text.font=(serif?docketType:bodyType)??uiFont;
            return text;
        }

        void SheetButton(RectTransform page,string key,string caption,float x,float y,float w,float h,Action action,bool primary=false)
        {
            var frame=UiRect(page,key,x,y,w,h);
            var idle=primary?(Color)Forest:(Color)Paper;
            var hover=primary?new Color32(64,96,71,255):PaperOver;
            var surface=Fill(frame,"Hit surface",0,0,w,h,idle);
            var t=BookText(frame,"Control",caption,primary?14:1,0,w-(primary?36:2),h,primary?24:19,primary?(Color)Paper:PaperInk);
            if(primary)BookText(frame,"Arrow","â€º",w-32,0,29,h,30,Paper);
            RegisterUiButton(frame,key,w,h,action,surface,idle,hover,true);
        }

        void DrawCredits()
        {
            DispatchHeader("Credits","Foundation "+Application.version,3);
            Label(menuPage,"Credit source","Workshop models and materials - Poly Haven (CC0 1.0)",26,151,746,36,24,UiCream,FontStyle.Bold);
            Label(menuPage,"Credit makers","Jule Bielitz, Harsh Vardhan Singh, James Ray Cock, Kirill Sannikov, Ulan Cabanilla, PierreB3D, Rob Tuytel, Jenelle van Heerden, Charlotte Baglioni, BKS and Dylan Detwiller.",26,195,746,86,20,UiMute);
            Label(menuPage,"Hand art","Hands - Miodrag Sejic; bucket - Marcel Plagmann; can - Charles Nderitu (CC0)",26,285,746,32,19,UiCream);
            Label(menuPage,"Nailer license","Nailer: HippoDevelopment / OpenGameArt (CC BY 3.0), reoriented",26,320,746,25,18,UiCream);
            Label(menuPage,"Type license","Crimson Text and Barlow - SIL Open Font License",26,346,746,24,17,UiMute);
            UiButton(menuPage,"MIXER CREDIT",27,376,292,44,()=>{menuTab=10;DrawMenuPage();},false,true);
        }

        void DrawMixerCredit()
        {
            DispatchHeader("Mixer credit","Workshop equipment",9);
            var record=Resources.Load<TextAsset>("ThirdPartyNotices");
            Label(menuPage,"Asset attribution",record?record.text:"Mixer by Polyfork (CC BY 4.0).",27,153,746,265,19,UiCream);
        }

        void DrawGuide()
        {
            Label(menuPage,"Guide eyebrow","Using your tools",27,207,320,22,12,UiGold,FontStyle.Bold);
            FieldCard(26,240,238,"01","CONTROLLERS","Left stick walks. Right stick turns. With teleport on, hold it forward and release. Grip grabs; trigger uses. Hold B to recall.");
            FieldCard(279,240,238,"02","HAND TRACKING","Set your controllers down with hand tracking enabled in Quest. Pinch right thumb and index to select. See Gestures for the full map.");
            FieldCard(532,240,238,"03","DESKTOP","WASD moves. Hold right mouse to look. E grabs or drops. Left click uses the item. Hold R to recall.");
            UiButton(menuPage,"START HANDS-ON TUTORIAL",26,378,293,39,()=>{CloseMenuUI();StartTutorial();},true,true);
            UiButton(menuPage,"BACK TO PLAY",334,378,180,39,()=>{menuTab=0;DrawMenuPage();},false,true);
        }

        void FieldCard(float x,float y,float w,string number,string title,string body)
        {
            Fill(menuPage,"Guide card",x,y,w,122,UiSurface);
            Label(menuPage,"Guide index",number,x+12,y+9,28,21,13,UiGold,FontStyle.Bold);
            Label(menuPage,"Guide title",title,x+46,y+8,w-54,24,15,UiCream,FontStyle.Bold);
            Label(menuPage,"Guide description",body,x+12,y+36,w-25,78,14,UiMute);
        }

        void DrawGestures()
        {
            Label(menuPage,"Gestures eyebrow","With controllers put down",27,207,550,23,12,UiGold,FontStyle.Bold);
            Fill(menuPage,"Right hand card",26,242,356,164,UiSurface);
            Label(menuPage,"Right hand","RIGHT HAND",42,250,326,24,18,UiGold,FontStyle.Bold);
            Label(menuPage,"Right hand controls",
                "INDEX + THUMB  |  Select or hold; release to drop.\nMIDDLE + THUMB  |  Use the held tool.\nRING + THUMB (HOLD)  |  Return tools.",
                42,277,326,116,16,UiCream,FontStyle.Normal,TextAnchor.UpperLeft);
            Fill(menuPage,"Left hand card",403,242,367,164,UiSurface);
            Label(menuPage,"Left hand","LEFT HAND",420,250,331,24,18,UiGold,FontStyle.Bold);
            Label(menuPage,"Left hand controls",
                "INDEX + THUMB  |  Use held right-hand tool.\nMIDDLE + THUMB  |  Aim and release with teleport on.\nRING + THUMB  |  Open this menu.",
                420,277,331,116,16,UiCream,FontStyle.Normal,TextAnchor.UpperLeft);
        }

        void SaveUiPreferences()
        {
            PlayerPrefs.SetFloat("Foundation.menuMoveSpeed",menuMoveSpeed);
            PlayerPrefs.SetInt("Foundation.teleportEnabled",menuTeleportEnabled?1:0);
            PlayerPrefs.SetFloat("Foundation.menuSnapAngle",menuSnapAngle);
            PlayerPrefs.SetInt("Foundation.smoothTurn",menuSmoothTurn?1:0);
            PlayerPrefs.SetInt("Foundation.menuShowHud",menuShowHud?1:0);
            PlayerPrefs.SetInt("Foundation.menuShowRay",menuShowRay?1:0);
            PlayerPrefs.Save();
        }

        void DrawOptions()
        {
            Label(menuPage,"Options eyebrow","Comfort and display",27,207,550,24,12,UiGold,FontStyle.Bold);
            UiButton(menuPage,"FOOTING GUIDE",455,201,146,34,()=>{menuTab=11;DrawMenuPage();},false,true,display:"Mixer guide");
            UiButton(menuPage,"CREDITS",610,201,146,34,()=>{menuTab=9;DrawMenuPage();},false,true);
            OptionRow(241,"Walk speed","Left stick moves you",menuMoveSpeed==0?"TELEPORT ONLY":menuMoveSpeed<1.6f?"SLOW":menuMoveSpeed<2.08f?"NORMAL":"FAST",
                ()=>{menuMoveSpeed=menuMoveSpeed==0?1.4f:menuMoveSpeed<1.6f?1.8f:menuMoveSpeed<2.08f?2.2f:menuTeleportEnabled?0:1.4f;SaveUiPreferences();DrawMenuPage();});
            OptionRow(281,"Turning","Right stick Â· snap angle or smooth",menuSmoothTurn?"SMOOTH":menuSnapAngle<20f?"15 DEG":menuSnapAngle<40f?"30 DEG":"45 DEG",
                ()=>{
                    if(menuSmoothTurn){menuSmoothTurn=false;menuSnapAngle=15f;}
                    else if(menuSnapAngle>=40f)menuSmoothTurn=true;
                    else menuSnapAngle=menuSnapAngle<20f?30f:45f;
                    SaveUiPreferences();DrawMenuPage();
                });
            OptionRow(321,"Teleport","Aim with right stick forward",menuTeleportEnabled?"ON":"OFF",
                ()=>{
                    menuTeleportEnabled=!menuTeleportEnabled;
                    if(!menuTeleportEnabled && menuMoveSpeed<=0)menuMoveSpeed=1.8f;
                    SaveUiPreferences();DrawMenuPage();
                });

            OptionRow(361,"Tool pointer","The menu always keeps its pointer",menuShowRay?"VISIBLE":"HIDDEN",
                ()=>{menuShowRay=!menuShowRay;SaveUiPreferences();DrawMenuPage();});
            OptionRow(401,"Field notes","Show prompts and tutorial hints",menuShowHud?"VISIBLE":"HIDDEN",
                ()=>{menuShowHud=!menuShowHud;SaveUiPreferences();DrawMenuPage();});
        }

        void OptionRow(float y,string key,string details,string value,Action change)
        {
            Fill(menuPage,"Option row",26,y,744,37,UiSurface);
            Label(menuPage,"Option name",key,40,y+3,168,31,17,UiCream,FontStyle.Bold);
            Label(menuPage,"Option hint",details,211,y+3,371,31,15,UiMute);
            UiButton(menuPage,value,596,y+3,156,31,change,false,true);
        }

        void EnsureUiFont()
        {
            if (uiFont) return;
            docketType=Resources.Load<Font>("Lettering/CrimsonText-Regular");
            bodyType=Resources.Load<Font>("Lettering/Barlow-Regular");
            try { uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch (ArgumentException) { }
            if (!uiFont) uiFont = Font.CreateDynamicFontFromOSFont(new[] {"Arial", "Roboto", "Liberation Sans"}, 24);
        }

        // Keeps the existing interaction and exact hit volume. The visible surface is a real Canvas, not a cube label.
        void StyleWorkshopButtonUI(GameObject existingButton,string caption)
        {
            if (!existingButton || existingButton.transform.Find("Workshop button UI")) return;
            var collider = existingButton.GetComponent<BoxCollider>();
            var action = existingButton.GetComponent<SiteAction>();
            if (!collider || !action) return;
            EnsureUiFont();
            var target=existingButton.transform;
            var scale=target.lossyScale;
            if (Mathf.Min(scale.x,Mathf.Min(scale.y,scale.z))<=.0001f) return;
            var pixelsPerMeter=540f;
            var width=scale.x*collider.size.x*pixelsPerMeter;
            var height=scale.y*collider.size.y*pixelsPerMeter;
            var canvas = WorldCanvas("Workshop button UI",target,width,height,1f/pixelsPerMeter,3);
            canvas.localPosition=collider.center+Vector3.back*(collider.size.z*.5f+.007f/scale.z);
            canvas.localScale=new Vector3(1f/scale.x,1f/scale.y,1f/scale.z)/pixelsPerMeter;
            var previousLabel=existingButton.GetComponentInChildren<TextMesh>();
            if(previousLabel) previousLabel.gameObject.SetActive(false);
            var enamelFill=new Color32(204,211,197,255);
            Fill(canvas,"Metal lip",0,0,width,height,new Color32(81,91,87,255));
            var bg=Fill(canvas,"Enamel face",2,2,width-4,height-4,enamelFill);
            float screw=Mathf.Clamp(height*.095f,3,5);
            foreach(float x in new[]{6f,width-6-screw})
                Fill(canvas,"Fixing",x,(height-screw)*.5f,screw,screw,new Color32(102,108,102,255));
            var fontSize=Mathf.RoundToInt(Mathf.Clamp(width/Mathf.Max(8,caption.Length)*1.36f,14,26));
            var legend=Label(canvas,"Action",caption,13,1,width-26,height-4,fontSize,PaperInk,FontStyle.Normal,TextAnchor.MiddleCenter);
            legend.font=bodyType;
            uiHits[action]=new UiHit{Background=bg,Idle=enamelFill,Hover=new Color32(245,240,213,255)};
        }

        GameObject BuildSupplyPanelUI(StockKind kind,Vector3 position,Action<float> order)
        {
            EnsureUiFont();
            var expired=new List<SiteAction>();
            foreach(var pair in uiHits) if(!pair.Key) expired.Add(pair.Key);
            foreach(var item in expired) uiHits.Remove(item);
            var panel=WorldCanvas(kind+" | Supply terminal",null,586,274,.00185f,6);
            var aim=eyes ? Vector3.ProjectOnPlane(position-eyes.position,Vector3.up) : Vector3.forward;
            if(aim.sqrMagnitude<.01f) aim=Vector3.forward;
            panel.SetPositionAndRotation(position, Quaternion.LookRotation(aim.normalized,Vector3.up));
            Fill(panel,"Terminal outline",0,0,586,274,UiLine);
            Fill(panel,"Terminal face",2,2,582,270,UiInk);
            
            Label(panel,"Terminal category","Material requisition",20,14,370,25,12,UiGold,FontStyle.Bold);
            Label(panel,"Stock name",kind+" lengths",19,47,388,44,33,UiCream,FontStyle.Bold);
            Label(panel,"Terminal instructions","Select a length. One piece will appear at the pickup area.",21,94,543,38,17,UiMute);
            UiButton(panel,"CLOSE",472,19,92,33,CloseSupply,false,true,false);
            var lengths=new[] {.6f,1.2f,2.4f};
            for(var j=0;j<lengths.Length;j++)
            {
                var length=lengths[j];
                var x=20+184*j;
                UiButton(panel,length.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+" m",x,153,174,56,
                    ()=>order(length),j==1,false,false);
            }
            Fill(panel,"Terminal footer",2,227,582,45,UiSurface);
            Label(panel,"Terminal status","PICKUP   /   MATERIALS APPEAR BY THE RACK",20,230,542,37,14,UiCream,FontStyle.Bold);
            Physics.SyncTransforms();
            return panel.gameObject;
        }

        RectTransform WorldCanvas(string name, Transform parent,float w,float h,float metersPerPixel,int sorting)
        {
            var node = new GameObject(name,typeof(RectTransform),typeof(Canvas));
            node.layer=5;
            if (parent) node.transform.SetParent(parent,false);
            var rect=(RectTransform)node.transform;
            var canvas=node.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.WorldSpace;
            canvas.worldCamera=view;
            canvas.sortingOrder=sorting;
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);
            rect.sizeDelta=new Vector2(w,h);
            rect.localScale=Vector3.one*metersPerPixel;
            return rect;
        }

        static RectTransform UiRect(RectTransform parent,string name,float x,float y,float w,float h)
        {
            var rect=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            rect.SetParent(parent,false);
            rect.gameObject.layer=parent.gameObject.layer;
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);
            rect.sizeDelta=new Vector2(w,h);
            rect.anchoredPosition3D=new Vector3(x,-y,0);
            return rect;
        }

        Image Fill(RectTransform parent,string name,float x,float y,float w,float h,Color shade)
        {
            var b=UiRect(parent,name,x,y,w,h).gameObject.AddComponent<Image>();
            b.color=shade;b.raycastTarget=false;
            return b;
        }

        Text Label(RectTransform parent,string name,string words,float x,float y,float w,float h,int size,Color shade,
            FontStyle style=FontStyle.Normal,TextAnchor anchor=TextAnchor.MiddleLeft)
        {
            var t=UiRect(parent,name,x,y,w,h).gameObject.AddComponent<Text>();
            t.font=bodyType?bodyType:uiFont;t.fontSize=size;t.fontStyle=style;t.text=words;t.color=shade;t.alignment=anchor;
            t.horizontalOverflow=HorizontalWrapMode.Wrap;
            t.verticalOverflow=VerticalWrapMode.Truncate;
            t.raycastTarget=false;
            return t;
        }

        void UiButton(RectTransform panel,string caption,float x,float y,float w,float h,Action action,bool primary=false,
            bool compact=false,bool menu=true,string display=null)
        {
            var frame=UiRect(panel,caption,x,y,w,h);
            frame.gameObject.layer=5; // built-in UI layer; Aim still sees the collider.
            var tint=primary ? (Color)UiGold : (Color)UiRaised;
            var over=primary ? (Color)UiBright : (Color)new Color32(65,79,80,255);
            var plate=Fill(frame,"Button plate",0,0,w,h,tint);
            string face=display??(caption==caption.ToUpperInvariant() && caption.Length>1
                ? char.ToUpperInvariant(caption[0])+caption.Substring(1).ToLowerInvariant():caption);
            Label(frame,"Button caption",face,7,1,w-14,h-2,compact?15:18,
                primary?(Color)UiInk:(Color)UiCream,FontStyle.Bold,TextAnchor.MiddleCenter);
            RegisterUiButton(frame,caption,w,h,action,plate,tint,over,menu);
        }

        System.Collections.IEnumerator ReleaseButton(SiteAction button)
        {
            yield return new WaitForSecondsRealtime(.12f);
            if(button && uiHits.TryGetValue(button,out var hit) && hit.Background)
                hit.Background.color=uiHover==button?hit.Hover:hit.Idle;
        }

        void RegisterUiButton(RectTransform frame,string caption,float w,float h,Action action,Image plate,Color tint,Color over,bool menu)
        {
            frame.gameObject.layer=5;
            var body=frame.gameObject.AddComponent<BoxCollider>();
            body.size=new Vector3(w,h,13);
            body.center=new Vector3(w*.5f,-h*.5f,-3f);
            if (walker) Physics.IgnoreCollision(body,walker,true);
            var callback=frame.gameObject.AddComponent<SiteAction>();
            callback.Caption=caption;
            callback.Run=()=>{
                if(plate)plate.color=UiBright;
                action();
                if(plate && plate.gameObject.activeInHierarchy)StartCoroutine(ReleaseButton(callback));
            };
            uiHits.Add(callback,new UiHit{Background=plate,Idle=tint,Hover=over});
            if (menu) pageHits.Add(callback);
        }
    }
}
