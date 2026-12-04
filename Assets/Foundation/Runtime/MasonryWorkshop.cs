using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int MortarBucketCapacity=12, MortarBedCapacity=3;
        const float MortarBedThickness=.008f;
        static readonly Vector3 MortarBucketSize=new(.28f,.26f,.28f);
        Material mortarBedFinish;
        SiteObject mortarBlade,mortarDip,mortarStrokeBrick;
        Transform mortarBladeLoad;
        Vector3 mortarStrokeStart;
        float mortarNextBond;
        readonly Collider[] mortarContactHits=new Collider[24];
        Material MortarFinish()=>mortarBedFinish??=Shaded("Mortar",new(.62f,.57f,.46f),.08f);

        Transform MortarFillVisual(Transform pail,Bounds fit)=>MakePailFill(pail,fit,"Wet mortar in pail",MortarFinish());

        void RefreshMortarBucket(SiteObject pot)
        {
            if(!pot || pot.Stock!=StockKind.MortarBucket || !pot.PaintFill)return;
            SetPailFill(pot.PaintFill,pot.GetComponent<BoxCollider>(),pot.SupplyUnits,MortarBucketCapacity);
            pot.InspectionLabel=pot.SupplyUnits==0?"Empty mortar bucket":"Mortar bucket";
        }

        void RefreshBrickMortar(SiteObject brick)
        {
            if(!brick || brick.Stock!=StockKind.Brick)return;
            if(brick.MortarUnits==0 && !brick.MortarVisual)return;
            if(!brick.MortarVisual){
                var parent=new GameObject("Mortar bed");
                parent.transform.SetParent(brick.transform,false);
                brick.MortarVisual=parent.transform;
                // Slight seams keep the individual spreads readable until the bed is complete.
                float length=brick.Extents.x*.97f, width=brick.Extents.z*.92f;
                float segment=length/3f;
                for(int i=0;i<MortarBedCapacity;i++){
                    var tile=Box("Mortar spread",new(-length*.5f+segment*(i+.5f),
                        brick.Extents.y*.5f+MortarBedThickness*.5f,0),
                        new(segment-.0004f,MortarBedThickness,width),MortarFinish(),parent.transform,false);
                    var collision=tile.GetComponent<Collider>();if(collision)collision.enabled=false;
                }
            }
            for(int i=0;i<brick.MortarVisual.childCount;i++)
                brick.MortarVisual.GetChild(i).gameObject.SetActive(i<brick.MortarUnits);
        }

        void UpdatePhysicalPlaster(SiteObject right,SiteObject left)
        {
            if(!hardwareXR || CrewGuest){plasterDip=null;plasterBoard=null;return;}
            var tool=right && right.IsTool && right.Tool==ToolKind.PlasteringFloat?right:
                left && left.IsTool && left.Tool==ToolKind.PlasteringFloat?left:null;
            var blade=tool?tool.GetComponent<BoxCollider>():null;
            if(!blade){plasterDip=null;plasterBoard=null;return;}
            var tip=tool.WorkingTip?tool.WorkingTip.position:
                tool.transform.TransformPoint(blade.center+Vector3.down*blade.size.y*.48f);
            TransferPlaster(tool,tip);
        }

        void RefreshMortarBlade(SiteObject tool,BoxCollider blade)
        {
            if(mortarBlade!=tool){if(mortarBladeLoad)Destroy(mortarBladeLoad.gameObject);mortarBladeLoad=null;mortarBlade=tool;}
            if(!mortarBladeLoad && tool.PaintCharge>0){
                var heap=Box("Mortar on brick trowel",
                    blade.center+new Vector3(0,blade.size.y*.10f,blade.size.z*.30f),
                    new Vector3(blade.size.x*.49f,.012f,blade.size.z*.28f),
                    MortarFinish(),tool.transform,false);
                var collision=heap.GetComponent<Collider>();if(collision)collision.enabled=false;
                mortarBladeLoad=heap.transform;
            }
            if(mortarBladeLoad)mortarBladeLoad.gameObject.SetActive(tool.PaintCharge>0);
        }

        void UpdatePhysicalMasonry(SiteObject right,SiteObject left)
        {
            if(!hardwareXR || CrewGuest){mortarDip=null;mortarStrokeBrick=null;return;}
            if(Time.unscaledTime>=mortarNextBond){
                mortarNextBond=Time.unscaledTime+.12f;TryBondStackedBricks();
            }
            var tool=right && right.IsTool && right.Tool==ToolKind.BrickTrowel?right:
                left && left.IsTool && left.Tool==ToolKind.BrickTrowel?left:null;
            var blade=tool?tool.GetComponent<BoxCollider>():null;
            if(!blade){mortarDip=null;mortarStrokeBrick=null;return;}
            var point=tool.WorkingTip?tool.WorkingTip.position:tool.transform.TransformPoint(
                blade.center+new Vector3(0,0,blade.size.z*.36f));
            RefreshMortarBlade(tool,blade);
            foreach(var pail in pieces){
                if(!pail || pail.Stock!=StockKind.MortarBucket || pail.SupplyUnits<=0 || !pail.PaintFill ||
                   pail.transform.up.y<.78f || tool.transform.up.y<.45f)continue;
                Vector3 p=pail.PaintFill.InverseTransformPoint(point);
                if(p.x*p.x+p.z*p.z>.22f || Mathf.Abs(point.y-pail.PaintFill.position.y)>.045f)continue;
                if(mortarDip!=pail && tool.PaintCharge==0){
                    int dose=Mathf.Min(MortarBedCapacity,pail.SupplyUnits);
                    pail.SupplyUnits-=dose;tool.PaintCharge=dose;
                    RefreshMortarBucket(pail);RefreshMortarBlade(tool,blade);crewRevision++;Feedback(.14f);
                }
                mortarDip=pail;mortarStrokeBrick=null;return;
            }
            mortarDip=null;
            if(tool.PaintCharge<=0){mortarStrokeBrick=null;return;}
            foreach(var brick in pieces){
                if(!brick || brick.Stock!=StockKind.Brick || brick==held || brick==leftHeld ||
                   brick.MortarUnits>=MortarBedCapacity || brick.transform.up.y<.90f ||
                   Vector3.Dot(brick.transform.up,tool.transform.up)<.50f)continue;
                var p=brick.transform.InverseTransformPoint(point);var half=brick.Extents*.5f;
                if(Mathf.Abs(p.x)>half.x+.01f || Mathf.Abs(p.z)>half.z+.01f ||
                   Mathf.Abs(p.y-half.y)>.045f)continue;
                if(mortarStrokeBrick!=brick){mortarStrokeBrick=brick;mortarStrokeStart=p;return;}
                var travel=p-mortarStrokeStart;travel.y=0;
                if(travel.sqrMagnitude<.039f*.039f)return;
                mortarStrokeStart=p;
                if(travel.sqrMagnitude>.15f*.15f)return;
                brick.MortarUnits++;tool.PaintCharge--;crewRevision++;
                RefreshBrickMortar(brick);RefreshMortarBlade(tool,blade);Feedback(.07f);
                return;
            }
            mortarStrokeBrick=null;
        }

        static bool BrickSeatFits(Vector3 upperBottom,Vector3 lowerSize,float upperUp,float align)=>upperUp>.94f &&
            align>.96f && Mathf.Abs(upperBottom.x)<lowerSize.x*.70f &&
            Mathf.Abs(upperBottom.z)<lowerSize.z*.27f &&
            Mathf.Abs(upperBottom.y-lowerSize.y*.5f)<.020f;

        void TryBondStackedBricks()
        {
            if(joints.Count>=2000)return;
            foreach(var lower in pieces){
                if(!lower || !lower.Body || lower.Stock!=StockKind.Brick || lower.MortarUnits<MortarBedCapacity ||
                   lower==held || lower==leftHeld || lower.transform.up.y<.94f ||
                   lower.Body.linearVelocity.sqrMagnitude>.10f*.10f)continue;
                var a=lower.transform;
                var probe=a.TransformPoint(Vector3.up*(lower.Extents.y*.5f+.026f));
                int found=Physics.OverlapBoxNonAlloc(probe,new Vector3(lower.Extents.x*.55f,.031f,lower.Extents.z*.51f),
                    mortarContactHits,a.rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int i=0;i<found;i++){
                    var upper=mortarContactHits[i].GetComponentInParent<SiteObject>();
                    if(!upper || !upper.Body || upper==lower || upper.Stock!=StockKind.Brick || upper==held ||
                       upper==leftHeld || upper.Body.isKinematic || upper.Body.linearVelocity.sqrMagnitude>.12f*.12f ||
                       upper.Body.angularVelocity.sqrMagnitude>.9f)continue;
                    var b=upper.transform;
                    var bottom=a.InverseTransformPoint(b.TransformPoint(Vector3.down*upper.Extents.y*.5f));
                    if(!BrickSeatFits(bottom,lower.Extents,b.up.y,Mathf.Abs(Vector3.Dot(a.right,b.right))))continue;
                    bool linked=false;
                    foreach(var joint in joints){
                        if((joint.A==upper.Id && joint.B==lower.Id)||(joint.A==lower.Id && joint.B==upper.Id)){
                            linked=true;break;
                        }
                    }
                    if(linked)continue;
                    var lift=lower.Extents.y*.5f+MortarBedThickness-bottom.y;
                    if(lift>0)upper.Body.position+=a.up*lift;
                    upper.Body.linearVelocity=default;upper.Body.angularVelocity=default;
                    Link(upper,lower);
                    return; // Limit joint work to one settled pair per scan.
                }
            }
        }
    }
}