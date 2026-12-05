using System.Collections.Generic;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed class WorkshopVehicleState : MonoBehaviour
    {
        public float Soil, ActionStarted=-100, VisualPhase;
        public bool Tipping, Digging;
        public Transform MovingFrame, Bucket, Cargo;
        public readonly List<Transform> Wheels=new(6);
    }

    public sealed partial class FoundationWorld
    {
        const int ExcavatorMaterialId=24,DumpTruckMaterialId=25;
        static readonly Vector3 ExcavatorSize=new(1.15f,2.20f,3.32f),DumpTruckSize=new(1.68f,2.17f,5.30f);
        const float TruckSoilCapacity=MaxShovelLoad*6f;
        SiteObject workshopDriver;
        readonly RaycastHit[] vehicleSweep=new RaycastHit[24];
        Material vehicleEnamel,vehicleGlass;
        bool WorkshopVehicleOccupied=>workshopDriver;
        static bool WorkshopMachine(StockKind kind)=>kind==StockKind.Excavator || kind==StockKind.DumpTruck;
        static string WorkshopMachineModel(StockKind kind)=>kind==StockKind.Excavator?"excavator_cc0":"dump_truck_cc0";
        static WorkshopVehicleState WorkshopMachineState(SiteObject item)=>item && !item.IsTool && WorkshopMachine(item.Stock)?item.GetComponent<WorkshopVehicleState>():null;
        bool BuildWorkshopVehicle(Transform root,StockKind stock,Vector3 size,bool collision)
        {
            bool excavator=stock==StockKind.Excavator;
            if(!PlaceImported(WorkshopMachineModel(stock),root,Vector3.zero,size,Quaternion.identity,out _,true))return false;
            vehicleEnamel??=Shaded("Construction amber enamel",new Color(.88f,.45f,.092f),.24f);
            vehicleGlass??=Shaded("Cab tinted glass",new Color(.086f,.19f,.23f),.74f);
            var axis=new GameObject(excavator?"Excavator boom pivot":"Dumper rear tip hinge").transform;
            axis.SetParent(root,false);axis.localPosition=excavator?new(.066f,.18f,-.48f):new(0,-.42f,-2.42f);
            var curl=new GameObject("Excavator bucket hinge").transform;
            curl.SetParent(axis,false);
            curl.position=root.TransformPoint(new(.064f,-.69f,1.43f));
            var wheels=new List<Transform>(6);
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true)){
                string name=renderer.name;
                bool tyre=name.Contains("Wheel") || name.Contains("Tracks");
                renderer.sharedMaterial=tyre?dark:name.Contains("Glass")?vehicleGlass:
                    name.Contains("Frame") || name.Contains("Axle") || name.Contains("Bumper") || name.Contains("Bucket")?steel:vehicleEnamel;
                if(excavator && name.Contains("Vehicle_Arm"))renderer.transform.SetParent(axis,true);
                else if(excavator && name.Contains("Vehicle_Bucket"))renderer.transform.SetParent(curl,true);
                else if(!excavator && name.Contains("Vehicle_Bed"))renderer.transform.SetParent(axis,true);
                else if(!excavator && name.Contains("Vehicle_Wheel"))wheels.Add(renderer.transform);
            }
            if(!excavator){
                // Preserve the artist's headboard and ribs around a hollow payload bed.
                var whole=axis.InverseTransformPoint(root.TransformPoint(new Vector3(0,-.36f,-.56f)));
                ExpandedBox(axis,"Open tipper bed floor",whole,new(size.x*.965f,.055f,4.10f),vehicleEnamel,false);
                ExpandedBox(axis,"Tipper left wall",whole+new Vector3(-.784f,.32f,0),new(.052f,.63f,4.10f),vehicleEnamel,false);
                ExpandedBox(axis,"Tipper right wall",whole+new Vector3(.784f,.32f,0),new(.052f,.63f,4.10f),vehicleEnamel,false);
                ExpandedBox(axis,"Tipper tailgate",whole+new Vector3(0,.31f,-2.04f),new(1.57f,.61f,.062f),vehicleEnamel,false);
            }
            if(!collision)return true;
            if(excavator){
                ExpandedCollider(root,new(0,-.79f,-.75f),new(size.x,.60f,1.60f));
                ExpandedCollider(root,new(0,-.20f,-.76f),new(size.x*.91f,.92f,1.24f));
            }else{
                ExpandedCollider(root,new(0,-.65f,0),new(size.x*.96f,.86f,size.z*.94f));
                ExpandedCollider(root,new(0,.06f,1.94f),new(size.x*.94f,1.18f,1.13f));
                ExpandedCollider(root,new(0,-.04f,-.61f),new(size.x*.97f,.68f,4.08f));
            }
            var state=root.gameObject.AddComponent<WorkshopVehicleState>();
            state.MovingFrame=axis;state.Bucket=excavator?curl:null;state.Wheels.AddRange(wheels);
            var cargo=GameObject.CreatePrimitive(PrimitiveType.Sphere);cargo.name="Machine soil load";cargo.transform.SetParent(excavator?curl:axis,false);
            cargo.transform.position=root.TransformPoint(excavator?new(.064f,-.73f,1.45f):new(0,-.15f,-.60f));
            var collider=cargo.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
            cargo.GetComponent<Renderer>().sharedMaterial=dirt;cargo.SetActive(false);state.Cargo=cargo.transform;
            return true;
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
            state.Cargo.localScale=machine.Stock==StockKind.Excavator?
                new Vector3(.30f,.083f*fill,.19f):new Vector3(1.45f,.59f*fill,3.74f);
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
            vehicle.Stock==StockKind.Excavator?new Vector3(-.26f,vehicle.Extents.y*.52f,-.32f):
                new Vector3(-.35f,vehicle.Extents.y*.55f,1.91f);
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
            if(parked){parked.MovingFrame.localRotation=Quaternion.identity;if(parked.Bucket)parked.Bucket.localRotation=Quaternion.identity;parked.VisualPhase=0;parked.ActionStarted=-100;}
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
        bool StepWorkshopVehicle(Vector2 move,bool idle)
        {
            if(!workshopDriver)return false;
            if(atTitle || CrewGuest || !workshopDriver.gameObject.activeInHierarchy){workshopDriver=null;return false;}
            var state=WorkshopMachineState(workshopDriver);
            if(!state){workshopDriver=null;return false;}
            var age=Time.unscaledTime-state.ActionStarted;
            if(age>=.75f && state.VisualPhase!=0){
                state.MovingFrame.localRotation=Quaternion.identity;
                if(state.Bucket)state.Bucket.localRotation=Quaternion.identity;
                state.VisualPhase=0;
            }else if(age<.75f){
                float phase=Mathf.Sin(Mathf.Clamp01(age/.75f)*Mathf.PI);state.VisualPhase=phase;
                if(workshopDriver.Stock==StockKind.Excavator){
                    state.MovingFrame.localRotation=Quaternion.Euler((state.Digging?30f:-19f)*phase,0,0);
                    if(state.Bucket)state.Bucket.localRotation=Quaternion.Euler((state.Digging?-34f:55f)*phase,0,0);
                }else state.MovingFrame.localRotation=Quaternion.Euler(-35f*phase,0,0);
            }
            if(!idle && age>=.75f)MoveWorkshopMachine(workshopDriver,Vector2.ClampMagnitude(move,1f),Mathf.Min(Time.unscaledDeltaTime,.038f));
            PositionWorkshopDriver();return true;
        }
        bool HandleWorkshopVehicleAim(RaycastHit? hit,bool pressed,bool blocked)
        {
            if(blocked || !pressed)return WorkshopVehicleOccupied;
            if(!workshopDriver){
                if(CrewGuest || atTitle || held || leftHeld || !hit.HasValue)return false;
                var vehicle=hit.Value.collider.GetComponentInParent<SiteObject>();
                var state=WorkshopMachineState(vehicle);if(!state)return false;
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
            if(!machine || Time.unscaledTime-machine.ActionStarted<.75f)return true;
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
