using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    [Serializable] public sealed class MetalCutShape
    {
        public Vector3 SourceSize, Centre;
        public Vector2[] SourceOutline;
        // Source-local half spaces: dot(normal,p) <= w. Bounded to protect save loading and replicas.
        public Vector4[] Planes;
    }

    public sealed partial class FoundationWorld
    {
        const int MaxMetalCutPlanes=8,MaxVolumeCutPieces=64;
        const float MetalKerf=.002f,MetalEpsilon=.000015f;
        sealed class MetalCell
        {
            public readonly List<List<Vector3>> Faces=new();
        }

        static bool SameMetalCut(MetalCutShape a,MetalCutShape b)=>
            a==null?b==null:b!=null && a.SourceSize==b.SourceSize && a.Centre==b.Centre &&
                SameCutFootprint(a.SourceOutline,b.SourceOutline) && a.Planes.SequenceEqual(b.Planes);

        static MetalCutShape MirrorMetalCut(MetalCutShape shape)=>shape==null?null:new MetalCutShape{
            SourceSize=shape.SourceSize,Centre=new Vector3(-shape.Centre.x,shape.Centre.y,shape.Centre.z),
            SourceOutline=MirrorCutFootprint(shape.SourceOutline),Planes=shape.Planes.Select(p=>new Vector4(-p.x,p.y,p.z,p.w)).ToArray()};
        static Vector3 PlaneNormal(Vector4 plane)=>new(plane.x,plane.y,plane.z);
        static Vector4 MetalPlane(Vector3 axis,float offset)=>new(axis.x,axis.y,axis.z,offset);
        static float DistanceFromMetalPlane(Vector3 point,Vector4 plane)=>Vector3.Dot(point,PlaneNormal(plane))-plane.w;

        static MetalCell ExtrudeMetalCell(IReadOnlyList<Vector3> basePoints,Vector3 length)
        {
            var cell=new MetalCell();var end=basePoints.Select(p=>p+length).ToList();
            cell.Faces.Add(basePoints.ToList());cell.Faces.Add(end);
            for(int i=0;i<basePoints.Count;i++){
                int j=(i+1)%basePoints.Count;
                cell.Faces.Add(new(){basePoints[i],basePoints[j],end[j],end[i]});
            }
            return cell;
        }

        static MetalCell MetalBox(Vector3 centre,Vector3 size)
        {
            var h=size*.5f;
            return ExtrudeMetalCell(new[]{
                centre+new Vector3(-h.x,-h.y,-h.z),centre+new Vector3(h.x,-h.y,-h.z),
                centre+new Vector3(h.x,-h.y,h.z),centre+new Vector3(-h.x,-h.y,h.z)},Vector3.up*size.y);
        }

        static void MakeMetalTube(List<MetalCell> cells,Vector3 centre,float length,float outer,float inner,bool vertical)
        {
            const int segments=16;
            for(int i=0;i<segments;i++){
                float a=i*2*Mathf.PI/segments,b=(i+1)*2*Mathf.PI/segments;
                Vector3 At(float angle,float radius)=>centre+(vertical?
                    new Vector3(Mathf.Cos(angle)*radius,-length*.5f,Mathf.Sin(angle)*radius):
                    new Vector3(-length*.5f,Mathf.Cos(angle)*radius,Mathf.Sin(angle)*radius));
                cells.Add(ExtrudeMetalCell(new[]{At(a,outer),At(b,outer),At(b,inner),At(a,inner)},
                    (vertical?Vector3.up:Vector3.right)*length));
            }
        }

        static List<MetalCell> SourceMetalCells(StockKind stock,Vector3 size,Vector2[] outline)
        {
            var cells=new List<MetalCell>(16);
            if(stock==StockKind.MetalPipe){
                MakeMetalTube(cells,Vector3.zero,size.x,size.y*.5f,size.y*.33f,false);
            }else if(stock==StockKind.AngleBracket){
                for(int flange=0;flange<2;flange++){
                    bool horizontal=flange==0;
                    float min=horizontal?-BracketHalf:-BracketHalf+BracketGauge;
                    float holeMin=.014f-BracketHoleRadius,holeMax=.014f+BracketHoleRadius;
                    Span(-BracketHalf,BracketHalf,min,holeMin);
                    Span(-BracketHalf,BracketHalf,holeMax,BracketHalf);
                    Span(-BracketHalf,-.024f-BracketHoleRadius,holeMin,holeMax);
                    Span(-.024f+BracketHoleRadius,.024f-BracketHoleRadius,holeMin,holeMax);
                    Span(.024f+BracketHoleRadius,BracketHalf,holeMin,holeMax);
                    void Span(float x0,float x1,float t0,float t1){
                        float x=(x0+x1)*.5f,t=(t0+t1)*.5f,h=-BracketHalf+BracketGauge*.5f;
                        cells.Add(MetalBox(horizontal?new(x,h,t):new(x,t,h),
                            horizontal?new(x1-x0,BracketGauge,t1-t0):new(x1-x0,t1-t0,BracketGauge)));
                    }
                }
            }else if(stock==StockKind.Hinge){
                cells.Add(MetalBox(new(-.027f,0,0),new(.041f,size.y,.0035f)));
                cells.Add(MetalBox(new(.027f,0,0),new(.041f,size.y,.0035f)));
                MakeMetalTube(cells,Vector3.zero,size.y,.007f,.002f,true);
            }else if(HasCutFootprint(outline)){
                cells.Add(ExtrudeMetalCell(outline.Select(p=>Xyz(p,-size.y*.5f)).ToArray(),Vector3.up*size.y));
            }else cells.Add(MetalBox(Vector3.zero,size));
            return cells;
        }

        static void AddMetalPoint(List<Vector3> points,Vector3 point)
        {
            if(!points.Any(p=>(p-point).sqrMagnitude<MetalEpsilon*MetalEpsilon))points.Add(point);
        }

        static MetalCell ClipMetalCell(MetalCell input,Vector4 plane)
        {
            bool inside=false,outside=false;
            foreach(var face in input.Faces)foreach(var point in face){
                float d=DistanceFromMetalPlane(point,plane);inside|=d<-MetalEpsilon;outside|=d>MetalEpsilon;
            }
            if(!outside)return input;
            if(!inside)return null;
            var output=new MetalCell();var cap=new List<Vector3>(18);
            foreach(var face in input.Faces){
                var clipped=new List<Vector3>(face.Count+1);
                var previous=face[face.Count-1];float d=DistanceFromMetalPlane(previous,plane);
                foreach(var point in face){
                    float e=DistanceFromMetalPlane(point,plane);
                    if((d>0)!=(e>0)){
                        var crossing=Vector3.LerpUnclamped(previous,point,d/(d-e));
                        AddMetalPoint(clipped,crossing);AddMetalPoint(cap,crossing);
                    }
                    if(e<=0)AddMetalPoint(clipped,point);
                    if(Mathf.Abs(e)<MetalEpsilon)AddMetalPoint(cap,point);
                    d=e;previous=point;
                }
                if(clipped.Count>=3)output.Faces.Add(clipped);
            }
            if(cap.Count<3)return null;
            var middle=cap.Aggregate(Vector3.zero,(sum,x)=>sum+x)/cap.Count;
            var n=PlaneNormal(plane);
            var xAxis=Vector3.Cross(n,Mathf.Abs(n.y)>.85f?Vector3.right:Vector3.up).normalized;
            var yAxis=Vector3.Cross(n,xAxis);
            float Bearing(Vector3 p)=>Mathf.Atan2(Vector3.Dot(p-middle,yAxis),Vector3.Dot(p-middle,xAxis));
            cap.Sort((a,b)=>Bearing(a).CompareTo(Bearing(b)));
            output.Faces.Add(cap);
            return output.Faces.Count>=4?output:null;
        }

        static List<MetalCell> ClipMetalCells(List<MetalCell> cells,Vector4 plane)
        {
            var result=new List<MetalCell>(cells.Count);
            foreach(var cell in cells){
                var fragment=ClipMetalCell(cell,plane);
                if(fragment!=null)result.Add(fragment);
            }
            return result;
        }

        static List<MetalCell> BuildMetalCutCells(StockKind stock,MetalCutShape shape)
        {
            var cells=SourceMetalCells(stock,shape.SourceSize,shape.SourceOutline);
            foreach(var plane in shape.Planes)cells=ClipMetalCells(cells,plane);
            return cells;
        }

        static bool MetalCutBounds(List<MetalCell> cells,out Vector3 centre,out Vector3 size)
        {
            var lo=Vector3.one*float.PositiveInfinity;var hi=Vector3.one*float.NegativeInfinity;
            foreach(var cell in cells)foreach(var face in cell.Faces)foreach(var p in face){
                lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);
            }
            centre=(lo+hi)*.5f;size=hi-lo;
            return FinitePoint(size) && Mathf.Min(size.x,size.y,size.z)>=.0015f &&
                Mathf.Max(size.x,size.y,size.z)>=.012f;
        }

        static bool ValidMetalCut(PieceData piece)
        {
            var d=piece.MetalCut;
            if(d==null)return true;
            if(!piece.WasCut || !WeldableWorkshopStock(piece.Stock) || HasCutFootprint(piece.CutFootprint) ||
               !FinitePoint(d.SourceSize) || d.SourceSize.magnitude>9f || Mathf.Min(d.SourceSize.x,d.SourceSize.y,d.SourceSize.z)<.0015f ||
               !FinitePoint(d.Centre) || d.Planes==null || d.Planes.Length<1 || d.Planes.Length>MaxMetalCutPlanes ||
               d.Planes.Any(p=>!FinitePoint(PlaneNormal(p)) || !float.IsFinite(p.w) || Mathf.Abs(p.w)>5f ||
                   Mathf.Abs(PlaneNormal(p).sqrMagnitude-1f)>.002f))return false;
            if(HasCutFootprint(d.SourceOutline) && !ValidCutFootprint(new PieceData{
                Stock=piece.Stock,Size=d.SourceSize,WasCut=true,CutFootprint=d.SourceOutline}))return false;
            if(piece.Stock==StockKind.AngleBracket && (d.SourceSize-AngleBracketSize).sqrMagnitude>1e-6f)return false;
            if(piece.Stock==StockKind.Hinge && (d.SourceSize-HingeSize).sqrMagnitude>1e-6f)return false;
            if(piece.Stock==StockKind.MetalPipe && !ValidExpandedStock(new PieceData{
                Stock=StockKind.MetalPipe,Size=d.SourceSize,WasCut=true}))return false;
            return MetalCutBounds(BuildMetalCutCells(piece.Stock,d),out var centre,out var size) &&
                (size-piece.Size).sqrMagnitude<1e-6f && (centre-d.Centre).sqrMagnitude<1e-6f;
        }

        static Mesh MetalCellMesh(MetalCell cell,Vector3 centre)
        {
            var vertices=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();
            var all=cell.Faces.SelectMany(x=>x).ToList();var inside=all.Aggregate(Vector3.zero,(sum,p)=>sum+p)/all.Count;
            foreach(var face in cell.Faces){
                Vector3 faceNormal=Vector3.zero,midpoint=Vector3.zero;
                for(int i=0;i<face.Count;i++){
                    faceNormal+=Vector3.Cross(face[i]-face[0],face[(i+1)%face.Count]-face[0]);
                    midpoint+=face[i];
                }
                if(faceNormal.sqrMagnitude<1e-15f)continue;
                bool flip=Vector3.Dot(faceNormal,midpoint/face.Count-inside)<0;
                var tangent=(face[1]-face[0]).normalized;var binormal=Vector3.Cross(faceNormal.normalized,tangent);
                int start=vertices.Count;
                foreach(var p in face){
                    vertices.Add(p-centre);uv.Add(new(Vector3.Dot(p,tangent),Vector3.Dot(p,binormal)));
                }
                for(int j=1;j<face.Count-1;j++)triangles.AddRange(new[]{start,start+(flip?j+1:j),start+(flip?j:j+1)});
            }
            if(triangles.Count<12)return null;
            var mesh=new Mesh{name="Cut steel fragment"};mesh.SetVertices(vertices);mesh.SetUVs(0,uv);
            mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();return mesh;
        }

        // Rebuild only from bounded trusted stock primitives; never send meshes over the relay.
        void ApplyMetalCut(SiteObject item,MetalCutShape shape,List<MetalCell> precomputed=null)
        {
            if(shape==null)return;
            item.MetalCut=shape;
            foreach(var c in item.GetComponents<Collider>()){c.enabled=false;Destroy(c);}
            for(int i=item.transform.childCount-1;i>=0;i--){
                var t=item.transform.GetChild(i);t.gameObject.SetActive(false);Destroy(t.gameObject);
            }
            foreach(var cell in precomputed??BuildMetalCutCells(item.Stock,shape)){
                var mesh=MetalCellMesh(cell,shape.Centre);if(!mesh)continue;
                var node=new GameObject("Shaped metal");node.transform.SetParent(item.transform,false);
                node.AddComponent<MeshFilter>().sharedMesh=mesh;
                node.AddComponent<MeshRenderer>().sharedMaterial=steel;
                var col=node.AddComponent<MeshCollider>();col.convex=true;col.sharedMesh=mesh;col.contactOffset=.001f;
                item.GeneratedMetalMeshes??=new List<Mesh>();item.GeneratedMetalMeshes.Add(mesh);
            }
            item.Body.ResetCenterOfMass();item.Body.ResetInertiaTensor();
        }

        bool TryCutMetalVolume(SiteObject piece,Vector3 normal,Vector3 touch)
        {
            if(!CanSplitStock(piece) || !WeldableWorkshopStock(piece.Stock) || normal.sqrMagnitude<.98f || normal.sqrMagnitude>1.02f)return false;
            var prior=piece.MetalCut??new MetalCutShape{
                SourceSize=piece.Extents,SourceOutline=piece.CutFootprint,Planes=Array.Empty<Vector4>()};
            if(prior.Planes.Length>=MaxMetalCutPlanes ||
                pieces.Count(p=>p && p.MetalCut!=null)+(piece.MetalCut!=null?1:2)>MaxVolumeCutPieces)return false;
            var current=BuildMetalCutCells(piece.Stock,prior);
            float offset=Vector3.Dot(normal,touch+prior.Centre);
            var lowPlane=MetalPlane(normal,offset-MetalKerf*.5f);var highPlane=MetalPlane(-normal,-offset-MetalKerf*.5f);
            var low=ClipMetalCells(current,lowPlane);var high=ClipMetalCells(current,highPlane);
            if(!MetalCutBounds(low,out var ca,out var sizeA) || !MetalCutBounds(high,out var cb,out var sizeB))return false;
            if(held==piece)Release(ref held);if(leftHeld==piece)Release(ref leftHeld);
            SiteObject Make(Vector3 centre,Vector3 size,Vector4 plane,List<MetalCell> cells)
            {
                var child=Spawn(piece.Stock,size,piece.transform.TransformPoint(centre-prior.Centre),piece.transform.rotation);
                var shape=new MetalCutShape{SourceSize=prior.SourceSize,SourceOutline=prior.SourceOutline,
                    Centre=centre,Planes=prior.Planes.Concat(new[]{plane}).ToArray()};
                child.WasCut=true;child.InspectionLabel+="   /   cut";
                ApplyMetalCut(child,shape,cells);
                foreach(var m in piece.Marks){
                    if(DistanceFromMetalPlane(m+prior.Centre,plane)<=.002f)AddMark(child,m+prior.Centre-centre);
                }
                foreach(var m in piece.FastenerTargets){
                    if(DistanceFromMetalPlane(m+prior.Centre,plane)<=.001f)child.FastenerTargets.Add(m+prior.Centre-centre);
                }
                return child;
            }
            var first=Make(ca,sizeA,lowPlane,low);var second=Make(cb,sizeB,highPlane,high);
            TransferCutConnections(piece,first,second,normal,offset-Vector3.Dot(normal,prior.Centre));
            var movement=Vector3.ClampMagnitude(piece.Body.linearVelocity,2f);
            var separation=piece.transform.TransformDirection(normal)*.035f;
            first.Body.linearVelocity=movement-separation;second.Body.linearVelocity=movement+separation;
            pieces.Remove(piece);piece.gameObject.SetActive(false);Destroy(piece.gameObject);
            return true;
        }
    }

}
