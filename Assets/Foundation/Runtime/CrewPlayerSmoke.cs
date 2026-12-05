#if FOUNDATION_CREW_TEST
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        string crewTestSide,crewTestRoom;
        void InitializeCrewTest()
        {
            var args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-foundationCrewTest");
            if(i<0 || i+2>=args.Length)return;
            crewTestSide=args[i+1];crewTestRoom=args[i+2];
            saveDirectory=Path.Combine(crewTestRoom,crewTestSide);
            Directory.CreateDirectory(saveDirectory);workshopSlot=0;
            Application.runInBackground=true;StartCoroutine(RunCrewTest());
        }
        IEnumerator RunCrewTest()
        {
            yield return null;
            var routine=crewTestSide=="twohand"?TwoHandCarrySmoke():crewTestSide=="workshoppolish"?WorkshopPolishSmoke():crewTestSide=="relayv2host"?RelayV2HostSmoke():crewTestSide=="relayv2guest"?RelayV2GuestSmoke():crewTestSide=="combined"?CombinedUpdateSmoke():crewTestSide=="bucket"?BucketSupplySmoke():crewTestSide=="cement"?CementSupplySmoke():crewTestSide=="sawauthority"?SawAuthoritySmoke():crewTestSide=="drywall"?DrywallSmoke():crewTestSide=="rackhost"?RackHostSmoke():crewTestSide=="rackguest"?RackGuestSmoke():crewTestSide=="relayhost"?RelayHostSmoke():crewTestSide=="relayguest"?RelayGuestSmoke():crewTestSide=="stationarytitle"?StationaryTitleSmoke():crewTestSide=="title"?TitleSmoke():crewTestSide=="handle"?MixerHandleSmoke():crewTestSide=="concrete"?ConcretePlayerSmoke():crewTestSide=="hands"?HandPlayerSmoke():crewTestSide=="visual"?CaptureFrontEnd():crewTestSide=="profile"?ProfileInspections():crewTestSide=="host"?HostSmoke():GuestSmoke();
            while(true){
                object wait;
                try{
                    if(!routine.MoveNext())break;
                    wait=routine.Current;
                }catch(Exception e){Debug.LogException(e);Application.Quit(1);yield break;}
                yield return wait;
            }
            Debug.Log("[Foundation] "+crewTestSide+(crewTestSide=="bucket"||crewTestSide=="cement"||crewTestSide=="sawauthority"||crewTestSide=="drywall"||crewTestSide=="title"||crewTestSide=="stationarytitle"||crewTestSide=="profile"||crewTestSide=="visual"||crewTestSide=="concrete"||crewTestSide=="hands"||crewTestSide=="handle"?" player checks passed.":" multiplayer game-player checks passed."));
            Application.Quit(0);
        }
        void AssertActivePanelLaser(string name)
        {
            Require(menuAimSurface!=null,"No visible panel for "+name);
            var surface=menuAimSurface;var within=surface.TransformPoint(surface.rect.center);
            var ray=new Ray(within-surface.forward*.5f,surface.forward);
            Require(TryAimAtUiPanel(ray,null,out var point) && (point-within).sqrMagnitude<.000001f,"Laser did not terminate on "+name);
            var outside=surface.TransformPoint(surface.rect.center+Vector2.right*(surface.rect.width+20f));
            Require(!TryAimAtUiPanel(new Ray(outside-surface.forward*.5f,surface.forward),null,out _),"Laser stopped outside the visible "+name+" panel");
        }
        void CheckToolQuotas()
        {
            var kind=PaletteToolKinds.First(k=>PaletteToolAt(k,0)!=null);
            var quotaOrigin=new Vector3(-6,.8f,-4);
            Require(PlacePaletteTool(kind,false,quotaOrigin) && PlacePaletteTool(kind,false,quotaOrigin+Vector3.right) && !PlacePaletteTool(kind,false,quotaOrigin),"Host two-tool quota");
            Require(PlacePaletteTool(kind,true,quotaOrigin+Vector3.forward) && PlacePaletteTool(kind,true,quotaOrigin+Vector3.one) && !PlacePaletteTool(kind,true,quotaOrigin),"Independent guest two-tool quota");
            var toolSave=CaptureWorkshop();ValidateWorkshop(toolSave);RestoreWorkshop(toolSave);
            Require(tools.Count(t=>t.Tool==kind && t.gameObject.activeSelf)==4 && tools.Where(t=>t.Tool==kind).Select(t=>t.Id).Distinct().Count()==4,"Four distinct host/guest tools did not round-trip");
            foreach(var t in tools.Where(t=>t.Tool==kind))t.gameObject.SetActive(false);
        }
        IEnumerator WorkshopPolishSmoke()
        {
            yield return null;
            Require(atTitle && IsMainMenuOpen(),"Title did not open");
            AssertActivePanelLaser("title");
            menuTab=4;DrawMenuPage();AssertActivePanelLaser("height calibration");
            menuTab=0;DrawMenuPage();Press("NEW WORLD");
            ToggleMenuUI();AssertActivePanelLaser("pause");
            Press("SAVE WORLD");AssertActivePanelLaser("save picker");
            CloseMenuUI();OpenSpawnPalette();AssertActivePanelLaser("spawn menu");CloseSpawnPalette();
            CheckToolQuotas();
            var size=new Vector3(1.2f,.10f,.20f);
            var beam=Spawn(StockKind.Timber,size,new Vector3(10,1,8),Quaternion.identity);beam.Body.isKinematic=true;
            Physics.SyncTransforms();
            var above=beam.transform.position+Vector3.up;
            Require(Physics.Raycast(above,Vector3.down,out var hit,2f) && hit.collider.GetComponentInParent<SiteObject>()==beam,"Could not aim at the top of the existing beam");
            Require(CheckSpawnClearance(hit,size,above,UseDistance,null,out var position),"Single beam on an existing beam was rejected");
            Require(CheckSpawnClearance(hit,PaletteStackBox(size,3),above,UseDistance,null,out var multiple) && (PaletteStackBase(multiple,size,3)-position).sqrMagnitude<.000001f,"Quantity changed the first beam position");
            Debug.Log("[Foundation] Menu surface, stacked placement, and tool allotment checks passed.");
        }
        IEnumerator CombinedUpdateSmoke()
        {
            yield return null;
            Require(atTitle && IsMainMenuOpen(),"Title did not open");
            AssertActivePanelLaser("title");
            menuTab=4;DrawMenuPage();AssertActivePanelLaser("height calibration");menuTab=0;DrawMenuPage();
            var newPath=SlotPath(9);var oldPath=SlotPath(0);
            File.WriteAllText(oldPath,"{\"Schema\":1,\"Pieces\":[],\"Joints\":[],\"Excavations\":[]}");
            var legacy=File.ReadAllText(oldPath);
            Press("NEW WORLD");
            Require(!atTitle && !IsMainMenuOpen() && autosaveSlot<0 && !File.Exists(newPath) && File.ReadAllText(oldPath)==legacy,"New World did not stay unsaved");
            ToggleMenuUI();AssertActivePanelLaser("pause");Press("SAVE WORLD");AssertActivePanelLaser("save picker");Press("SLOT 10");Press("TYPE T");Press("CASE");Press("TYPE e");Press("TYPE n");Press("CONFIRM SAVE");
            Require(PeekWorldSlot(9)?.DisplayName=="Ten" && autosaveSlot<0,"Named save failed or enabled autosave");
            Press("AUTOSAVE");Press("CHOOSE AUTOSAVE SLOT");Press("SLOT 10");Press("CONFIRM SAVE");
            Require(menuTab==OverwritePage && autosaveSlot<0,"Overwrite confirmation was bypassed");
            Press("OVERWRITE SAVE");Require(autosaveSlot==9,"Autosave did not bind to slot 10");Press("RESUME");
            OpenSpawnPalette();
            Require(SpawnPaletteOpen,"Could not open spawn palette");
            var centre=menuPage.TransformPoint(menuPage.rect.center);
            var aimAtMenu=new Ray(centre+menuPage.forward*.5f,-menuPage.forward);
            Require(TryAimAtSpawnPanel(aimAtMenu,null,out var aimHit) && (aimHit-centre).sqrMagnitude<.000001f,"Laser endpoint did not stop on the spawn panel");
            var outside=menuPage.TransformPoint(menuPage.rect.center+Vector2.right*menuPage.rect.width);
            Require(!TryAimAtSpawnPanel(new Ray(outside+menuPage.forward*.5f,-menuPage.forward),null,out _),"Laser hit outside the spawn panel");
            CloseSpawnPalette();
            CheckToolQuotas();
            var board=Spawn(StockKind.Timber,new Vector3(.12f,.35f,.25f),new Vector3(-5,1,-4),Quaternion.identity);
            var size=new Vector3(.014f,.065f,.014f);
            var angle=new Vector3(.8f,.6f,0);
            var nail=Spawn(StockKind.Nail,size,board.transform.position+Vector3.right*.060f+angle*.0325f,Quaternion.FromToRotation(Vector3.up,angle));
            string nailId=nail.Id;Take(nail,ref held);
            Require(TrySeatHeldNail(ref held) && Vector3.Dot(FastenerAxis(placedNails[nailId]),angle)>.999f,"Unmarked angled nail did not keep its angle");
            var seat=placedNails[nailId];
            var fixture=new GameObject("Test hammer");
            var box=fixture.AddComponent<BoxCollider>();box.size=new Vector3(.09f,.22f,.08f);
            var hammer=fixture.AddComponent<SiteObject>();hammer.IsTool=true;hammer.Tool=ToolKind.Hammer;
            var offset=StrikePoint(hammer,box);
            for(int i=0;i<3;i++){
                nextHammerStrike=0;SiteObject striker=null;var last=Vector3.zero;var head=FastenerHead(seat);
                hammer.transform.position=head+angle*.08f-offset;CheckNailStrike(hammer,ref striker,ref last);
                hammer.transform.position=head+angle*.02f-offset;CheckNailStrike(hammer,ref striker,ref last);
            }
            Destroy(fixture);
            Require(seat.Strikes==3 && seat.ExplicitBacking && !seat.Backing && joints.Count==0,"Single board nail did not drive independently");
            var face=Spawn(StockKind.Timber,new Vector3(.023f,.4f,.2f),new Vector3(-7,1,-4),Quaternion.identity);
            var support=Spawn(StockKind.Timber,new Vector3(.13f,.08f,.25f),new Vector3(-7.0765f,1,-4),Quaternion.identity);
            var screw=Spawn(StockKind.Screw,size,face.transform.position+Vector3.right*(.0115f+.0325f),Quaternion.FromToRotation(Vector3.up,Vector3.right));
            string screwId=screw.Id;Take(screw,ref held);Physics.SyncTransforms();
            Require(TrySeatHeldNail(ref held),"Sideways screw did not seat");
            var screwSeat=placedNails[screwId];
            for(int i=0;i<4;i++){
                var found=FindScrewContact(FastenerHead(screwSeat)+Vector3.right*.003f,Vector3.left,out var backing);
                Require(found==screwSeat && backing==support,"Horizontal screw backing did not resolve");
                ApplyScrewProgress(found,backing,.25f);
            }
            Require(joints.Count==1 && screwSeat.Backing==support,"Sideways screw did not join perpendicular pieces");
            // Validate every retail nail option plus both panel materials.
            for(int i=0;i<3;i++)
                Require(ResolveSpawnSelection(5,i,out var kind,out var nailSize) && kind==StockKind.Nail &&
                    ValidLooseFastenerSize(kind,nailSize) && nailSize.y>=.065f,"Nail size is not spawnable and saveable");
            Require(!ValidLooseFastenerSize(StockKind.Screw,NailStockSize(2)),"Nail sizes leaked into screw stock");
            foreach(var panelKind in new[]{StockKind.Drywall,StockKind.Plywood}){
                var panel=Spawn(panelKind,new Vector3(1.2f,.018f,.60f),new Vector3(panelKind==StockKind.Drywall?-8:-10,1,-5),Quaternion.identity);
                for(int i=0;i<2;i++){
                    var panelStock=i==0?StockKind.Nail:StockKind.Screw;
                    var panelSize=NailStockSize(i==0?2:0);
                    var point=panel.transform.position+new Vector3(i*.18f,(panel.Extents.y+panelSize.y)*.5f,0);
                    var fastener=Spawn(panelStock,panelSize,point,Quaternion.identity);
                    Take(fastener,ref held);
                    Require(TrySeatHeldNail(ref held) && placedNails[fastener.Id].Board==panel,"Panel rejected "+panelStock);
                    if(i==1)ApplyScrewProgress(placedNails[fastener.Id],null,1f);
                }
            }
            nextWorldAutosave=0;TickWorldAutosave();
            Require(PeekWorldSlot(9)?.Pieces.Any(x=>x.Id==board.Id)==true && File.ReadAllText(oldPath)==legacy,"Autosave wrote the wrong slot");
            ToggleMenuUI();Press("AUTOSAVE");Press("AUTOSAVE OFF");Require(autosaveSlot<0,"Autosave did not turn off");
            GoToPausePage();var saved=File.ReadAllText(newPath);Press("MAIN MENU");Press("LEAVE WORLD");
            Require(File.ReadAllText(newPath)==saved && atTitle,"Returning to title wrote the world");
            Press("NEW WORLD");Require(pieces.Count==0 && autosaveSlot<0 && File.ReadAllText(newPath)==saved,"New World carried over pieces or changed a save");
            ToggleMenuUI();Press("MAIN MENU");Press("LEAVE WORLD");Press("LOAD WORLD");Press("SLOT 10");
            Require(!atTitle && placedNails[nailId].Strikes==3 && Vector3.Dot(FastenerAxis(placedNails[nailId]),angle)>.999f && joints.Count==1 && placedNails[screwId].Backing,"Fasteners did not survive a reload");
            Require(placedNails.Values.Count(n=>n.Board.Stock==StockKind.Drywall || n.Board.Stock==StockKind.Plywood)==4 &&
                placedNails.Values.Count(n=>n.Nail.Stock==StockKind.Nail && n.Nail.Extents.y>.13f)==2,"Panel fasteners or long nail sizes were lost from the save");
            ResetWorkshop();
            VerifyAngleBracketWorkshop();
            ResetWorkshop();
            Debug.Log("[Foundation] Combined save, laser, fastener and bracket player checks passed.");
        }

        
        IEnumerator TitleSmoke()
        {
            yield return null; yield return new WaitForEndOfFrame();
            Require(atTitle && IsMainMenuOpen(),"Title did not open");
            Require(view.cullingMask==((1<<31)|(1<<30)) && view.clearFlags==CameraClearFlags.SolidColor,"Title camera not isolated to UI and title pointers");
            CaptureView("Opening");
            Physics.SyncTransforms();
            foreach(var label in new[]{"NEW WORLD","LOAD WORLD","ONLINE","OPTIONS","EXIT"}){
                var target=workMenu.GetComponentsInChildren<SiteAction>().Single(x=>x.Caption==label);
                var collider=target.GetComponent<BoxCollider>();
                var hit=Aim(new Ray(eyes.position,(collider.bounds.center-eyes.position).normalized));
                Require(hit.HasValue && hit.Value.collider==collider,"Opening action cannot be reached by pointer: "+label);
            }
            // Pre-change save schema remains selectable, and choosing it for New cannot overwrite it.
            string legacy=SlotPath(1);
            Directory.CreateDirectory(Path.GetDirectoryName(legacy));
            string oldJson="{\"Schema\":1,\"Pieces\":[],\"Joints\":[],\"Excavations\":[]}";
            File.WriteAllText(legacy,oldJson);
            string recovery=SlotPath(2);File.WriteAllText(recovery+".bak",oldJson);
            Press("NEW WORLD");
            Require(!atTitle && !IsMainMenuOpen() && autosaveSlot<0,"New free world failed or entered automatic save");
            Require(File.ReadAllText(legacy)==oldJson,"New world overwrote legacy save");
            Require(!File.Exists(recovery) && File.ReadAllText(recovery+".bak")==oldJson,"New world overwrote a backup-only slot");
            Require(!titleSceneShowing && view.cullingMask==worldCameraMask,"World camera did not restore after title");
            Require(!orderAccepted && !showOrderInField,"World started with an objective");
            // Simulate tracked leaning into a wall and intentional locomotion separately.
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Test movement obstruction";
            wall.transform.position=new Vector3(-5,1.0f,-2.3f);wall.transform.localScale=new Vector3(1.5f,2f,.3f);
            var oldEye=eyes.localPosition;var oldRotation=eyes.localRotation;bool oldHardware=hardwareXR;
            hardwareXR=true;eyes.localRotation=Quaternion.identity;TeleportTo(new Vector3(-5,.08f,-3.0f));Physics.SyncTransforms();
            StepWalking(Vector2.zero,1,.02f);var rigBeforeLean=walker.transform.position;
            eyes.localPosition=oldEye+Vector3.forward*.48f;Physics.SyncTransforms();
            StepWalking(Vector2.zero,1,.02f);Require((walker.transform.position-rigBeforeLean).sqrMagnitude<.000001f,"Room-scale lean pushed the camera rig");
            Require(TrackedBodyObstructed(walker.height,walker.center),"Test lean did not reach the wall");
            StepWalking(Vector2.up,1,.02f);Require((walker.transform.position-rigBeforeLean).sqrMagnitude<.000001f,"Stick moved through an overlapping obstacle");
            Require(!LandingClear(new Vector3(-5,.10f,-2.3f)),"Teleport destination inside wall was accepted");
            eyes.localPosition=oldEye;TeleportTo(new Vector3(-5,.08f,-3));Physics.SyncTransforms();
            for(int step=0;step<90;step++)StepWalking(Vector2.up,1,.02f);
            Require(eyes.position.z< -2.45f,"Stick movement crossed the wall");
            hardwareXR=oldHardware;eyes.localPosition=oldEye;eyes.localRotation=oldRotation;Destroy(wall);Physics.SyncTransforms();
            Debug.Log("[Foundation] Room-scale lean preserved camera; stick and teleport rejected wall crossing.");
            Physics.SyncTransforms();
            // Along the aisle outside the cart, a player's collision capsule must have room
            // to approach the shovel without entering the cart or the tool collider.
            for(int step=0;step<=8;step++){
                var approach=new Vector3(-2.55f,.12f,.62f+step*.10f);
                Require(LandingClear(approach),"Shovel aisle approach obstructed at step "+step);
            }
            // Check a player-sized unobstructed approach in front of both pegboard tools.
            foreach(float x in new[]{-1.17f,-.20f})
                for(int step=0;step<=6;step++){
                    var approach=new Vector3(x,.12f,5.30f+step*.10f);
                    Require(LandingClear(approach),"Pegboard approach obstructed at "+x+" step "+step);
                }
            foreach(var kind in new[]{ToolKind.Hammer,ToolKind.HandSaw,ToolKind.Shovel}){
                var tool=tools.Single(t=>t.Tool==kind);var collider=tool.GetComponent<Collider>();
                Require(collider && tool.GetComponentsInChildren<MeshFilter>().Length>0,"Licensed tool mesh or collider missing: "+kind);
                foreach(float eyeHeight in new[]{1.28f,1.68f}){
                    var origin=kind==ToolKind.Shovel?new Vector3(-2.55f,eyeHeight,1.42f):new Vector3(tool.transform.position.x,eyeHeight,5.90f);
                    // The upper shaft is reachable without requiring the hand to reach the blade centre.
                    var to=(kind==ToolKind.Shovel?collider.ClosestPoint(origin):collider.bounds.center)-origin;
                    Require(to.magnitude<.75f,"Tool outside simulated reach: "+kind+" "+eyeHeight);
                    var hit=Aim(new Ray(origin,to.normalized));
                    Require(hit.HasValue && hit.Value.collider.GetComponentInParent<SiteObject>()==tool,"Tool obstructed from simulated reach: "+kind+" "+eyeHeight);
                }
                var handProbe=new GameObject("Test grab hand").transform;
                handProbe.position=collider.bounds.center+Vector3.back*.70f;
                Require(collider.Raycast(new Ray(handProbe.position,Vector3.forward),out var farHit,1f),"Tool ray fixture missed "+kind);
                bool previousHardware=hardwareXR;hardwareXR=true;
                TryNearGrab(handProbe,farHit,ref held);Require(!held,"Distant right hand grabbed a ray target "+kind);
                TryNearGrab(handProbe,farHit,ref leftHeld);Require(!leftHeld,"Distant left hand grabbed a ray target "+kind);
                handProbe.position=collider.bounds.center;
                TryNearGrab(handProbe,null,ref held);Require(held==tool,"Near right hand could not grasp "+kind);Release(ref held);
                TryNearGrab(handProbe,null,ref leftHeld);Require(leftHeld==tool,"Near left hand could not grasp "+kind);Release(ref leftHeld);
                hardwareXR=false;handProbe.position=collider.bounds.center+Vector3.back*.70f;
                TryNearGrab(handProbe,farHit,ref held);Require(held==tool,"Desktop ray grab no longer works "+kind);Release(ref held);
                hardwareXR=previousHardware;Destroy(handProbe.gameObject);Recall();Physics.SyncTransforms();
            }
            Debug.Log("[Foundation] Standing and seated tool sightlines and simulated near-grabs passed.");
            Require(!FindObjectsByType<RackPickup>(FindObjectsSortMode.None).Any(),"Old shelf pickup remains");
            CloseMenuUI();int beforePlacement=pieces.Count;
            OpenSpawnPalette();Require(SpawnPaletteOpen,"Dedicated spawn palette did not open");
            Press("CATEGORY 2");Press("MATERIAL 2");Require(spawnSelected && spawnGhost && pieces.Count==beforePlacement,"Selecting a material mutated the world");
            CloseSpawnPalette();Require(!SpawnPaletteOpen && pieces.Count==beforePlacement,"Cancel created material");
            ownSite=new WorldData();OpenSpawnPalette();Require(!SpawnPaletteOpen && pieces.Count==beforePlacement,"Guest opened unvalidated placement");ownSite=null;
            OpenSpawnPalette();Press("CATEGORY 2");Press("MATERIAL 2");
            var platform=GameObject.CreatePrimitive(PrimitiveType.Cube);platform.name="Placement fixture surface";platform.transform.localScale=new Vector3(.6f,.1f,.6f);
            RaycastHit placementHit=default;bool foundPlacement=false;
            foreach(float angle in new[]{0f,45f,-45f,90f,-90f,135f,-135f,180f}){
                var direction=Quaternion.Euler(0,angle,0)*Facing(eyes.rotation);
                platform.transform.position=eyes.position+direction*1.5f+Vector3.down*.75f;Physics.SyncTransforms();
                if(Physics.Raycast(new Ray(platform.transform.position+Vector3.up*.5f,Vector3.down),out placementHit,1f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                   placementHit.collider.gameObject==platform && SpawnPlacement(placementHit,out _)){foundPlacement=true;break;}
            }
            Require(foundPlacement,"No clear fixture surface for spawn test");
            UpdateSpawnGhost(placementHit);Require(spawnGhostValid && pieces.Count==beforePlacement,"Preview did not validate without spawning");
            var expected=spawnGhostPosition;
            var obstruction=GameObject.CreatePrimitive(PrimitiveType.Cube);obstruction.transform.position=expected;obstruction.transform.localScale=new Vector3(.12f,.12f,.12f);Physics.SyncTransforms();
            UpdateSpawnGhost(placementHit);Require(!spawnGhostValid,"Occupied placement accepted");CommitSpawnGhost(placementHit);Require(pieces.Count==beforePlacement,"Occupied placement mutated the world");
            obstruction.GetComponent<Collider>().enabled=false;Destroy(obstruction);Physics.SyncTransforms();
            UpdateSpawnGhost(placementHit);Require(spawnGhostValid,"Cleared placement stayed invalid");CommitSpawnGhost(placementHit);
            Require(SpawnPaletteOpen && spawnSelected && pieces.Count==beforePlacement+1 && Vector3.Distance(pieces.Last().transform.position,expected)<.001f,"Committed item differed from preview");
            CloseSpawnPalette();platform.GetComponent<Collider>().enabled=false;Destroy(platform);
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && pieces.Count==beforePlacement+1,"Placed material failed save/reload");
            ResetWorkshop();Physics.SyncTransforms();
            var marked=Spawn(StockKind.Timber,new Vector3(1,.10f,.20f),new Vector3(-5,1,-4),Quaternion.identity);
            AddMark(marked,new Vector3(0,.0518f,0));
            var nail=Spawn(StockKind.Nail,new Vector3(.014f,.065f,.014f),marked.transform.TransformPoint(new Vector3(0,.0843f,0)),Quaternion.identity);
            string nailId=nail.Id,boardId=marked.Id;Take(nail,ref held);
            nail.transform.position+=Vector3.right*.4f;Require(!TrySeatHeldNail(ref held) && held==nail,"Distant nail snapped to a mark");
            nail.transform.position=marked.transform.TransformPoint(new Vector3(0,.0843f,0));
            Require(TrySeatHeldNail(ref held) && !held && placedNails.ContainsKey(nailId),"Nail did not seat on marked timber");
            var seated=placedNails[nailId];var hammerTool=tools.Single(t=>t.Tool==ToolKind.Hammer);hammerTool.gameObject.SetActive(true);Take(hammerTool,ref held);
            var hammerBox=hammerTool.GetComponent<BoxCollider>();var hammerOffset=hammerTool.transform.Find("FoundationHammerFace")?.localPosition ?? (hammerBox.center+Vector3.up*(hammerBox.size.y*.43f));
            void HammerHead(Vector3 point){hammerTool.transform.SetPositionAndRotation(point-hammerOffset,Quaternion.identity);}
            void HammerStrike(){var axis=seated.Board.transform.TransformDirection(seated.LocalNormal).normalized;var head=seated.Nail.transform.position+axis*(seated.Nail.Extents.y*.5f);hammerHeadKnown=false;nextHammerStrike=0;HammerHead(head+axis*.09f);UpdatePhysicalNails(held,null);HammerHead(head+axis*.02f);UpdatePhysicalNails(held,null);}
            var headPos=seated.Nail.transform.position+Vector3.up*(seated.Nail.Extents.y*.5f);HammerHead(headPos+Vector3.right);hammerHeadKnown=false;UpdatePhysicalNails(held,null);UpdatePhysicalNails(held,null);
            Require(seated.Strikes==0 && joints.Count==0,"Missed or stationary hammer drove nail");
            HammerStrike();Require(seated.Strikes==0 && joints.Count==0,"Unsupported board accepted a fastener");
            var backing=Spawn(StockKind.Timber,new Vector3(1,.10f,.20f),new Vector3(-5,.90f,-4),Quaternion.identity);Physics.SyncTransforms();
            ownSite=new WorldData();HammerStrike();ownSite=null;Require(seated.Strikes==0 && joints.Count==0,"Guest drove a host nail");
            HammerStrike();Require(seated.Strikes==1 && joints.Count==0,"First strike created a phantom joint");
            Release(ref held);Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false),"Partial nail save/load failed");
            Require(placedNails.TryGetValue(nailId,out seated) && seated.Board.Id==boardId && seated.Strikes==1,"Partial nail identity or depth was not restored");
            hammerTool=tools.Single(t=>t.Tool==ToolKind.Hammer);Take(hammerTool,ref held);hammerBox=hammerTool.GetComponent<BoxCollider>();hammerOffset=hammerTool.transform.Find("FoundationHammerFace")?.localPosition ?? (hammerBox.center+Vector3.up*(hammerBox.size.y*.43f));
            HammerStrike();Require(seated.Strikes==2 && joints.Count==0,"Second strike created a premature joint");
            HammerStrike();Require(seated.Strikes==3 && joints.Count==1,"Physical hammer strikes failed to fasten touching boards");
            Release(ref held);Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && placedNails[nailId].Strikes==3 && joints.Count==1,"Completed nail did not survive save/load");
            var looseA=pieces.Single(p=>p.Id==boardId);
            var pair=joints.Single();
            var looseB=pieces.Single(p=>p.Id==(pair.A==boardId?pair.B:pair.A));
            Require(CanGrab(looseA) && CanGrab(looseB),"Loose joined timber was not grabbable from either side");
            var beforeConstraints=looseB.Body.constraints;
            looseB.Body.constraints=RigidbodyConstraints.FreezeAll;
            Require(!CanGrab(looseA),"Anchored joined timber was grabbable");
            looseB.Body.constraints=beforeConstraints;
            Take(looseA,ref held);
            Require(held==looseA && !CanGrab(looseB) && joints.Count==1,"Both hands could fight over one joint, or the fastener disconnected");
            Release(ref held);
            var clawHammer=tools.Single(t=>t.Tool==ToolKind.Hammer);
            var realClaw=clawHammer.transform.Find("FoundationHammerClaw");
            Require(realClaw,"Imported claw hammer has no claw contact point");
            var nailToPull=placedNails[nailId];var pullHead=FastenerHead(nailToPull);
            var clawRotation=Quaternion.Euler(90,0,0);
            void PoseClaw(float lift)=>clawHammer.transform.SetPositionAndRotation(
                pullHead+Vector3.up*lift-clawRotation*realClaw.localPosition,clawRotation);
            clawTool=null;
            PoseClaw(.025f);UpdateClaw(clawHammer);
            PoseClaw(.006f);UpdateClaw(clawHammer);
            Require(clawNail==nailToPull,"Claw did not hook the driven nail");
            PoseClaw(.046f);UpdateClaw(clawHammer);
            Require(!placedNails.ContainsKey(nailId) && joints.Count==0 && !nailToPull.Nail.Body.isKinematic,
                "Pulling the claw did not free the nail and separate the boards");
            ResetWorkshop();Physics.SyncTransforms();
            var spade=tools.Single(t=>t.Tool==ToolKind.Shovel);spade.gameObject.SetActive(true);Take(spade,ref held);
            var spadeBox=spade.GetComponent<BoxCollider>();var spadeEdge=spadeBox.center-Vector3.up*(spadeBox.size.y*.48f);
            var digPoint=new Vector3(-7,0,-4);
            float originalSoil=SoilElevation(digPoint);
            var targetSoil=digPoint;
            void TestSpade(float gap,Quaternion pose){
                var surface=targetSoil;surface.y=SoilElevation(targetSoil);
                spade.transform.SetPositionAndRotation(surface+Vector3.up*gap-pose*spadeEdge,pose);
                Physics.SyncTransforms();UpdateShovelStroke(spade);
            }
            TestSpade(.01f,Quaternion.identity);TestSpade(.01f,Quaternion.identity);
            Require(digs.Count==0,"Stationary shovel dug soil");
            TestSpade(.30f,Quaternion.identity);TestSpade(.18f,Quaternion.identity);TestSpade(.015f,Quaternion.identity);
            Require(digs.Count==1 && SoilElevation(digPoint)<originalSoil && shovelLoad>0 &&
                   shovelSoilVisual && shovelSoilVisual.activeSelf,"A planted shovel stroke did not carry visible soil");
            TestSpade(.015f,Quaternion.identity);Require(digs.Count==1,"Held blade repeatedly dug without being lifted");
            Release(ref held);
            float recordedSoil=SoilElevation(digPoint);
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && digs.Count==1 &&
                   Mathf.Abs(SoilElevation(digPoint)-recordedSoil)<.002f && shovelLoad>0 &&
                   shovelSoilVisual && shovelSoilVisual.activeSelf,"The cut or the carried soil did not survive save/restore");
            spade=tools.Single(t=>t.Tool==ToolKind.Shovel);Take(spade,ref held);nextBladeDig=0;
            var dumpPoint=new Vector3(-10,0,-4);
            targetSoil=dumpPoint;float originalDump=SoilElevation(dumpPoint);
            TestSpade(.31f,Quaternion.Euler(-90,0,0));TestSpade(.31f,Quaternion.Euler(90,0,0));
            Require(soilDeposits.Count==1 && !shovelSoilVisual.activeSelf && shovelLoad==0 &&
                   SoilElevation(dumpPoint)>originalDump+.03f,"Rolling the loaded shovel did not create a dirt pile");
            nextBladeDig=0;
            TestSpade(.30f,Quaternion.identity);TestSpade(.18f,Quaternion.identity);TestSpade(.015f,Quaternion.identity);
            Require(digs.Count==2 && shovelLoad>0 && SoilElevation(dumpPoint)<originalDump+.025f,
                    "Dumped dirt could not be scooped back up");
            nextBladeDig=0;targetSoil=digPoint;
            TestSpade(.31f,Quaternion.Euler(-90,0,0));TestSpade(.31f,Quaternion.Euler(90,0,0));
            Require(soilDeposits.Count==2 && shovelLoad==0 && Mathf.Abs(SoilElevation(digPoint)-originalSoil)<.027f,
                    "Carried soil did not backfill the original hole");
            Release(ref held);float savedPile=SoilElevation(dumpPoint);
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && soilDeposits.Count==2 && digs.Count==2 &&
                    Mathf.Abs(SoilElevation(dumpPoint)-savedPile)<.002f &&
                    Mathf.Abs(SoilElevation(digPoint)-originalSoil)<.027f,"The ordered scoop, pile and backfill terrain did not persist");
            ResetWorkshop();Physics.SyncTransforms();
            var screwBoard=Spawn(StockKind.Timber,new Vector3(1,.055f,.20f),new Vector3(-5,1,-4),Quaternion.identity);
            var physicalPencil=tools.Single(t=>t.Tool==ToolKind.Pencil);
            Require(physicalPencil.HasPencilTip,"The imported pencil did not resolve a tapered mesh tip");
            var pencilRotation=Quaternion.FromToRotation(physicalPencil.PencilAxis,Vector3.down);
            var touchPoint=screwBoard.transform.TransformPoint(new Vector3(-.22f,.0275f,0));
            void PosePencil(float gap)=>physicalPencil.transform.SetPositionAndRotation(touchPoint+Vector3.up*gap-pencilRotation*physicalPencil.PencilTip,pencilRotation);
            physicalPencil.gameObject.SetActive(true);Take(physicalPencil,ref held);Physics.SyncTransforms();
            PosePencil(.08f);Require(!UpdatePhysicalPencil(held) && screwBoard.Marks.Count==0,"Distant pencil marked timber");
            PosePencil(.003f);Require(UpdatePhysicalPencil(held) && screwBoard.Marks.Count==1,"Pencil mesh tip contact did not mark timber");
            Release(ref held);ResetPencilStroke();
            var center=new Vector3(0,.0293f,0);
            var circle=Enumerable.Range(0,21).Select(i=>center+new Vector3(Mathf.Cos(i*Mathf.PI/10f)*.027f,0,Mathf.Sin(i*Mathf.PI/10f)*.027f)).ToArray();
            Require(!TryPencilCircle(circle.Take(15).ToArray(),Vector3.up,out _),"An open pencil arc created a snap target");
            Require(!TryPencilCircle(circle,Vector3.right,out _),"An off-face loop created a snap target");
            foreach(var p in circle){AddMark(screwBoard,p);TrackPencilStroke(screwBoard,p);}
            Require(screwBoard.FastenerTargets.Count==1 && Vector3.Distance(screwBoard.FastenerTargets[0],center)<.004f,"Closed circle did not resolve to one centre");
            materialKind=7;materialVariant=0;
            Require(SpawnSelection(out var screwKind,out var screwSize) && screwKind==StockKind.Screw,"Loose screw is missing from the palette");
            var screw=Spawn(screwKind,screwSize,screwBoard.transform.TransformPoint(center+Vector3.up*screwSize.y*.5f),Quaternion.identity);
            var screwId=screw.Id;Take(screw,ref held);
            Require(TrySeatHeldNail(ref held) && placedNails.TryGetValue(screwId,out _) &&
                    Vector3.Distance(placedNails[screwId].LocalPoint,center)<.004f,"Screw did not seat at the pencil circle centre");
            Require(CanGrab(screw),"Undriven pencil-circle screw could not be recovered");
            Take(screw,ref held);
            Require(held==screw && !placedNails.ContainsKey(screwId) && !TrySeatHeldNail(ref held),
                "A recovered screw immediately snapped back onto the pencil circle");
            var oldScrewPose=screw.transform.position;
            screw.transform.position+=Vector3.up*.18f;
            Require(!TrySeatHeldNail(ref held) && held==screw,"Loose screw did not leave its previous seat");
            screw.transform.position=oldScrewPose;
            Require(TrySeatHeldNail(ref held) && !held,"A recovered screw could not be seated again");
            var seatedScrew=placedNails[screwId];
            var driver=tools.Single(t=>t.Tool==ToolKind.Drill);driver.gameObject.SetActive(true);Take(driver,ref held);
            var driverBox=driver.GetComponent<BoxCollider>();var driverOffset=driver.WorkingTip?driver.WorkingTip.localPosition:driverBox.center+Vector3.forward*driverBox.size.z*.5f;
            void LineUpDriver(bool facing=true){
                var angle=Quaternion.LookRotation(facing?Vector3.down:Vector3.forward,facing?Vector3.forward:Vector3.up);
                driver.transform.SetPositionAndRotation(seatedScrew.Nail.transform.position+Vector3.up*(screwSize.y*.5f+.003f)-angle*driverOffset,angle);
            }
            LineUpDriver();
            var detentRotation=driver.transform.rotation;
            var detentPosition=driver.transform.position+Vector3.up*.02f;
            ApplyDrillSeatAssist(driver,ref detentPosition,ref detentRotation);
            Require((detentPosition+detentRotation*driverOffset-FastenerHead(seatedScrew)).sqrMagnitude<.005f*.005f,
                "Approaching drill did not seat on the screw head");
            var withdrawal=driver.transform.position+Vector3.up*.12f;
            var freePosition=withdrawal;
            ApplyDrillSeatAssist(driver,ref freePosition,ref detentRotation);
            Require(freePosition==withdrawal,"Pulling the drill away left it magnetically stuck");
            UpdatePhysicalScrews(driver,true,.05f);
            Require(seatedScrew.DriveProgress==0,"Screw drove without backing");
            Spawn(StockKind.Timber,new Vector3(1,.055f,.20f),new Vector3(-5,.945f,-4),Quaternion.identity);Physics.SyncTransforms();
            LineUpDriver(false);UpdatePhysicalScrews(driver,true,.05f);
            LineUpDriver();UpdatePhysicalScrews(driver,false,.05f);
            Require(seatedScrew.DriveProgress==0,"Misaligned or unpowered driver turned screw");
            UpdatePhysicalScrews(driver,true,.05f);
            Require(seatedScrew.DriveProgress>0 && joints.Count==0,"Initial contact did not drive only part of the screw");
            float savedDrive=seatedScrew.DriveProgress;Release(ref held);
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false),"Partial screw failed save and load");
            seatedScrew=placedNails[screwId];
            Require(Mathf.Abs(savedDrive-seatedScrew.DriveProgress)<.001f && joints.Count==0,"Partial screw depth was not restored");
            var manual=tools.Single(t=>t.Tool==ToolKind.Screwdriver);
            Require(manual.HasScrewdriverTip && !manual.gameObject.activeSelf,"Manual screwdriver did not fit as a dormant palette tool");
            manual.gameObject.SetActive(true);Take(manual,ref held);
            var initialManualRotation=Quaternion.FromToRotation(manual.ScrewdriverAxis,Vector3.down);
            void PositionManual(float spin,float lift=0){
                var rotation=Quaternion.AngleAxis(spin,Vector3.down)*initialManualRotation;
                var head=seatedScrew.Nail.transform.position+Vector3.up*(screwSize.y*.5f+.003f+lift);
                manual.transform.SetPositionAndRotation(head-rotation*manual.ScrewdriverTip,rotation);
            }
            Physics.SyncTransforms();
            PositionManual(0,.10f);UpdateManualScrewdriver(manual);PositionManual(-20,.10f);UpdateManualScrewdriver(manual);
            Require(Mathf.Abs(seatedScrew.DriveProgress-savedDrive)<.001f,"Distant manual screwdriver advanced the screw");
            PositionManual(0);UpdateManualScrewdriver(manual);UpdateManualScrewdriver(manual);
            Require(Mathf.Abs(seatedScrew.DriveProgress-savedDrive)<.001f,"Stationary manual screwdriver advanced the screw");
            PositionManual(-20);UpdateManualScrewdriver(manual);
            Require(seatedScrew.DriveProgress>savedDrive && joints.Count==0,"A real clockwise turn did not drive the screw incrementally");
            PositionManual(-10);UpdateManualScrewdriver(manual);
            Require(seatedScrew.DriveProgress>savedDrive && seatedScrew.DriveProgress<savedDrive+.020f,
                "A small reverse turn did not retract the screw slightly");
            Release(ref held);ResetManualScrewdriver();
            driver=tools.Single(t=>t.Tool==ToolKind.Drill);Take(driver,ref held);driverBox=driver.GetComponent<BoxCollider>();
            driverOffset=driver.WorkingTip?driver.WorkingTip.localPosition:driverBox.center+Vector3.forward*driverBox.size.z*.5f;
            Physics.SyncTransforms();
            for(int i=0;i<24;i++){LineUpDriver();UpdatePhysicalScrews(driver,true,.05f);}
            Require(joints.Count==1 && seatedScrew.DriveProgress==1,"Aligned drill failed to complete the screw joint");
            Release(ref held);Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && placedNails[screwId].DriveProgress==1 && joints.Count==1,"Completed screw failed save and load");
            ResetWorkshop();Physics.SyncTransforms();
            var nailerBoard=Spawn(StockKind.Timber,new Vector3(1,.055f,.20f),new Vector3(-5,1,-4),Quaternion.identity);
            var nailerPoint=new Vector3(.05f,.0293f,0);AddMark(nailerBoard,nailerPoint);
            var nailer=tools.Single(t=>t.Tool==ToolKind.NailGun);
            Require(nailer.PaletteManaged && !nailer.gameObject.activeSelf,"Nailer is not a dormant palette tool");
            nailer.gameObject.SetActive(true);Take(nailer,ref held);
            var nailerBox=nailer.GetComponent<BoxCollider>();
            var nailerNose=nailerBox.center+new Vector3(0,nailerBox.size.y*.40f,nailerBox.size.z*.5f);
            var nailerRotation=Quaternion.LookRotation(Vector3.down,Vector3.forward);
            var realMark=nailerBoard.transform.TransformPoint(nailerPoint);
            nailer.transform.SetPositionAndRotation(realMark+Vector3.up*.011f-nailerRotation*nailerNose,nailerRotation);
            Require(!TryApplyNailer(nailer),"Unsupported nailer contact produced a joint");
            Spawn(StockKind.Timber,new Vector3(1,.055f,.20f),new Vector3(-5,.945f,-4),Quaternion.identity);Physics.SyncTransforms();
            nailer.transform.position+=Vector3.right*.15f;
            Require(!TryApplyNailer(nailer),"Distant nailer contact produced a fastener");
            nailer.transform.position-=Vector3.right*.15f;
            Require(TryApplyNailer(nailer) && placedNails.Count==1 && joints.Count==1,"Marked supported contact did not place a nail");
            Require(!TryApplyNailer(nailer) && placedNails.Count==1 && joints.Count==1,"Repeated contact duplicated an existing fastener");
            Release(ref held);ResetWorkshop();Physics.SyncTransforms();
            var torch=tools.Single(t=>t.Tool==ToolKind.Welder);
            Require(!torch.gameObject.activeSelf && torch.PaletteManaged && torch.WorkingTip,"Welding torch import or contact marker missing");
            torch.gameObject.SetActive(true);Take(torch,ref held);
            var seam=new Vector3(-6,1,-4);
            var leftSteel=Spawn(StockKind.Steel,new Vector3(.50f,.06f,.06f),seam+Vector3.left*.25f,Quaternion.identity);
            materialKind=10;materialVariant=0;
            Require(SpawnSelection(out var panelStock,out var panelSize) && panelStock==StockKind.SheetSteel && panelSize.y<.01f,
                "Sheet metal was missing or used bar geometry");
            var rightSteel=Spawn(panelStock,panelSize,seam+Vector3.right*(panelSize.x*.5f)+Vector3.up*(.03f-panelSize.y*.5f),Quaternion.identity);
            void WeldTip(Vector3 point)=>torch.transform.position+=point-torch.WorkingTip.position;
            Require(WeldContactCanJoin(Vector3.zero,Vector3.right*.002f,Vector3.up*.02f,.041f) &&
                !WeldContactCanJoin(Vector3.zero,Vector3.right*.010f,Vector3.up*.02f,.041f) &&
                !WeldContactCanJoin(Vector3.zero,Vector3.right*.002f,Vector3.up*.30f,.041f),
                "Weld contact accepted non-touching or remote metal surfaces");
            WeldTip(seam+Vector3.left*.20f+Vector3.up*.031f);Physics.SyncTransforms();
            for(int w=0;w<20;w++)UpdatePhysicalWeld(torch,true,.05f);
            Require(joints.Count==0 && surfaceWeldBeads.Any(bead=>bead && bead.transform.parent==leftSteel.transform),
                "Single steel piece should receive a bead without creating a joint");
            UpdatePhysicalWeld(torch,false,.05f);
            WeldTip(seam+Vector3.up*.50f);Physics.SyncTransforms();
            for(int w=0;w<17;w++)UpdatePhysicalWeld(torch,true,.05f);
            Require(joints.Count==0,"Remote torch joined steel");
            WeldTip(seam+Vector3.up*.035f);Physics.SyncTransforms();
            for(int w=0;w<9;w++)UpdatePhysicalWeld(torch,true,.05f);
            Require(joints.Count==0,"Short contact joined steel prematurely");
            UpdatePhysicalWeld(torch,false,.05f);
            for(int w=0;w<8;w++)UpdatePhysicalWeld(torch,true,.05f);
            Require(joints.Count==0,"A break in power did not reset contact");
            for(int w=0;w<10;w++)UpdatePhysicalWeld(torch,true,.05f);
            Require(joints.Count==1 && joints.Any(j=>(j.A==leftSteel.Id && j.B==rightSteel.Id) || (j.A==rightSteel.Id && j.B==leftSteel.Id)),"Valid seam contact did not join both steel pieces");
            Release(ref held);Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && joints.Count==1 &&
                pieces.Any(p=>p.Stock==StockKind.SheetSteel && Vector3.Distance(p.Extents,panelSize)<.001f),
                "Sheet dimensions or joined seam did not survive save/reload");
            ResetWorkshop();Physics.SyncTransforms();
            var lineA=new Vector3(-7,0,-7);lineA.y=SoilElevation(lineA)+StakeSize.y*.5f-.033f;
            var lineB=lineA+Vector3.right*1.20f;lineB.y=SoilElevation(lineB)+StakeSize.y*.5f-.033f;
            var stakeA=Spawn(StockKind.SurveyStake,StakeSize,lineA,Quaternion.identity);
            var stakeB=Spawn(StockKind.SurveyStake,StakeSize,lineB,Quaternion.identity);
            var stakeAId=stakeA.Id;var stakeBId=stakeB.Id;
            Require(stakeA.Body.isKinematic && !CanGrab(stakeA),"Set stake could be picked up as loose stock");
            Require(!ToggleSurveyLine(stakeA,stakeA),"Survey line tied to its own stake");
            ownSite=new WorldData();Require(!ToggleSurveyLine(stakeA,stakeB),"Guest created a survey line");ownSite=null;
            Require(ToggleSurveyLine(stakeA,stakeB) && surveyLines.Count==1 && surveyLineViews.Count==1,"Valid survey line was not tied");
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && surveyLines.Count==1 &&
                SurveyPairKey(surveyLines[0].A,surveyLines[0].B)==SurveyPairKey(stakeAId,stakeBId),"Survey endpoints did not survive save/reload");
            stakeA=pieces.Single(p=>p.Id==stakeAId);stakeB=pieces.Single(p=>p.Id==stakeBId);
            Require(ToggleSurveyLine(stakeB,stakeA) && surveyLines.Count==0 && surveyLineViews.Count==0,"Reverse tie did not release existing string");
            ResetWorkshop();Physics.SyncTransforms();
            var board=Spawn(StockKind.Timber,new Vector3(1,.10f,.20f),new Vector3(-5,1,-4),Quaternion.identity);
            Physics.SyncTransforms();peerHead=board.transform.position+Vector3.up;
            var oldCutPoint=board.transform.position+Vector3.up*.05f;
            var oldCutHit=AimCrewSurface(peerHead,oldCutPoint-peerHead);
            Require(oldCutHit.HasValue && oldCutHit.Value.collider.GetComponentInParent<SiteObject>()==board,"Remote-cut denial fixture obstructed");
            Require(!CrewTools.Contains("Cut") && !ApplyCrewEdit(new Packet{tool="Cut",point=oldCutPoint}) && pieces.Count==1,"Remote click-to-cut bypass survived");
            bool originalXR=hardwareXR;hardwareXR=true;
            try{
                void CheckEndGrab(Transform hand,ref SiteObject slot,float sign){
                    Vector3 localPoint=new Vector3(sign*.44f,.05f,0);
                    hand.SetPositionAndRotation(board.transform.TransformPoint(localPoint+Vector3.up*.025f),Quaternion.Euler(12,24,0));
                    var first=board.transform.position;var firstRotation=board.transform.rotation;
                    Physics.SyncTransforms();
                    TryNearGrab(hand,null,ref slot);
                    Require(slot==board && slot.HasFreeGrabPoint && (slot.FreeGrabLocal-localPoint).sqrMagnitude<.000004f,
                        "Physical grasp did not keep the selected plank end");
                    UpdateGrip(slot,hand,.048f);
                    Require((board.transform.position-first).sqrMagnitude<.000001f && Quaternion.Angle(board.transform.rotation,firstRotation)<.05f,
                        "Board jumped to a generic grip on the first frame");
                    var pivot=hand.InverseTransformPoint(board.transform.TransformPoint(localPoint));
                    hand.SetPositionAndRotation(hand.position+new Vector3(.17f,.19f,.08f),hand.rotation*Quaternion.Euler(27,-14,31));
                    UpdateGrip(slot,hand,.048f);
                    Require((board.transform.TransformPoint(localPoint)-hand.TransformPoint(pivot)).sqrMagnitude<.000001f,
                        "Plank slid away from the held end while turning");
                    Release(ref slot);
                    Require(!board.HasFreeGrabPoint,"Released plank kept stale grip point");
                    board.transform.SetPositionAndRotation(first,firstRotation);
                    Physics.SyncTransforms();
                }
                CheckEndGrab(rightAnchor,ref held,1);
                CheckEndGrab(leftAnchor,ref leftHeld,-1);
            }finally{hardwareXR=originalXR;}
            var saw=tools.Single(t=>t.Tool==ToolKind.HandSaw);Take(saw,ref held);saw.transform.rotation=Quaternion.Euler(0,90,0);
            var sawBlade=saw.GetComponent<BoxCollider>();
            void PositionSaw(float z){saw.transform.position=board.transform.TransformPoint(Vector3.up*(board.Extents.y*.5f))-saw.transform.rotation*FittedSawGeometry(saw,sawBlade).EdgeMid+Vector3.forward*z;}
            PositionSaw(1);for(int i=0;i<8;i++)UpdatePhysicalSaw(saw);Require(pieces.Count==1,"Distant saw cut the board");
            PositionSaw(0);for(int i=0;i<8;i++)UpdatePhysicalSaw(saw);Require(pieces.Count==1,"Stationary saw cut the board");
            var boardCollider=board.GetComponentInChildren<Collider>();
            Require(boardCollider.Raycast(new Ray(board.transform.position+Vector3.up,Vector3.down),out var boardHit,2),"Board contact ray missed");
            Use(boardHit);Require(pieces.Count==1,"Trigger click cut without sawing");
            saw.transform.rotation=Quaternion.identity;
            for(int i=0;i<8;i++){PositionSaw((i%2==0?.08f:-.08f));UpdatePhysicalSaw(saw);}
            Require(pieces.Count==1,"Saw aligned lengthwise cut board");
            saw.transform.rotation=Quaternion.Euler(0,90,0);Take(board,ref leftHeld);
            for(int i=0;i<8;i++){PositionSaw((i%2==0?.08f:-.08f));UpdatePhysicalSaw(saw);}
            Require(pieces.Count==2 && pieces.All(x=>x.WasCut),"Sawing contact strokes failed to cut the board");
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && pieces.Count==2 && pieces.All(x=>x.WasCut),"Physical cut failed save/reload");
            ResetWorkshop();Physics.SyncTransforms();
            Require(!FindObjectsByType<SiteAction>(FindObjectsSortMode.None).Any(x=>x.Caption=="Cut at fence" || x.Caption=="Order timber" || x.Caption=="Order steel" || x.Caption=="Get brick" || x.Caption=="Return tools"),"Old action button remains");
            Debug.Log("[Foundation] Material preview, placement, guest denial, saw contact strokes and save/reload passed.");
            TeleportTo(new Vector3(-3.3f,.08f,1.1f));Physics.SyncTransforms();
            var hand=new GameObject("Test shutter hand").transform;
            hand.position=shutterPull.position+Vector3.right*.4f;
            Require(!TryShutterGrip(false,hand),"Distant hand grabbed shutter");
            hand.position=shutterPull.position;Require(TryShutterGrip(false,hand),"Could not grasp shutter pull");
            hand.position+=Vector3.down*.08f;UpdateShutterGrip(hand);Require(Mathf.Abs(shutterTravel-.1f)<.01f,"Shutter did not track small hand movement");
            hand.position+=Vector3.down*.32f;UpdateShutterGrip(hand);Require(Mathf.Abs(shutterTravel-.5f)<.01f,"Shutter did not follow hand to half height");
            Require(Mathf.Abs(shutterStrap.position.y-shutterStrap.localScale.y*.5f-shutterPull.position.y)<.001f,"Shutter strap detached from handle");EndShutterGrip(false);
            Require(portalDaylight && portalDaylight.enabled && Mathf.Abs(portalDaylight.intensity-PortalIntensity(.5f))<.02f,"Daylight did not follow partial shutter");
            SetGaragePracticalLights(false);
            Require(!lamps.Any(l=>l && l.enabled) && lampLens.GetColor("_EmissionColor")==Color.black && portalDaylight.enabled,"Wall switch incorrectly affected daylight");
            SetGaragePracticalLights(true);
            Require(lamps.Count==2 && lamps.All(l=>l && l.enabled),"Both strip lights did not switch back on");
            Require(TrySaveWorkshop(),"Could not save shutter");SetShutterTravel(0);
            Require(ReadWorkshop(workshopSlot,false) && Mathf.Abs(shutterTravel-.5f)<.01f,"Partial shutter state did not reload");
            hand.position=shutterPull.position;Require(TryShutterGrip(true,hand),"Left hand could not grasp pull");
            hand.position+=Vector3.up*.40f;UpdateShutterGrip(hand);Require(shutterTravel<.01f && !shutterPanel.activeSelf,"Push did not open shutter");EndShutterGrip(true);
            TeleportTo(new Vector3(0,.08f,.15f));hand.position=shutterPullOutside.position;
            Require(TryShutterGrip(false,hand),"Outside hand could not grasp pull");hand.position+=Vector3.down*.18f;UpdateShutterGrip(hand);
            Require(shutterTravel<.01f && !shutterPanel.activeSelf,"Shutter closed on player in doorway");EndShutterGrip(false);
            TeleportTo(new Vector3(-3.3f,.08f,1.1f));Physics.SyncTransforms();
            var shutterRay=Aim(new Ray(eyes.position,(shutterPull.position-eyes.position).normalized));
            Require(shutterRay.HasValue && shutterRay.Value.collider.transform==shutterPull,"Desktop pull is obstructed");
            Require(TryShutterGrip(false,rightAnchor,shutterRay),"Desktop could not grasp pull");
            var priorEyes=eyes.rotation;eyes.rotation=Quaternion.Euler(20,priorEyes.eulerAngles.y,0);UpdateShutterGrip(rightAnchor);
            Require(shutterTravel>.1f && shutterTravel<.9f,"Desktop look did not move shutter");EndShutterGrip(false);eyes.rotation=priorEyes;SetShutterTravel(0);
            Require(!FindObjectsByType<SiteAction>(FindObjectsSortMode.None).Any(x=>x.Caption=="Shutter"),"Old shutter button remains");
            Destroy(hand.gameObject);
            Debug.Log("[Foundation] Continuous shutter hand motion, doorway safety, desktop grasp, both hands and partial save/reload passed.");
            ToggleMenuUI();yield return null;yield return new WaitForEndOfFrame();
            CaptureView("Pause");
            Press("MAIN MENU");Require(atTitle,"Could not return to title");
            Press("LOAD WORLD");Press("SLOT 1");
            Require(!atTitle && !orderAccepted && !showOrderInField,"Saved free world failed to load");
            ToggleMenuUI();Press("MAIN MENU");Press("LOAD WORLD");Press("SLOT 2");
            Require(!atTitle && !orderAccepted && !showOrderInField && workshopSlot==1,"Legacy world failed to open as free play");
            Require(!FindObjectsByType<SiteAction>(FindObjectsSortMode.None).Any(x=>x.Caption=="Work orders"),"Physical work order control remains");
            Debug.Log("[Foundation] Title new world, overwrite guard, pause/save/return, current and legacy load passed.");
            ToggleMenuUI();Press("MAIN MENU");
            File.WriteAllText(recovery,"corrupt save");Press("LOAD WORLD");Press("SLOT 3");
            Require(atTitle && File.ReadAllText(recovery)=="corrupt save","Corrupt primary did not remain untouched");
            Press("BACKUP 3");Require(!atTitle && workshopSlot==2 && restoredBackup,"Title backup recovery failed");
            Require(TrySaveWorkshop() && File.ReadAllText(recovery+".bak")==oldJson,"Saving recovered world changed backup");
            Debug.Log("[Foundation] Backup-only slot guard, corrupt primary recovery and backup preservation passed.");
        }

        void Press(string name)
        {
            workMenu.GetComponentsInChildren<SiteAction>().Single(a=>a.Caption==name).Run();
        }
        void CrewPage()
        {
            if(!IsMainMenuOpen())ToggleMenuUI();
            if(menuTab==8)return;
            if(menuTab!=0)Press("PLAY");Press("LAN CREW");
        }
        static void Require(bool ok,string message){if(!ok)throw new Exception(message);}
        IEnumerator Await(Func<bool> predicate,string purpose)
        {
            float limit=CrewTime+28;
            while(!predicate()){
                if(CrewTime>=limit){
                    Debug.LogError("[Foundation] Timed out: "+purpose+" role="+crewEditor+" auth="+authenticated+" pieces="+pieces.Count+" notice="+notice);
                    Application.Quit(2);yield break;
                }
                yield return null;
            }
        }
        IEnumerator CaptureFrontEnd()
        {
            using var drawCalls=Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render,"Draw Calls Count");
            using var setPass=Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render,"SetPass Calls Count");
            using var triangles=Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render,"Triangles Count");
            IEnumerator MeasureView(string shot)
            {
                for(int i=0;i<6;i++)yield return null;
                var draws=new long[7];var passes=new long[7];var tris=new long[7];
                for(int i=0;i<draws.Length;i++){
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    draws[i]=drawCalls.LastValue;passes[i]=setPass.LastValue;tris[i]=triangles.LastValue;
                }
                Array.Sort(draws);Array.Sort(passes);Array.Sort(tris);
                Debug.Log($"[Foundation] Settled camera {shot}: median draws={draws[3]}, setPass={passes[3]}, triangles={tris[3]} (7 frames, no manual render)");
            }
            if(menuTab!=0)Press("PLAY");
            yield return new WaitForEndOfFrame();
            yield return null;yield return new WaitForEndOfFrame();
            yield return MeasureView("Play");CaptureView("Workshop-Play");
            Press("FREE BUILD");
            LookFrom(new Vector3(0,0,-4.7f),new Vector3(0,1.38f,5.9f));
            noticeUntil=0;
            foreach(var sign in FindObjectsByType<UnityEngine.UI.Text>(FindObjectsSortMode.None))
                Require(sign.text!="JOINERY" && sign.text!="FABRICATION" && sign.text!="SITE OFFICE" && sign.text!="TIMBER" && sign.text!="STEEL",
                    "Station identity sign visible: "+sign.text);
            yield return null;yield return new WaitForEndOfFrame();
            CaptureView("Garage-front");
            ToggleMenuUI();if(menuTab!=0)Press("PLAY");
            Press("WORK ORDERS");Press("ACCEPT ORDER");
            Require(orderAccepted && !IsMainMenuOpen(),"Order did not open the workshop");
            LookFrom(new Vector3(-1.28f,.12f,1.0f),new Vector3(.35f,1.42f,6.1f));
            noticeUntil=0;
            yield return null;yield return new WaitForEndOfFrame();
            yield return MeasureView("Garage");CaptureView("Garage");
            var docket=FindObjectsByType<SiteAction>(FindObjectsSortMode.None).Single(a=>a.Caption=="Work orders");
            var foot=docket.transform.position-docket.transform.forward*1.43f;foot.y=.12f;
            LookFrom(foot,docket.transform.position);
            yield return null;yield return new WaitForEndOfFrame();
            CaptureView("Dispatch-desk");
            var deskHit=Aim(new Ray(eyes.position,(docket.transform.position-eyes.position).normalized));
            Require(deskHit.HasValue && deskHit.Value.collider.GetComponentInParent<SiteAction>()==docket,"Desk job switch physically obstructed");
            Use(deskHit);
            if(menuTab==4){Press("PLAY");Press("WORK ORDERS");}
            Require(menuTab==5 && IsMainMenuOpen(),"Desk did not open work order");
            yield return null;yield return new WaitForEndOfFrame();
            var corners=new Vector3[4];
            workMenu.GetWorldCorners(corners);
            foreach(var corner in corners){
                var point=eyes.GetComponent<Camera>().WorldToViewportPoint(corner);
                Require(point.z>0 && point.x>.01f && point.x<.99f && point.y>.01f && point.y<.99f,
                    "Opening the job sheet at the desk cropped a corner: "+point);
            }
            CaptureView("Job-sheet");
            Press("RETURN TO SITE");
            var rack=FindObjectsByType<SiteAction>(FindObjectsSortMode.None).Single(a=>a.Caption=="Order timber");
            foot=rack.transform.position-rack.transform.forward*1.55f-Vector3.right*.36f;foot.y=.12f;
            LookFrom(foot,rack.transform.position);
            yield return null;yield return new WaitForEndOfFrame();
            CaptureView("Materials");
            var rackHit=Aim(new Ray(eyes.position,(rack.transform.position-eyes.position).normalized));
            Require(rackHit.HasValue && rackHit.Value.collider.GetComponentInParent<SiteAction>()==rack,"Timber rack control physically obstructed");
            Use(rackHit);
            var order=supplyMenu.Single().GetComponentsInChildren<SiteAction>().Single(a=>a.Caption=="1.2 m");
            order.Run();
            var rail=pieces.Single();
            Require(rail.Stock==StockKind.Timber && Mathf.Abs(rail.Extents.x-1.2f)<.001f,"Rack did not deliver ordered stock");
            LookFrom(new Vector3(-.78f,.12f,3.84f),new Vector3(-.15f,1.42f,6.54f));
            yield return null;yield return new WaitForEndOfFrame();
            yield return MeasureView("Workbench");CaptureView("Workbench");

            // Put the delivered board on the same bench marks for each capture.
            Take(rail,ref held);
            rail.transform.SetPositionAndRotation(new Vector3(-.12f,1.15f,5.96f),Quaternion.identity);
            Release(ref held);
            LookFrom(new Vector3(-.49f,.12f,4.94f),rail.transform.position);
            Take(tools.Single(t=>t.Tool==ToolKind.Pencil),ref held);
            Physics.SyncTransforms();
            var box=rail.GetComponentInChildren<Collider>();
            Require(box.Raycast(new Ray(rail.transform.position+Vector3.up,Vector3.down),out var hit,2),"Job timber missing");
            Use(hit);
            Require(rail.Marks.Count==1 && orderAccepted,"Pencil did not mark the order");
            yield return null;yield return new WaitForEndOfFrame();
            CaptureView("Bench-repair");
            Take(tools.Single(t=>t.Tool==ToolKind.HandSaw),ref held);
            Use(hit);
            Require(pieces.Count(p=>p.WasCut)==2 && pieces.Any(p=>p.Marks.Count==1),"Working saw failed to split the marked rail");
            yield return null;yield return new WaitForEndOfFrame();
            yield return MeasureView("Saw-cut");CaptureView("Saw-cut");
        }

        void LookFrom(Vector3 foot,Vector3 target)
        {
            TeleportTo(foot);
            var local=Quaternion.Inverse(walker.transform.rotation)*Quaternion.LookRotation(target-eyes.position);
            yaw=local.eulerAngles.y; pitch=Mathf.DeltaAngle(0,local.eulerAngles.x);
            eyes.localRotation=Quaternion.Euler(pitch,yaw,0);
        }

        void CaptureView(string name)
        {
            var camera=eyes.GetComponent<Camera>();
            var target=RenderTexture.GetTemporary(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            var previous=RenderTexture.active;
            var previousTarget=camera.targetTexture;
            camera.targetTexture=target;camera.Render();RenderTexture.active=target;
            var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            pixels.ReadPixels(new Rect(0,0,pixels.width,pixels.height),0,0);pixels.Apply();
            camera.targetTexture=previousTarget;RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);
            Require(pixels && pixels.width>=800,"Game window screenshot failed");
            using(var stream=File.Create(Path.Combine(crewTestRoom,name+".ppm"))){
                byte[] header=System.Text.Encoding.ASCII.GetBytes($"P6\n{pixels.width} {pixels.height}\n255\n");
                stream.Write(header,0,header.Length);
                byte[] rgb=pixels.GetRawTextureData();
                Require(rgb.Max()>96 && rgb.Min()<64,"Workshop camera produced a blank frame");
                for(int y=pixels.height-1;y>=0;y--)stream.Write(rgb,y*pixels.width*3,pixels.width*3);
            }
            Destroy(pixels);
            var planes=GeometryUtility.CalculateFrustumPlanes(camera);
            var filters=FindObjectsByType<MeshFilter>(FindObjectsSortMode.None);
            long faces=0;int visible=0;
            foreach(var filter in filters){
                var mesh=filter.sharedMesh;
                if(!mesh || !filter.TryGetComponent<Renderer>(out var renderer) || !renderer.enabled ||
                    !GeometryUtility.TestPlanesAABB(planes,renderer.bounds))continue;
                visible++;
                for(int part=0;part<mesh.subMeshCount;part++)
                    if(mesh.GetTopology(part)==MeshTopology.Triangles)faces+=mesh.GetIndexCount(part)/3;
            }
            var textures=Resources.FindObjectsOfTypeAll<Texture2D>();
            long textureBytes=0;
            foreach(var texture in textures){
                for(int level=0;level<texture.mipmapCount;level++)
                    textureBytes+=UnityEngine.Experimental.Rendering.GraphicsFormatUtility.ComputeMipmapSize(
                        Mathf.Max(1,texture.width>>level),Mathf.Max(1,texture.height>>level),texture.graphicsFormat);
            }
            Debug.Log($"[Foundation] Camera {name}: mesh renderers in frustum={visible}, triangles before occlusion={faces}, estimated full mip storage={textureBytes} bytes, textures={textures.Length}");

        }

        void VerifyFrontEnd()
        {
            if(menuTab!=0)Press("PLAY");Physics.SyncTransforms();
            foreach(var caption in new[]{"WORK ORDERS","TUTORIAL","FREE BUILD","LAN CREW","WORKSHOPS","SAVE CURRENT WORLD"}){
                var action=workMenu.GetComponentsInChildren<SiteAction>().Single(a=>a.Caption==caption);
                var box=action.GetComponent<BoxCollider>();
                var hit=Aim(new Ray(eyes.position,(box.bounds.center-eyes.position).normalized));
                Require(hit.HasValue && hit.Value.collider==box,"Workshop pointer cannot reach "+caption);
            }
            Press("OPTIONS");Press("CREDITS");
            Require(menuTab==9 && workMenu.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t=>t.text.Contains("CC0 1.0")),"Credits missing from Options");
            Press("MIXER CREDIT");
            Require(menuTab==10 && menuPage.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t=>t.text.Contains("creativecommons.org")),
                "Mixer attribution unavailable in the player");
            Press("BACK");Press("BACK");if(menuTab!=0)Press("PLAY");Press("TUTORIAL");
            Take(tools.Single(t=>t.Tool==ToolKind.Hammer),ref held);
            Require(tutorial==1,"Hammer pickup failed to advance lesson");
            ToggleMenuUI();if(menuTab!=0)Press("PLAY");Press("FREE BUILD");
            Require(tutorialPaused,"Free build failed to pause lesson");
            Step("Supply");Require(tutorial==1,"Paused lesson advanced");
            ToggleMenuUI();if(menuTab!=0)Press("PLAY");Press("SAVE CURRENT WORLD");
            Require(ReadWorkshop(workshopSlot,false) && tutorial==1 && tutorialPaused,"Save lost paused lesson");
            Press("TUTORIAL");Require(!tutorialPaused && tutorial==1,"Tutorial failed to resume");
            tutorial=milestones.Length-1;
            ToggleMenuUI();if(menuTab!=0)Press("PLAY");Press("SAVE CURRENT WORLD");
            Require(tutorial==milestones.Length && ReadWorkshop(workshopSlot,false) && tutorial==milestones.Length,"Final lesson did not survive save and load");

            // Simulate the loss of a tracked pose during an aimed teleport and a held tool.
            var start=walker.transform.position;
            Take(tools.Single(t=>t.Tool==ToolKind.Hammer),ref held);
            teleportAiming=canLand=true;landingPoint=start+Vector3.forward*4f;
            Require(!HeadInputAvailable(false) && !teleportAiming && !held && !IsMainMenuOpen(),"Tracking loss retained input");
            Require(HeadInputAvailable(true),"Reacquired pose rejected");UpdateMenuUI();
            Require(IsMainMenuOpen() && !AcceptNeutralInput(false,false) && !AcceptNeutralInput(true,true) && AcceptNeutralInput(false,true) && walker.transform.position==start,"Recovery moved player or accepted held input");
            Debug.Log("[Foundation] Play, credits, free build, tutorial save/resume/completion and tracking suspension/neutral recovery passed.");
        }

        void CheckFootingRules()
        {
            var sample=new System.Random(421);
            signedOrders=3;
            for(int n=0;n<210;n++){
                digs.Clear();
                var pos=new Vector3[10];
                var qualifies=new bool[pos.Length];
                for(int i=0;i<pos.Length;i++){
                    pos[i]=new Vector3(sample.Next(-4,5)*.15f,sample.Next(-1,2)*.45f,sample.Next(-4,5)*.15f);
                    pieces[i].transform.position=pos[i];
                    if(i%3==0)digs.Add(pos[i]+new Vector3((n%3-1)*.3f,(n%5-2)*.225f,0));
                }
                for(int i=0;i<pos.Length;i++)
                    qualifies[i]=digs.Any(d=>Mathf.Abs(d.y-pos[i].y)<.45f && Flat(pos[i],d)<.30f);
                bool expected=false;
                for(int i=0;i<pos.Length;i++)
                for(int j=0;j<i;j++)
                for(int k=0;k<j;k++)
                    if(qualifies[i]&&qualifies[j]&&qualifies[k]&&Flat(pos[i],pos[j])>=.60f&&Flat(pos[i],pos[k])>=.60f&&Flat(pos[j],pos[k])>=.60f)expected=true;
                Require(InspectOrder()==expected,"Footing inspection diverged from distance rules in case "+n);
            }
            static float Flat(Vector3 a,Vector3 b)=>new Vector2(a.x-b.x,a.z-b.z).magnitude;
        }

        IEnumerator ProfileInspections()
        {
            VerifyFrontEnd();
            for(int i=0;i<399;i++)
                Spawn(StockKind.Concrete,new Vector3(.4f,.12f,.4f),new Vector3(5+(i%20)*.7f,.06f,5+(i/20)*.7f),Quaternion.identity);
            for(int i=0;i<598;i++)digs.Add(new Vector3(-22+(i%30)*.5f,0,-18+(i/30)*.5f));
            digs.Add(pieces[0].transform.position);digs.Add(pieces[1].transform.position);
            signedOrders=3;orderAccepted=true;
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false),"Profiler site failed to round trip");
            if(menuTab!=0)Press("PLAY");Press("WORK ORDERS");Press("REQUEST INSPECTION");
            Require(signedOrders==3,"Incomplete footing passed inspection");
            for(int i=0;i<3;i++)Require(!InspectOrder(),"Invalid warmup result");
            var times=new double[31];
            var watch=new System.Diagnostics.Stopwatch();
            for(int i=0;i<times.Length;i++){
                watch.Restart();bool accepted=InspectOrder();watch.Stop();times[i]=watch.Elapsed.TotalMilliseconds;
                Require(!accepted,"Incomplete fixture accepted");yield return null;
            }
            Array.Sort(times);
            Debug.Log($"[Foundation] Standalone inspection: 399 pads, 600 digs, 31 samples. Median={times[15]:F3} ms, p95={times[29]:F3} ms.");
            digs[2]=pieces[2].transform.position;Press("REQUEST INSPECTION");
            Require(signedOrders==4,"Completed footing failed to sign");
            CheckFootingRules();
            Debug.Log("[Foundation] 210 footing layouts matched the original distance rules.");
            var wetSite=new ConcreteData();
            foreach(var piece in pieces)wetSite.Footings.Add(new FootingData{PieceId=piece.Id,Age=1});
            RestoreConcrete(wetSite);
            Require(curingFootings.Count==399,"Wet footing load lost timed states");
            for(int sample=0;sample<times.Length;sample++){
                watch.Restart();TickConcrete(.016f);watch.Stop();times[sample]=watch.Elapsed.TotalMilliseconds;
                yield return null;
            }
            Array.Sort(times);
            Debug.Log($"[Foundation] 399 simultaneous wet footing timers, 31 samples. Median={times[15]:F4} ms, p95={times[29]:F4} ms.");
            TickConcrete(40);
            Require(curingFootings.Count==0 && pouredFootings.Values.All(x=>BearingFooting(x.Piece.Id)),"Curing timers failed to retire");
        }

        IEnumerator HostSmoke()
        {
            foreach(int n in new[]{-1,0,2049,int.MaxValue}){
                bool rejected=false;
                try{CrewWire.ValidateLength(n,2048);}catch(InvalidDataException){rejected=true;}
                Require(rejected,"Frame bound failed");
            }
            CrewWire.ValidateLength(2048,2048);
            for(int i=0;i<397;i++)
                Spawn(StockKind.Concrete,new Vector3(.40f,.12f,.40f),new Vector3(6+(i%20)*.55f,.06f,-17+(i/20)*.55f),Quaternion.identity);
            var beam=Spawn(StockKind.Timber,new Vector3(1.2f,.06f,.13f),new Vector3(10,.2f,5),Quaternion.identity);
            var cross=Spawn(StockKind.Timber,beam.Extents,beam.transform.position+Vector3.forward*.135f,Quaternion.identity);
            AddMark(beam,Vector3.up*.03f);Link(beam,cross);Excavate(new Vector3(-8,0,5));signedOrders=1;orderAccepted=true;
            MixerAction("aggregate",MixerPosition);
            CrewPage();Press("HOST SITE");Require(listener!=null,"Host menu failed");
            // Joining players must only see the invitation after the host closes its file.
            string invite=Path.Combine(crewTestRoom,"invite");
            File.WriteAllText(invite+".tmp",crewCode);
            File.Move(invite+".tmp",invite);
            yield return Await(()=>CrewRejected>=2,"Viewer construction and mixer refusal");
            Require(MixerCement==0 && MixerAggregate==1,"Viewer loaded a batch");
            var parked=MixerPosition;
            Require(pieces.Count==399 && remoteBody && crewTag.text=="Cedar  /  Viewer","Viewer changed world or avatar missing");
            Require(menuOwnershipText.text=="LAN HOST  /  ADMIN","Host footer lost ownership");
            Debug.Log("[Foundation] Host rejected Viewer edit. Populated site and Viewer nametag verified.");
            Press("GRANT EDITOR");
            yield return Await(()=>pieces.Count==400,"Guest brick");
            Require(pieces.Count(p=>p.Stock==StockKind.Brick)==1,"Unexpected build");
            Require(MixerCement==1 && MixerAggregate==1 && (parked-MixerPosition).sqrMagnitude>.001f,"Authorized mixer edits missing");
            Require(TrySaveWorkshop(),"Host save failed");
            Load();Require(pieces.Count==400,"Host reload failed");Press("SET VIEWER");
            yield return Await(()=>CrewRejected>=4,"Demoted construction and mixer refusal");
            Require(MixerWater==0 && MixerCement==1,"Demoted guest changed the drum");
            Debug.Log("[Foundation] Host saved and reloaded Editor construction, then refused edit after demotion.");
            Require(pieces.Count==400,"Demoted guest changed site");Press("GRANT EDITOR");
            yield return Await(()=>!authenticated,"Socket interruption");
            yield return Await(()=>authenticated && hasPose,"Rejoin");
            Require(MixerCement==1 && MixerAggregate==1,"Host lost batch on rejoin");
            Require(crewEditor && pieces.Count==400,"Grant or world lost on rejoin");
            yield return Await(()=>!authenticated,"Guest departure");
            Require(listener!=null && pieces.Count==400,"Host ownership lost");
            yield return Await(()=>authenticated && hasPose,"Final guest arrival");
            yield return new WaitForSecondsRealtime(1);
            Press("END SESSION");Require(listener==null && pieces.Count==400,"Ending session changed ownership");
        }
        RaycastHit StandAtMixerControl(string key)
        {
            var target=MixerControlFor(key);
            Require(target,"No physical control for "+key);
            for(int attempt=0;attempt<24;attempt++){
                var outward=Vector3.ProjectOnPlane(target.position-MixerPosition,Vector3.up).normalized;
                var radial=Quaternion.Euler(0,attempt*15,0)*outward;
                var ground=target.position+radial*1.38f;
                ground.y=SoilElevation(ground)+.02f;
                LookFrom(ground,target.position);
                Physics.SyncTransforms();
                var hit=AimCrewSurface(eyes.position,target.position-eyes.position);
                if(hit.HasValue && hit.Value.collider.GetComponentInParent<MixerControl>()?.ActionKey==key)return hit.Value;
            }
            throw new Exception("Control has no usable approach: "+key);
        }

        IEnumerator GuestSmoke()
        {
            Spawn(StockKind.Concrete,new Vector3(.4f,.1f,.4f),new Vector3(8,.1f,-4),Quaternion.identity,"own-site");
            Require(TrySaveWorkshop(),"Solo setup failed");
            string original=File.ReadAllText(SavePath);
            string invite=Path.Combine(crewTestRoom,"invite");
            yield return Await(()=>File.Exists(invite),"Invitation");
            CrewPage();
            Press("NAME: Atlas");
            foreach(char digit in File.ReadAllText(invite))Press(digit.ToString());
            Press("JOIN WORKSHOP");
            yield return Await(()=>authenticated && replica.Count==399 && remoteBody,"Populated late join and avatar");
            Require(joints.Count==1 && digs.Count==1 && orderAccepted && signedOrders==1 && pieces.Count(p=>p.Marks.Count==1)==1,"Late join lost site details");
            Require(MixerAggregate==1 && MixerCement==0,"Late join lost an in-progress batch");
            Require(crewTag.text.Contains("Admin") && !crewEditor && !replica.ContainsKey("own-site"),"Wrong authority or site");
            Require(menuOwnershipText.text=="LAN GUEST  /  VIEWER","Viewer footer disagrees with role");
            Require(!TrySaveWorkshop()&&File.ReadAllText(SavePath)==original,"Guest overwrote solo save");
            TeleportTo(new Vector3(-6,.08f,-3));yield return new WaitForSecondsRealtime(.5f);
            Require(remoteBody.activeInHierarchy && remoteHead.GetComponent<Renderer>().enabled &&
                remoteLabel.gameObject.activeInHierarchy,"Peer geometry or nametag hidden across the site");
            var ground=FindFirstObjectByType<TerrainCollider>();
            var ray=new Ray(eyes.position+Vector3.forward*.5f,Vector3.down);
            Require(ground.Raycast(ray,out var hit,4),"No construction point");
            // Same supported edit request as a normal client, sent without the UI's optional role guard.
            yield return Await(()=>wire.Idle,"Viewer request");
            Send(new Packet{kind="edit",tool="Brick",epoch=crewEpoch,revision=replicaRevision,point=hit.point});
            yield return Await(()=>wire.Idle,"Viewer mixer attempt");
            Send(new Packet{kind="mixer",tool="cement",epoch=crewEpoch,revision=replicaRevision});
            yield return Await(()=>crewEditor,"Editor grant");
            yield return Await(()=>menuOwnershipText.text=="LAN GUEST  /  EDITOR","Editor footer");
            Press("Brick");
            StandAtMixerControl("cement");
            yield return new WaitForSecondsRealtime(.65f);
            yield return Await(()=>wire.Idle,"Editor mixer input");
            var currentContact=Aim(new Ray(eyes.position,MixerControlFor("cement").position-eyes.position));
            Require(!IsMainMenuOpen() && currentContact.HasValue &&
                currentContact.Value.collider.GetComponentInParent<MixerControl>()?.ActionKey=="cement",
                "Editor lost the mixer control before use: "+(currentContact.HasValue?currentContact.Value.collider.name:"none"));
            Use(currentContact);
            yield return Await(()=>MixerCement==1,"Host accepted the real cement control");
            StandAtMixerControl("roll");
            yield return new WaitForSecondsRealtime(.65f);
            var previous=MixerPosition;
            var step=Quaternion.Euler(0,MixerHeading,0)*Vector3.forward*.09f;
            yield return Await(()=>wire.Idle,"Editor handle input");
            Require(RequestMixerTransport(previous+step,MixerHeading),"Mixer could not roll on clear ground");
            yield return new WaitForSecondsRealtime(.7f);
            TeleportTo(new Vector3(-6,.08f,-3));
            yield return new WaitForSecondsRealtime(.5f);
            yield return Await(()=>wire.Idle,"Editor build input");
            Use(hit);
            yield return Await(()=>replica.Count==400 && !crewEditor,"Reloaded site and live demotion");
            yield return Await(()=>menuOwnershipText.text=="LAN GUEST  /  VIEWER","Demoted footer");
            yield return Await(()=>wire.Idle,"Demoted request");
            Send(new Packet{kind="edit",tool="Brick",epoch=crewEpoch-1,revision=replicaRevision,point=hit.point});
            yield return Await(()=>wire.Idle,"Demoted mixer attempt");
            Send(new Packet{kind="mixer",tool="water",epoch=crewEpoch-1,revision=replicaRevision});
            yield return Await(()=>crewEditor,"New grant");
            wire.Dispose();
            yield return Await(()=>!CrewGuest,"Recovery to solo");
            Require(MixerCement==0 && MixerAggregate==0 && pieces.Single().Id=="own-site" && File.ReadAllText(SavePath)==original,"Disconnect changed solo site or drum");
            yield return new WaitForSecondsRealtime(.75f);
            CrewPage();Press("JOIN WORKSHOP");
            yield return Await(()=>authenticated && crewEditor && replica.Count==400 && remoteBody,"Reconnect with saved role");
            Require(MixerCement==1 && MixerAggregate==1 && MixerWater==0,"Rejoin did not restore the loaded drum");
            yield return new WaitForSecondsRealtime(1.5f);
            Press("LEAVE SESSION");Require(pieces.Single().Id=="own-site","Leave did not restore original site");
            yield return new WaitForSecondsRealtime(.75f);
            CrewPage();Press("JOIN WORKSHOP");
            yield return Await(()=>authenticated && replica.Count==400,"Last join");
            yield return Await(()=>!CrewGuest,"Host ended session");
            Require(pieces.Single().Id=="own-site" && File.ReadAllText(SavePath)==original,"Host exit changed guest save");
            yield return Await(()=>menuOwnershipText.text=="LOCAL SAVE  /  QUEST WORKSHOP","Restored solo footer");
            Debug.Log("[Foundation] Live guest footer followed Viewer, Editor, demotion and return to solo.");
        }
    }
}
#endif