using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Freezer.Foundation
{
    [Serializable] public struct TimberIncision
    {
        public Vector2 Start, End;
        public int Face;
    }

    public sealed partial class FoundationWorld
    {
        const int MaxPieceIncisions=96,MaxWorldIncisions=1200;
        const float IncisionMin=.007f,IncisionMax=.05f;
        SiteObject carvingBoard, carvingKnife;
        Vector2 carvePrevious;
        int carvingFace;
        Material incisionLight;

        static bool IncisionStep(float distanceSquared)=>
            distanceSquared>=IncisionMin*IncisionMin && distanceSquared<=IncisionMax*IncisionMax;
        static bool IncisionPointFits(Vector2 p,Vector3 size)=>
            Mathf.Abs(p.x)<=size.x*.5f-.0035f && Mathf.Abs(p.y)<=size.z*.5f-.0035f;
        static bool ValidIncision(TimberIncision i,Vector3 size)=>
            (i.Face==1 || i.Face==-1) && IncisionPointFits(i.Start,size) && IncisionPointFits(i.End,size) &&
            (i.End-i.Start).sqrMagnitude>1e-8f && (i.End-i.Start).sqrMagnitude<=(IncisionMax+.0001f)*(IncisionMax+.0001f);
        static bool ValidCarving(PieceData p)=>p.Incisions==null || p.Incisions.Count==0 ||
            (p.Stock==StockKind.Timber && p.Incisions.Count<=MaxPieceIncisions && p.Incisions.All(i=>ValidIncision(i,p.Size)));

        void UpdatePhysicalCarving(SiteObject right,SiteObject left)
        {
            var knife=right && right.IsTool && right.Tool==ToolKind.UtilityKnife?right:
                left && left.IsTool && left.Tool==ToolKind.UtilityKnife?left:null;
            if(!hardwareXR || CrewGuest || !FindKnifeContact(knife,StockKind.Timber,.0035f,.028f,null,
                out var board,out var local,out int face)){carvingBoard=null;return;}
            var point=new Vector2(local.x,local.z);
            if(!IncisionPointFits(point,board.Extents)){carvingBoard=null;return;}
            float delta=(point-carvePrevious).sqrMagnitude;
            if(board!=carvingBoard || knife!=carvingKnife || face!=carvingFace || delta>.115f*.115f){
                carvingBoard=board;carvingKnife=knife;carvingFace=face;carvePrevious=point;return;
            }
            if(delta<IncisionMin*IncisionMin)return;
            var previous=carvePrevious;carvePrevious=point;
            int available=Mathf.Min(MaxPieceIncisions-board.Incisions.Count,MaxWorldIncisions-pieces.Sum(p=>p.Incisions.Count));
            if(available<=0)return;
            int segments=Mathf.CeilToInt(Mathf.Sqrt(delta)/(IncisionMax-.0001f));
            if(segments<1 || segments>available)return;
            for(int i=0;i<segments;i++){
                var a=Vector2.Lerp(previous,point,i/(float)segments);
                var b=Vector2.Lerp(previous,point,(i+1f)/segments);
                if(board.Incisions.Any(j=>j.Face==face &&
                    (((j.Start-a).sqrMagnitude<.00000625f && (j.End-b).sqrMagnitude<.00000625f) ||
                     ((j.End-a).sqrMagnitude<.00000625f && (j.Start-b).sqrMagnitude<.00000625f))))continue;
                board.Incisions.Add(new TimberIncision{Start=a,End=b,Face=face});
            }
            RebuildIncisions(board);crewRevision++;Feedback(.045f);RecordWorkshopPractice("knife");
        }

        static bool ClipIncision(ref TimberIncision i,float min,float max,float shift,int axis=0)
        {
            int coord=axis==2?1:0;
            float start=i.Start[coord],delta=i.End[coord]-start;
            var offset=Vector2.zero;offset[coord]=shift;
            if(Mathf.Abs(delta)<.000001f){
                if(start<min || start>max)return false;
                i.Start-=offset;i.End-=offset;return true;
            }
            float a=(min-start)/delta,b=(max-start)/delta;
            float lo=Mathf.Max(0,Mathf.Min(a,b)),hi=Mathf.Min(1,Mathf.Max(a,b));
            if(hi-lo<.0001f)return false;
            var from=i.Start;var to=i.End;
            i.Start=Vector2.LerpUnclamped(from,to,lo)-offset;
            i.End=Vector2.LerpUnclamped(from,to,hi)-offset;
            return true;
        }

        void TransferCutIncisions(SiteObject old,SiteObject left,SiteObject right,float leftX,float rightX,int axis=0)
        {
            if(old.Incisions.Count==0)return;
            // Splitting must not grow the total saved engraving data without limit.
            int remaining=MaxWorldIncisions-pieces.Sum(p=>p.Incisions.Count)+old.Incisions.Count;
            void Transfer(SiteObject piece,float centre)
            {
                float half=piece.Extents[axis]*.5f-.0036f;
                foreach(var mark in old.Incisions){
                    if(remaining<=0)break;
                    var clipped=mark;
                    if(!ClipIncision(ref clipped,centre-half,centre+half,centre,axis) || !ValidIncision(clipped,piece.Extents))continue;
                    piece.Incisions.Add(clipped);remaining--;
                }
                RebuildIncisions(piece);
            }
            Transfer(left,leftX);Transfer(right,rightX);
        }

        void RestoreIncisions(SiteObject item,List<TimberIncision> state)
        {
            if(item.Incisions.Count==(state?.Count??0) && (state==null || item.Incisions.SequenceEqual(state)))return;
            item.Incisions.Clear();if(state!=null)item.Incisions.AddRange(state);
            RebuildIncisions(item);
        }

        void RebuildIncisions(SiteObject board)
        {
            if(!board.IncisionMesh){
                if(board.Incisions.Count==0)return;
                var view=new GameObject("Timber engraving");
                view.transform.SetParent(board.transform,false);
                board.IncisionMesh=view.AddComponent<PaintVisual>().Mesh;
                board.IncisionMesh.name="Timber engraving facets";
                var renderer=view.GetComponent<MeshRenderer>();
                incisionLight??=Shaded("Freshly scored timber",new Color(.60f,.40f,.21f),.07f);
                renderer.sharedMaterials=new[]{incisionLight,dark};
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            // An inset-colour reading with separate light/shadow facets. The board collider and strength stay unchanged.
            var verts=new List<Vector3>(board.Incisions.Count*8);
            var normals=new List<Vector3>(board.Incisions.Count*8);
            var tris=new[]{new List<int>(),new List<int>()};
            foreach(var m in board.Incisions){
                var delta=(m.End-m.Start).normalized;
                var width=new Vector2(-delta.y,delta.x)*.0019f;
                float plane=board.Extents.y*.5f+.0012f;
                void Facet(Vector2 outer,int material)
                {
                    int n=verts.Count;
                    verts.Add(new(m.Start.x+outer.x,m.Face*(plane+.0004f),m.Start.y+outer.y));
                    verts.Add(new(m.End.x+outer.x,m.Face*(plane+.0004f),m.End.y+outer.y));
                    verts.Add(new(m.End.x,m.Face*plane,m.End.y));
                    verts.Add(new(m.Start.x,m.Face*plane,m.Start.y));
                    var normal=(Vector3.up*m.Face+new Vector3(-outer.x,0,-outer.y).normalized*.25f).normalized;
                    for(int k=0;k<4;k++)normals.Add(normal);
                    tris[material].AddRange((material==1)==(m.Face>0)?new[]{n,n+2,n+1,n,n+3,n+2}:new[]{n,n+1,n+2,n,n+2,n+3});
                }
                Facet(width,0);Facet(-width,1);
            }
            var mesh=board.IncisionMesh;mesh.Clear();mesh.SetVertices(verts);mesh.SetNormals(normals);
            mesh.subMeshCount=2;for(int k=0;k<2;k++)mesh.SetTriangles(tris[k],k);
            mesh.RecalculateBounds();
        }
    }
}
