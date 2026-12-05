using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int MaxCutCorners=16;
        const float CutCornerMin=.0025f,DiagonalCutMinimumArea=.0022f;

        static bool HasCutFootprint(Vector2[] footprint)=>footprint!=null && footprint.Length>0;
        static bool SameCutFootprint(Vector2[] a,Vector2[] b)=>!HasCutFootprint(a)?!HasCutFootprint(b):HasCutFootprint(b) && a.SequenceEqual(b);
        static bool PolygonCuttable(StockKind stock)=>IsTimberStock(stock) || stock==StockKind.SheetSteel || stock==StockKind.Steel;
        static Vector2 Xz(Vector3 v)=>new(v.x,v.z);
        static Vector3 Xyz(Vector2 v,float y=0)=>new(v.x,y,v.y);
        static float Cross2(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
        static Vector2[] RectFootprint(float x,float z)=>new[]{new Vector2(-x,-z),new Vector2(x,-z),new Vector2(x,z),new Vector2(-x,z)};
        static Vector2[] StockOutline(SiteObject item)=>HasCutFootprint(item.CutFootprint)?item.CutFootprint:RectFootprint(item.Extents.x*.5f,item.Extents.z*.5f);

        static float FootprintArea(IReadOnlyList<Vector2> points)
        {
            float area=0;
            for(int i=0;i<points.Count;i++)area+=Cross2(points[i],points[(i+1)%points.Count]);
            return area*.5f;
        }
        static bool InsideOutline(IReadOnlyList<Vector2> outline,Vector2 point,float margin=0f)
        {
            if(outline==null || outline.Count<3)return true;
            for(int i=0;i<outline.Count;i++){
                var a=outline[i];var edge=outline[(i+1)%outline.Count]-a;
                if(Cross2(edge,point-a)<-margin*edge.magnitude)return false;
            }
            return true;
        }
        static bool ValidCutFootprint(PieceData p)
        {
            var outline=p.CutFootprint;
            if(!HasCutFootprint(outline))return true;
            if(!PolygonCuttable(p.Stock) || !p.WasCut || p.Size.x<.025f || p.Size.z<.025f ||
               Mathf.Max(p.Size.x,p.Size.z)>5f || outline.Length<3 || outline.Length>MaxCutCorners)return false;
            var half=Xz(p.Size)*.5f;
            var min=new Vector2(float.PositiveInfinity,float.PositiveInfinity);var max=-min;
            foreach(var v in outline){
                if(!float.IsFinite(v.x) || !float.IsFinite(v.y) ||
                   Mathf.Abs(v.x)>half.x+.001f || Mathf.Abs(v.y)>half.y+.001f)return false;
                min=Vector2.Min(min,v);max=Vector2.Max(max,v);
            }
            if((min+half).sqrMagnitude>.000001f || (max-half).sqrMagnitude>.000001f || FootprintArea(outline)<DiagonalCutMinimumArea)return false;
            for(int i=0;i<outline.Length;i++){
                var a=outline[i];var edge=outline[(i+1)%outline.Length]-a;
                if(edge.sqrMagnitude<CutCornerMin*CutCornerMin)return false;
                // Each vertex must lie on the inside of every directed edge.
                // This excludes concave, clockwise, self-intersecting and overlapping inputs.
                for(int j=0;j<outline.Length;j++)if(j!=i && j!=(i+1)%outline.Length &&
                    Cross2(edge,outline[j]-a)<.00000005f)return false;
            }
            return true;
        }

        static List<Vector2> ClipFootprint(IReadOnlyList<Vector2> polygon,Vector2 plane,float line)
        {
            var result=new List<Vector2>(polygon.Count+1);
            if(polygon.Count<3)return result;
            var previous=polygon[polygon.Count-1];float prev=Vector2.Dot(previous,plane)-line;
            foreach(var point in polygon){
                float dist=Vector2.Dot(point,plane)-line;
                if((dist<=0)!=(prev<=0))result.Add(Vector2.LerpUnclamped(previous,point,prev/(prev-dist)));
                if(dist<=0)result.Add(point);
                previous=point;prev=dist;
            }
            return result;
        }
        static void SimplifyFootprint(List<Vector2> outline)
        {
            for(int pass=0;pass<MaxCutCorners && outline.Count>=4;pass++){
                bool changed=false;
                for(int i=0;i<outline.Count;i++){
                    var before=outline[i]-outline[(i+outline.Count-1)%outline.Count];
                    var after=outline[(i+1)%outline.Count]-outline[i];
                    if(before.sqrMagnitude>=CutCornerMin*CutCornerMin && after.sqrMagnitude>=CutCornerMin*CutCornerMin &&
                       Mathf.Abs(Cross2(before,after))>=.00000008f)continue;
                    outline.RemoveAt(i);changed=true;break;
                }
                if(!changed)break;
            }
        }

        static bool CenterCutOutline(List<Vector2> outline,StockKind stock,float thickness,
            out Vector2 centre,out Vector3 size,out Vector2[] footprint)
        {
            centre=default;size=default;footprint=null;
            SimplifyFootprint(outline);
            if(outline.Count<3 || outline.Count>MaxCutCorners || FootprintArea(outline)<DiagonalCutMinimumArea)return false;
            var lo=outline[0];var hi=lo;foreach(var v in outline){lo=Vector2.Min(lo,v);hi=Vector2.Max(hi,v);}
            centre=(lo+hi)*.5f;size=Xyz(hi-lo,thickness);
            var local=centre;footprint=outline.Select(v=>v-local).ToArray();
            return ValidCutFootprint(new PieceData{WasCut=true,Stock=stock,Size=size,CutFootprint=footprint});
        }

        bool TryCutStockPrism(SiteObject target,Vector2 plane,float line,bool snapped=false)
        {
            if(!CanSplitStock(target) || !PolygonCuttable(target.Stock) || plane.sqrMagnitude<.9f || plane.sqrMagnitude>1.1f || !float.IsFinite(line))return false;
            var outline=StockOutline(target);
            var a=ClipFootprint(outline,plane,line);var b=ClipFootprint(outline,-plane,-line);
            float thick=target.Extents.y;
            if(!CenterCutOutline(a,target.Stock,thick,out var ac,out var sa,out var ca) ||
               !CenterCutOutline(b,target.Stock,thick,out var bc,out var sb,out var cb))return false;
            var rotation=target.transform.rotation;
            var first=Spawn(target.Stock,sa,target.transform.TransformPoint(Xyz(ac-plane*.003f)),rotation);
            var second=Spawn(target.Stock,sb,target.transform.TransformPoint(Xyz(bc+plane*.003f)),rotation);
            ApplyCutFootprint(first,ca);ApplyCutFootprint(second,cb);
            first.WasCut=second.WasCut=true;
            first.InspectionLabel+="   /   cut";second.InspectionLabel+="   /   cut";
            foreach(var m in target.Marks){
                bool left=Vector2.Dot(Xz(m),plane)<line;var child=left?first:second;
                Vector3 local=m-Xyz(left?ac:bc);
                if(InsideOutline(child.CutFootprint,Xz(local),.002f))AddMark(child,local);
            }
            foreach(var mark in target.FastenerTargets){
                bool left=Vector2.Dot(Xz(mark),plane)<line;var child=left?first:second;
                Vector3 local=mark-Xyz(left?ac:bc);
                if(InsideOutline(child.CutFootprint,Xz(local),.001f))child.FastenerTargets.Add(local);
            }
            TransferPrismFinish(target,first,ac,second,bc);
            TransferCutConnections(target,first,second,Xyz(plane),line);
            var velocity=Vector3.ClampMagnitude(target.Body.linearVelocity,3f);
            var separation=rotation*Xyz(plane)*(snapped?.18f:.035f);
            first.Body.linearVelocity=velocity-separation;second.Body.linearVelocity=velocity+separation;
            if(snapped){AddPolygonSnapSplinters(first,plane,line-Vector2.Dot(ac,plane),1);AddPolygonSnapSplinters(second,plane,line-Vector2.Dot(bc,plane),-1);}
            timberKerfs.Remove(target);
            pieces.Remove(target);target.gameObject.SetActive(false);Destroy(target.gameObject);
            return true;
        }

        // Redirect each surviving attachment to the material on its own side of the kerf.
        // A weld/fastener directly intersected by the kerf must not keep the offcuts bridged.
        void TransferCutConnections(SiteObject original,SiteObject first,SiteObject second,Vector3 normal,float line)
        {
            const float severedBand=.005f;
            var old=original.transform;
            SiteObject ChildAt(Vector3 world){
                float side=Vector3.Dot(old.InverseTransformPoint(world),normal)-line;
                return side<-severedBand?first:side>severedBand?second:null;
            }
            var related=placedNails.Values.Where(n=>n.Nail && (n.Board==original || n.Backing==original)).ToArray();
            var links=joints.Where(x=>x.A==original.Id || x.B==original.Id).ToArray();
            var plainMounts=new List<(SiteObject child,SiteObject other)>();
            foreach(var link in links){
                var other=pieces.Find(p=>p && p.Id==(link.A==original.Id?link.B:link.A));
                if(other){
                    if(!link.HasWeld && !related.Any(n=>n.Board && n.Backing && SameFastenerPair(link,n.Board,n.Backing))){
                        var o=original.GetComponentInChildren<Collider>();var q=other.GetComponentInChildren<Collider>();
                        if(o && q){
                            var where=o.ClosestPoint(q.ClosestPoint(o.ClosestPoint(other.transform.position)));
                            var child=ChildAt(where);if(child)plainMounts.Add((child,other));
                        }
                    }
                    var owner=link.A==original.Id?original:other;
                    var mate=owner==original?other:original;
                    var joint=owner.GetComponents<FixedJoint>().FirstOrDefault(j=>j && j.connectedBody==mate.Body);
                    if(joint){joint.connectedBody=null;Destroy(joint);}
                }
                joints.Remove(link);
                if(link.HasWeld && weldSeams.Remove(WeldKey(link),out var visual) && visual)Destroy(visual);
            }
            bool HasBearing(SiteObject child,Vector3 p,Vector3 n){
                if(child.Stock==StockKind.AngleBracket)return child.MetalCut==null && ValidBracketHole(p,n);
                var abs=new Vector3(Mathf.Abs(n.x),Mathf.Abs(n.y),Mathf.Abs(n.z));
                return Mathf.Abs(Vector3.Dot(p,n)-Vector3.Dot(child.Extents*.5f,abs))<=.014f &&
                    (!HasCutFootprint(child.CutFootprint)||InsideOutline(child.CutFootprint,Xz(p),.004f));
            }
            foreach(var n in related){
                var mount=n.Board.transform.TransformPoint(n.LocalPoint);
                var drive=FastenerAxis(n);
                if(n.Board==original){
                    var child=ChildAt(mount);
                    if(!child || !HasBearing(child,child.transform.InverseTransformPoint(mount),n.LocalNormal)){
                        // Bracket screw validation requires an attached backing; severed seats become loose stock.
                        placedNails.Remove(n.Nail.Id);n.Nail.Body.isKinematic=false;n.Nail.Body.detectCollisions=true;
                        n.Nail.transform.position=mount+drive*(n.Nail.Extents.y*.65f+.008f);
                        n.Nail.Body.linearVelocity=Vector3.ClampMagnitude(original.Body.linearVelocity,2f)+drive*.08f;
                        continue;
                    }
                    n.Board=child;n.LocalPoint=child.transform.InverseTransformPoint(mount);
                }
                if(n.Backing==original){
                    var inside=mount-drive*n.Nail.Extents.y*.82f;
                    var child=ChildAt(inside);
                    if(child && child!=n.Board &&
                        (!HasCutFootprint(child.CutFootprint) || InsideOutline(child.CutFootprint,Xz(child.transform.InverseTransformPoint(inside)),.014f)))
                        n.Backing=child;
                    else{
                        n.Backing=null;
                        if(n.Board.Stock==StockKind.AngleBracket){
                            placedNails.Remove(n.Nail.Id);n.Nail.Body.isKinematic=false;n.Nail.Body.detectCollisions=true;
                            n.Nail.transform.position=mount+drive*(n.Nail.Extents.y*.65f+.008f);
                            continue;
                        }
                    }
                }
                UpdatePlacedNailPose(n);
            }
            foreach(var link in links){
                if(!link.HasWeld)continue;
                var other=pieces.Find(p=>p && p.Id==(link.A==original.Id?link.B:link.A));
                if(!other)continue;
                var oldOwner=link.A==original.Id?original:other;
                var worldSeam=oldOwner.transform.TransformPoint(link.WeldPoint);
                var child=ChildAt(worldSeam);
                if(!child)continue;
                var a=oldOwner==original?child:other;var b=a==other?child:other;
                EnsureFastenerJoint(a,b);
                var written=joints.Find(j=>SameFastenerPair(j,a,b));
                if(written==null)continue;
                var newOwner=written.A==a.Id?a:b;
                written.HasWeld=true;written.WeldPoint=newOwner.transform.InverseTransformPoint(worldSeam);
                written.WeldAlong=newOwner.transform.InverseTransformDirection(oldOwner.transform.TransformDirection(link.WeldAlong));
                RestoreWeldSeam(written,newOwner);
            }
            foreach(var n in related)
                if(n.Nail && placedNails.ContainsKey(n.Nail.Id) && n.Strikes==3 && n.Board && n.Backing && n.Board!=n.Backing &&
                    (joints.Count<2000 || joints.Any(j=>SameFastenerPair(j,n.Board,n.Backing))))EnsureFastenerJoint(n.Board,n.Backing);
            foreach(var link in plainMounts)
                if(joints.Count<2000)EnsureFastenerJoint(link.child,link.other);
            TransferCutHinges(original,ChildAt);
            // Runtime provisional alignment and active tool contacts should not outlive a severed board.
            StopBracketAid(original);
            foreach(var seat in drillSeats.Where(x=>x.Value!=null && related.Contains(x.Value)).Select(x=>x.Key).ToArray())
                drillSeats.Remove(seat);
            if(clawNail!=null && related.Contains(clawNail))clawNail=null;
            crewRevision++;
        }

        void TransferCutHinges(SiteObject original,Func<Vector3,SiteObject> childAt)
        {
            foreach(var record in workshopHinges.Where(h=>h.Hardware==original.Id || h.Base==original.Id || h.Door==original.Id).ToArray()){
                var hardware=pieces.Find(p=>p && p.Id==record.Hardware);
                var hingeBaseStock=pieces.Find(p=>p && p.Id==record.Base);
                var door=pieces.Find(p=>p && p.Id==record.Door);
                workshopHinges.Remove(record);
                if(!hardware || !hingeBaseStock || !door)continue;
                var leaf=hardware.GetComponents<FixedJoint>().FirstOrDefault(j=>j && j.connectedBody==hingeBaseStock.Body);
                var hinge=door.GetComponents<HingeJoint>().FirstOrDefault(j=>j && j.connectedBody==hingeBaseStock.Body);
                if(leaf){leaf.connectedBody=null;Destroy(leaf);}
                if(hinge){hinge.connectedBody=null;Destroy(hinge);}
                if(hardware==original)continue; // A cut through the hardware breaks the hinge mechanism.
                var baseAnchor=hingeBaseStock.transform.TransformPoint(record.BaseAnchor);
                var doorAnchor=door.transform.TransformPoint(record.DoorAnchor);
                var axis=door.transform.TransformDirection(record.DoorAxis);
                if(hingeBaseStock==original)hingeBaseStock=childAt(baseAnchor);
                if(door==original)door=childAt(doorAnchor);
                if(!hingeBaseStock || !door || hingeBaseStock==door)continue;
                record.Base=hingeBaseStock.Id;record.Door=door.Id;
                record.BaseAnchor=hingeBaseStock.transform.InverseTransformPoint(baseAnchor);
                record.DoorAnchor=door.transform.InverseTransformPoint(doorAnchor);
                record.DoorAxis=door.transform.InverseTransformDirection(axis).normalized;
                AddWorkshopHinge(hardware,hingeBaseStock,door,record);
            }
            if(hingeBase==original)hingeBase=null;
            if(hingeHeld==original)hingeHeld=null;
        }

        void ApplyCutFootprint(SiteObject item,Vector2[] outline)
        {
            if(!HasCutFootprint(outline))return;
            item.CutFootprint=(Vector2[])outline.Clone();
            // Spawned prism-capable stock has one standard render/collision child.
            // Replacing it, rather than adding an overlapping collider, keeps grabs and rays accurate.
            Material originalFinish=null;
            for(int i=item.transform.childCount-1;i>=0;i--){
                var child=item.transform.GetChild(i);
                if(!child.GetComponent<MeshFilter>() || !child.GetComponent<Collider>())continue;
                var original=child.GetComponent<MeshRenderer>();if(original)originalFinish=original.sharedMaterial;
                child.gameObject.SetActive(false);Destroy(child.gameObject);
            }
            var node=new GameObject("Cut stock prism");node.transform.SetParent(item.transform,false);
            var mesh=BuildCutPrismMesh(node,outline,item.Extents.y);
            node.GetComponent<MeshRenderer>().sharedMaterial=originalFinish?originalFinish:
                item.Stock==StockKind.OSB?OsbMaterial():IsTimberStock(item.Stock)?wood:steel;
            var collision=node.AddComponent<MeshCollider>();collision.convex=true;collision.sharedMesh=mesh;
            collision.contactOffset=Mathf.Clamp(item.Extents.y*.25f,.001f,.004f);
            item.Body.mass=Mathf.Clamp(item.Body.mass*FootprintArea(outline)/(item.Extents.x*item.Extents.z),.08f,50f);
            item.Body.ResetCenterOfMass();item.Body.ResetInertiaTensor();
        }

        static Mesh BuildCutPrismMesh(GameObject node,Vector2[] outline,float thickness)
        {
            var mesh=node.AddComponent<PaintVisual>().Mesh;mesh.name="Convex cut stock";
            var verts=new List<Vector3>(outline.Length*6);var uv=new List<Vector2>(outline.Length*6);var tris=new List<int>(outline.Length*12);
            float h=thickness*.5f;
            foreach(int sign in new[]{1,-1}){
                int offset=verts.Count;
                foreach(var p in outline){verts.Add(Xyz(p,sign*h));uv.Add(p*.73f);}
                for(int i=1;i<outline.Length-1;i++){
                    tris.Add(offset);tris.Add(offset+(sign>0?i+1:i));tris.Add(offset+(sign>0?i:i+1));
                }
            }
            for(int i=0;i<outline.Length;i++){
                var x=outline[i];var y=outline[(i+1)%outline.Length];int offset=verts.Count;
                verts.Add(Xyz(x,-h));verts.Add(Xyz(x,h));verts.Add(Xyz(y,h));verts.Add(Xyz(y,-h));
                float span=(x-y).magnitude*.73f;uv.Add(new(0,0));uv.Add(new(0,2*h*.73f));uv.Add(new(span,2*h*.73f));uv.Add(new(span,0));
                tris.AddRange(new[]{offset,offset+1,offset+2,offset,offset+2,offset+3});
            }
            mesh.SetVertices(verts);mesh.SetUVs(0,uv);mesh.SetTriangles(tris,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
            return mesh;
        }

        static Vector2[] MirrorCutFootprint(Vector2[] input)
        {
            if(!HasCutFootprint(input))return input;
            var reflected=new Vector2[input.Length];
            for(int i=0;i<input.Length;i++){
                var p=input[input.Length-i-1];reflected[i]=new Vector2(-p.x,p.y);
            }
            return reflected;
        }

        static bool CutOutlineLine(IReadOnlyList<Vector2> outline,Vector2 plane,float line,out Vector2 low,out Vector2 high)
        {
            low=high=default;float min=float.PositiveInfinity,max=float.NegativeInfinity;
            var tangent=new Vector2(-plane.y,plane.x);
            for(int i=0;i<outline.Count;i++){
                var a=outline[i];var b=outline[(i+1)%outline.Count];float d=Vector2.Dot(a,plane)-line,e=Vector2.Dot(b,plane)-line;
                if((d<0)==(e<0) && Mathf.Abs(d)>.0001f)continue;
                Vector2 p=Mathf.Abs(d)<.0001f?a:Vector2.LerpUnclamped(a,b,d/(d-e));
                float t=Vector2.Dot(p,tangent);
                if(t<min){min=t;low=p;}if(t>max){max=t;high=p;}
            }
            return max-min>.008f;
        }

        void AddPolygonSnapSplinters(SiteObject piece,Vector2 plane,float line,int sign)
        {
            if(!CutOutlineLine(piece.CutFootprint,plane,line,out var a,out var b))return;
            float width=Mathf.Min(.009f,(b-a).magnitude*.13f);
            for(int i=1;i<=5;i++){
                var p=Vector2.Lerp(a,b,i/6f)+sign*plane*.002f;
                var chip=Box("Broken grain",Xyz(p,(i%2==0?.26f:-.22f)*piece.Extents.y),
                    new Vector3(width,Mathf.Min(.01f,piece.Extents.y*.4f),.012f+i%3*.004f),wood,piece.transform,false);
                chip.transform.localRotation=Quaternion.LookRotation(Xyz(plane)*sign,Vector3.up);
            }
        }

        static bool ClipIncisionToOutline(ref TimberIncision mark,IReadOnlyList<Vector2> outline)
        {
            var start=mark.Start;var delta=mark.End-start;float lo=0,hi=1;
            for(int i=0;i<outline.Count;i++){
                var a=outline[i];var edge=outline[(i+1)%outline.Count]-a;
                float x=Cross2(edge,start-a)-edge.magnitude*.0022f;
                float slope=Cross2(edge,delta);
                if(Mathf.Abs(slope)<.0000001f){if(x<0)return false;continue;}
                float t=-x/slope;
                if(slope>0)lo=Mathf.Max(lo,t);else hi=Mathf.Min(hi,t);
                if(hi-lo<.0001f)return false;
            }
            mark.Start=start+delta*lo;mark.End=start+delta*hi;return true;
        }

        void TransferPrismFinish(SiteObject original,SiteObject a,Vector2 ac,SiteObject b,Vector2 bc)
        {
            int availablePaint=MaxWorldPaintTiles-pieces.Sum(p=>p.Paint.Count)+original.Paint.Count;
            int availableIncisions=MaxWorldIncisions-pieces.Sum(p=>p.Incisions.Count)+original.Incisions.Count;
            void Decorate(SiteObject child,Vector2 origin)
            {
                foreach(var p in original.Paint){
                    if(availablePaint<=0 || child.Paint.Count>=MaxPaintTiles)break;
                    var local=new Vector2(Mathf.Min((p.X+.5f)*PaintCell,original.Extents.x-.001f)-original.Extents.x*.5f,
                        Mathf.Min((p.Z+.5f)*PaintCell,original.Extents.z-.001f)-original.Extents.z*.5f)-origin;
                    if(!InsideOutline(child.CutFootprint,local,PaintCell*.55f))continue;
                    int x=PaintIndex(local.x,child.Extents.x),z=PaintIndex(local.y,child.Extents.z);
                    if(child.Paint.Any(t=>t.X==x && t.Z==z && t.Face==p.Face))continue;
                    child.Paint.Add(new PaintTile{X=x,Z=z,Face=p.Face,Colour=p.Colour});availablePaint--;
                }
                foreach(var mark in original.Incisions){
                    if(availableIncisions<=0 || child.Incisions.Count>=MaxPieceIncisions)break;
                    var copy=mark;copy.Start-=origin;copy.End-=origin;
                    if(!ClipIncisionToOutline(ref copy,child.CutFootprint) || !ValidIncision(copy,child.Extents))continue;
                    child.Incisions.Add(copy);availableIncisions--;
                }
                RebuildPaint(child);RebuildIncisions(child);
            }
            Decorate(a,ac);Decorate(b,bc);
        }
    }
}