using System.Collections.Generic;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed class WorkshopVehicleState : MonoBehaviour
    {
        public float Soil, ActionStarted=-100, VisualPhase;
        public bool Tipping, Digging;
        public Transform Slew, MovingFrame, Dipper, Bucket, Cargo;
        public AudioSource Engine;
        public float AimYaw, AimPitch;
        public readonly List<Transform> Wheels=new(6);
    }

    public sealed partial class FoundationWorld
    {
        const int ExcavatorMaterialId=24,DumpTruckMaterialId=25;
        static readonly Vector3 ExcavatorSize=new(1.15f,2.20f,3.32f),DumpTruckSize=new(1.68f,2.17f,5.30f);
        const float TruckSoilCapacity=MaxShovelLoad*6f;
        SiteObject workshopDriver;
        readonly RaycastHit[] vehicleSweep=new RaycastHit[24];
        Material vehicleEnamel,vehicleGlass,vehicleSoil,vehicleWhite,vehicleAmber,vehicleRed;
        static readonly Vector3 TruckBedFloor=new(0,-.225f,-.90f);
        static readonly Vector3 TruckBedHinge=new(0,-.274f,-2.396f);
        Mesh vehicleSoilMesh;
        AudioClip diggerDiesel,tipperDiesel;
        bool WorkshopVehicleOccupied=>workshopDriver;
        static bool WorkshopMachine(StockKind kind)=>kind==StockKind.Excavator || kind==StockKind.DumpTruck;
        static string WorkshopMachineModel(StockKind kind)=>kind==StockKind.Excavator?"excavator_innerscene_cc0":"dump_truck_innerscene_cc0";
        static WorkshopVehicleState WorkshopMachineState(SiteObject item)=>item && !item.IsTool && WorkshopMachine(item.Stock)?item.GetComponent<WorkshopVehicleState>():null;
        bool BuildWorkshopVehicle(Transform root,StockKind stock,Vector3 size,bool collision)
        {
            bool excavator=stock==StockKind.Excavator;
            if(!PlaceImported(WorkshopMachineModel(stock),root,Vector3.zero,size,Quaternion.identity,out _,true))return false;
            vehicleEnamel??=Shaded("Construction amber enamel",new Color(.88f,.45f,.092f),.24f);
            vehicleGlass??=Shaded("Cab tinted glass",new Color(.086f,.19f,.23f),.74f);
            vehicleWhite??=Shaded("Work truck warm paint",new Color(.79f,.80f,.75f),.30f);
            vehicleAmber??=Shaded("Amber marker lights",new Color(1f,.399f,.031f),.66f);
            vehicleRed??=Shaded("Red marker lights",new Color(.67f,.041f,.02f),.66f);
            Transform Joint(string label,Transform parent,Vector3 pivot)
            {
                var joint=new GameObject(label).transform;
                joint.SetParent(parent,false);joint.position=root.TransformPoint(pivot);
                return joint;
            }
            // Fitted to the lugs and joint centres of the original Innerscene meshes.
            var slew=excavator?Joint("Cab slewing ring",root,new(.014f,-.464f,-.682f)):root;
            var axis=Joint(excavator?"Boom pivot":"Dumper tip hinge",slew,
                excavator?new(.220f,-.116f,-.174f):TruckBedHinge);
            var dipper=excavator?Joint("Dipper knuckle",axis,new(.220f,.955f,.644f)):null;
            var curl=excavator?Joint("Bucket wrist",dipper,new(.220f,-.454f,1.207f)):null;
            var wheels=new List<Transform>(6);
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true)){
                string name=renderer.name;
                renderer.sharedMaterial=name.EndsWith("_Dark")?dark:name.EndsWith("_Glass")?vehicleGlass:
                    name.EndsWith("_Metal")?steel:name.EndsWith("_Red")?vehicleRed:
                    name.EndsWith("_Amber")?vehicleAmber:name.EndsWith("_White")?vehicleWhite:vehicleEnamel;
                if(excavator && name.StartsWith("ArmStick_"))renderer.transform.SetParent(dipper,true);
                else if(excavator && name.StartsWith("Arm_"))renderer.transform.SetParent(axis,true);
                else if(excavator && name.StartsWith("Upper_"))renderer.transform.SetParent(slew,true);
                else if(excavator && name.StartsWith("Bucket_"))renderer.transform.SetParent(curl,true);
                else if(!excavator && name.StartsWith("Bed_"))renderer.transform.SetParent(axis,true);
                else if(!excavator && name.StartsWith("Wheel"))wheels.Add(renderer.transform);
            }
            if(!collision)return true;
            if(excavator){
                ExpandedCollider(root,new(0,-.79f,-.75f),new(size.x,.60f,1.60f));
                ExpandedCollider(root,new(0,-.20f,-.76f),new(size.x*.91f,.92f,1.24f));
            }else{
                ExpandedCollider(root,new(0,-.65f,0),new(size.x*.96f,.86f,size.z*.94f));
                ExpandedCollider(root,new(0,.06f,1.94f),new(size.x*.94f,1.18f,1.13f));
                var bottom=axis.InverseTransformPoint(root.TransformPoint(TruckBedFloor));
                ExpandedCollider(axis,bottom,new(1.28f,.055f,3.08f));
                ExpandedCollider(axis,bottom+new Vector3(-.655f,.43f,0),new(.052f,.85f,3.08f));
                ExpandedCollider(axis,bottom+new Vector3(.655f,.43f,0),new(.052f,.85f,3.08f));
                ExpandedCollider(axis,bottom+new Vector3(0,.42f,-1.52f),new(1.35f,.86f,.062f));
            }
            var state=root.gameObject.AddComponent<WorkshopVehicleState>();
            state.Slew=excavator?slew:null;state.MovingFrame=axis;state.Dipper=dipper;state.Bucket=curl;
            state.Wheels.AddRange(wheels);
            var cargo=new GameObject("Textured soil load");
            cargo.transform.SetParent(excavator?curl:axis,false);
            cargo.transform.position=root.TransformPoint(excavator?new(.220f,-.666f,1.306f):TruckBedFloor+Vector3.up*.045f);
            cargo.AddComponent<MeshFilter>().sharedMesh=WorkshopSoilLoadMesh();
            if(!vehicleSoil){
                vehicleSoil=Surface("brown_mud_dry",new(.37f,.27f,.20f),.08f,0,Vector2.one);
                var scanned=Resources.Load<Texture2D>("WorkshopScans/ReferenceDrySoil");
                if(scanned){vehicleSoil.mainTexture=scanned;vehicleSoil.color=Color.white;}
            }
            cargo.AddComponent<MeshRenderer>().sharedMaterial=vehicleSoil;
            cargo.SetActive(false);state.Cargo=cargo.transform;
            return true;
        }
        Mesh WorkshopSoilLoadMesh()
        {
            if(vehicleSoilMesh)return vehicleSoilMesh;
            const int width=14,length=28;
            var points=new List<Vector3>();var uv=new List<Vector2>();var faces=new List<int>();
            int Id(int x,int z)=>z*(width+1)+x;
            void Triangle(int i,int j,int k){faces.Add(i);faces.Add(j);faces.Add(k);}
            for(int z=0;z<=length;z++)for(int x=0;x<=width;x++){
                float u=x/(float)width,v=z/(float)length;
                float edge=Mathf.Max(Mathf.Abs(u*2f-1),Mathf.Abs(v*2f-1));
                float lumps=Mathf.PerlinNoise(u*9.6f+5,v*13.9f+7)*.20f+Mathf.PerlinNoise(u*29f+31,v*39f+12)*.10f;
                points.Add(new(u-.5f,.24f+.48f*(1-Mathf.SmoothStep(0,1,edge))+lumps,v-.5f));uv.Add(new(u*1.8f,v*4.2f));
                if(x<width && z<length){Triangle(Id(x,z),Id(x,z+1),Id(x+1,z));Triangle(Id(x+1,z),Id(x,z+1),Id(x+1,z+1));}
            }
            void Side(int from,int to){
                var a=points[from];var b=points[to];int n=points.Count;
                points.Add(a);points.Add(b);points.Add(new(a.x,0,a.z));points.Add(new(b.x,0,b.z));
                uv.Add(new(a.x+a.z,a.y));uv.Add(new(b.x+b.z,b.y));uv.Add(new(a.x+a.z,0));uv.Add(new(b.x+b.z,0));
                Triangle(n,n+1,n+2);Triangle(n+1,n+3,n+2);
            }
            for(int x=0;x<width;x++){Side(Id(x,0),Id(x+1,0));Side(Id(x+1,length),Id(x,length));}
            for(int z=0;z<length;z++){Side(Id(0,z+1),Id(0,z));Side(Id(width,z),Id(width,z+1));}
            vehicleSoilMesh=new Mesh{name="Textured, irregular soil cargo"};
            vehicleSoilMesh.SetVertices(points);vehicleSoilMesh.SetUVs(0,uv);vehicleSoilMesh.SetTriangles(faces,0);
            vehicleSoilMesh.RecalculateNormals();vehicleSoilMesh.RecalculateTangents();vehicleSoilMesh.RecalculateBounds();
            return vehicleSoilMesh;
        }
        static AudioClip VehicleDieselLoop(bool digger)
        {
            const int rate=22050;
            var samples=new float[rate*2];
            int rhythm=digger?23:32;
            for(int i=0;i<samples.Length;i++){
                float t=2*Mathf.PI*i/rate;
                var pulse=Mathf.Pow(.5f+.5f*Mathf.Sin(rhythm*t),4);
                var casing=Mathf.Sin(t*(rhythm*2))*.25f+Mathf.Sin(t*(rhythm*4))*.13f+Mathf.Sin(t*(rhythm*7))*.045f;
                var vibration=Mathf.Sin(t*(digger?109:151))*.09f+Mathf.Sin(t*(digger?206:229))*.04f;
                samples[i]=casing+vibration*(.6f+.4f*Mathf.Sin(t*3f))+pulse*Mathf.Sin(t*(rhythm*3))*.17f;
            }
            var clip=AudioClip.Create(digger?"Excavator diesel":"Tipper diesel",samples.Length,1,rate,false);
            clip.SetData(samples,0);return clip;
        }
        void UpdateVehicleAudio(SiteObject vehicle,WorkshopVehicleState state,float throttle,float hydraulic)
        {
            bool digger=vehicle.Stock==StockKind.Excavator;
            if(!state.Engine){
                state.Engine=vehicle.gameObject.AddComponent<AudioSource>();
                state.Engine.playOnAwake=false;state.Engine.loop=true;state.Engine.spatialBlend=.83f;
                state.Engine.rolloffMode=AudioRolloffMode.Logarithmic;
                state.Engine.minDistance=1.25f;state.Engine.maxDistance=16f;state.Engine.dopplerLevel=0;
                state.Engine.clip=digger?(diggerDiesel??=VehicleDieselLoop(true)):(tipperDiesel??=VehicleDieselLoop(false));
                state.Engine.volume=.12f;
            }
            var rpm=Mathf.Clamp01(throttle*.74f+hydraulic*.46f);
            state.Engine.pitch=Mathf.MoveTowards(state.Engine.pitch,.77f+rpm*.58f,Time.unscaledDeltaTime*1.9f);
            state.Engine.volume=Mathf.MoveTowards(state.Engine.volume,.12f+rpm*.20f,Time.unscaledDeltaTime*.85f);
            if(!state.Engine.isPlaying)state.Engine.Play();
        }

        float WorkshopMachineSoilForSave(SiteObject item){var state=WorkshopMachineState(item);return state?state.Soil:0;}
        static bool ValidWorkshopMachineCargo(PieceData p)
        {
            if(!WorkshopMachine(p.Stock))return p.WorkshopMachineSoil==0;
            bool excavator=p.Stock==StockKind.Excavator;
            return p.SupplyUnits==0 && (p.Size-(excavator?ExcavatorSize:DumpTruckSize)).sqrMagnitude<1e-6f &&
                float.IsFinite(p.WorkshopMachineSoil) && p.WorkshopMachineSoil>=0 &&
                p.WorkshopMachineSoil<=(excavator?MaxSingleScoop:TruckSoilCapacity)+SoilNoiseEpsilon &&
                Resources.Load<GameObject>("WorkshopModels/"+WorkshopMachineModel(p.Stock)+"/Mesh");
        }
        void RestoreWorkshopMachineCargo(SiteObject item,PieceData p)
        {
            var state=WorkshopMachineState(item);if(!state)return;
            state.Soil=p.WorkshopMachineSoil;
            RefreshWorkshopMachineCargo(item,state);
        }
        void RefreshWorkshopMachineCargo(SiteObject machine,WorkshopVehicleState state)
        {
            if(!state.Cargo)return;
            float capacity=machine.Stock==StockKind.Excavator?MaxSingleScoop:TruckSoilCapacity;
            float fill=Mathf.Clamp01(state.Soil/capacity);
            state.Cargo.gameObject.SetActive(state.Soil>SoilNoiseEpsilon);
            float footprint=Mathf.Lerp(.34f,1f,Mathf.Sqrt(fill));
            state.Cargo.localScale=machine.Stock==StockKind.Excavator?
                new Vector3(.34f*footprint,.14f*fill,.28f*footprint):new Vector3(1.16f*footprint,.66f*fill,2.93f*footprint);
        }
        bool CanLiftWorkshopMachine(SiteObject item)=>!item || item.IsTool || !WorkshopMachine(item.Stock);
        bool MoveWorkshopMachine(SiteObject vehicle, Vector2 move, float step)
        {
            if(step<=0 || move.sqrMagnitude<.025f)return false;
            var from=vehicle.transform.position;var heading=vehicle.transform.rotation;
            bool excavator=vehicle.Stock==StockKind.Excavator;
            float yawRate=excavator?42f:30f;
            // Trucks need some forward/reverse motion to steer; tracks can pivot gently in place.
            float steer=excavator?move.x:move.x*Mathf.Abs(move.y)*Mathf.Sign(move.y);
            Quaternion targetRotation=heading*Quaternion.Euler(0,yawRate*step*steer,0);
            var advance=targetRotation*Vector3.forward*move.y*(excavator?1.12f:1.96f)*step;
            var sample=from+advance;
            if(!TryGroundFloor(sample,out var y) || !OutdoorDigCentre(sample))return false;
            float targetY=y+vehicle.Extents.y*.5f+.012f;
            if(Mathf.Abs(targetY-from.y)>.23f)return false;
            Vector3 trackCentre=excavator?new(0,-.44f,-.65f):new(0,-.38f,0);
            Vector3 half=excavator?new(.56f,.44f,.92f):new(.81f,.49f,2.55f);
            if(advance.sqrMagnitude>1e-6f){
                int count=Physics.BoxCastNonAlloc(vehicle.transform.TransformPoint(trackCentre),half,advance.normalized,
                    vehicleSweep,targetRotation,advance.magnitude+.035f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if(count==vehicleSweep.Length)return false;
                for(int i=0;i<count;i++){
                    var hit=vehicleSweep[i];var collider=hit.collider;
                    if(!collider || collider==walker || collider is TerrainCollider || collider.transform.IsChildOf(vehicle.transform) ||
                       Mathf.Abs(hit.normal.y)>.57f)continue;
                    return false;
                }
            }
            // For both a pivot and translation, reject hull overlap with other props/workshop walls.
            var overlapCentre=new Vector3(sample.x,targetY,sample.z)+targetRotation*trackCentre;
            int overlaps=Physics.OverlapBoxNonAlloc(overlapCentre,half*.97f,materialDeliveryHits,targetRotation,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(overlaps==materialDeliveryHits.Length)return false;
            for(int i=0;i<overlaps;i++){
                var collider=materialDeliveryHits[i];
                if(!collider || collider==walker || collider is TerrainCollider || collider.transform.IsChildOf(vehicle.transform))continue;
                return false;
            }
            sample.y=Mathf.MoveTowards(from.y,targetY,step*1.65f);
            vehicle.transform.SetPositionAndRotation(sample,targetRotation);
            if(!excavator && advance.sqrMagnitude>1e-6f){
                var state=WorkshopMachineState(vehicle);
                if(state)foreach(var wheel in state.Wheels)if(wheel && wheel.TryGetComponent<Renderer>(out var render))
                    wheel.RotateAround(render.bounds.center,vehicle.transform.right,move.y*advance.magnitude/.36f*Mathf.Rad2Deg);
            }
            return true;
        }
        static Vector3 WorkshopMachineViewOffset(SiteObject vehicle)=>
            vehicle.Stock==StockKind.Excavator?new Vector3(-.16f,vehicle.Extents.y*.52f,-.57f):
                new Vector3(-.28f,vehicle.Extents.y*.55f,1.85f);
        void PositionWorkshopDriver()
        {
            if(!workshopDriver || !walker || !eyes)return;
            var anchor=workshopDriver.transform.TransformPoint(WorkshopMachineViewOffset(workshopDriver));
            var trackingOffset=eyes.position-walker.transform.position;
            // Keep orientation and tracked head motion untouched. The virtual lookout is above the cab.
            walker.transform.position=anchor-Vector3.up*Mathf.Clamp(trackingOffset.y,.55f,2.15f)-
                Vector3.ClampMagnitude(Vector3.ProjectOnPlane(trackingOffset,Vector3.up),.42f);
            verticalVelocity=0;walkingVelocity=Vector3.zero;
        }
        bool ExitWorkshopVehicle()
        {
            if(!workshopDriver)return false;
            var vehicle=workshopDriver;workshopDriver=null;
            var parked=WorkshopMachineState(vehicle);
            if(parked){ResetVehicleHydraulics(parked);parked.ActionStarted=-100;if(parked.Engine)parked.Engine.Stop();}
            if(atTitle || !walker)return true;
            Vector3 local=new(vehicle.Extents.x*.5f+.58f,0,-.22f);
            for(int i=0;i<4;i++){
                var safe=vehicle.transform.TransformPoint(i==0?local:i==1?new Vector3(-local.x,0,local.z):
                    new Vector3(0,0,(i==2?1:-1)*(vehicle.Extents.z*.5f+.65f)));
                if(!TryGroundFloor(safe,out var floor))continue;
                safe.y=floor+.05f;
                if(Physics.CheckCapsule(safe+Vector3.up*.37f,safe+Vector3.up*1.59f,.24f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
                TeleportTo(safe);Tell("Vehicle parked.");return true;
            }
            TeleportTo(stand+Vector3.up*.08f);Tell("Vehicle parked. Returned to the workshop because the cab was blocked.");return true;
        }
        static void ResetVehicleHydraulics(WorkshopVehicleState state)
        {
            state.MovingFrame.localRotation=Quaternion.identity;
            if(state.Slew)state.Slew.localRotation=Quaternion.identity;
            if(state.Dipper)state.Dipper.localRotation=Quaternion.identity;
            if(state.Bucket)state.Bucket.localRotation=Quaternion.identity;
            state.VisualPhase=0;
        }

        bool StepWorkshopVehicle(Vector2 move,bool idle)
        {
            if(!workshopDriver)return false;
            var state=WorkshopMachineState(workshopDriver);
            if(atTitle || CrewGuest || !workshopDriver.gameObject.activeInHierarchy || !state){
                if(state && state.Engine)state.Engine.Stop();
                workshopDriver=null;return false;
            }
            var age=Time.unscaledTime-state.ActionStarted;
            const float travel=.88f;
            if(age>=travel && state.VisualPhase!=0)ResetVehicleHydraulics(state);
            else if(age<travel){
                float u=Mathf.Clamp01(age/travel);
                float phase=Mathf.Sin(u*Mathf.PI);
                float curlPhase=Mathf.Sin(Mathf.Clamp01((u-.18f)/.82f)*Mathf.PI);
                state.VisualPhase=phase;
                if(workshopDriver.Stock==StockKind.Excavator){
                    state.Slew.localRotation=Quaternion.Euler(0,state.AimYaw*phase,0);
                    state.MovingFrame.localRotation=Quaternion.Euler((state.Digging?27f:-21f)*phase+state.AimPitch*phase,0,0);
                    state.Dipper.localRotation=Quaternion.Euler((state.Digging?24f:-15f)*Mathf.Sin(Mathf.Clamp01((u-.05f)/.95f)*Mathf.PI),0,0);
                    state.Bucket.localRotation=Quaternion.Euler((state.Digging?-51f:64f)*curlPhase,0,0);
                }else state.MovingFrame.localRotation=Quaternion.Euler(-39f*phase,0,0);
            }
            bool moving=!idle && age>=travel && MoveWorkshopMachine(workshopDriver,Vector2.ClampMagnitude(move,1f),Mathf.Min(Time.unscaledDeltaTime,.038f));
            UpdateVehicleAudio(workshopDriver,state,moving?Mathf.Clamp01(move.magnitude):0,state.VisualPhase);
            PositionWorkshopDriver();return true;
        }

        bool HandleWorkshopVehicleAim(RaycastHit? hit,bool pressed,bool blocked)
        {
            if(blocked || !pressed)return WorkshopVehicleOccupied;
            if(!workshopDriver){
                if(CrewGuest || atTitle || held || leftHeld || !hit.HasValue)return false;
                var vehicle=hit.Value.collider.GetComponentInParent<SiteObject>();
                var state=WorkshopMachineState(vehicle);if(!state)return HandleLadderExtension(hit.Value);
                if((hit.Value.point-eyes.position).sqrMagnitude>3.2f*3.2f){Tell("Move closer to the vehicle to board.");return true;}
                workshopDriver=vehicle;walkingVelocity=Vector3.zero;verticalVelocity=0;
                PositionWorkshopDriver();Feedback(.14f);
                Tell(vehicle.Stock==StockKind.Excavator?
                    "Left stick: drive. Trigger: dig or dump at what you aim at. X: leave.":
                    "Left stick: drive. Trigger: tip soil behind the truck. X: leave.");
                return true;
            }
            if(CrewGuest)return true;
            var driver=workshopDriver;var machine=WorkshopMachineState(driver);
            if(!machine || Time.unscaledTime-machine.ActionStarted<.88f)return true;
            if(driver.Stock==StockKind.DumpTruck){
                if(machine.Soil<=SoilNoiseEpsilon){Tell("Truck bed is empty. Load it from the excavator.");return true;}
                var target=driver.transform.TransformPoint(new Vector3(0,0,-driver.Extents.z*.5f-.54f));
                if(!TryGroundFloor(target,out float y)){Tell("Move the truck onto clear outdoor dirt first.");return true;}
                target.y=y;
                if(!TryDepositTruckSoil(driver,machine,target)){Tell("The ground behind the truck is blocked.");return true;}
                machine.ActionStarted=Time.unscaledTime;machine.Tipping=true;
                Tell(machine.Soil>SoilNoiseEpsilon?"Soil tipped. Pull trigger again for the rest.":"Dump truck emptied.");return true;
            }
            if(!hit.HasValue){Tell("Aim the excavator at dirt or at a nearby dump truck.");return true;}
            var point=hit.Value.point;
            Vector3 relative=driver.transform.InverseTransformPoint(point);
            if(relative.z<-.10f || relative.z>2.86f || Mathf.Abs(relative.x)>1.45f){Tell("Move the bucket closer to the target.");return true;}
            if(machine.Soil>SoilNoiseEpsilon){
                var target=hit.Value.collider.GetComponentInParent<SiteObject>();
                var truck=WorkshopMachineState(target);
                if(truck && target.Stock==StockKind.DumpTruck){
                    if(target.transform.InverseTransformPoint(point).z>1.45f){Tell("Aim at the truck's rear bed.");return true;}
                    if(!TransferWorkshopSoil(machine,truck)){Tell("That truck bed is full.");return true;}
                    RefreshWorkshopMachineCargo(target,truck);
                }else if(hit.Value.collider is TerrainCollider){
                    float moved=DepositSoil(point,machine.Soil,true);
                    if(moved<=SoilNoiseEpsilon){Tell("The bucket needs clear dirt to dump here.");return true;}
                    machine.Soil-=moved;
                }else{Tell("Aim at dirt or at the rear bed of a dump truck.");return true;}
                if(machine.Soil<=SoilNoiseEpsilon)machine.Soil=0;
                machine.Digging=false;
                PlayWorkshopCue(WorkshopCue.SoilDump,point);
                Tell(truck?"Bucket tipped into the truck.":"Bucket tipped onto the ground.");
            }else{
                if(!(hit.Value.collider is TerrainCollider) || !ExcavateAmount(point,true,false,out float scooped) || scooped<=SoilNoiseEpsilon){
                    Tell("The bucket needs exposed dirt to dig.");return true;
                }
                machine.Soil=Mathf.Min(MaxSingleScoop,scooped);machine.Digging=true;
                PlayWorkshopCue(WorkshopCue.SoilScoop,point);Tell("Bucket loaded. Aim at a truck bed or clear dirt, then pull trigger.");
            }
            machine.AimYaw=Mathf.Clamp(Mathf.Atan2(relative.x,Mathf.Max(.20f,relative.z+.65f))*Mathf.Rad2Deg,-47f,47f);
            machine.AimPitch=Mathf.Clamp(-relative.y*7f,-12f,12f);
            machine.ActionStarted=Time.unscaledTime;RefreshWorkshopMachineCargo(driver,machine);Feedback(.22f);crewRevision++;return true;
        }
        static bool TransferWorkshopSoil(WorkshopVehicleState from,WorkshopVehicleState to)
        {
            float moved=Mathf.Min(from.Soil,TruckSoilCapacity-to.Soil);
            if(moved<=SoilNoiseEpsilon)return false;
            to.Soil=Mathf.Min(TruckSoilCapacity,to.Soil+moved);
            from.Soil=Mathf.Max(0,from.Soil-moved);
            return true;
        }
        bool TryDepositTruckSoil(SiteObject truck,WorkshopVehicleState state,Vector3 point)
        {
            float moved=DepositSoil(point,Mathf.Min(MaxShovelLoad,state.Soil),true);
            if(moved<=SoilNoiseEpsilon)return false;
            state.Soil=Mathf.Max(0,state.Soil-moved);
            if(state.Soil<=SoilNoiseEpsilon)state.Soil=0;
            RefreshWorkshopMachineCargo(truck,state);
            PlayWorkshopCue(WorkshopCue.SoilDump,point);Feedback(.22f);crewRevision++;return true;
        }
    }
}
