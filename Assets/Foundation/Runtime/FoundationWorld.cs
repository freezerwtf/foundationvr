using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using XR = UnityEngine.XR;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld : MonoBehaviour
    {
        const float UseDistance=2.4f, RecallSeconds=1.2f;
        readonly List<SiteObject> tools=new(), pieces=new();
        readonly List<JointData> joints=new();
        readonly List<Vector3> digs=new();
        readonly List<GameObject> supplyMenu=new();
        readonly string[] lessons={
            "Open Spawn Items, place a hammer, and pick it up","Open Spawn Items and place timber",
            "Use the pencil on timber","Use the hand saw to cut the timber",
            "Join touching timber with the hammer or drill","Hold recall to return the tools","Save the world"
        };
        readonly string[] milestones={"Grab","Supply","Mark","Cut","Join","Recall","Save"};
        Transform eyes, rightAim, leftAim;
        CharacterController walker;
        SiteObject held, leftHeld;
        LineRenderer rayLine,leftMenuRay; bool leftMenuTrigger; UnityEngine.UI.Image primaryAimDot,leftAimDot; Sprite menuAimSprite;
        Camera view;
        SiteObject measuredPiece;
        int measuredCentimeters=-1;
        string cutReadout;
        readonly RaycastHit[] rayBuffer=new RaycastHit[32];
        AudioSource siteAudio;
        AudioClip toolClick;
        Vector3 stand=new(.15f,0,-.78f);
        float yaw,pitch,recall,noticeUntil;
        bool rightGrip, leftGrip, trigger, recallHeld, recalledThisPress;
        bool hardwareXR;
        int tutorial=-1;
        bool tutorialPaused,awaitingTrackingRelease,headSuspended;
        bool showOrderInField=true;
        string notice="Pick up a tool or select Tutorial inside the workshop.";
        int workshopSlot;
        string saveDirectory;
        string SlotPath(int slot)=>Path.Combine(saveDirectory??Application.persistentDataPath,slot==0?"foundation-world-v1.json":"foundation-workshop-"+(slot+1)+".json");
        string SavePath=>SlotPath(workshopSlot);
        readonly Vector3 dropRack=new(1.55f,1.33f,1.0f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartSite()
        {
            if (FindFirstObjectByType<FoundationWorld>()==null)
                new GameObject("Foundation world").AddComponent<FoundationWorld>();
        }
        internal bool StartupComplete { get; private set; }

        void VerifyPrimitiveComponents()
        {
            foreach (PrimitiveType type in System.Enum.GetValues(typeof(PrimitiveType)))
            {
                var probe=GameObject.CreatePrimitive(type);
                if (!probe || !probe.GetComponent<MeshFilter>() || !probe.GetComponent<MeshRenderer>() || !probe.GetComponent<Collider>())
                    throw new System.InvalidOperationException("Primitive components missing at startup: "+type);
                probe.SetActive(false);
                Destroy(probe);
            }
        }

        void Awake()
        {
            VerifyPrimitiveComponents();
            QualitySettings.pixelLightCount=2;
            QualitySettings.shadowDistance=27;
            BuildWorkshop();
            BuildPlayerRig();
            rayLine=new GameObject("Pointer").AddComponent<LineRenderer>();
            rayLine.gameObject.layer=30;rayLine.positionCount=2; rayLine.widthMultiplier=.005f;
            rayLine.sharedMaterial=new Material(Shader.Find("Sprites/Default"));
            rayLine.startColor=new(.72f,.97f,1,1); rayLine.endColor=new(.35f,.75f,.88f,.85f);
            leftMenuRay=Instantiate(rayLine);leftMenuRay.name="Left menu pointer";leftMenuRay.enabled=false;
            siteAudio=gameObject.AddComponent<AudioSource>();
            toolClick=AudioClip.Create("Wood shop click",4800,1,48000,false);
            var sample=new float[4800];
            var noise=new System.Random(38);
            for(int i=0;i<sample.Length;i++)
            {
                float t=i/48000f;
                sample[i]=(Mathf.Sin(t*2100f)*.6f+((float)noise.NextDouble()-.5f)*.7f)*Mathf.Exp(-44f*t)*.49f;
            }
            toolClick.SetData(sample,0);
            CreateWorkshopToolAudio();
            Application.targetFrameRate=72;
            workshopSlot=Mathf.Clamp(PlayerPrefs.GetInt("Foundation.workshopSlot",0),0,WorldSlotCount-1);
#if UNITY_EDITOR
            saveDirectory=UnityEditor.SessionState.GetString("Foundation.testSaveDirectory","");
            if(string.IsNullOrEmpty(saveDirectory))saveDirectory=null;else workshopSlot=0;
#endif
#if FOUNDATION_CREW_TEST
            InitializeCrewTest();
#endif
            // A world is opened only after a player selects a save slot.
            hardwareXR=Application.platform==RuntimePlatform.Android || XR.XRSettings.isDeviceActive;
            BuildMenuUI();
            StartupComplete=walker && eyes && view && workMenu && tools.Count==PaletteToolKinds.Length && PaletteToolKinds.All(kind=>tools.Count(t=>t.Tool==kind)==1);
            if(!StartupComplete)throw new System.InvalidOperationException("Foundation startup incomplete: rig="+(walker && eyes && view)+", menu="+(workMenu!=null)+", tools="+tools.Count+"/"+PaletteToolKinds.Length+", inventory errors="+string.Join(", ",PaletteToolKinds.Where(kind=>tools.Count(t=>t.Tool==kind)!=1)));
            Debug.Log("[Foundation] Playable world initialized: primitive colliders, rig, menu and "+tools.Count+" tools ready.");
        }

        void LateUpdate()
        {
#if FOUNDATION_CREW_TEST
            if(handCaptureInput!=null)handCaptureInput();
#endif
            UpdateWorkSuit();
        }

        void Update()
        {
            UpdateCrew();
            TickFoundationWardrobe();
            TickWorldAutosave();

            var right=XR.InputDevices.GetDeviceAtXRNode(XR.XRNode.RightHand);
            var left=XR.InputDevices.GetDeviceAtXRNode(XR.XRNode.LeftHand);
            var head=XR.InputDevices.GetDeviceAtXRNode(XR.XRNode.Head);
            // Do not ever fall back to desktop input during XR tracking loss on Quest.
            hardwareXR=XR.XRSettings.isDeviceActive || head.isValid || Application.platform==RuntimePlatform.Android;
            Vector2 move=Vector2.zero;
            bool g=false,lg=false,use=false,rec=false,menuButton=false,spawnButton=false,teleportConsumed=false,jumpPressed=false,crouchPressed=false;
            bool toolLeftButton=false, toolLeftTrigger=false;
            if(hardwareXR)
            {
                RefreshXRSubsystems();
                RefreshHeadReference();
                if(!HeadInputAvailable(poseReady)){UpdateDrillAudio(null);StopExpandedGrinder();ResetWeldContact();return;}
                UpdateXRHands(right,left);
                move=leftIsOptical ? default : Stick(left);
                jumpPressed=rightTracked&&!rightIsOptical&&Digital(right,XR.CommonUsages.primary2DAxisClick);
                crouchPressed=leftTracked&&!leftIsOptical&&Digital(left,XR.CommonUsages.primary2DAxisClick);
                var turn=rightIsOptical ? default : Stick(right);
                bool opticalTeleportInput=leftIsOptical&&leftMiddle&&!leftIndex&&!leftRing;
                bool teleportInput = (!rightIsOptical && turn.y>.65f && Mathf.Abs(turn.x)<.65f) || opticalTeleportInput;
                g=rightTracked&&(rightIsOptical ? rightIndex : Digital(right,XR.CommonUsages.gripButton) || Analog(right,XR.CommonUsages.grip)>(rightGrip?.47f:.63f));
                lg=leftTracked&&(leftIsOptical ? leftIndex : Digital(left,XR.CommonUsages.gripButton) || Analog(left,XR.CommonUsages.grip)>(leftGrip?.47f:.63f));
                use=rightTracked&&!rightIsOptical&&(Digital(right,XR.CommonUsages.triggerButton)||Analog(right,XR.CommonUsages.trigger)>(trigger?.44f:.60f));
                rec=rightIsOptical ? rightRing&&!rightIndex&&!rightMiddle : rightTracked&&Digital(right,XR.CommonUsages.secondaryButton);
                toolLeftButton=leftTracked&&!leftIsOptical&&Digital(left,XR.CommonUsages.secondaryButton);
                toolLeftTrigger=leftTracked&&!leftIsOptical&&(Digital(left,XR.CommonUsages.triggerButton)||Analog(left,XR.CommonUsages.trigger)>(toolLeftTriggerWasDown?.44f:.60f));
                menuButton=leftIsOptical ? leftRing&&!leftIndex&&!leftMiddle : leftTracked&&Digital(left,XR.CommonUsages.primaryButton);
                spawnButton=rightTracked&&!rightIsOptical&&Digital(right,XR.CommonUsages.primaryButton);
                if(awaitingTrackingRelease){
                    UpdateMenuUI();
                    bool activeInput=atTitle?(rightIsOptical?g:use)||(leftIsOptical?lg:toolLeftTrigger):
                        g||lg||use||rec||menuButton||spawnButton||teleportInput||rightMiddle||leftMiddle||toolLeftButton||toolLeftTrigger||turn.sqrMagnitude>.02f||move.sqrMagnitude>.02f;
                    if(!AcceptNeutralInput(activeInput,rightTracked||leftTracked))return;
                }
                if(!atTitle && opticalTeleportInput)teleportWasOptical=true;
                bool handTeleport=opticalTeleportInput||(teleportAiming&&teleportWasOptical);
                var tpAim=handTeleport?leftAim:rightAim;
                bool tracking=handTeleport?leftTracked:rightTracked;
                if(!atTitle)teleportConsumed=HandleTeleport(teleportInput&&!IsMainMenuOpen()&&!WorkshopVehicleOccupied,tpAim,tracking);
                if(!teleportAiming)teleportWasOptical=false;
                if(!atTitle&&rightTracked&&!rightIsOptical&&!teleportConsumed&&(!IsMainMenuOpen()||SpawnPaletteOpen))HandleSnap(turn);
            }
            else
            {
                rightTracked=true;leftTracked=false;rightIsOptical=leftIsOptical=false;
                var mouse=Mouse.current;var key=Keyboard.current;
                if(mouse!=null&&mouse.rightButton.isPressed)
                {
                    var delta=mouse.delta.ReadValue();
                    yaw+=delta.x*.125f; pitch=Mathf.Clamp(pitch-delta.y*.125f,-83,83);
                }
                eyes.localRotation=Quaternion.Euler(pitch,yaw,0);
                if(key!=null)
                {
                    move=new((key.dKey.isPressed?1:0)-(key.aKey.isPressed?1:0),(key.wKey.isPressed?1:0)-(key.sKey.isPressed?1:0));
                    g=rightGrip;if(key.eKey.wasPressedThisFrame)g=!g;
                    rec=key.rKey.isPressed;
                    if(!atTitle && !workshopPracticeActive && key.f5Key.wasPressedThisFrame && !CrewGuest)OpenSlotPage(true);
                    menuButton=key.escapeKey.isPressed;
                    spawnButton=key.mKey.isPressed;
                    jumpPressed=key.spaceKey.isPressed;crouchPressed=key.cKey.isPressed;
                }
                use=mouse!=null&&mouse.leftButton.isPressed;
            }
#if FOUNDATION_CREW_TEST
            if(crewTestSide=="rackguest")g=rackSmokeGrip;
#endif
            if(atTitle){
                StopExpandedGrinder();ResetWeldContact();
                bool titleRightDown=rightIsOptical?g:use;
                bool titleLeftDown=leftIsOptical?lg:toolLeftTrigger;
                UpdateStationaryTitle(move,titleRightDown && !trigger,titleLeftDown && !leftMenuTrigger,titleRightDown,titleLeftDown);
                spawnPaletteShortcut=spawnButton;_handMenuPressed=menuButton;recallHeld=rec;
                return;
            }
            if(spawnButton&&!spawnPaletteShortcut&&!WorkshopVehicleOccupied){if(SpawnPaletteOpen)CloseSpawnPalette();else OpenSpawnPalette();}
            spawnPaletteShortcut=spawnButton;
            if(menuButton&&!_handMenuPressed){if(!ExitWorkshopVehicle() && !SpawnPaletteOpen)ToggleMenuUI();}
            _handMenuPressed=menuButton;
            bool menuOpen=IsMainMenuOpen();
            ScrollUpdateHistory(move);
            if(!atTitle && !menuOpen && move.sqrMagnitude>.035f)RecordWorkshopPractice("move");
            if(!atTitle && SpawnPaletteOpen && spawnButton)RecordWorkshopPractice("spawn");
            if(!atTitle && menuOpen && !SpawnPaletteOpen && menuButton)RecordWorkshopPractice("pause");

            if((menuOpen && !SpawnPaletteOpen)||teleportConsumed||(hardwareXR && menuMoveSpeed==0)){move=Vector2.zero;walkingVelocity=Vector3.zero;}
            bool canChangeStance=!atTitle && (!menuOpen || SpawnPaletteOpen) && !teleportConsumed && !WorkshopVehicleOccupied;
            if(canChangeStance && jumpPressed)RecordWorkshopPractice("jump");
            UpdateJumpAndCrouch(canChangeStance&&jumpPressed,canChangeStance&&crouchPressed);
            bool driving=StepWorkshopVehicle(move,menuOpen||teleportConsumed);
            bool climbing=!driving && !teleportConsumed && TryClimbExpandedLadder(g,lg);
            if(!driving && !climbing)MovePlayer(move,hardwareXR?Mathf.Clamp(menuMoveSpeed,.8f,3f):2.4f);
            UpdateExpandedBelt();
            if(!hardwareXR)
            {
                rightAim.SetPositionAndRotation(eyes.position,eyes.rotation);
                rightAnchor.SetPositionAndRotation(eyes.position,eyes.rotation);
                PoseDesktopHands(use);
            }

            UpdateMenuUI();
            if(SpawnPaletteOpen){PlaceSpawnPalette();UpdateMenuUI();}
            bool useLeftPointer=hardwareXR&&!rightTracked&&leftTracked;
            var pointer=useLeftPointer?leftAim:rightAim;
            bool pointerTracked=rightTracked||useLeftPointer;
            var ray=new Ray(pointer.position,pointer.forward);
            var mainHit=pointerTracked&&!teleportConsumed ? Aim(ray):null;
            var rightRay=new Ray(rightAim.position,rightAim.forward);
            var rightHit=rightTracked&&!teleportConsumed?(useLeftPointer?Aim(rightRay):mainHit):null;
            bool blueprintInput=UpdateBlueprintAim(rightHit,use&&!trigger,menuOpen||teleportConsumed);
            bool vehicleInput=HandleWorkshopVehicleAim(rightHit,rightIsOptical?(g&&!rightGrip):(use&&!trigger),menuOpen||teleportConsumed);
            var leftHit=leftTracked&&!teleportConsumed?Aim(new Ray(leftAim.position,leftAim.forward)):null;
            bool onPalette=SpawnPaletteOpen && pointerTracked && !teleportConsumed && TryAimAtSpawnPanel(ray,mainHit,out _);
            bool rightOnPalette=onPalette && !useLeftPointer;
            if(SpawnPaletteOpen)UpdateSpawnGhost(rightHit,rightOnPalette);
            DrawExpandedTape(rightHit);
            var rightAction=rightHit?.collider.GetComponentInParent<SiteAction>();
            var leftAction=leftHit?.collider.GetComponentInParent<SiteAction>();
            bool rightNearRack=!menuOpen && rightIsOptical && g && !rightGrip && HandNearRack(rightAnchor);
            bool leftNearRack=!menuOpen && leftIsOptical && lg && !leftGrip && HandNearRack(leftAnchor);
            bool opticalRightSelect=rightIsOptical&&g&&!rightNearRack&&(menuOpen||!GuestSawNear(rightAnchor) && !GuestCarryNear(rightAnchor))&&((CrewGuest && !(rightHit?.collider.GetComponent<RackPickup>()))||menuOpen||rightAction!=null||CanInspectPour(rightHit));
            bool leftInspects=leftIsOptical&&lg&&CanInspectPour(leftHit);
            bool opticalLeftSelect=leftIsOptical&&lg&&!leftNearRack&&(menuOpen||leftAction!=null||leftInspects);
            // A second free-hand pinch activates the right-hand tool without forcing an awkward
            // simultaneous thumb/index/middle pinch on a single hand.
            bool opticalUse=rightIsOptical&&held&&held.IsTool&&(rightMiddle||(leftIsOptical&&lg&&leftAction==null&&!leftInspects&&leftHeld==null&&!pairedCarry));
            if(!teleportConsumed && !blueprintInput && !vehicleInput && !WorkshopVehicleOccupied)
            {
                bool rightRoll=ladderGrabHand==rightAnchor || (!menuOpen && !held && g && !rightGrip && (TrySurveyGrip(false,rightAnchor) || TryShutterGrip(false,rightAnchor,rightHit)));
                bool leftRoll=ladderGrabHand==leftAnchor || (!menuOpen && !leftHeld && lg && !leftGrip && (TrySurveyGrip(true,leftAnchor) || TryShutterGrip(true,leftAnchor,leftHit)));
                if(!rightRoll && !(g && !rightGrip && !menuOpen && TryBeginTwoHandCarry(false,rightAnchor))){
                    if(opticalRightSelect&&!rightGrip && (!rightOnPalette || (rightAction && rightAction.transform.IsChildOf(workMenu))))Use(rightHit);
                    else if(!menuOpen&&g&&!rightGrip && !TryGrabExpandedBelt(rightAnchor,ref held) && !TryRackGrab(rightAnchor,rightHit,ref held) && !TryGuestSawGrab(rightAnchor,rightHit,false) && !TryGuestWorkshopGrab(rightAnchor,false))TryNearGrab(rightAnchor,rightHit,ref held);
                }
                if(!leftRoll && !(lg && !leftGrip && !menuOpen && TryBeginTwoHandCarry(true,leftAnchor))){
                    if(opticalLeftSelect&&!leftGrip&&(!rightTracked || leftAction!=null || leftInspects) && (!SpawnPaletteOpen || (leftAction && leftAction.transform.IsChildOf(workMenu))))Use(leftHit);
                    else if(!menuOpen&&!opticalUse&&lg&&!leftGrip && !TryGrabExpandedBelt(leftAnchor,ref leftHeld) && !TryRackGrab(leftAnchor,leftHit,ref leftHeld) && !TryGuestSawGrab(leftAnchor,leftHit,true) && !TryGuestWorkshopGrab(leftAnchor,true))TryNearGrab(leftAnchor,leftHit,ref leftHeld);
                }
                if(use&&!trigger&&!rightRoll){
                    if(!SpawnPaletteOpen)Use(rightHit);
                    else if(rightAction && rightAction.transform.IsChildOf(workMenu))Use(rightHit);
                    else if(!rightOnPalette)CommitSpawnGhost(rightHit);
                }
                else if(!hardwareXR&&use&&held&&held.IsTool&&held.Tool==ToolKind.Pencil&&rightHit.HasValue)MarkAt(rightHit.Value);
                if(!menuOpen && opticalUse&&!opticalActionWasPressed && (!pairedCarry || rightMiddle))Use(rightHit);
            }
            UpdateSurveyGrip(menuOpen || teleportConsumed,g,lg);

            if(shutterGripRight && g && rightTracked)UpdateShutterGrip(rightAnchor);
            if(shutterGripLeft && lg && leftTracked)UpdateShutterGrip(leftAnchor);
            // Retry a held support grip when the player reaches the object or when a guest
            // lease arrives after both grip buttons were pressed.
            if (!pairedCarry && !menuOpen && !teleportConsumed && !WorkshopVehicleOccupied &&
                !ladderGrabHand && !shutterGripRight && !shutterGripLeft && g && lg && rightTracked && leftTracked)
            {
                if(held && !leftHeld)TryBeginTwoHandCarry(true,leftAnchor);
                else if(leftHeld && !held)TryBeginTwoHandCarry(false,rightAnchor);
            }
            UpdateTwoHandCarryInputs(g && rightTracked,lg && leftTracked);
            if(!g&&rightGrip){bool rack=held && held.Id==guestRackItem;var item=held;EndGuestRack(false);EndGuestSaw(false);EndShutterGrip(false);Release(ref held);if(rack && item)item.Body.isKinematic=true;else if(rightTracked)TryStoreExpandedBelt(item,rightAnchor);}
            if(!lg&&leftGrip){bool rack=leftHeld && leftHeld.Id==guestRackItem;var item=leftHeld;EndGuestRack(true);EndGuestSaw(true);EndShutterGrip(true);Release(ref leftHeld);if(rack && item)item.Body.isKinematic=true;else if(leftTracked)TryStoreExpandedBelt(item,leftAnchor);}

            bool leftToolPress=toolLeftTrigger && !toolLeftTriggerWasDown;
            toolLeftTriggerWasDown=toolLeftTrigger;
            if(UpdateToolModeInputs(!menuOpen&&!teleportConsumed,rec&&!rightIsOptical,toolLeftButton,use&&!trigger,leftToolPress))rec=false;
            opticalActionWasPressed=opticalUse;
            var activeDrill=!menuOpen&&!teleportConsumed
                ?(use||opticalUse)&&held && held.Tool==ToolKind.Drill?held:
                    toolLeftTrigger&&leftHeld&&leftHeld.Tool==ToolKind.Drill?leftHeld:null
                :null;
            UpdateDrillAudio(activeDrill);
            if(rightTracked)UpdateGrip(held,rightAnchor, hardwareXR || (CrewGuest && held && held.Id==guestRackItem) ? .048f : .60f);
            if(leftTracked)UpdateGrip(leftHeld,leftAnchor,.048f);
            bool readyMetalInput=!menuOpen && !teleportConsumed;
            UpdateGuestRack(readyMetalInput && leftTracked && toolLeftTrigger,
                readyMetalInput && rightTracked && (use || opticalUse));UpdateGuestSaw();
            if(!menuOpen && !teleportConsumed)TickBulkBucket(rightTracked?held:null,leftTracked?leftHeld:null,Time.deltaTime);else ResetBulkBucketMotion();
            var paintRight=!menuOpen&&!teleportConsumed&&rightTracked?held:null;
            var paintLeft=!menuOpen&&!teleportConsumed&&leftTracked?leftHeld:null;
            UpdatePhysicalPaint(paintRight,paintLeft);UpdatePhysicalMasonry(paintRight,paintLeft,(use&&!trigger)||opticalUse,leftToolPress);UpdatePhysicalPlaster(paintRight,paintLeft);
            if(!menuOpen)UpdateDrywall(rightTracked?held:null,leftTracked?leftHeld:null,rightAnchor,leftAnchor,g&&rightTracked,lg&&leftTracked);
            else {scoreTarget=null;snapTarget=null;}
            if(!menuOpen && !teleportConsumed)UpdatePhysicalCarving(rightTracked?held:null,leftTracked?leftHeld:null);
            else UpdatePhysicalCarving(null,null);
            if(!menuOpen){
                UpdatePhysicalNails(held,leftHeld);
                UpdatePhysicalEraser(held);UpdatePhysicalEraser(leftHeld);

                UpdatePhysicalScrews(activeDrill,activeDrill!=null,Time.deltaTime);
                var poweredWelder=!teleportConsumed
                    ?(!hardwareXR || rightTracked) && (use || opticalUse) && held && held.Tool==ToolKind.Welder?held:
                        leftTracked && toolLeftTrigger && leftHeld && leftHeld.Tool==ToolKind.Welder?leftHeld:null
                    :null;
                if(!poweredWelder)poweredWelder=ActivePeerMetalTool(ToolKind.Welder);
                UpdatePhysicalWeld(poweredWelder,poweredWelder!=null,Time.deltaTime);
            }else{
                hammerHeadKnown=false;
                var peerTorch=ActivePeerMetalTool(ToolKind.Welder);
                UpdatePhysicalWeld(peerTorch,peerTorch!=null,Time.deltaTime);
            }
            var poweredGrinder=!menuOpen && !teleportConsumed
                ?(!hardwareXR || rightTracked) && (use || opticalUse) && held && held.Tool==ToolKind.AngleGrinder?held:
                    leftTracked && toolLeftTrigger && leftHeld && leftHeld.Tool==ToolKind.AngleGrinder?leftHeld:null
                :null;
            if(!poweredGrinder)poweredGrinder=ActivePeerMetalTool(ToolKind.AngleGrinder);
            UpdateExpandedGrinder(poweredGrinder,poweredGrinder!=null,Time.deltaTime);
            if(hardwareXR && !menuOpen && !teleportConsumed){
                var screwdriver=rightTracked && held && held.Tool==ToolKind.Screwdriver?held:
                    leftTracked && leftHeld && leftHeld.Tool==ToolKind.Screwdriver?leftHeld:null;
                UpdateManualScrewdriver(screwdriver);
            }else ResetManualScrewdriver();
            if(hardwareXR){
                var pencil=rightTracked && held && held.Tool==ToolKind.Pencil?held:
                    leftTracked && leftHeld && leftHeld.Tool==ToolKind.Pencil?leftHeld:null;
                if(menuOpen || teleportConsumed || !UpdatePhysicalPencil(pencil))ResetPencilStroke();
            }else if(menuOpen || !use || !held || held.Tool!=ToolKind.Pencil)ResetPencilStroke();
            if(!menuOpen)UpdatePhysicalSaw(held && held.IsTool && held.Tool==ToolKind.HandSaw?held:leftHeld);
            else ResetSawContact();
            if(hardwareXR && !menuOpen && !teleportConsumed){
                var shovel=rightTracked && held && held.Tool==ToolKind.Shovel?held:
                   leftTracked && leftHeld && leftHeld.Tool==ToolKind.Shovel?leftHeld:null;
                UpdateShovelStroke(shovel);
            }else ResetShovelStroke();
            if(rec && !CrewGuest)
            {
                if(!recallHeld) { recall=0; recalledThisPress=false; }
                recall+=Time.unscaledDeltaTime;
                if(recall>=RecallSeconds&&!recalledThisPress){Recall();recalledThisPress=true;}
            }
            rightGrip=g; leftGrip=lg; trigger=use; recallHeld=rec;
            if(supplyMenu.Count>0&&Vector3.Distance(eyes.position,supplyPosition)>3.1f)CloseSupply();
            var tip=mainHit?.collider.GetComponentInParent<SiteAction>();
            onPalette=onPalette && SpawnPaletteOpen;
            bool onUi=TryAimAtUiPanel(ray,mainHit,out var uiPoint);
            var end=onUi?uiPoint-ray.direction*.001f:
                mainHit.HasValue?mainHit.Value.point:ray.GetPoint(UseDistance);
            rayLine.startColor=tip!=null?new Color(.37f,1f,.74f):new Color(.72f,.97f,1,1);
            rayLine.endColor=rayLine.startColor;
            if(SpawnPaletteOpen && spawnSelected && !onPalette){rayLine.startColor=rayLine.endColor=spawnGhostValid?new Color(.18f,.64f,1f):new Color(1f,.22f,.18f);}
            rayLine.enabled=pointerTracked&&!teleportConsumed&&(menuShowRay||menuOpen);
            UpdateMenuAimDot(ref primaryAimDot,onUi && rayLine.enabled && IsMainMenuOpen(),uiPoint,rayLine.endColor);
            if(rayLine.enabled)
            {
                rayLine.SetPosition(0,ray.GetPoint(Mathf.Min(.06f,Vector3.Distance(ray.origin,end)*.4f)));
                rayLine.SetPosition(1,end);
            }
            leftMenuRay.enabled=hardwareXR && menuOpen && !SpawnPaletteOpen && rightTracked && leftTracked && !teleportConsumed;
            if(leftMenuRay.enabled){
                var leftRay=new Ray(leftAim.position,leftAim.forward);
                bool leftUi=TryAimAtUiPanel(leftRay,leftHit,out var leftPoint);
                var leftEnd=leftUi?leftPoint-leftRay.direction*.001f:leftHit.HasValue?leftHit.Value.point:leftRay.GetPoint(UseDistance);
                leftMenuRay.startColor=leftMenuRay.endColor=leftAction?new Color(.37f,1f,.74f):new Color(.72f,.97f,1,1);
                leftMenuRay.SetPosition(0,leftRay.GetPoint(Mathf.Min(.045f,Vector3.Distance(leftRay.origin,leftEnd)*.4f)));
                leftMenuRay.SetPosition(1,leftEnd);
                UpdateMenuAimDot(ref leftAimDot,leftUi,leftPoint,leftMenuRay.endColor);
            }else UpdateMenuAimDot(ref leftAimDot,false,default,default);
            if(hardwareXR && menuOpen && !SpawnPaletteOpen && leftTracked && !leftIsOptical){
                bool leftPressed=Digital(left,XR.CommonUsages.triggerButton) || Analog(left,XR.CommonUsages.trigger)>.60f;
                if(leftPressed && !leftMenuTrigger && leftAction && leftAction.transform.IsChildOf(workMenu))Use(leftHit);
                leftMenuTrigger=leftPressed;
            }else leftMenuTrigger=false;
            bool induction=!tutorialPaused && tutorial>=0 && tutorial<lessons.Length;
            string line=induction && tip?tip.Caption:"";
            var inspected=mainHit?.collider.GetComponentInParent<SiteObject>();
            if(!menuOpen && inspected && !inspected.IsTool)
            {
                if(induction)line=inspected.InspectionLabel;
                if(held && held.IsTool && (held.Tool==ToolKind.Pencil || held.Tool==ToolKind.HandSaw) && inspected.Stock==StockKind.Timber)
                {
                    float fromEnd=inspected.transform.InverseTransformPoint(mainHit.Value.point).x+inspected.Extents.x*.5f;
                    int cm=Mathf.RoundToInt(Mathf.Clamp(fromEnd,0,inspected.Extents.x)*100);
                    if(measuredPiece!=inspected || cm!=measuredCentimeters){
                        measuredPiece=inspected;measuredCentimeters=cm;
                        cutReadout="Timber   /   "+cm+" cm from end   /   "+Mathf.Max(0,Mathf.RoundToInt(inspected.Extents.x*100)-cm)+" cm remaining";
                    }
                    line=cutReadout;
                }
            }

            if(!tutorialPaused && tutorial>=0&&tutorial<lessons.Length) line="Tutorial "+(tutorial+1)+"/"+lessons.Length+": "+lessons[tutorial]+"\n"+line;

            if(false && orderAccepted && showOrderInField && (tutorialPaused || tutorial<0 || tutorial>=lessons.Length) && string.IsNullOrEmpty(line))line=OrderHint;
            if(rec&&!recalledThisPress)line="Return tools: "+Mathf.RoundToInt(100*recall/RecallSeconds)+"%";
            else if(Time.unscaledTime<noticeUntil)line=notice+"\n"+line;
            OutputStatus(workshopPracticeActive ? WorkshopPracticeHint() : line);
        }
        void UpdateStationaryTitle(Vector2 scroll,bool rightSelect,bool leftSelect,bool rightDown,bool leftDown)
        {
            walkingVelocity=Vector3.zero;verticalVelocity=0;
            if(!hardwareXR){
                rightAim.SetPositionAndRotation(eyes.position,eyes.rotation);
                rightAnchor.SetPositionAndRotation(eyes.position,eyes.rotation);
            }
            UpdateMenuUI();ScrollUpdateHistory(scroll);
            if(IsMainMenuOpen()){
                var mainHit=rightTracked?Aim(new Ray(rightAim.position,rightAim.forward)):null;
                var altHit=leftTracked?Aim(new Ray(leftAim.position,leftAim.forward)):null;
                PaintTitleRay(rayLine,rightAim,rightTracked,mainHit,ref primaryAimDot);
                PaintTitleRay(leftMenuRay,leftAim,leftTracked,altHit,ref leftAimDot);
                if(rightSelect && mainHit.HasValue)Use(mainHit);
                else if(leftSelect && altHit.HasValue)Use(altHit);
            }else{
                rayLine.enabled=false;leftMenuRay.enabled=false;HideMenuAimDots();
            }
            // Consume the selected action on the frame it opens gameplay; an input
            // held while entering a world cannot also grab or fire a tool there.
            trigger=rightDown;leftMenuTrigger=leftDown;
            rightGrip=rightIsOptical&&rightDown;leftGrip=leftIsOptical&&leftDown;
            if(!atTitle){rayLine.enabled=false;leftMenuRay.enabled=false;HideMenuAimDots();}
        }

        void PaintTitleRay(LineRenderer line,Transform pointer,bool tracked,RaycastHit? hit,ref UnityEngine.UI.Image dot)
        {
            line.enabled=tracked;
            if(!tracked){UpdateMenuAimDot(ref dot,false,default,default);return;}
            var target=hit?.collider.GetComponentInParent<SiteAction>();
            line.startColor=line.endColor=target?new Color(1f,.76f,.35f):new Color(.72f,.93f,1f,.80f);
            var ray=new Ray(pointer.position,pointer.forward);
            bool onUi=TryAimAtUiPanel(ray,hit,out var point);
            var end=onUi?point-ray.direction*.001f:hit?.point ?? ray.GetPoint(.89f);
            line.SetPosition(0,ray.GetPoint(Mathf.Min(.055f,Vector3.Distance(ray.origin,end)*.4f)));
            line.SetPosition(1,end);
            UpdateMenuAimDot(ref dot,onUi,point,line.endColor);
        }
        bool TryAimAtSpawnPanel(Ray ray,RaycastHit? hit,out Vector3 point)=>TryAimAtUiSurface(ray,hit,menuPage,workMenu,out point);
        bool TryAimAtUiPanel(Ray ray,RaycastHit? hit,out Vector3 point)
        {
            point=default;
            float nearest=float.PositiveInfinity;
            if(IsMainMenuOpen() && TryAimAtUiSurface(ray,hit,menuAimSurface?menuAimSurface:menuPage,workMenu,out var main)){
                point=main;nearest=(main-ray.origin).sqrMagnitude;
            }
            foreach(var supply in supplyMenu){
                if(supply && supply.transform is RectTransform surface && TryAimAtUiSurface(ray,hit,surface,surface,out var candidate)){
                    float distance=(candidate-ray.origin).sqrMagnitude;
                    if(distance<nearest){point=candidate;nearest=distance;}
                }
            }
            return !float.IsPositiveInfinity(nearest);
        }
        static bool TryAimAtUiSurface(Ray ray,RaycastHit? hit,RectTransform surface,Transform canvas,out Vector3 point)
        {
            point=default;
            if(!surface || !surface.gameObject.activeInHierarchy) return false;
            var plane=new Plane(surface.forward,surface.position);
            if(!plane.Raycast(ray,out float distance) || distance>UseDistance) return false;
            var candidate=ray.GetPoint(distance);
            var local=surface.InverseTransformPoint(candidate);
            if(!surface.rect.Contains(new Vector2(local.x,local.y)))return false;
            if(hit.HasValue && hit.Value.distance<distance && !hit.Value.collider.transform.IsChildOf(canvas))return false;
            point=candidate;return true;
        }

        void HideMenuAimDots(){UpdateMenuAimDot(ref primaryAimDot,false,default,default);UpdateMenuAimDot(ref leftAimDot,false,default,default);}
        void UpdateMenuAimDot(ref UnityEngine.UI.Image dot,bool visible,Vector3 point,Color color)
        {
            if(!visible){if(dot && dot.gameObject.activeSelf)dot.gameObject.SetActive(false);return;}
            if(!dot){
                var marker=UiRect(workMenu,"Controller aim marker",0,0,14,14);
                marker.anchorMin=marker.anchorMax=marker.pivot=new Vector2(.5f,.5f);
                dot=marker.gameObject.AddComponent<UnityEngine.UI.Image>();
                dot.raycastTarget=false;
            }
            if(!menuAimSprite){
                var texture=new Texture2D(24,24,TextureFormat.RGBA32,false);
                texture.filterMode=FilterMode.Bilinear;texture.wrapMode=TextureWrapMode.Clamp;
                var pixels=new Color32[24*24];
                for(int y=0;y<24;y++)for(int x=0;x<24;x++){
                    float distance=new Vector2(x-11.5f,y-11.5f).magnitude;
                    byte alpha=(byte)Mathf.RoundToInt(Mathf.Clamp01(11.75f-distance)*255);
                    byte value=distance<8.3f?(byte)255:(byte)32;
                    pixels[y*24+x]=new Color32(value,value,value,alpha);
                }
                texture.SetPixels32(pixels);texture.Apply(false,true);
                menuAimSprite=Sprite.Create(texture,new Rect(0,0,24,24),new Vector2(.5f,.5f));
            }
            if(dot.sprite!=menuAimSprite)dot.sprite=menuAimSprite;
            dot.rectTransform.position=point;
            dot.color=color;
            if(!dot.gameObject.activeSelf)dot.gameObject.SetActive(true);
        }

        RaycastHit? Aim(Ray ray)
        {
            var count=Physics.RaycastNonAlloc(ray,rayBuffer,UseDistance,atTitle?1<<31:Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            RaycastHit? nearest=null;float distance=UseDistance+.01f;
            for(int i=0;i<count;i++)
            {
                var hit=rayBuffer[i];if(hit.collider==walker||hit.distance>=distance||(atTitle && !hit.collider.transform.IsChildOf(workMenu)))continue;
                var item=hit.collider.GetComponentInParent<SiteObject>();
                if(item&&(item==held||item==leftHeld))continue;
                nearest=hit;distance=hit.distance;
            }
            // Blank panel areas must block tool/world selections behind the UI too.
            if(nearest.HasValue && TryAimAtUiPanel(ray,nearest,out var screen) &&
                (screen-ray.origin).sqrMagnitude+.00001f<nearest.Value.distance*nearest.Value.distance &&
                (!nearest.Value.collider.GetComponentInParent<SiteAction>() || !uiHits.ContainsKey(nearest.Value.collider.GetComponentInParent<SiteAction>())))return null;
            return nearest;
        }
        bool CanGrab(SiteObject o) => !CrewGuest && o && CanLiftWorkshopMachine(o) && !(o.Stock==StockKind.Hinge && !o.IsTool && HasWorkshopHinge(o)) && o!=peerRackItem && o!=peerSaw && o!=held && o!=leftHeld && CanTakeFromSoil(o) && (o.IsTool||(o.Stock!=StockKind.Concrete && !IsLooseBulkPatch(o.Stock) && o.Stock!=StockKind.SurveyStake))
                        && (o.IsTool||(CanTakeFastener(o) && CanLiftJoinedStock(o)));
        bool CanLiftJoinedStock(SiteObject start)=>!IsAssemblyFollower(start) && (!joints.Any(j=>j.A==start.Id||j.B==start.Id)||TryCollectAssembly(start,out _));
        bool TryCollectAssembly(SiteObject start,out List<SiteObject> group,bool guestReplica=false,int memberLimit=400)
        {
            group=new List<SiteObject>{start};
            for(int i=0;i<group.Count;i++){
                var part=group[i];
                if(!part.Body || (!guestReplica && part.Body.isKinematic && !IsProvisionallyBracketParked(part)) || part.Body.constraints!=RigidbodyConstraints.None ||
                   part==held || part==leftHeld || (guestReplica && (!replica.TryGetValue(part.Id,out var member) || member!=part)) || (!IsTimberStock(part.Stock) && part.Stock!=StockKind.Drywall && part.Stock!=StockKind.Brick && part.Stock!=StockKind.AngleBracket && part.Stock!=StockKind.MetalPipe && part.Stock!=StockKind.CinderBlock && !IsSteelStock(part.Stock)) || TouchesUncured(part))return false;
                foreach(var joint in joints){
                    var other=joint.A==part.Id?joint.B:joint.B==part.Id?joint.A:null;
                    if(other==null)continue;
                    var next=pieces.Find(p=>p && p.Id==other);
                    if(!next)return false;
                    if(!group.Contains(next)){if(group.Count>=memberLimit)return false;group.Add(next);}
                }
            }
            return true;
        }
        void TryGrab(RaycastHit? target,ref SiteObject slot)
        {
            if(!target.HasValue)return;
            var o=target.Value.collider.GetComponentInParent<SiteObject>();
            if(CanGrab(o))Take(o,ref slot,target.Value.point);
        }
        void Take(SiteObject o,ref SiteObject slot,Vector3? freeGripPoint=null)
        {
            if(slot)Release(ref slot);
            if(rightSheetGrip.Item==o)rightSheetGrip.Item=null;
            if(leftSheetGrip.Item==o)leftSheetGrip.Item=null;
            DetachUndrivenFastener(o);
            ReleaseBracketAidsInvolving(o);
            if(!o.IsTool&&joints.Any(j=>j.A==o.Id||j.B==o.Id))BeginAssemblyCarry(o);
            slot=o;
            o.BuriedByEarthwork=false;
            o.HasFreeGrabPoint=freeGripPoint.HasValue && UsesContactCarry(o);
            if(o.HasFreeGrabPoint)o.FreeGrabLocal=o.transform.InverseTransformPoint(freeGripPoint.Value);
            if(!o.Body.isKinematic){o.Body.linearVelocity=default;o.Body.angularVelocity=default;}
            o.Body.isKinematic=true;
            o.Body.detectCollisions=false;
            if(o.IsTool)RecordWorkshopPractice("grab");
            if(o.IsTool&&o.Tool==ToolKind.Hammer)Step("Grab");
        }
        void Release(ref SiteObject slot)
        {
            if(slot){
                EndAssemblyCarry(slot);slot.Body.detectCollisions=true;
                if(CrewGuest){slot.Body.isKinematic=true;slot.HasFreeGrabPoint=false;slot=null;return;}
                slot.Body.isKinematic=false;
                slot.Body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
                slot.Body.maxDepenetrationVelocity=2.2f;
                slot.HasFreeGrabPoint=false;
                CorrectReleasedItemBelowFloor(slot,true);
                TryParkBracketPlacement(slot);
            }
            slot=null;
        }
        sealed class SheetGrip
        {
            public SiteObject Item;
            public Vector3 LocalContact,HandLocalContact;
            public Quaternion RelativeRotation;
        }
        readonly SheetGrip rightSheetGrip=new(),leftSheetGrip=new();
        void UpdateGrip(SiteObject o,Transform aim,float distance)
        {
            var sheetGrip=aim==leftAnchor?leftSheetGrip:rightSheetGrip;
            if(!o){sheetGrip.Item=null;return;}
            var position=aim.position+aim.forward*distance-aim.up*.03f;
            var rotation=aim.rotation;
            if(TryUpdateTwoHandCarry(o,aim))return;
            if(TryRollWheelbarrow(o,aim,position))return;
            if(TryUpdateWorkshopHingeGrip(o,position))return;
            if((hardwareXR || (!o.IsTool && IsTimberStock(o.Stock))) && TryUpdateContactCarry(o,aim))return;
            if(hardwareXR && !o.IsTool && (o.Stock==StockKind.SheetSteel || o.Stock==StockKind.Plywood || o.Stock==StockKind.OSB)){
                if(sheetGrip.Item!=o){
                    sheetGrip.Item=o;
                    var box=o.GetComponentInChildren<BoxCollider>();
                    var local=o.transform.InverseTransformPoint(aim.position);
                    var half=o.Extents*.5f;
                    if(box)half=box.size*.5f;
                    sheetGrip.LocalContact=new Vector3(Mathf.Clamp(local.x,-half.x,half.x),0,Mathf.Clamp(local.z,-half.z,half.z));
                    sheetGrip.RelativeRotation=Quaternion.Inverse(rotation)*o.transform.rotation;
                }
                rotation*=sheetGrip.RelativeRotation;
                position-=rotation*sheetGrip.LocalContact;
                if(IsTimberStock(o.Stock))AssistWoodToBracketGrip(o,ref position,ref rotation);
                o.transform.SetPositionAndRotation(position,rotation);
                UpdateAssemblyCarry(o);return;
            }
            sheetGrip.Item=null;
            if(hardwareXR && o.IsTool)rotation*=HardwareToolOrientation(o);
            if(hardwareXR && o.IsTool && o.HasGripLocal)position-=rotation*o.GripLocal;
            if(!hardwareXR && o.IsTool){
                position+=aim.right*.15f-aim.up*.08f;
                if(o.Tool==ToolKind.HandSaw)rotation*=HardwareToolOrientation(o)*Quaternion.Euler(-12,0,-12);
                if(o.Tool==ToolKind.Hammer || o.Tool==ToolKind.UtilityKnife)rotation*=HardwareToolOrientation(o);
                if(o.Tool==ToolKind.Pencil)rotation*=Quaternion.Euler(48,0,26);
            }
            if(hardwareXR && o.IsTool)KeepToolBodyOutsideStock(o,ref position,ref rotation);
            if(o.IsTool && o.Tool==ToolKind.Drill)ApplyDrillSeatAssist(o,ref position,ref rotation);
            if(!o.IsTool && o.Stock==StockKind.AngleBracket)AssistAngleBracketGrip(o,ref position,ref rotation);
            else if(!o.IsTool && IsTimberStock(o.Stock))AssistWoodToBracketGrip(o,ref position,ref rotation);
            o.transform.SetPositionAndRotation(position,rotation);UpdateAssemblyCarry(o);
        }
        void Recall()
        {
            ResetExpandedWorkshopControls();
            foreach(var o in tools)
            {
                if(o==peerSaw)continue;
                o.BuriedByEarthwork=false;
                if(held==o)held=null;
                if(leftHeld==o)leftHeld=null;
                if(!o.Body.isKinematic) {o.Body.linearVelocity=Vector3.zero;o.Body.angularVelocity=Vector3.zero;}
                o.Body.isKinematic=true; o.Body.detectCollisions=true; o.transform.SetPositionAndRotation(o.HomePosition,o.HomeRotation);
            }
            Tell("Tools returned. Materials and joints stayed in place."); Step("Recall");
        }
        void Use(RaycastHit? h)
        {
            if(!h.HasValue)return;
            var hit=h.Value;
            var b=hit.collider.GetComponentInParent<SiteAction>();
            if(IsMainMenuOpen() && (!b || !b.transform.IsChildOf(workMenu)))return;


            if(CrewGuest && !IsMainMenuOpen()){
                if(hit.collider.GetComponent<RackPickup>()){Tell("Only the host can take stock directly from this rack.");return;}
                RequestCrewBuild(hit);
                return;
            }
            if(b){b.Run?.Invoke();Feedback(.23f);return;}
            var target=hit.collider.GetComponentInParent<SiteObject>();
            if(!IsMainMenuOpen() && (TryDeleteExpandedPlacement(target) || TryUseWheelbarrow(hit) || TryMeasureExpandedTape(hit) || TryUseWorkshopHinge(target,hit)))return;
            if(!hardwareXR && !held && target && target.Stock==StockKind.SurveyStake){UseDesktopSurveyStake(target);return;}
            if(UseDesktopBulkBucket(held,hit))return;
            if(!held||!held.IsTool)return;
            if(!hardwareXR && held.Tool==ToolKind.Shovel&&(hit.collider is TerrainCollider || (target && !target.IsTool && target.Stock==StockKind.GravelPatch)))
            {
                UseDesktopShovel(hit.point);
                return;
            }

            if(!target||target.IsTool)return;
            switch(held.Tool)
            {
                case ToolKind.Pencil:
                    if(!hardwareXR && MarkAt(hit))Feedback(.14f); break;
                case ToolKind.HandSaw:
                    break; // A cut requires blade contact and repeated physical strokes.
                case ToolKind.Hammer:

                    break; // Timber nails require a seated nail and physical hammer strikes.
                case ToolKind.Drill:
                    if(hardwareXR && (!held.WorkingTip || (held.WorkingTip.position-hit.point).sqrMagnitude>.055f*.055f))break;

                    if(target.Stock==StockKind.Drywall)FastenDrywall(target,hit.point);
                    break; // Timber screws require local bit contact while powered.

                case ToolKind.Welder:
                    break; // Only the powered handpiece at a supported seam can weld steel.
                case ToolKind.Trowel:
                    if(target.Stock==StockKind.Brick)JoinNear(target);else Tell("Use the trowel where two bricks meet."); break;
            }
        }
        bool UpdatePhysicalPencil(SiteObject pencil)
        {
            if(CrewGuest || !pencil || !pencil.IsTool || !pencil.HasPencilTip)return false;
            var axis=pencil.transform.TransformDirection(pencil.PencilAxis);
            var tip=pencil.transform.TransformPoint(pencil.PencilTip);
            var ray=new Ray(tip-axis*.022f,axis);
            if(!Physics.Raycast(ray,out var hit,.031f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
               Vector3.Dot(hit.normal,axis)>-.16f)return false;
            var board=hit.collider.GetComponentInParent<SiteObject>();
            if(!board || board.IsTool || board.Stock!=StockKind.Timber)return false;
            MarkAt(hit);return true;
        }
        bool MarkAt(RaycastHit hit)
        {
            var target=hit.collider.GetComponentInParent<SiteObject>();
            if(!target||target.IsTool||target.Stock!=StockKind.Timber||target.Marks.Count>=200)return false;
            var point=target.transform.InverseTransformPoint(hit.point+hit.normal*.0018f);
            if(target.Marks.Count>0&&Vector3.Distance(point,target.Marks[target.Marks.Count-1])<.007f)return false;
            AddMark(target,point);TrackPencilStroke(target,point);Step("Mark");return true;
        }
        void Feedback(float strength)
        {
            if(siteAudio&&toolClick)siteAudio.PlayOneShot(toolClick,strength*.72f);
            if(!hardwareXR)return;
            var device=XR.InputDevices.GetDeviceAtXRNode(XR.XRNode.RightHand);
            if(device.TryGetHapticCapabilities(out var caps)&&caps.supportsImpulse)
                device.SendHapticImpulse(0,strength,.065f);
        }
        void Tell(string txt){notice=txt;noticeUntil=Time.unscaledTime+3.8f;}
        bool HeadInputAvailable(bool tracked)
        {
            if(tracked){headSuspended=false;return true;}
            // Discard an aimed teleport without committing its landing on reacquisition.
            if(!headSuspended){
                headSuspended=true; roomHeadKnown=false; walkingVelocity=Vector3.zero;

                HandleTeleport(false,rightAim,false);
                teleportWasOptical=false;
                rightGrip=leftGrip=trigger=recallHeld=opticalActionWasPressed=_handMenuPressed=false;
                Release(ref held);Release(ref leftHeld);
                rightGlove.SetVisible(false);leftGlove.SetVisible(false);
                rightTracked=leftTracked=false;
                rayLine.enabled=false;if(leftMenuRay)leftMenuRay.enabled=false;
                OutputStatus("");
                if(SpawnPaletteOpen)CloseSpawnPalette();else CloseMenuUI();menuNeedsPose=true;
            }
            awaitingTrackingRelease=true;
            return false;
        }

        bool AcceptNeutralInput(bool active,bool pointerTracked)
        {
            if(!awaitingTrackingRelease)return true;
            if(!pointerTracked){AlertMenu("Tracking restored. Bring a hand or controller into view.");return false;}
            AlertMenu(active?"Tracking restored. Release controls and centre the sticks to continue.":"Tracking ready. Choose a workshop activity.");
            if(active)return false;
            awaitingTrackingRelease=false;
            return true;
        }

        void StartTutorial()
        {
            if(CrewGuest){Tell("Return to your own site for the tutorial.");return;}
            EndConcreteGuide();
            if(tutorial<0 || tutorial>=lessons.Length)tutorial=0;
            tutorialPaused=false;
            Tell("Lesson "+(tutorial+1)+" of "+lessons.Length+"  /  "+lessons[tutorial]);
        }
        void Step(string id)
        {
            if(!CrewGuest && !tutorialPaused && tutorial>=0&&tutorial<milestones.Length&&milestones[tutorial]==id)
                if(++tutorial==milestones.Length)Tell("Workshop tutorial complete.");
        }
        void OnGUI()
        {
            if(hardwareXR){
                if(!poseReady && !XR.XRSettings.isDeviceActive)
                    GUI.Label(new Rect(20,20,Screen.width-40,72),"Waiting for Quest tracking. Put on the headset and confirm the boundary. The workshop will reopen when tracking returns.");
                return;
            }
            GUI.Label(new Rect(12,10,700,28),"FOUNDATION   |   WASD move   •   hold RMB to look   •   E grab/drop   •   LMB use   •   hold R recall");
            GUI.Label(new Rect(Screen.width/2f-5,Screen.height/2f-10,20,25),"+");
        }
    }
}
