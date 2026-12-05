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
            var barrowKind=StockKind.Wheelbarrow;var barrowSize=WheelbarrowSize;
            Require(!ResolveSpawnSelection(WheelbarrowMaterialId,0,out _,out _) &&
                barrowKind==StockKind.Wheelbarrow && !CrewMaterialAllowed(WheelbarrowMaterialId,0),
                "Retired wheelbarrow visible in the current spawn palette.");
            VerifyBulkBucketWorkflow();
            var barrow=Spawn(barrowKind,barrowSize,new Vector3(-6,2,-3),Quaternion.identity);
            var shovel=tools.Single(t=>t.Tool==ToolKind.Shovel);
            SetShovelLoad(.035f,1,shovel);
            Require(TryLoadWheelbarrow(barrow.transform.TransformPoint(BarrowTrough),shovel) &&
                Mathf.Abs(WheelbarrowSoilForSave(barrow)-.035f)<.0001f && shovelLoad==0,
                "Wheelbarrow loading lost or duplicated soil from the shovel.");
            VerifyConstructionSiteProps();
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
        void VerifyConstructionSiteProps()
        {
            foreach(int id in new[]{ConeMaterialId,BarrierMaterialId,ScaffoldMaterialId}){
                Require(ResolveSpawnSelection(id,0,out var stock,out var dimensions),"Licensed site prop unavailable: "+id);
                Require(SitePropLoaded(stock) && ValidExpandedStock(new PieceData{Stock=stock,Size=dimensions}),
                    "Site prop save validation did not match catalogue size: "+stock);
                var prop=Spawn(stock,dimensions,new Vector3(-8,5+id*.04f,-4),Quaternion.identity);
                Require(prop.GetComponentInChildren<MeshFilter>() && prop.GetComponentsInChildren<BoxCollider>().Length>=3,
                    "Licensed prop mesh or shape colliders missing: "+stock);
            }
            Require(ConeSize.y<.50f && ValidExpandedStock(new PieceData{Stock=StockKind.TrafficCone,Size=LegacyConeSize}),
                "Cone scale changed without preserving legacy saves.");
            var cone=pieces.Single(p=>p.Stock==StockKind.TrafficCone);
            Require(cone.GetComponentsInChildren<Renderer>().Any(x=>x.name.StartsWith("Dark") &&
                    x.bounds.center.y<cone.transform.position.y-.13f),
                "Traffic cone base is not planted below the tip.");
            var scaffold=pieces.Single(p=>p.Stock==StockKind.Scaffold);
            Require(CanCrewPlaceSharedStock(ScaffoldMaterialId,0,false) &&
                    CanCrewPlaceSharedStock(21,0,false) && CanCrewPlaceSharedStock(32,0,false) &&
                    !CanCrewPlaceSharedStock(ScaffoldMaterialId,99,false),
                "Site stock must be free and still reject invalid variants.");
            for(int group=0;group<FoundationWardrobeNames.Length;group++){
                for(int variant=0;variant<FoundationWardrobeNames[group].Length;variant++)
                    Require(CanEquipFoundationFinish(group,variant),"A wardrobe variant was not free.");
                Require(!CanEquipFoundationFinish(group,FoundationWardrobeNames[group].Length),"Invalid wardrobe variant was accepted.");
            }
            Require(CanWriteWorldSlot(0) && CanWriteWorldSlot(29) && !CanWriteWorldSlot(30),
                "All existing world slots must be free without changing save bounds.");
            var scaffoldRung=ScaffoldLadderCentre+ScaffoldLadderFacing*new Vector3(0,LadderRungY(LadderSectionHeight,4),0);
            Require(OnExtendableLadderRung(scaffold,scaffoldRung) &&
                    !OnExtendableLadderRung(scaffold,Vector3.zero),
                "Scaffold climb grip is not aligned with the end ladder.");
            var extension=Spawn(StockKind.Ladder,LadderSize(1),new Vector3(-7,5,-4),Quaternion.identity);
            Require(extension.GetComponentsInChildren<BoxCollider>().Length==22 &&
                OnExtendableLadderRung(extension,new Vector3(0,LadderRungY(2.10f,8)+.45f,0)),
                "Extended ladder visual or upper rung grip missing.");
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
            Require(bucket && bed && bucket.Bucket && bucket.Slew && bucket.Dipper && bed.MovingFrame &&
                bucket.Bucket.parent==bucket.Dipper && bucket.Dipper.parent==bucket.MovingFrame &&
                bucket.MovingFrame.parent==bucket.Slew,"Independent vehicle joints unavailable.");
            Require(bucket.Slew.GetComponentsInChildren<Renderer>(true).Any(r=>r.name.StartsWith("Upper_")) &&
                bucket.MovingFrame.GetComponentsInChildren<Renderer>(true).Any(r=>r.name.StartsWith("Arm_")) &&
                bucket.Dipper.GetComponentsInChildren<Renderer>(true).Any(r=>r.name.StartsWith("ArmStick_")) &&
                bucket.Bucket.GetComponentsInChildren<Renderer>(true).Any(r=>r.name.StartsWith("Bucket_")) &&
                bed.MovingFrame.GetComponentsInChildren<Renderer>(true).Any(r=>r.name.StartsWith("Bed_")) && bed.Wheels.Count==6,
                "Imported vehicle joints are not connected to the corresponding visible parts.");
            Require(bed.Cargo.GetComponent<MeshFilter>().sharedMesh.vertexCount==771,
                "Truck bed is missing the textured packed-soil shape.");
            bucket.Soil=.18f;
            Require(TransferWorkshopSoil(bucket,bed) && Mathf.Abs(bed.Soil-.18f)<.0001f && bucket.Soil==0,
                "Excavator transfer lost or duplicated soil.");
            Require(!TransferWorkshopSoil(bucket,bed),"Empty bucket duplicated soil.");
        }
    }
}
#endif
