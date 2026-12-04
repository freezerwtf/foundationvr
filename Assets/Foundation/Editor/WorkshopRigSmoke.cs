using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.InputSystem.LowLevel;
using System.Reflection;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Hands.ProviderImplementation;
using Unity.Collections;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Freezer.Foundation.Editor
{
    [InitializeOnLoad]
    public static class WorkshopRigSmoke
    {
        const string Run="Foundation.RigSmoke";
        const string Height="Foundation.eyeHeight", Seat="Foundation.seated";
        static double started;
        static WorkshopRigSmoke(){InputSystem.onAfterUpdate+=Tick;}

        public static void Begin()
        {
            string testDir=Path.Combine(Application.temporaryCachePath,"WorkshopSmoke",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDir);
            File.WriteAllText(Path.Combine(testDir,"foundation-world-v1.json"),"{\"Schema\":1,\"Pieces\":[],\"Excavations\":[],\"Joints\":[]}");
            SessionState.SetString("Foundation.testSaveDirectory",testDir);
            SessionState.SetFloat(Run+"Height",PlayerPrefs.GetFloat(Height,-1));
            SessionState.SetInt(Run+"Seat",PlayerPrefs.GetInt(Seat,-1));
            PlayerPrefs.DeleteKey(Height);PlayerPrefs.DeleteKey(Seat);
            SessionState.SetBool(Run,true);
            EditorSceneManager.OpenScene("Assets/Foundation/Scenes/Workshop.unity");
            EditorApplication.EnterPlaymode();
        }

        static void Check(bool valid,string message)
        {
            if(!valid)throw new InvalidOperationException(message);
        }

        static void TestCenterEye(Camera camera, FoundationWorld world)
        {
            var headset=InputSystem.AddDevice<XRHMD>();
            try
            {
                var driver=camera.GetComponent<TrackedPoseDriver>();
                Check(driver,"Workshop camera has no tracked center-eye driver");
                driver.enabled=true;
                var origin=camera.transform.GetComponentInParent<CharacterController>().transform;
                origin.rotation=Quaternion.Euler(0,37,0);
                InputState.Change(headset.trackingState,3);
                // Deliberately disagree with center-eye yaw to catch use of the generic device pose.
                InputState.Change(headset.deviceRotation,Quaternion.Euler(0,180,0));
                var position=new Vector3(.21f,1.41f,-.18f);
                foreach(int yaw in new[]{-40,0,40})
                foreach(int pitch in new[]{-25,0,25})
                {
                    var rotation=Quaternion.Euler(pitch,yaw,0);
                    InputState.Change(headset.centerEyePosition,position);
                    InputState.Change(headset.centerEyeRotation,rotation);
                    driver.SendMessage("UpdateCallback");
                    Check(Quaternion.Angle(camera.transform.rotation,origin.rotation*rotation)<.1f,$"Center-eye yaw={yaw} pitch={pitch}, expected={rotation.eulerAngles} actual={camera.transform.localEulerAngles} device={headset.centerEyeRotation.ReadValue().eulerAngles} action={driver.rotationInput.action.ReadValue<Quaternion>().eulerAngles} tracking={driver.trackingStateInput.action.ReadValue<int>()} enabled={headset.enabled} controls={driver.rotationInput.action.controls.Count}");
                    Check((camera.transform.localPosition-position).magnitude<.001f,"Center-eye translation failed");
                    world.SendMessage("PlaceMenuUI");
                    var panel=Resources.FindObjectsOfTypeAll<Canvas>().Single(c=>c.name=="Foundation | Workbench menu");
                    Check(Vector3.Dot(panel.transform.forward,origin.rotation*Quaternion.Euler(0,yaw,0)*Vector3.forward)>.999f,"Menu heading disagrees with rendered view");
                }
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                void Invoke(string name,params object[] args)=>typeof(FoundationWorld).GetMethod(name,flags).Invoke(world,args);
                Invoke("SetHeadReference",true,position.y);
                Check(Mathf.Abs(origin.InverseTransformPoint(camera.transform.position).y-position.y)<.001f,"Floor origin added eye height twice");
                Invoke("SetHeadReference",false,.21f);
                Invoke("OriginChanged",new object[]{null});
                Invoke("SetHeadReference",false,.31f);
                Check(Mathf.Abs(camera.transform.parent.localPosition.y-(1.65f-.31f))<.001f,"Recenter retained old device reference");
                Invoke("SetHeadReference",true,position.y);
                // Grounded signed walk travel is measured below over integrated steps away from
                // authored furniture, after recalibrating the capsule to this synthetic HMD.
                TestHands(world,origin);
                TestLocomotion(camera,world);
                var lateRotation=Quaternion.Euler(-12,-33,5);
                var before=camera.transform.localRotation;
                InputState.Change(headset.trackingState,0);
                InputState.Change(headset.centerEyeRotation,lateRotation);
                driver.SendMessage("OnBeforeRender");
                Check(Quaternion.Angle(camera.transform.localRotation,before)<.1f,"Untracked sample changed view");
                InputState.Change(headset.trackingState,3);
                driver.SendMessage("OnBeforeRender");
                Check(Quaternion.Angle(camera.transform.localRotation,lateRotation)<.1f,"Latest eye pose missing at render time");
                Check(camera.stereoTargetEye==StereoTargetEyeMask.Both && camera.transform.localToWorldMatrix.determinant>0,"Stereo camera or rig reflection");
                Debug.Log("[Foundation] Input System HMD passed nine signed center-eye yaw/pitch combinations under rotated origin; floor/device recenter, movement, controller/hand rays, tracking loss and before-render update passed.");
            }
            finally { InputSystem.RemoveDevice(headset); }
        }

        static void TestHands(FoundationWorld world,Transform origin)
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var type=typeof(FoundationWorld);
            foreach(bool left in new[]{true,false})
            {
                string side=left?"Left":"Right";
                var grip=origin.Find(side+" hand grip");
                var aim=origin.Find(side+" interaction ray");
                var handSkin=type.GetField(left?"leftGlove":"rightGlove",flags).GetValue(world);
                var skin=origin.Find(side+" bare hand").GetComponent<SkinnedMeshRenderer>();
                var mesh=skin.sharedMesh;
                Check(mesh.vertexCount==1764 && mesh.GetIndexCount(0)==9156 && skin.bones.Length==26 &&
                    skin.sharedMaterial.mainTexture && skin.sharedMaterial.mainTexture.width<=512,
                    "Imported textured low-budget hand was missing: "+side);
                var p=new Vector3(left?-.24f:.24f,1.12f,.25f);
                Quaternion rotation=Quaternion.Euler(-19,left?-31:31,6);
                void Controller(float squeeze,float pull)=>type.GetMethod("ApplyControllerPose",flags)
                    .Invoke(world,new object[]{grip,aim,handSkin,p,rotation,squeeze,pull});
                skin.gameObject.SetActive(true);
                Controller(0,0);
                var palmCentre=Vector3.Lerp(skin.bones[XRHandJointID.Wrist.ToIndex()].position,
                    skin.bones[XRHandJointID.MiddleProximal.ToIndex()].position,.55f);
                var visibility=handSkin.GetType().GetMethod("SetTrackingVisibility");
                visibility.Invoke(handSkin,new object[]{true,palmCentre});
                Check(!skin.gameObject.activeSelf,"Hand intersecting the headset remained visible");
                visibility.Invoke(handSkin,new object[]{true,palmCentre+Vector3.up*.14f});
                Check(skin.gameObject.activeSelf,"Hand failed to reappear past the near zone");
                var open=new Mesh();
                skin.BakeMesh(open);
                var middle=skin.bones[XRHandJointID.MiddleTip.ToIndex()];
                var middleOpen=middle.position;
                var thumb=skin.bones[XRHandJointID.ThumbTip.ToIndex()];
                var little=skin.bones[XRHandJointID.LittleTip.ToIndex()];
                Check(Vector3.Dot(thumb.position-little.position,grip.right)*(left?1:-1)>.03f,"Mirrored controller hand "+side);
                Check(Vector3.Distance(aim.position,origin.TransformPoint(p))<.001f &&
                    Quaternion.Angle(aim.rotation,origin.rotation*rotation)<.1f,"Controller ray lost rig reference");
                Controller(.95f,0);
                Check(Vector3.Distance(middle.position,middleOpen)>.05f,"Grip did not flex middle finger");
                var index=skin.bones[XRHandJointID.IndexTip.ToIndex()];
                var beforePull=index.position;
                Controller(.95f,1);
                Check(Vector3.Distance(index.position,beforePull)>.03f,"Trigger did not flex index independently");
                var closed=new Mesh();
                skin.BakeMesh(closed);
                var va=open.vertices;var vb=closed.vertices;
                int changed=0;for(int i=0;i<va.Length;i++)if((va[i]-vb[i]).sqrMagnitude>.0001f)changed++;
                Check(changed>150,"Controller animated transforms without deforming the authored skin");
                UnityEngine.Object.Destroy(open);UnityEngine.Object.Destroy(closed);

                Controller(.18f,0);
                var hand=XRHandProviderUtility.CreateHand(left?Handedness.Left:Handedness.Right,Allocator.Temp);
                try
                {
                    object boxed=hand;
                    typeof(XRHand).GetProperty("isTracked").SetValue(boxed,true);
                    var joints=(NativeArray<XRHandJoint>)typeof(XRHand).GetField("m_Joints",flags).GetValue(boxed);
                    var expected=new Vector3[joints.Length];
                    for(int i=0;i<joints.Length;i++){
                        var id=XRHandJointIDUtility.FromIndex(i);
                        expected[i]=origin.InverseTransformPoint(skin.bones[i].position)+new Vector3(.025f,.035f,.017f);
                        if(id==XRHandJointID.IndexTip)expected[i]+=new Vector3(0,-.023f,-.004f);
                        joints[i]=XRHandProviderUtility.CreateJoint(left?Handedness.Left:Handedness.Right,XRHandJointTrackingState.Pose,id,new Pose(expected[i],rotation));
                    }
                    bool tracked=(bool)type.GetMethod("OpticalPose",flags).Invoke(world,new object[]{boxed,null,grip,aim,handSkin,false,false,false});
                    Check(tracked,"Valid optical pose rejected");
                    for(int i=0;i<expected.Length;i++)Check(Vector3.Distance(origin.TransformPoint(expected[i]),skin.bones[i].position)<.001f,
                        "Optical skin joint missed tracked target "+side+" "+i);
                    int tip=XRHandJointID.IndexTip.ToIndex(),knuckle=XRHandJointID.IndexProximal.ToIndex(),wrist=XRHandJointID.Wrist.ToIndex();
                    Vector3 ray=Vector3.Slerp((expected[knuckle]-expected[wrist]).normalized,(expected[tip]-expected[knuckle]).normalized,.67f);
                    Check(Vector3.Dot(aim.forward,origin.TransformDirection(ray).normalized)>.999f,"Optical ray lost rig reference");
                    var hidden=XRHandJointID.IndexIntermediate;
                    joints[hidden.ToIndex()]=XRHandProviderUtility.CreateJoint(left?Handedness.Left:Handedness.Right,XRHandJointTrackingState.None,hidden,Pose.identity);
                    tracked=(bool)type.GetMethod("OpticalPose",flags).Invoke(world,new object[]{boxed,null,grip,aim,handSkin,false,false,false});
                    Check(tracked && Vector3.Distance(index.position,origin.TransformPoint(expected[tip]))<.001f,
                        "One hidden finger joint hid a hand with a valid fingertip");
                }
                finally{XRHandProviderUtility.DisposeHand(hand);}
            }
        }

        static void TestLocomotion(Camera camera,FoundationWorld world)
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var t=typeof(FoundationWorld);
            void Set(string key,object value)=>t.GetField(key,flags).SetValue(world,value);
            T Get<T>(string key)=>(T)t.GetField(key,flags).GetValue(world);
            void Call(string key,params object[] args)=>t.GetMethod(key,flags).Invoke(world,args);
            var walker=camera.GetComponentInParent<CharacterController>();var rig=walker.transform;
            var start=rig.position;var direction=rig.rotation;
            var eye=camera.transform;var originalEye=eye.localPosition;var originalLook=eye.localRotation;
            bool wasXR=Get<bool>("hardwareXR"),smooth=Get<bool>("menuSmoothTurn");
            float angle=Get<float>("menuSnapAngle");
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                floor.transform.position=new Vector3(101,-.1f,0);floor.transform.localScale=new Vector3(8,.2f,8);
                wall.transform.position=new Vector3(101.9f,1,0);wall.transform.localScale=new Vector3(.1f,2,4);
                walker.enabled=false;rig.SetPositionAndRotation(new Vector3(101,.045f,0),Quaternion.identity);walker.enabled=true;
                eye.SetLocalPositionAndRotation(new Vector3(0,1.6f,0),Quaternion.Euler(33,0,0));
                Set("roomHeadKnown",false);Set("walkingVelocity",Vector3.zero);Set("hardwareXR",true);
                Physics.SyncTransforms();
                foreach(float yaw in new[]{-38f,38f}){
                    eye.localRotation=Quaternion.Euler(29,yaw,0);
                    Set("walkingVelocity",Vector3.zero);
                    var prior=rig.position;
                    for(int step=0;step<8;step++)Call("StepWalking",Vector2.up,1.8f,.02f);
                    var travelled=Vector3.ProjectOnPlane(rig.position-prior,Vector3.up);
                    Check(travelled.magnitude>.03f && Vector3.Dot(travelled.normalized,FoundationWorld.Facing(eye.rotation))>.985f,
                        "Signed headset-relative walk disagreed with rendered yaw "+yaw+" travel "+travelled);
                }
                eye.localRotation=Quaternion.Euler(33,0,0);
                Set("walkingVelocity",Vector3.zero);
                Call("StepWalking",Vector2.up,1.8f,.02f);
                Check(Mathf.Abs(Get<Vector3>("walkingVelocity").magnitude-.09f)<.002f,"Walk accelerated instantaneously");
                for(int i=0;i<22;i++)Call("StepWalking",Vector2.up,1.8f,.02f);
                Check(Mathf.Abs(Get<Vector3>("walkingVelocity").z-1.8f)<.001f && Mathf.Abs(rig.position.y)<.15f,
                    "Walk did not reach requested horizontal speed on solid ground");
                Call("StepWalking",Vector2.zero,1.8f,.02f);
                Check(Get<Vector3>("walkingVelocity").z>0 && Get<Vector3>("walkingVelocity").z<1.8f,"Walking did not brake gradually");
                for(int i=0;i<16;i++)Call("StepWalking",Vector2.zero,1.8f,.02f);
                var before=rig.position;
                eye.localPosition+=Vector3.right*.17f;
                Call("StepWalking",Vector2.zero,1.8f,.02f);
                Check(Mathf.Abs(rig.position.x-before.x)<.02f,"Free room-scale step moved the tracking origin");
                eye.localPosition+=Vector3.right*.90f;
                Call("StepWalking",Vector2.zero,1.8f,.02f);
                Check(eye.position.x<wall.transform.position.x-.17f && rig.position.x<before.x-.15f,
                    "Room-scale head passed through a solid wall");
                Vector3 pivot=eye.position;
                Set("menuSmoothTurn",false);Set("menuSnapAngle",30f);Set("snapReady",true);
                Call("StepTurn",Vector2.right,.02f);Call("StepTurn",Vector2.right,.02f);
                Check(Quaternion.Angle(rig.rotation,Quaternion.Euler(0,30,0))<.05f,"Held snap repeated");
                Call("StepTurn",Vector2.zero,.02f);Call("StepTurn",Vector2.left,.02f);
                Set("menuSmoothTurn",true);
                Set("walkingVelocity",Vector3.forward*1.4f);
                for(int i=0;i<10;i++)Call("StepTurn",Vector2.right,.02f);
                Check((Get<Vector3>("walkingVelocity")-rig.forward*1.4f).sqrMagnitude<.0001f,
                    "Simultaneous walking and turning lost forward speed");
                Check(Quaternion.Angle(rig.rotation,Quaternion.Euler(0,9.6f,0))<.06f &&
                    Vector3.Distance(pivot,eye.position)<.002f,"Turning shifted the measured head, tilted the horizon, or lost signed yaw");
                Debug.Log("[Foundation] Grounded acceleration/braking, free and obstructed room-scale movement, snap hysteresis, smooth pivot, and bilateral skinned/optical hand regressions passed.");
            }
            finally
            {
                walker.enabled=false;rig.SetPositionAndRotation(start,direction);walker.enabled=true;
                eye.SetLocalPositionAndRotation(originalEye,originalLook);Set("walkingVelocity",Vector3.zero);Set("roomHeadKnown",false);
                Set("hardwareXR",wasXR);Set("menuSnapAngle",angle);Set("menuSmoothTurn",smooth);
                UnityEngine.Object.Destroy(floor);UnityEngine.Object.Destroy(wall);
            }
        }

        static void TestDispatch(FoundationWorld world,GameObject panel)
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var type=typeof(FoundationWorld);
            object Call(string name,params object[] args)=>type.GetMethod(name,flags).Invoke(world,args);
            T Field<T>(string name)=>(T)type.GetField(name,flags).GetValue(world);
            var pieces=Field<List<SiteObject>>("pieces");
            Check(Field<string>("notice").Length>0 && !Field<bool>("unreadableSlot"),"Legacy slot did not open");
            void Button(string caption)=>panel.GetComponentsInChildren<SiteAction>().First(x=>x.Caption==caption).Run();
            void OpenOrders(){
                if(!panel.activeSelf)world.SendMessage("ToggleMenuUI");
                if(panel.GetComponentsInChildren<SiteAction>().Any(a=>a.Caption=="PLAY"))Button("PLAY");Button("WORK ORDERS");
            }
            void Inspect(int expected){
                if(!panel.activeSelf)OpenOrders();
                Button("REQUEST INSPECTION");Check(Field<int>("signedOrders")==expected,"Inspection count mismatch "+expected);
            }
            SiteObject Stock(StockKind kind,Vector3 size,Vector3 location)=>(SiteObject)Call("Spawn",kind,size,location,Quaternion.identity,null);
            void Use(ToolKind tool,Collider collider,Vector3 point)
            {
                var equipped=Field<List<SiteObject>>("tools").Single(t=>t.Tool==tool);
                type.GetField("held",flags).SetValue(world,equipped);
                Physics.SyncTransforms();
                Check(collider.Raycast(new Ray(point+Vector3.up*5,Vector3.down),out var hit,10),"Tool ray missed "+tool);
                Call("Use",(RaycastHit?)hit);
            }
            OpenOrders();Button("ACCEPT ORDER");Inspect(0);Button("RETURN TO SITE");
            var cam=Camera.main;
            var controller=cam.GetComponentInParent<CharacterController>();
            var rack=UnityEngine.Object.FindObjectsByType<SiteAction>(FindObjectsSortMode.None).Single(a=>a.Caption=="Order timber");
            controller.enabled=false;
            controller.transform.position+=new Vector3(15,0,0);
            rack.Run();
            Check(!UnityEngine.Object.FindObjectsByType<SiteAction>(FindObjectsSortMode.None).Any(a=>a.Caption=="1.2 m"),"Distant rack accepted order");
            controller.transform.position+=rack.transform.position-cam.transform.position;
            controller.enabled=true;
            rack.Run();
            UnityEngine.Object.FindObjectsByType<SiteAction>(FindObjectsSortMode.None).Single(a=>a.Caption=="1.2 m").Run();
            var timber=pieces.Single();
            Check(timber.Stock==StockKind.Timber && Mathf.Abs(timber.Extents.x-1.2f)<.001f,"Incorrect timber delivery");
            var box=timber.GetComponentInChildren<Collider>();
            Use(ToolKind.Pencil,box,timber.transform.position+Vector3.right*.2f);
            Use(ToolKind.HandSaw,box,timber.transform.position);
            var rail=pieces.First(p=>p.Stock==StockKind.Timber && p.Marks.Count>0);
            Use(ToolKind.Hammer,rail.GetComponentInChildren<Collider>(),rail.transform.position);
            Inspect(1);
            Button("ACCEPT ORDER");
            var steel=Stock(StockKind.Steel,new Vector3(1.2f,.05f,.05f),new Vector3(9,1,5));
            Stock(StockKind.Steel,new Vector3(.6f,.05f,.05f),steel.transform.position+Vector3.forward*.07f);
            Use(ToolKind.Welder,steel.GetComponentInChildren<Collider>(),steel.transform.position);Inspect(2);
            Button("ACCEPT ORDER");
            var size=new Vector3(.20f,.065f,.10f);
            var mid=Stock(StockKind.Brick,size,new Vector3(9,1,6));
            var left=Stock(StockKind.Brick,size,mid.transform.position-Vector3.right*.21f);
            Use(ToolKind.Trowel,left.GetComponentInChildren<Collider>(),left.transform.position);
            var right=Stock(StockKind.Brick,size,mid.transform.position+Vector3.right*.21f);
            Use(ToolKind.Trowel,right.GetComponentInChildren<Collider>(),right.transform.position);Inspect(3);
            Button("ACCEPT ORDER");
            var terrain=UnityEngine.Object.FindFirstObjectByType<TerrainCollider>();
            for(int i=0;i<3;i++){
                var point=new Vector3(-7+i,0,-3);
                Use(ToolKind.Shovel,terrain,point);
                int before=pieces.Count;Use(ToolKind.ConcreteBucket,terrain,point);
                Check(pieces.Count==before,"An empty legacy bucket minted a new footing");
                // Old saves contain solid pre-mixer pads with no curing record.
                var oldPad=Stock(StockKind.Concrete,new Vector3(.50f,.12f,.50f),point+Vector3.up*.062f);
                oldPad.Body.isKinematic=true;
            }
            Inspect(4);
            int count=pieces.Count;
            Button("BACK");Button("WORKSHOPS");Button("START HERE");
            Check(Field<int>("workshopSlot")==1 && pieces.Count==0,"New workshop retained old construction");
            Button("WORKSHOPS");Button("LOAD");Check(pieces.Count==count && Field<int>("signedOrders")==4,"Slot round trip lost job/world state");
            string path=Path.Combine(Field<string>("saveDirectory"),"foundation-world-v1.json");
            Button("WORKSHOPS");Button("LOAD");Button("KEEP WORKING");
            Check(pieces.Count==count && Field<int>("signedOrders")==4,"Cancelled reload changed site");
            File.WriteAllText(path,"invalid");
            Check(!(bool)Call("ReadWorkshop",0,false) && pieces.Count==count,"Damaged save replaced active workshop");
            Button("USE BACKUP");Button("RELOAD SITE");
            Check(Field<bool>("restoredBackup") && Field<int>("signedOrders")==4,"Backup recovery failed");
            var fixture=new WorldData();
            for(int i=0;i<399;i++)
            {
                fixture.Pieces.Add(new PieceData{Id="load-"+i,Stock=StockKind.Brick,Position=new Vector3(-15+(i%20)*.3f,1,-15+(i/20)*.3f),Size=size,Rotation=Quaternion.identity});
            }
            var legacyJson=JsonUtility.ToJson(fixture).Replace("\"WasCut\":false,","").Replace("\"SignedOrders\":0,","").Replace("\"OrderAccepted\":false,","");
            Check(!legacyJson.Contains("WasCut") && !legacyJson.Contains("SignedOrders") && !legacyJson.Contains("OrderAccepted"),"Legacy fixture contains new fields");
            File.WriteAllText(Path.Combine(Field<string>("saveDirectory"),"foundation-workshop-3.json"),legacyJson);
            var timer=System.Diagnostics.Stopwatch.StartNew();
            Check((bool)Call("ReadWorkshop",2,false) && pieces.Count==399,"Populated legacy-format world failed");
            long loadMs=timer.ElapsedMilliseconds;
            Call("SpawnPieces",StockKind.Brick,size,1,new Vector3(15,1,15));
            Call("SpawnPieces",StockKind.Brick,size,1,new Vector3(14,1,15));
            Check(pieces.Count==400,"Piece limit allowed excess material or rejected last free space");
            timer.Restart();Check((bool)Call("TrySaveWorkshop"),"Full workshop save failed");
            Debug.Log($"[Foundation] Editor capacity check: loaded 399 pieces in {loadMs} ms; saved 400 pieces in {timer.ElapsedMilliseconds} ms; rejected piece 401.");
            Debug.Log("[Foundation] Four work orders passed through menu actions and tool hit handlers. Legacy slot, failed inspection, signed progression, separate new site, reload and backup recovery passed.");
        }

        static void Tick()
        {
            if(InputState.currentUpdateType!=InputUpdateType.Dynamic || !SessionState.GetBool(Run,false)||!EditorApplication.isPlaying)return;
            if(started==0)started=EditorApplication.timeSinceStartup;
            if(EditorApplication.timeSinceStartup-started<2)return;
            int result=1;
            try{
                var cam=Camera.main;
                Check(cam!=null,"Workshop camera missing");
                var suit=cam.GetComponentInParent<CharacterController>().transform.Find("Workshop coveralls");
                var slab=UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Single(c=>c.name=="Concrete slab");
                Check(slab.Raycast(new Ray(new Vector3(0,1,2.2f),Vector3.down),out var floorHit,1.5f) &&
                    floorHit.normal.y>.99f && Mathf.Abs(floorHit.point.y-.12f)<.02f,"Garage landing surface lost its slab collider");
                var panel=GameObject.Find("Foundation | Workbench menu");
                Check(suit && panel,"Startup rig or menu missing");
                SiteAction Button(string label)=>panel.GetComponentsInChildren<SiteAction>().Single(x=>x.Caption==label);
                Check(Vector3.Dot(cam.transform.forward,(panel.transform.position-cam.transform.position).normalized)>.98f,"First-run menu outside view");
                Button("SET SEATED").Run();
                Check(PlayerPrefs.GetInt(Seat)==1 && Mathf.Abs(cam.transform.localPosition.y-1.18f)<.001f,"Seated fit failed");
                Button("HEIGHT").Run();Button("SET STANDING").Run();
                Check(PlayerPrefs.GetInt(Seat)==0 && Mathf.Abs(cam.transform.localPosition.y-1.65f)<.001f,"Standing fit failed");
                Button("HEIGHT").Run();Button("RESET FIT").Run();
                Check(!PlayerPrefs.HasKey(Height) && !PlayerPrefs.HasKey(Seat),"Reset failed");
                Button("CLOSE").Run();
                var world=UnityEngine.Object.FindFirstObjectByType<FoundationWorld>();
                foreach(int yaw in new[]{0,90,180,270}){
                    cam.transform.localRotation=Quaternion.Euler(0,yaw,0);
                    world.SendMessage("ToggleMenuUI");
                    Check(panel.activeSelf && Vector3.Dot(cam.transform.forward,(panel.transform.position-cam.transform.position).normalized)>.98f,"Reopened panel behind player");
                    Button("CLOSE").Run();
                }
                cam.transform.localRotation=Quaternion.Euler(84,0,0);
                world.SendMessage("UpdateWorkSuit");
                var planes=GeometryUtility.CalculateFrustumPlanes(cam);
                var bodyRenderers=suit.GetComponentsInChildren<SkinnedMeshRenderer>();
                Check(bodyRenderers.Length>0,"Skinned body missing");
                Check(bodyRenderers.Any(mesh=>mesh.enabled && GeometryUtility.TestPlanesAABB(planes,mesh.bounds)),"Skinned body outside look-down view");
                TestCenterEye(cam,world);
                TestDispatch(world,panel);
                Debug.Log("[Foundation] Workshop Play Mode passed: first-run setup, seated and standing fit, reset, four menu reopens, skinned body look-down bounds.");
                result=0;
            }catch(Exception ex){Debug.LogException(ex);}
            finally{
                float height=SessionState.GetFloat(Run+"Height",-1);
                int seat=SessionState.GetInt(Run+"Seat",-1);
                if(height<0)PlayerPrefs.DeleteKey(Height);else PlayerPrefs.SetFloat(Height,height);
                if(seat<0)PlayerPrefs.DeleteKey(Seat);else PlayerPrefs.SetInt(Seat,seat);
                PlayerPrefs.Save();SessionState.SetBool(Run,false);
                SessionState.EraseString("Foundation.testSaveDirectory");
                EditorApplication.Exit(result);
            }
        }
    }
}
