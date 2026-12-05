#if FOUNDATION_CREW_TEST
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        void ExpandedWorkshopSmoke()
        {
            Require(SpawnOptionCount(5)==5 && SpawnOptionCount(7)==5 && SpawnOptionCount(11)==8,
                "Expanded catalog counts are missing.");
            for(int variant=0;variant<5;variant++){
                Require(ResolveSpawnSelection(5,variant,out var nail,out var nailSize) && nail==StockKind.Nail &&
                    ValidLooseFastenerSize(nail,nailSize),"Long nail failed spawn/save validation.");
                Require(ResolveSpawnSelection(7,variant,out var screw,out var screwSize) && screw==StockKind.Screw &&
                    ValidLooseFastenerSize(screw,screwSize),"Long screw failed spawn/save validation.");
            }
            Require(!ResolveSpawnSelection(20,4,out _,out _) && !CrewMaterialAllowed(-1,0),
                "Out-of-range material option was accepted.");
            Require(SpawnPaintIndex(11,3)==4 && SpawnPaintIndex(15,0)==PlasterFinish && ValidPaintColour(SpawnPaintIndex(11,7)),
                "Paint variants aliased the plaster finish.");
            foreach(int id in new[]{19,20,21,22}){
                Require(ResolveSpawnSelection(id,0,out var kind,out var dimensions),"Expanded stock unavailable: "+id);
                var piece=Spawn(kind,dimensions,new Vector3(-5,2,-4),Quaternion.identity);
                Require(piece.GetComponentInChildren<Renderer>() && piece.GetComponentInChildren<Collider>(),
                    "New stock must have visible geometry and collision: "+kind);
            }
            foreach(var tool in new[]{ToolKind.MeasuringTape,ToolKind.AngleGrinder})
                Require(tools.Any(t=>t && t.Tool==tool && t.PaletteManaged),"New licensed tool missing: "+tool);
            Require(ResolveSpawnSelection(WheelbarrowMaterialId,0,out var barrowKind,out var barrowSize) &&
                barrowKind==StockKind.Wheelbarrow && !CrewMaterialAllowed(WheelbarrowMaterialId,0),
                "Free host wheelbarrow missing or sent through the guest placement workflow.");
            var barrow=Spawn(barrowKind,barrowSize,new Vector3(-6,2,-3),Quaternion.identity);
            var shovel=tools.Single(t=>t.Tool==ToolKind.Shovel);
            SetShovelLoad(.035f,1,shovel);
            Require(TryLoadWheelbarrow(barrow.transform.TransformPoint(BarrowTrough),shovel) &&
                Mathf.Abs(WheelbarrowSoilForSave(barrow)-.035f)<.0001f && shovelLoad==0,
                "Wheelbarrow loading lost or duplicated soil from the shovel.");
            VerifyWorkshopMachines();
            var pipe=pieces.Single(p=>p.Stock==StockKind.MetalPipe);
            var trimmed=Spawn(StockKind.MetalPipe,new Vector3(.50f,pipe.Extents.y,pipe.Extents.z),new Vector3(-5,3,-4),Quaternion.identity);
            trimmed.WasCut=true;
            var hardware=pieces.Single(p=>p.Stock==StockKind.Hinge);
            var a=Spawn(StockKind.Plywood,PlywoodStockSize(0),new Vector3(-5,4,-4),Quaternion.identity);
            var b=Spawn(StockKind.Plywood,PlywoodStockSize(0),new Vector3(-5,4,-4.61f),Quaternion.identity);
            AddWorkshopHinge(hardware,a,b,new WorkshopHingeSave{Hardware=hardware.Id,Base=a.Id,Door=b.Id,
                BaseAnchor=new(0,0,-.305f),DoorAnchor=new(0,0,.305f),DoorAxis=Vector3.right});
            var saved=CaptureWorkshop();ValidateWorkshop(saved);RestoreWorkshop(saved);
            Require(Mathf.Abs(WheelbarrowSoilForSave(pieces.Single(p=>p.Stock==StockKind.Wheelbarrow))-.035f)<.0001f,
                "Wheelbarrow cargo failed save round trip.");
            var restoredTruck=pieces.Single(p=>p.Stock==StockKind.DumpTruck);
            Require(Mathf.Abs(WorkshopMachineSoilForSave(restoredTruck)-.18f)<.0001f,
                "Truck soil failed save/restore.");
            Require(workshopHinges.Count==1 && pieces.Single(p=>p.Id==saved.Hinges[0].Door).GetComponent<HingeJoint>(),
                "Hinge did not survive save round-trip.");
            Require(pieces.Any(p=>p.Stock==StockKind.MetalPipe && p.WasCut && Mathf.Abs(p.Extents.x-.50f)<.001f),
                "Cut pipe did not survive save round-trip.");
            ResetWorkshop();
        }
        void VerifyWorkshopMachines()
        {
            Require(ResolveSpawnSelection(ExcavatorMaterialId,0,out var excavator,out var excSize), "Excavator unavailable.");
            Require(ResolveSpawnSelection(DumpTruckMaterialId,0,out var truck,out var truckSize), "Dump truck unavailable.");
            Require(!CrewMaterialAllowed(ExcavatorMaterialId,0) && !CrewMaterialAllowed(DumpTruckMaterialId,0),"Guest vehicle authority bypass.");
            var a=Spawn(excavator,excSize,new Vector3(-12,2,-9),Quaternion.identity);
            var b=Spawn(truck,truckSize,new Vector3(-9,2,-11),Quaternion.identity);
            Require(a.Body.isKinematic && b.Body.isKinematic && !CanLiftWorkshopMachine(a) && !CanLiftWorkshopMachine(b),
                "Vehicle should be driven, not physically lifted.");
            var bucket=WorkshopMachineState(a);var bed=WorkshopMachineState(b);
            Require(bucket && bed && bucket.Bucket && bed.MovingFrame,"Vehicle model rig unavailable.");
            bucket.Soil=.18f;
            Require(TransferWorkshopSoil(bucket,bed) && Mathf.Abs(bed.Soil-.18f)<.0001f && bucket.Soil==0,
                "Excavator transfer lost or duplicated soil.");
            Require(!TransferWorkshopSoil(bucket,bed),"Empty bucket duplicated soil.");
        }
    }
}
#endif
