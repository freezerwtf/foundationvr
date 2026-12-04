#if FOUNDATION_CREW_TEST
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        void ToolUpdateSmoke()
        {
            ResetWorkshop();
            var drill=tools.Single(t=>t.Tool==ToolKind.Drill);
            Require(toolSwitches.ContainsKey(drill) && !ToolAlternate(drill),"Drill did not start in forward");
            var board=Spawn(StockKind.Timber,new Vector3(1,.055f,.135f),new Vector3(-4,1.055f,-4),Quaternion.identity);
            var backing=Spawn(StockKind.Timber,new Vector3(1,.055f,.135f),new Vector3(-4,1,-4),Quaternion.identity);
            var screw=Spawn(StockKind.Screw,ScrewStockSize(1),board.transform.position,Quaternion.identity);
            screw.Body.isKinematic=true;screw.Body.detectCollisions=false;
            var placement=new PlacedNail{Board=board,Nail=screw,LocalPoint=Vector3.up*.0275f,
                LocalNormal=Vector3.up,LocalDriveAxis=Vector3.up};
            placedNails.Add(screw.Id,placement);UpdatePlacedNailPose(placement);Physics.SyncTransforms();
            var rotation=Quaternion.FromToRotation(Vector3.forward,Vector3.down);
            void TurnScrew()
            {
                drill.transform.SetPositionAndRotation(FastenerHead(placement)-rotation*DrillLocalTip(drill),rotation);
                UpdatePhysicalScrews(drill,true,.05f);
            }
            for(int i=0;i<24;i++)TurnScrew();
            Require(placement.DriveProgress>=1 && joints.Exists(j=>SameFastenerPair(j,board,backing)),"Forward drill did not attach the boards");
            Take(drill,ref held);
            Require(UpdateToolModeInputs(true,true,false,false,false) && ToolAlternate(drill),"B did not switch the held drill, or triggered Recall");
            UpdateToolModeInputs(true,true,false,false,false);
            Require(ToolAlternate(drill),"Holding the button toggled repeatedly");
            UpdateToolModeInputs(true,false,false,false,false);
            for(int i=0;i<24 && placedNails.ContainsKey(screw.Id);i++)TurnScrew();
            Require(!placedNails.ContainsKey(screw.Id) && !screw.Body.isKinematic && screw.Body.detectCollisions &&
                !joints.Exists(j=>SameFastenerPair(j,board,backing)),"Reverse failed to detach and free the screw");
            Release(ref held);

            Require(TryHeldStockEntry(new Vector3(0,1,0),new Vector3(0,-1,0),Vector3.one*.1f,out var hit) &&
                Mathf.Abs(hit-.45f)<.002f && !TryHeldStockEntry(new Vector3(.3f,1,0),new Vector3(.3f,-1,0),Vector3.one*.1f,out _),
                "Held-stock swept solid collision did not distinguish contact from a miss");

            var trowel=tools.Single(t=>t.Tool==ToolKind.BrickTrowel);
            var mortar=Spawn(StockKind.MortarBucket,MortarBucketSize,new Vector3(-5,1,-4),Quaternion.identity);
            var brick=Spawn(StockKind.Brick,new Vector3(.20f,.065f,.10f),new Vector3(-5,1,-5),Quaternion.identity);
            trowel.transform.SetPositionAndRotation(mortar.PaintFill.position- trowel.WorkingTip.localPosition,Quaternion.identity);
            UpdatePhysicalMasonry(trowel,null,false,false);
            Require(trowel.PaintCharge==MortarBedCapacity && mortar.SupplyUnits==MortarBucketCapacity-MortarBedCapacity,
                "Bricklaying trowel did not collect one measured load");
            trowel.transform.position=brick.transform.position+Vector3.up*(brick.Extents.y*.5f+.03f)-trowel.WorkingTip.localPosition;
            UpdatePhysicalMasonry(trowel,null,false,false);Require(brick.MortarUnits==0,"Mortar spread before trigger");
            UpdatePhysicalMasonry(trowel,null,true,false);
            Require(brick.MortarUnits==MortarBedCapacity && freshMortar.ContainsKey(brick) && trowel.PaintCharge==0 &&
                Enumerable.Range(0,brick.MortarVisual.childCount).All(i=>brick.MortarVisual.GetChild(i).gameObject.activeSelf),
                "A trigger did not coat the full brick bed or did not start curing");
            freshMortar[brick]=Time.unscaledTime-26f;mortarNextTint=0;TickMortarCure();
            Require(!freshMortar.ContainsKey(brick),"Mortar did not complete curing");

            var a=Spawn(StockKind.Steel,new Vector3(.45f,.16f,.30f),new Vector3(-7,1,-5),Quaternion.identity);
            var b=Spawn(StockKind.Steel,new Vector3(.45f,.16f,.30f),new Vector3(-7.45f,1,-5),Quaternion.identity);
            var seam=(a.transform.position+b.transform.position)*.5f+Vector3.up*.08f;
            Link(a,b);DrawWeldSeam(a,b,seam);
            var record=joints.Single(j=>j.HasWeld);
            Require(ValidWeldData(record) && weldSeams.Count==1,"Weld did not leave a persistent seam record");
            UpdateWeldArc(seam,Vector3.up);Require(weldArcLight && weldArcLight.enabled && weldSparkLines.Any(l=>l.enabled),"Weld contact did not show the momentary arc");
            StopWeldArc();Require(!weldArcLight.enabled && weldSparkLines.All(l=>!l.enabled),"Weld arc did not extinguish");
            var state=CaptureWorkshop();ValidateWorkshop(state);RestoreWorkshop(state);
            Require(weldSeams.Count==1 && joints.Any(j=>j.HasWeld),"A saved weld seam did not restore");
            ResetWorkshop();
            Debug.Log("[Foundation] Tool update fixture: forward and reverse drill, held-stock sweep, whole-brick mortar and cure, weld effects, and weld reload.");
        }
    }
}
#endif
