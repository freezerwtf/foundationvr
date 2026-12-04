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
            var pipe=pieces.Single(p=>p.Stock==StockKind.MetalPipe);
            var trimmed=Spawn(StockKind.MetalPipe,new Vector3(.50f,pipe.Extents.y,pipe.Extents.z),new Vector3(-5,3,-4),Quaternion.identity);
            trimmed.WasCut=true;
            var hardware=pieces.Single(p=>p.Stock==StockKind.Hinge);
            var a=Spawn(StockKind.Plywood,PlywoodStockSize(0),new Vector3(-5,4,-4),Quaternion.identity);
            var b=Spawn(StockKind.Plywood,PlywoodStockSize(0),new Vector3(-5,4,-4.61f),Quaternion.identity);
            AddWorkshopHinge(hardware,a,b,new WorkshopHingeSave{Hardware=hardware.Id,Base=a.Id,Door=b.Id,
                BaseAnchor=new(0,0,-.305f),DoorAnchor=new(0,0,.305f),DoorAxis=Vector3.right});
            var saved=CaptureWorkshop();ValidateWorkshop(saved);RestoreWorkshop(saved);
            Require(workshopHinges.Count==1 && pieces.Single(p=>p.Id==saved.Hinges[0].Door).GetComponent<HingeJoint>(),
                "Hinge did not survive save round-trip.");
            Require(pieces.Any(p=>p.Stock==StockKind.MetalPipe && p.WasCut && Mathf.Abs(p.Extents.x-.50f)<.001f),
                "Cut pipe did not survive save round-trip.");
            ResetWorkshop();
        }
    }
}
#endif
