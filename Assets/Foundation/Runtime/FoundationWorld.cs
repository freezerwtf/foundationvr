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
            "Join touching timber with the hammer, nail gun or drill","Hold recall to return the tools","Save the world"
        };
        readonly string[] milestones={"Grab","Supply","Mark","Cut","Join","Recall","Save"};
        Transform eyes, rightAim, leftAim;
        CharacterController walker;
        SiteObject held, leftHeld;
        LineRenderer rayLine,leftMenuRay; bool leftMenuTrigger;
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
            workshopSlot=Mathf.Clamp(PlayerPrefs.GetInt("Foundation.workshopSlot",0),0,2);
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
            TickConcrete(Time.deltaTime);
            var right=XR.InputDevices.GetDeviceAtXRNode(XR.XRNode.RightHand);
            var left=XR.InputDevices.GetDeviceAtXRNode(XR.XRNode.LeftHand);
            var head=XR.InputDevices.GetDeviceAtXRNode(XR.XRNode.Head);
            // Do not ever fall back to desktop input during XR tracking loss on Quest.
            hardwareXR=XR.XRSettings.isDeviceActive || head.isValid || Application.platform==RuntimePlatform.Android;
            Vector2 move=Vector2.zero;
            bool g=false,lg=false,use=false,rec=false,menuButton=false,spawnButton=false,teleportConsumed=false;
            if(hardwareXR)
            {
                RefreshXRSubsystems();
                RefreshHeadReference();
                if(!HeadInputAvailable(poseReady)){UpdateDrillAudio(null);return;}
                UpdateXRHands(right,left);
                move=leftIsOptical ? default : Stick(left);
                var turn=rightIsOptical ? default : Stick(right);
                bool opticalTeleportInput=leftIsOptical&&leftMiddle&&!leftIndex&&!leftRing;
                bool teleportInput = (!rightIsOptical && turn.y>.65f && Mathf.Abs(turn.x)<.65f) || opticalTeleportInput;
                g=rightTracked&&(rightIsOptical ? rightIndex : Digital(right,XR.CommonUsages.gripButton) || Analog(right,XR.CommonUsages.grip)>(rightGrip?.47f:.63f));
                lg=leftTracked&&(leftIsOptical ? leftIndex : Digital(left,XR.CommonUsages.gripButton) || Analog(left,XR.CommonUsages.grip)>(leftGrip?.47f:.63f));
                use=rightTracked&&!rightIsOptical&&(Digital(right,XR.CommonUsages.triggerButton)||Analog(right,XR.CommonUsages.trigger)>(trigger?.44f:.60f));
                rec=rightIsOptical ? rightRing&&!rightIndex&&!rightMiddle : rightTracked&&Digital(right,XR.CommonUsages.secondaryButton);
                menuButton=leftIsOptical ? leftRing&&!leftIndex&&!leftMiddle : leftTracked&&Digital(left,XR.CommonUsages.primaryButton);
                spawnButton=rightTracked&&!rightIsOptical&&Digital(right,XR.CommonUsages.primaryButton);
                if(awaitingTrackingRelease){
                    UpdateMenuUI();
                    if(!AcceptNeutralInput(g||lg||use||rec||menuButton||spawnButton||teleportInput||rightMiddle||leftMiddle||turn.sqrMagnitude>.02f||move.sqrMagnitude>.02f,rightTracked||leftTracked))return;
                }
                if(opticalTeleportInput)teleportWasOptical=true;
                bool handTeleport=opticalTeleportInput||(teleportAiming&&teleportWasOptical);
                var tpAim=handTeleport?leftAim:rightAim;
                bool tracking=handTeleport?leftTracked:rightTracked;
                teleportConsumed=HandleTeleport(teleportInput&&!IsMainMenuOpen(),tpAim,tracking);
                if(!teleportAiming)teleportWasOptical=false;
                if(rightTracked&&!rightIsOptical&&!teleportConsumed&&!IsMainMenuOpen())HandleSnap(turn);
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
                    if(!atTitle && key.f5Key.wasPressedThisFrame)Save();
                    if(!atTitle && key.f9Key.wasPressedThisFrame)Load();
                    menuButton=key.escapeKey.isPressed;
                    spawnButton=key.mKey.isPressed;
                }
                use=mouse!=null&&mouse.leftButton.isPressed;
            }
#if FOUNDATION_CREW_TEST
            if(crewTestSide=="rackguest")g=rackSmokeGrip;
#endif
            if(spawnButton&&!spawnPaletteShortcut){if(SpawnPaletteOpen)CloseSpawnPalette();else OpenSpawnPalette();}
            spawnPaletteShortcut=spawnButton;
            if(menuButton&&!_handMenuPressed){if(!SpawnPaletteOpen)ToggleMenuUI();}
            _handMenuPressed=menuButton;
            bool menuOpen=IsMainMenuOpen();
            if(menuOpen){EndMixerTiltGrip(false);EndMixerTiltGrip(true);}
            if(menuOpen||teleportConsumed||(hardwareXR && menuMoveSpeed==0)){move=Vector2.zero;walkingVelocity=Vector3.zero;}
            MovePlayer(move,hardwareXR?Mathf.Clamp(menuMoveSpeed,.8f,3f):2.4f);
            if(!hardwareXR)
            {
                rightAim.SetPositionAndRotation(eyes.position,eyes.rotation);
                rightAnchor.SetPositionAndRotation(eyes.position,eyes.rotation);
                PoseDesktopHands(use);
            }

            UpdateMenuUI();
            UpdateStudioIntro();
            if(SpawnPaletteOpen){PlaceSpawnPalette();UpdateMenuUI();}
            bool useLeftPointer=hardwareXR&&!rightTracked&&leftTracked;
            var pointer=useLeftPointer?leftAim:rightAim;
            bool pointerTracked=rightTracked||useLeftPointer;
            var ray=new Ray(pointer.position,pointer.forward);
            var mainHit=pointerTracked&&!teleportConsumed ? Aim(ray):null;
            var rightHit=rightTracked&&!teleportConsumed?Aim(new Ray(rightAim.position,rightAim.forward)):null;
            var leftHit=leftTracked&&!teleportConsumed?Aim(new Ray(leftAim.position,leftAim.forward)):null;
            if(SpawnPaletteOpen)UpdateSpawnGhost(rightHit);
            var rightAction=rightHit?.collider.GetComponentInParent<SiteAction>();
            var leftAction=leftHit?.collider.GetComponentInParent<SiteAction>();
            bool rightNearRack=!menuOpen && rightIsOptical && g && !rightGrip && HandNearRack(rightAnchor);
            bool leftNearRack=!menuOpen && leftIsOptical && lg && !leftGrip && HandNearRack(leftAnchor);
            bool opticalRightSelect=rightIsOptical&&g&&!rightNearRack&&(menuOpen||!GuestSawNear(rightAnchor))&&((CrewGuest && !(rightHit?.collider.GetComponent<RackPickup>()))||menuOpen||rightAction!=null||CanInspectPour(rightHit));
            bool leftInspects=leftIsOptical&&lg&&CanInspectPour(leftHit);
            bool opticalLeftSelect=leftIsOptical&&lg&&!leftNearRack&&(menuOpen||leftAction!=null||leftInspects);
            // A second free-hand pinch activates the right-hand tool without forcing an awkward
            // simultaneous thumb/index/middle pinch on a single hand.
            bool opticalUse=rightIsOptical&&held&&held.IsTool&&(rightMiddle||(leftIsOptical&&lg&&leftAction==null&&!leftInspects&&leftHeld==null));
            if(!teleportConsumed)
            {
                bool rightRoll=!menuOpen && !held && g && !rightGrip && (TrySurveyGrip(false,rightAnchor) || TryShutterGrip(false,rightAnchor,rightHit) || TryMixerWashGrip(false,rightAnchor) || TryMixerTiltGrip(false,rightAnchor) || TryMixerGrip(false,rightAnchor,rightHit));
                bool leftRoll=!menuOpen && !leftHeld && lg && !leftGrip && (TrySurveyGrip(true,leftAnchor) || TryShutterGrip(true,leftAnchor,leftHit) || TryMixerWashGrip(true,leftAnchor) || TryMixerTiltGrip(true,leftAnchor) || TryMixerGrip(true,leftAnchor,leftHit));
                if(!rightRoll){
                    if(opticalRightSelect&&!rightGrip)Use(rightHit);
                    else if(!menuOpen&&g&&!rightGrip && !TryRackGrab(rightAnchor,rightHit,ref held) && !TryGuestSawGrab(rightAnchor,rightHit,false))TryNearGrab(rightAnchor,rightHit,ref held);
                }
                if(!leftRoll){
                    if(opticalLeftSelect&&!leftGrip&&(!rightTracked || leftAction!=null || leftInspects))Use(leftHit);
                    else if(!menuOpen&&!opticalUse&&lg&&!leftGrip && !TryRackGrab(leftAnchor,leftHit,ref leftHeld) && !TryGuestSawGrab(leftAnchor,leftHit,true))TryNearGrab(leftAnchor,leftHit,ref leftHeld);
                }
                if(use&&!trigger&&!rightRoll){if(SpawnPaletteOpen && (!rightAction || !rightAction.transform.IsChildOf(workMenu)))CommitSpawnGhost(rightHit);else Use(rightHit);}
                else if(!hardwareXR&&use&&held&&held.IsTool&&held.Tool==ToolKind.Pencil&&rightHit.HasValue)MarkAt(rightHit.Value);
                if(!menuOpen && opticalUse&&!opticalActionWasPressed)Use(rightHit);
            }
            UpdateSurveyGrip(menuOpen || teleportConsumed,g,lg);
            UpdateMixerContacts(menuOpen || teleportConsumed,rightTracked && !held,leftTracked && !leftHeld,g,lg);
            if(mixerTiltGrip && mixerTiltGripLeft && lg && leftTracked)UpdateMixerTiltGrip(leftAnchor);
            if(mixerTiltGrip && !mixerTiltGripLeft && g && rightTracked)UpdateMixerTiltGrip(rightAnchor);
            if(shutterGripRight && g && rightTracked)UpdateShutterGrip(rightAnchor);
            if(shutterGripLeft && lg && leftTracked)UpdateShutterGrip(leftAnchor);
            if(!g&&rightGrip){bool rack=held && held.Id==guestRackItem;var item=held;EndGuestRack(false);EndGuestSaw(false);EndShutterGrip(false);EndMixerGrip(false);EndMixerTiltGrip(false);Release(ref held);if(rack && item)item.Body.isKinematic=true;}
            if(!lg&&leftGrip){bool rack=leftHeld && leftHeld.Id==guestRackItem;var item=leftHeld;EndGuestRack(true);EndGuestSaw(true);EndShutterGrip(true);EndMixerGrip(true);EndMixerTiltGrip(true);Release(ref leftHeld);if(rack && item)item.Body.isKinematic=true;}
            bool nailerPressed=(use&&!trigger)||(opticalUse&&!opticalActionWasPressed);
            opticalActionWasPressed=opticalUse;
            UpdateDrillAudio(!menuOpen&&!teleportConsumed&&(use||opticalUse)?held:null);
            if(rightTracked)UpdateGrip(held,rightAnchor, hardwareXR || (CrewGuest && held && held.Id==guestRackItem) ? .048f : .60f);
            if(leftTracked)UpdateGrip(leftHeld,leftAnchor,.048f);
            UpdateGuestRack();UpdateGuestSaw();
            if(!menuOpen)UpdatePhysicalCement(held,leftHeld,Time.deltaTime);else UpdatePhysicalCement(null,null,0);
            if(!menuOpen)UpdatePhysicalWater(held,leftHeld,Time.deltaTime);else UpdatePhysicalWater(null,null,0);
            if(!menuOpen)UpdatePhysicalAggregate(held,leftHeld,Time.deltaTime);else UpdatePhysicalAggregate(null,null,0);
            if(!menuOpen && !teleportConsumed){
                UpdatePhysicalBucket(rightTracked?held:null,leftTracked?leftHeld:null,Time.deltaTime);
                UpdateMixerGroundPour(rightTracked?held:null,leftTracked?leftHeld:null,Time.deltaTime);
            }else{UpdatePhysicalBucket(null,null,0);ResetMixerGroundPour();}
            if(!menuOpen)UpdatePhysicalTrowel(held,leftHeld);else UpdatePhysicalTrowel(null,null);
            if(!menuOpen)UpdatePhysicalPaint(rightTracked?held:null,leftTracked?leftHeld:null);else UpdatePhysicalPaint(null,null);
            if(!menuOpen)UpdateDrywall(rightTracked?held:null,leftTracked?leftHeld:null,rightAnchor,leftAnchor,g&&rightTracked,lg&&leftTracked);
            else {scoreTarget=null;snapTarget=null;}
            if(!menuOpen && !teleportConsumed)UpdatePhysicalCarving(rightTracked?held:null,leftTracked?leftHeld:null);
            else UpdatePhysicalCarving(null,null);
            if(!menuOpen){
                UpdatePhysicalNails(held,leftHeld);
                if(nailerPressed && !teleportConsumed)TryApplyNailer(held);
                UpdatePhysicalScrews(held,!teleportConsumed && (use || opticalUse),Time.deltaTime);
                UpdatePhysicalWeld(held,!teleportConsumed && (use || opticalUse),Time.deltaTime);
            }else{hammerHeadKnown=false;ResetWeldContact();}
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
            var end=mainHit.HasValue?mainHit.Value.point:ray.GetPoint(UseDistance);
            rayLine.startColor=tip!=null?new Color(.37f,1f,.74f):new Color(.72f,.97f,1,1);
            rayLine.endColor=rayLine.startColor;
            if(SpawnPaletteOpen && spawnSelected){rayLine.startColor=rayLine.endColor=spawnGhostValid?new Color(.18f,.64f,1f):new Color(1f,.22f,.18f);}
            rayLine.enabled=pointerTracked&&!teleportConsumed&&(menuShowRay||menuOpen);
            if(rayLine.enabled)
            {
                rayLine.SetPosition(0,ray.GetPoint(Mathf.Min(.06f,Vector3.Distance(ray.origin,end)*.4f)));
                rayLine.SetPosition(1,end);
            }
            leftMenuRay.enabled=hardwareXR && menuOpen && !SpawnPaletteOpen && rightTracked && leftTracked && !teleportConsumed;
            if(leftMenuRay.enabled){
                var leftEnd=leftHit.HasValue?leftHit.Value.point:leftAim.position+leftAim.forward*UseDistance;
                leftMenuRay.startColor=leftMenuRay.endColor=leftAction?new Color(.37f,1f,.74f):new Color(.72f,.97f,1,1);
                leftMenuRay.SetPosition(0,leftAim.position+leftAim.forward*.045f);
                leftMenuRay.SetPosition(1,leftEnd);
            }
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
            if(!menuOpen && concreteGuideStep>0)line=ConcreteGuideHint();
            if(false && orderAccepted && showOrderInField && (tutorialPaused || tutorial<0 || tutorial>=lessons.Length) && string.IsNullOrEmpty(line))line=OrderHint;
            if(rec&&!recalledThisPress)line="Return tools: "+Mathf.RoundToInt(100*recall/RecallSeconds)+"%";
            else if(Time.unscaledTime<noticeUntil)line=notice+"\n"+line;
            OutputStatus(line);
        }
        RaycastHit? Aim(Ray ray)
        {
            var count=Physics.RaycastNonAlloc(ray,rayBuffer,UseDistance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            RaycastHit? nearest=null;float distance=UseDistance+.01f;
            for(int i=0;i<count;i++)
            {
                var hit=rayBuffer[i];if(hit.collider==walker||hit.distance>=distance||(atTitle && !hit.collider.transform.IsChildOf(workMenu)))continue;
                var item=hit.collider.GetComponentInParent<SiteObject>();
                if(item&&(item==held||item==leftHeld))continue;
                nearest=hit;distance=hit.distance;
            }
            return nearest;
        }
        bool CanGrab(SiteObject o) => !CrewGuest && o && o!=peerRackItem && o!=peerSaw && o!=held && o!=leftHeld && (o.IsTool||(o.Stock!=StockKind.Concrete && o.Stock!=StockKind.GravelPatch && o.Stock!=StockKind.SurveyStake))
                        && (o.IsTool||(!placedNails.ContainsKey(o.Id) && CanLiftJoinedStock(o)));
        bool CanLiftJoinedStock(SiteObject start)
        {
            if(!joints.Any(j=>j.A==start.Id||j.B==start.Id))return true;
            var group=new List<SiteObject>{start};
            for(int i=0;i<group.Count;i++){
                var part=group[i];
                if(!part.Body || part.Body.isKinematic || part.Body.constraints!=RigidbodyConstraints.None ||
                   part==held || part==leftHeld || (part.Stock!=StockKind.Timber && part.Stock!=StockKind.Drywall && !IsSteelStock(part.Stock)) || TouchesUncured(part))return false;
                foreach(var joint in joints){
                    var other=joint.A==part.Id?joint.B:joint.B==part.Id?joint.A:null;
                    if(other==null)continue;
                    var next=pieces.Find(p=>p && p.Id==other);
                    if(!next)return false;
                    if(!group.Contains(next))group.Add(next);
                }
            }
            return true;
        }
        void TryGrab(RaycastHit? target,ref SiteObject slot)
        {
            if(!target.HasValue)return;
            var o=target.Value.collider.GetComponentInParent<SiteObject>();
            if(CanGrab(o))Take(o,ref slot);
        }
        void Take(SiteObject o,ref SiteObject slot)
        {
            if(slot)Release(ref slot);
            if(rightSheetGrip.Item==o)rightSheetGrip.Item=null;
            if(leftSheetGrip.Item==o)leftSheetGrip.Item=null;
            slot=o;
            if(!o.Body.isKinematic){o.Body.linearVelocity=default;o.Body.angularVelocity=default;}
            o.Body.isKinematic=true;
            o.Body.detectCollisions=false;
            if(o.IsTool&&o.Tool==ToolKind.Hammer)Step("Grab");
        }
        static void Release(ref SiteObject slot)
        {
            if(slot){slot.Body.detectCollisions=true;slot.Body.isKinematic=false;}
            slot=null;
        }
        sealed class SheetGrip
        {
            public SiteObject Item;
            public Vector3 LocalContact;
            public Quaternion RelativeRotation;
        }
        readonly SheetGrip rightSheetGrip=new(),leftSheetGrip=new();
        void UpdateGrip(SiteObject o,Transform aim,float distance)
        {
            var sheetGrip=aim==leftAnchor?leftSheetGrip:rightSheetGrip;
            if(!o){sheetGrip.Item=null;return;}
            var position=aim.position+aim.forward*distance-aim.up*.03f;
            var rotation=aim.rotation;
            if(hardwareXR && !o.IsTool && o.Stock==StockKind.SheetSteel){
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
                o.transform.SetPositionAndRotation(position-rotation*sheetGrip.LocalContact,rotation);
                return;
            }
            sheetGrip.Item=null;
            if(hardwareXR && o.IsTool && o.Tool==ToolKind.Shovel)position-=rotation*Vector3.up*.30f;
            if(!hardwareXR && o.IsTool){
                position+=aim.right*.15f-aim.up*.08f;
                if(o.Tool==ToolKind.HandSaw)rotation*=Quaternion.Euler(-12,55,-12);
                if(o.Tool==ToolKind.Pencil)rotation*=Quaternion.Euler(48,0,26);
            }
            if(hardwareXR && o.IsTool)KeepToolBodyOutsideStock(o,ref position,ref rotation);
            o.transform.SetPositionAndRotation(position,rotation);
        }
        void Recall()
        {
            foreach(var o in tools)
            {
                if(o==peerSaw)continue;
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
            if(hardwareXR && hit.collider.GetComponentInParent<MixerControl>())return; // XR uses the physical contacts, not the aim-and-trigger shortcut.
            if(!IsMainMenuOpen() && InspectionHandFree && InspectPouredFooting(hit.collider.GetComponentInParent<SiteObject>()))return;
            if(CrewGuest && !IsMainMenuOpen()){
                if(hit.collider.GetComponent<RackPickup>()){Tell("Only the host can take stock directly from this rack.");return;}
                var machine=b ? b.GetComponentInParent<MixerControl>() : null;
                if(machine){
                    if(machine.ActionKey=="roll")b.Run?.Invoke();else RequestMixerAction(machine.ActionKey,hit.point);
                    Feedback(.23f);
                }
                else RequestCrewBuild(hit);
                return;
            }
            if(b){b.Run?.Invoke();Feedback(.23f);return;}
            var target=hit.collider.GetComponentInParent<SiteObject>();
            if(!hardwareXR && !held && target && target.Stock==StockKind.SurveyStake){UseDesktopSurveyStake(target);return;}
            if(!held||!held.IsTool)return;
            if(!hardwareXR && held.Tool==ToolKind.Shovel&&hit.collider.GetComponent<TerrainCollider>())
            {
                UseDesktopShovel(hit.point);
                return;
            }
            if(held.Tool==ToolKind.ConcreteBucket&&hit.collider.GetComponent<TerrainCollider>())
            {
                Tell("Load cement, aggregate and water at the mixer, then tip the drum over the excavation.");return;
            }
            if(!target||target.IsTool)return;
            switch(held.Tool)
            {
                case ToolKind.Pencil:
                    if(!hardwareXR && MarkAt(hit))Feedback(.14f); break;
                case ToolKind.HandSaw:
                    break; // A cut requires blade contact and repeated physical strokes.
                case ToolKind.Hammer:
                case ToolKind.NailGun:
                    break; // Timber nails require a seated nail and physical hammer strikes.
                case ToolKind.Drill:
                    if(hardwareXR && (!held.WorkingTip || (held.WorkingTip.position-hit.point).sqrMagnitude>.055f*.055f))break;
                    if(target.Stock==StockKind.Concrete){if(AnchorFooting(target,hit.point))Feedback(.44f);break;}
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
                StopMixerTransport();EndMixerTiltGrip(false);EndMixerTiltGrip(true);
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
