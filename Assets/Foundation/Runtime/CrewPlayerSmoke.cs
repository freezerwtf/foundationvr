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
            var routine=crewTestSide=="sawauthority"?SawAuthoritySmoke():crewTestSide=="drywall"?DrywallSmoke():crewTestSide=="rackhost"?RackHostSmoke():crewTestSide=="rackguest"?RackGuestSmoke():crewTestSide=="relayhost"?RelayHostSmoke():crewTestSide=="relayguest"?RelayGuestSmoke():crewTestSide=="title"?TitleSmoke():crewTestSide=="handle"?MixerHandleSmoke():crewTestSide=="concrete"?ConcretePlayerSmoke():crewTestSide=="hands"?HandPlayerSmoke():crewTestSide=="visual"?CaptureFrontEnd():crewTestSide=="profile"?ProfileInspections():crewTestSide=="host"?HostSmoke():GuestSmoke();
            while(true){
                object wait;
                try{
                    if(!routine.MoveNext())break;
                    wait=routine.Current;
                }catch(Exception e){Debug.LogException(e);Application.Quit(1);yield break;}
                yield return wait;
            }
            Debug.Log("[Foundation] "+crewTestSide+(crewTestSide=="sawauthority"||crewTestSide=="drywall"||crewTestSide=="title"||crewTestSide=="profile"||crewTestSide=="visual"||crewTestSide=="concrete"||crewTestSide=="hands"||crewTestSide=="handle"?" player checks passed.":" multiplayer game-player checks passed."));
            Application.Quit(0);
        }
        IEnumerator TitleSmoke()
        {
            yield return null; yield return new WaitForEndOfFrame();
            Require(atTitle && IsMainMenuOpen(),"Title did not open");
            Require(view.cullingMask==(1<<31) && view.clearFlags==CameraClearFlags.SolidColor && titleBackdropTexture && titleBackdropTexture.IsCreated(),"Title camera or separate workshop background missing");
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
            Press("NEW WORLD"); Press("SLOT 2");
            Require(atTitle && File.ReadAllText(legacy)==oldJson,"New world overwrote legacy save");
            Press("SLOT 1");
            Require(!atTitle && !IsMainMenuOpen() && File.Exists(SavePath),"New free world failed");
            Require(view.cullingMask!= (1<<31),"World camera did not restore after title");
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
            foreach(var kind in new[]{ToolKind.Hammer,ToolKind.HandSaw,ToolKind.Shovel}){
                var tool=tools.Single(t=>t.Tool==kind);var collider=tool.GetComponent<Collider>();
                Require(collider && tool.GetComponentsInChildren<MeshFilter>().Length>0,"Licensed tool mesh or collider missing: "+kind);
                foreach(float eyeHeight in new[]{1.28f,1.68f}){
                    var origin=kind==ToolKind.Shovel?new Vector3(-3.25f,eyeHeight,1.18f):new Vector3(tool.transform.position.x,eyeHeight,5.82f);
                    var to=collider.bounds.center-origin;
                    Require(to.magnitude<.95f,"Tool outside simulated reach: "+kind+" "+eyeHeight);
                    var hit=Aim(new Ray(origin,to.normalized));
                    Require(hit.HasValue && hit.Value.collider.GetComponentInParent<SiteObject>()==tool,"Tool obstructed from simulated reach: "+kind+" "+eyeHeight);
                }
                var handProbe=new GameObject("Test grab hand").transform;handProbe.position=collider.bounds.center;
                bool previousHardware=hardwareXR;hardwareXR=true;TryNearGrab(handProbe,null,ref held);hardwareXR=previousHardware;
                Require(held==tool,"Near hand could not grasp "+kind);Release(ref held);Destroy(handProbe.gameObject);Recall();Physics.SyncTransforms();
            }
            Debug.Log("[Foundation] Standing and seated tool sightlines and simulated near-grabs passed.");
            var rackSources=FindObjectsByType<RackPickup>(FindObjectsSortMode.None).Where(r=>r.Slot!=7).ToArray();
            Require(rackSources.Length==7,"Expected six sized rack stocks and a brick stack");
            foreach(var rack in rackSources){
                var handRack=new GameObject("Test rack hand").transform;
                handRack.position=rack.transform.position+(rack.Stock==StockKind.Brick?Vector3.right*.08f:Vector3.right*.155f);
                bool prev=hardwareXR;hardwareXR=true;Physics.SyncTransforms();
                var from=new Vector3(2.20f,1.28f,rack.transform.position.z);
                var sight=Aim(new Ray(from,(rack.transform.position-from).normalized));
                Require(sight.HasValue && sight.Value.collider.GetComponent<RackPickup>()==rack,"Rack pickup obstructed from aisle: "+rack.Stock);
                int before=pieces.Count;Require(TryRackGrab(handRack,null,ref held) && held && held.Stock==rack.Stock && pieces.Count==before+1,"Direct rack grab failed: "+rack.Stock);
                Release(ref held);ownSite=new WorldData();before=pieces.Count;
                Require(TryRackGrab(handRack,null,ref held) && pieces.Count==before && !held,"Guest created stock without host authority");ownSite=null;
                hardwareXR=prev;Destroy(handRack.gameObject);
            }
            Require(pieces.Count==7 && TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && pieces.Count==7,"Direct rack stock failed save/reload");
            ResetWorkshop();Physics.SyncTransforms();
            var board=Spawn(StockKind.Timber,new Vector3(1,.10f,.20f),new Vector3(-5,1,-4),Quaternion.identity);
            Physics.SyncTransforms();peerHead=board.transform.position+Vector3.up;
            var oldCutPoint=board.transform.position+Vector3.up*.05f;
            var oldCutHit=AimCrewSurface(peerHead,oldCutPoint-peerHead);
            Require(oldCutHit.HasValue && oldCutHit.Value.collider.GetComponentInParent<SiteObject>()==board,"Remote-cut denial fixture obstructed");
            Require(!CrewTools.Contains("Cut") && !ApplyCrewEdit(new Packet{tool="Cut",point=oldCutPoint}) && pieces.Count==1,"Remote click-to-cut bypass survived");
            var saw=tools.Single(t=>t.Tool==ToolKind.HandSaw);Take(saw,ref held);saw.transform.rotation=Quaternion.Euler(0,90,0);
            var sawBlade=saw.GetComponent<BoxCollider>();
            void PositionSaw(float z){saw.transform.position=board.transform.position-saw.transform.rotation*sawBlade.center+Vector3.forward*z;}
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
            Debug.Log("[Foundation] Direct rack pickup, guest denial, saw contact strokes and save/reload passed.");
            TeleportTo(new Vector3(-3.3f,.08f,1.1f));Physics.SyncTransforms();
            var hand=new GameObject("Test shutter hand").transform;
            hand.position=shutterPull.position+Vector3.right*.4f;
            Require(!TryShutterGrip(false,hand),"Distant hand grabbed shutter");
            hand.position=shutterPull.position;Require(TryShutterGrip(false,hand),"Could not grasp shutter pull");
            hand.position+=Vector3.down*.08f;UpdateShutterGrip(hand);Require(Mathf.Abs(shutterTravel-.1f)<.01f,"Shutter did not track small hand movement");
            hand.position+=Vector3.down*.32f;UpdateShutterGrip(hand);Require(Mathf.Abs(shutterTravel-.5f)<.01f,"Shutter did not follow hand to half height");
            Require(Mathf.Abs(shutterStrap.position.y-shutterStrap.localScale.y*.5f-shutterPull.position.y)<.001f,"Shutter strap detached from handle");EndShutterGrip(false);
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