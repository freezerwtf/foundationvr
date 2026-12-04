using System.Collections.Generic;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld : MonoBehaviour
    {
        readonly Dictionary<SiteObject,PlacedNail> drillSeats=new();

        Vector3 DrillLocalTip(SiteObject drill)
        {
            if(drill.WorkingTip)return drill.WorkingTip.localPosition;
            var box=drill.GetComponent<BoxCollider>();
            return box?box.center+Vector3.forward*(box.size.z*.5f):Vector3.forward*.13f;
        }

        // A small magnetic detent, not a joint: pull the uncorrected hand back
        // past the release radius and the drill immediately follows it again.
        void ApplyDrillSeatAssist(SiteObject drill,ref Vector3 position,ref Quaternion rotation)
        {
            if(CrewGuest || !drill)return;
            var localTip=DrillLocalTip(drill);
            var rawBit=position+rotation*localTip;
            var forward=rotation*Vector3.forward;
            bool Valid(PlacedNail seat,float radius,float alignment)
            {
                if(seat==null || !seat.Board || !seat.Nail || seat.Nail.Stock!=StockKind.Screw ||
                   (ToolAlternate(drill)?seat.DriveProgress<=0:seat.DriveProgress>=1f) ||
                   !placedNails.ContainsKey(seat.Nail.Id))return false;
                var axis=FastenerAxis(seat);
                var gap=rawBit-FastenerHead(seat);
                return gap.sqrMagnitude<radius*radius && Vector3.Dot(gap,axis)>-.016f &&
                    Vector3.Dot(forward,-axis)>alignment;
            }
            if(!drillSeats.TryGetValue(drill,out var chosen) || !Valid(chosen,.058f,.86f)){
                drillSeats.Remove(drill);
                chosen=null;float best=.031f*.031f;
                foreach(var seat in placedNails.Values){
                    if(!Valid(seat,.031f,.93f))continue;
                    float d=(rawBit-FastenerHead(seat)).sqrMagnitude;
                    if(d<best){best=d;chosen=seat;}
                }
                if(chosen==null)return;
                drillSeats[drill]=chosen;
                Feedback(.12f);
            }
            var axis=FastenerAxis(chosen);
            rotation=Quaternion.FromToRotation(forward,-axis)*rotation;
            position=FastenerHead(chosen)+axis*.002f-rotation*localTip;
        }

        SiteObject carryingDrill,carriedScrew,lastMagnetScrew;
        float noMagnetUntil;
        void ResetFastenerToolState()
        {
            drillSeats.Clear();blockedSeating.Clear();bracketAids.Clear();nextBracketAidCheck=0;
            carryingDrill=null;carriedScrew=null;lastMagnetScrew=null;noMagnetUntil=0;
            clawTool=null;clawNail=null;rightStriker=null;leftStriker=null;hammerHeadKnown=false;
            nextHammerStrike=0;nextErase=0;
        }
        void UpdateLooseDrillMagnet(SiteObject right,SiteObject left)
        {
            if(carriedScrew && (!carryingDrill || (carryingDrill!=right && carryingDrill!=left))){
                carriedScrew.Body.detectCollisions=true;carriedScrew.Body.isKinematic=false;
                lastMagnetScrew=carriedScrew;noMagnetUntil=Time.unscaledTime+.35f;
                carriedScrew=null;carryingDrill=null;
            }
            var drill=carryingDrill ? carryingDrill : right && right.IsTool && right.Tool==ToolKind.Drill ? right :
                left && left.IsTool && left.Tool==ToolKind.Drill ? left:null;
            if(!drill || (!carriedScrew && (drillSeats.ContainsKey(drill) || ToolAlternate(drill))))return;
            var bit=drill.transform.TransformPoint(DrillLocalTip(drill));
            var axis=-drill.transform.forward;
            if(!carriedScrew){
                float nearest=.022f*.022f;
                foreach(var screw in pieces){
                    if(!screw || screw.Stock!=StockKind.Screw || screw==right || screw==left ||
                       !screw.Body || screw.Body.isKinematic || placedNails.ContainsKey(screw.Id) ||
                       (screw==lastMagnetScrew && Time.unscaledTime<noMagnetUntil))continue;
                    var screwAxis=screw.transform.up;
                    if(Vector3.Dot(screwAxis,axis)<.80f)continue;
                    var head=screw.transform.position+screwAxis*(screw.Extents.y*.5f);
                    float d=(head-bit).sqrMagnitude;
                    if(d<nearest){nearest=d;carriedScrew=screw;}
                }
                if(!carriedScrew)return;
                carryingDrill=drill;
                carriedScrew.Body.linearVelocity=Vector3.zero;carriedScrew.Body.angularVelocity=Vector3.zero;
                carriedScrew.Body.isKinematic=true;carriedScrew.Body.detectCollisions=false;
                Feedback(.11f);
            }
            carriedScrew.transform.SetPositionAndRotation(bit-axis*(carriedScrew.Extents.y*.5f),
                Quaternion.LookRotation(drill.transform.up,axis));
            if(TrySeatHeldNail(ref carriedScrew))carryingDrill=null;
        }
        bool TryGrabMountedScrew(Transform hand,ref SiteObject slot)
        {
            if(!carriedScrew || !CanGrab(carriedScrew) ||
               (hand.position-carriedScrew.transform.position).sqrMagnitude>.061f*.061f)return false;
            var screw=carriedScrew;
            carriedScrew=null;carryingDrill=null;
            lastMagnetScrew=screw;noMagnetUntil=Time.unscaledTime+.35f;
            Take(screw,ref slot);return true;
        }

        static Quaternion ClawHammerAlignment(Transform item,Transform mount,Bounds shape)
        {
            var a=shape.size;
            int li=a.x>=a.y && a.x>=a.z?0:a.y>=a.z?1:2;
            int si=li==0?(a.y>=a.z?1:2):li==1?(a.x>=a.z?0:2):(a.x>=a.y?0:1);
            Vector3 up=Vector3.zero,right=Vector3.zero;up[li]=1;right[si]=1;
            float nearMin=float.MaxValue,nearMax=float.MinValue,farMin=float.MaxValue,farMax=float.MinValue;
            float sideMinUp=0,sideMaxUp=0;int sideMinCount=0,sideMaxCount=0;
            float lengthBand=a[li]*.22f,sideBand=a[si]*.13f;
            foreach(var filter in item.GetComponentsInChildren<MeshFilter>(true)){
                if(!filter.sharedMesh || !filter.sharedMesh.isReadable)continue;
                foreach(var vertex in filter.sharedMesh.vertices){
                    var p=mount.InverseTransformPoint(filter.transform.TransformPoint(vertex));
                    if(p[li]<shape.min[li]+lengthBand){nearMin=Mathf.Min(nearMin,p[si]);nearMax=Mathf.Max(nearMax,p[si]);}
                    if(p[li]>shape.max[li]-lengthBand){farMin=Mathf.Min(farMin,p[si]);farMax=Mathf.Max(farMax,p[si]);}
                    if(p[si]<shape.min[si]+sideBand){sideMinUp+=p[li];sideMinCount++;}
                    if(p[si]>shape.max[si]-sideBand){sideMaxUp+=p[li];sideMaxCount++;}
                }
            }
            if(nearMax-nearMin>farMax-farMin)up=-up;
            // The round face ends closer to the top; the claw curves down the handle.
            if(sideMinCount>0 && sideMaxCount>0 && (sideMaxUp/sideMaxCount-sideMinUp/sideMinCount)*up[li]<0)right=-right;
            return Quaternion.Inverse(Quaternion.LookRotation(Vector3.Cross(right,up),up));
        }

        // These use the established authoring/import convention: upright
        // handle, head toward local +Y. Only sourced assets enable the claw.
        void ConfigureClawHammer(SiteObject tool,Bounds fitted)
        {
            Vector3 head=new(fitted.center.x,fitted.max.y-fitted.size.y*.064f,fitted.center.z);
            Vector3 face=head+Vector3.right*fitted.extents.x*.92f;
            Vector3 claw=head-Vector3.right*fitted.extents.x*.83f+Vector3.down*fitted.size.y*.082f;
            Vector3 grip=new(fitted.center.x,fitted.min.y+fitted.size.y*.29f,fitted.center.z);
            Marker("FoundationHammerFace",face);
            Marker("FoundationHammerClaw",claw);
            Marker("FoundationHammerGrip",grip);
            void Marker(string name,Vector3 point)
            {
                var marker=new GameObject(name).transform;
                marker.SetParent(tool.transform,false);
                marker.localPosition=point;
            }
        }

        Mesh smoothNailMesh,threadedScrewMesh;
        Mesh FastenerSurface(bool screw)
        {
            if(screw && threadedScrewMesh)return threadedScrewMesh;
            if(!screw && smoothNailMesh)return smoothNailMesh;
            // Reusable normalized meshes for commodity stock. The screw's
            // countersink and helix remain readable at hand distance in VR.
            var v=new List<Vector3>();var tri=new List<int>();const int sides=12;
            void Ring(float y,float radius)
            {
                int at=v.Count;
                for(int i=0;i<sides;i++){
                    float angle=i*2f*Mathf.PI/sides;
                    v.Add(new Vector3(Mathf.Cos(angle)*radius,y,Mathf.Sin(angle)*radius));
                }
                if(at==0)return;
                for(int i=0;i<sides;i++){
                    int n=(i+1)%sides;
                    tri.Add(at-sides+i);tri.Add(at+i);tri.Add(at+n);
                    tri.Add(at-sides+i);tri.Add(at+n);tri.Add(at-sides+n);
                }
            }
            Ring(-.50f,.012f);Ring(-.41f,.188f);Ring(.35f,.188f);
            if(screw)Ring(.466f,.49f);else {Ring(.43f,.188f);Ring(.43f,.48f);}
            Ring(.499f,.48f);Ring(.499f,0);
            if(screw){
                for(int i=0;i<=105;i++){
                    float q=i/105f, a=q*9f*2f*Mathf.PI;
                    float y=Mathf.Lerp(-.43f,.29f,q);
                    Vector3 dir=new(Mathf.Cos(a),0,Mathf.Sin(a));
                    float edge=Mathf.Lerp(.22f,.36f,Mathf.Clamp01(q*9f));
                    int k=v.Count;
                    v.Add(dir*.168f+Vector3.up*(y-.025f));
                    v.Add(dir*edge+Vector3.up*y);
                    v.Add(dir*.168f+Vector3.up*(y+.022f));
                    if(i==0)continue;
                    for(int j=0;j<2;j++){
                        tri.Add(k+j-3);tri.Add(k+j);tri.Add(k+j+1);
                        tri.Add(k+j-3);tri.Add(k+j+1);tri.Add(k+j-2);
                    }
                }
            }
            var mesh=new Mesh{name=screw?"Threaded countersunk screw":"Smooth round-head nail"};
            mesh.SetVertices(v);mesh.SetTriangles(tri,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            if(screw)threadedScrewMesh=mesh;else smoothNailMesh=mesh;
            return mesh;
        }
        void AddFastenerStockVisual(Transform root,bool screw,Vector3 size)
        {
            var model=new GameObject(screw?"Threaded screw":"Smooth nail").transform;
            model.SetParent(root,false);model.localScale=size;
            model.gameObject.AddComponent<MeshFilter>().sharedMesh=FastenerSurface(screw);
            model.gameObject.AddComponent<MeshRenderer>().sharedMaterial=steel;
            if(screw){
                var top=Vector3.up*(size.y*.5f+.00005f);
                Box("Phillips recess",top,new Vector3(.008f,.0004f,.0017f),dark,root,false);
                Box("Phillips cross",top,new Vector3(.0017f,.0004f,.008f),dark,root,false);
            }
        }
        float nextErase;
        readonly List<Vector3> erasedMarks=new(24);
        void UpdatePhysicalEraser(SiteObject eraser)
        {
            if(CrewGuest || !eraser || !eraser.IsTool || eraser.Tool!=ToolKind.Eraser || Time.unscaledTime<nextErase)return;
            var box=eraser.GetComponent<BoxCollider>();
            if(!box)return;
            var half=box.size*.5f;var worldCenter=box.transform.TransformPoint(box.center);
            foreach(var board in pieces){
                if(!board || !IsTimberStock(board.Stock) || board.Marks.Count==0)continue;
                var boardProbe=board.transform.InverseTransformPoint(worldCenter);
                var boardHalf=board.Extents*.5f;
                if(Mathf.Abs(boardProbe.x)>boardHalf.x+.08f || Mathf.Abs(boardProbe.y)>boardHalf.y+.08f ||
                   Mathf.Abs(boardProbe.z)>boardHalf.z+.08f)continue;
                erasedMarks.Clear();
                for(int i=board.Marks.Count-1;i>=0;i--){
                    var mark=board.Marks[i];
                    var local=box.transform.InverseTransformPoint(board.transform.TransformPoint(mark))-box.center;
                    if(Mathf.Abs(local.x)>half.x+.005f || Mathf.Abs(local.y)>half.y+.006f || Mathf.Abs(local.z)>half.z+.005f)continue;
                    erasedMarks.Add(mark);board.Marks.RemoveAt(i);
                }
                if(erasedMarks.Count==0)continue;
                for(int i=board.FastenerTargets.Count-1;i>=0;i--){
                    var target=board.FastenerTargets[i];var normal=NailFaceNormal(board,target);
                    foreach(var mark in erasedMarks){
                        if(normal!=NailFaceNormal(board,mark) || (mark-target).sqrMagnitude>.056f*.056f)continue;
                        board.FastenerTargets.RemoveAt(i);break;
                    }
                }
                // Existing attachments stay physically where they are when graphite disappears.
                if(board.MarkBatch)board.MarkBatch.Rebuild(board.Marks);
                if(pencilStrokeBoard==board)ResetPencilStroke();
                crewRevision++;nextErase=Time.unscaledTime+.05f;Feedback(.06f);return;
            }
        }

    }
}