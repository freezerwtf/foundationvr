using System.Collections.Generic;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int MortarBucketCapacity=12, MortarBedCapacity=3;
        const float MortarBedThickness=.008f;
        static readonly Vector3 MortarBucketSize=new(.28f,.26f,.28f);
        Material mortarBedFinish;
        SiteObject mortarBlade,mortarDip;
        Transform mortarBladeLoad;
        float mortarNextBond,mortarNextTint;
        const float MortarCureSeconds=24f;
        static readonly Color MortarWet=new(.31f,.29f,.25f),MortarDry=new(.66f,.62f,.55f);
        readonly Dictionary<SiteObject,float> freshMortar=new();
        readonly List<SiteObject> curedMortar=new();
        MaterialPropertyBlock mortarTint;
        readonly Collider[] mortarContactHits=new Collider[24];
        Material MortarFinish()=>mortarBedFinish??=Shaded("Mortar",MortarDry,.08f);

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
                        new(segment,MortarBedThickness,width),MortarFinish(),parent.transform,false);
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

        void MarkFreshMortar(SiteObject brick)
        {
            freshMortar[brick]=Time.unscaledTime;
            UpdateMortarTint(brick,0f);
        }

        void UpdateMortarTint(SiteObject brick,float cure)
        {
            if(!brick || !brick.MortarVisual)return;
            mortarTint??=new MaterialPropertyBlock();
            var color=Color.Lerp(MortarWet,MortarDry,cure);
            mortarTint.SetColor("_BaseColor",color);
            mortarTint.SetColor("_Color",color);
            for(int i=0;i<brick.MortarVisual.childCount;i++){
                var renderer=brick.MortarVisual.GetChild(i).GetComponent<Renderer>();
                if(renderer)renderer.SetPropertyBlock(mortarTint);
            }
        }

        void TickMortarCure()
        {
            if(Time.unscaledTime<mortarNextTint || freshMortar.Count==0)return;
            mortarNextTint=Time.unscaledTime+.20f;
            curedMortar.Clear();
            foreach(var entry in freshMortar){
                if(!entry.Key){curedMortar.Add(entry.Key);continue;}
                float cure=Mathf.Clamp01((Time.unscaledTime-entry.Value)/MortarCureSeconds);
                UpdateMortarTint(entry.Key,cure);
                if(cure>=1f)curedMortar.Add(entry.Key);
            }
            foreach(var brick in curedMortar)freshMortar.Remove(brick);
        }

        void UpdatePhysicalMasonry(SiteObject right,SiteObject left,bool rightTrigger,bool leftTrigger)
        {
            TickMortarCure();
            if(CrewGuest){mortarDip=null;return;}
            if(Time.unscaledTime>=mortarNextBond){
                mortarNextBond=Time.unscaledTime+.12f;TryBondStackedBricks();
            }
            var tool=right && right.IsTool && right.Tool==ToolKind.BrickTrowel?right:
                left && left.IsTool && left.Tool==ToolKind.BrickTrowel?left:null;
            var blade=tool?tool.GetComponent<BoxCollider>():null;
            if(!blade){mortarDip=null;return;}
            var point=tool.WorkingTip?tool.WorkingTip.position:tool.transform.TransformPoint(
                blade.center+new Vector3(0,0,blade.size.z*.36f));
            RefreshMortarBlade(tool,blade);
            foreach(var pail in pieces){
                if(!pail || pail.Stock!=StockKind.MortarBucket || pail.SupplyUnits<MortarBedCapacity || !pail.PaintFill ||
                   pail.transform.up.y<.78f || tool.transform.up.y<.35f)continue;
                Vector3 p=pail.PaintFill.InverseTransformPoint(point);
                if(p.x*p.x+p.z*p.z>.25f || Mathf.Abs(point.y-pail.PaintFill.position.y)>.069f)continue;
                if(mortarDip!=pail && tool.PaintCharge==0){
                    pail.SupplyUnits-=MortarBedCapacity;tool.PaintCharge=MortarBedCapacity;
                    RefreshMortarBucket(pail);RefreshMortarBlade(tool,blade);crewRevision++;Feedback(.14f);
                    PlayWorkshopCue(WorkshopCue.MortarLoad,point);
                }
                mortarDip=pail;return;
            }
            mortarDip=null;
            if((tool==right?!rightTrigger:!leftTrigger) || tool.PaintCharge<=0)return;
            SiteObject closest=null;float best=.11f*.11f;
            foreach(var brick in pieces){
                if(!brick || !brick.gameObject.activeInHierarchy || brick.Stock!=StockKind.Brick ||
                   brick.MortarUnits>=MortarBedCapacity || brick.transform.up.y<.74f)continue;
                var p=brick.transform.InverseTransformPoint(point);var half=brick.Extents*.5f;
                var distance=p-new Vector3(Mathf.Clamp(p.x,-half.x,half.x),half.y,Mathf.Clamp(p.z,-half.z,half.z));
                if(p.y<half.y-.022f || distance.sqrMagnitude>=best)continue;
                best=distance.sqrMagnitude;closest=brick;
            }
            if(!closest)return;
            closest.MortarUnits=MortarBedCapacity;tool.PaintCharge=0;crewRevision++;
            RefreshBrickMortar(closest);MarkFreshMortar(closest);RefreshMortarBlade(tool,blade);Feedback(.18f);
            PlayWorkshopCue(WorkshopCue.MortarSpread,closest.transform.TransformPoint(Vector3.up*closest.Extents.y*.5f));
            RecordWorkshopPractice("brick");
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
                    PlayWorkshopCue(WorkshopCue.BrickSeat,b.TransformPoint(Vector3.down*upper.Extents.y*.5f));
                    return; // Limit joint work to one settled pair per scan.
                }
            }
        }
    }
}