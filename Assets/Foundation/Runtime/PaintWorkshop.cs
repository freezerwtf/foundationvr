using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Freezer.Foundation
{
    [Serializable] public sealed class PaintTile
    {
        public int X,Z,Face,Colour;
    }

    public sealed partial class FoundationWorld
    {
        const int PaintPotCapacity=64,PaintBrushCapacity=8,MaxPaintTiles=1024,MaxWorldPaintTiles=3000;
        const float PaintCell=.05f;
        static readonly Vector3 PaintPotSize=new(.24f,.25f,.24f);
        static readonly Color[] PaintColours={new(.87f,.81f,.68f),new(.12f,.34f,.27f),new(.44f,.17f,.12f)};
        static bool ValidPaintColour(int c)=>c>=0 && c<3;
        static bool Paintable(StockKind stock)=>stock==StockKind.Timber || stock==StockKind.Drywall || stock==StockKind.Brick || stock==StockKind.SheetSteel;
        static int PaintRefill(int available,int loaded)=>Math.Max(0,Math.Min(available,PaintBrushCapacity-loaded));
        static int PaintIndex(float coordinate,float size)=>Mathf.Clamp(Mathf.FloorToInt((coordinate+size*.5f)/PaintCell),0,Mathf.Max(0,Mathf.CeilToInt(size/PaintCell)-1));
        static bool PaintCellFits(PaintTile t,Vector3 size)=>t!=null && ValidPaintColour(t.Colour) && (t.Face==1 || t.Face==-1) &&
            t.X>=0 && t.Z>=0 && t.X*PaintCell<size.x && t.Z*PaintCell<size.z;
        static bool ValidPaintPiece(PieceData p)=>(p.Stock==StockKind.PaintPot?
            ValidPaintColour(p.PaintColour) && p.SupplyUnits>=0 && p.SupplyUnits<=PaintPotCapacity && (p.Size-PaintPotSize).sqrMagnitude<.000001f:
            p.PaintColour==0) && (p.Paint==null || p.Paint.Count==0 || (Paintable(p.Stock) && p.Paint.Count<=MaxPaintTiles &&
            p.Paint.All(t=>PaintCellFits(t,p.Size)) && p.Paint.Select(t=>(t.X,t.Z,t.Face)).Distinct().Count()==p.Paint.Count));

        Material[] paintMaterials;
        SiteObject paintDip,paintSurface;
        int paintFace;
        Vector3 paintPrevious;
        Material PaintMaterial(int colour)
        {
            paintMaterials??=new Material[3];
            return paintMaterials[colour] ??= Shaded("Workshop paint "+colour,PaintColours[colour],.29f);
        }

        Transform PaintFillVisual(Transform pot,Bounds fit,int colour)
        {
            var disk=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disk.name="Paint surface";disk.transform.SetParent(pot,false);
            disk.transform.localPosition=fit.center;disk.transform.localScale=new(fit.size.x*.63f,.003f,fit.size.z*.63f);
            disk.GetComponent<Collider>().enabled=false;
            Destroy(disk.GetComponent<Collider>());
            disk.GetComponent<Renderer>().sharedMaterial=PaintMaterial(colour);
            return disk.transform;
        }

        void RefreshPaintPot(SiteObject pot)
        {
            if(!pot || !pot.PaintFill)return;
            var box=pot.GetComponent<BoxCollider>();
            pot.PaintFill.gameObject.SetActive(pot.SupplyUnits>0);
            pot.PaintFill.localPosition=box.center+Vector3.up*box.size.y*Mathf.Lerp(-.25f,.15f,pot.SupplyUnits/(float)PaintPotCapacity);
            pot.PaintFill.GetComponent<Renderer>().sharedMaterial=PaintMaterial(pot.PaintColour);
        }

        void UpdatePhysicalPaint(SiteObject right,SiteObject left)
        {
            var brush=right && right.IsTool && right.Tool==ToolKind.Paintbrush?right:
                left && left.IsTool && left.Tool==ToolKind.Paintbrush?left:null;
            if(!brush || !brush.WorkingTip || !hardwareXR || CrewGuest){paintDip=null;paintSurface=null;return;}
            var tip=brush.WorkingTip.position;
            var bounds=brush.GetComponent<BoxCollider>();
            var axis=(tip-brush.transform.TransformPoint(bounds.center)).normalized;
            SiteObject pot=null;
            foreach(var p in pieces){
                if(!p || !p.PaintFill || p.SupplyUnits<=0 || Vector3.Dot(p.transform.up,Vector3.up)<.9f)continue;
                Vector3 local=p.PaintFill.InverseTransformPoint(tip);
                if(local.x*local.x+local.z*local.z>.18f || Mathf.Abs(tip.y-p.PaintFill.position.y)>.025f || Vector3.Dot(axis,p.transform.up)>-.45f)continue;
                pot=p;break;
            }
            if(pot){
                if(paintDip!=pot && (brush.PaintCharge==0 || brush.PaintColour==pot.PaintColour)){
                    int add=PaintRefill(pot.SupplyUnits,brush.PaintCharge);
                    if(add>0){
                        brush.PaintColour=pot.PaintColour;brush.PaintCharge+=add;pot.SupplyUnits-=add;
                        RefreshPaintPot(pot);crewRevision++;Feedback(.12f);
                    }
                }
                paintDip=pot;paintSurface=null;return;
            }
            paintDip=null;
            if(brush.PaintCharge==0 ||
               !Physics.Raycast(tip-axis*.026f,axis,out var hit,.059f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)){
                paintSurface=null;return;
            }
            var target=hit.collider.GetComponentInParent<SiteObject>();
            if(!target || target.IsTool || !Paintable(target.Stock)){paintSurface=null;return;}
            var n=target.transform.InverseTransformDirection(hit.normal);
            if(Mathf.Abs(n.y)<.95f){paintSurface=null;return;}
            int face=n.y>=0?1:-1;
            var localPoint=target.transform.InverseTransformPoint(hit.point);
            if(paintSurface!=target || paintFace!=face || (localPoint-paintPrevious).sqrMagnitude>.12f*.12f){
                paintSurface=target;paintFace=face;paintPrevious=localPoint;return;
            }
            if((localPoint-paintPrevious).sqrMagnitude<.018f*.018f)return;
            paintPrevious=localPoint;
            var tile=new PaintTile{X=PaintIndex(localPoint.x,target.Extents.x),Z=PaintIndex(localPoint.z,target.Extents.z),Face=face,Colour=brush.PaintColour};
            int existing=target.Paint.FindIndex(t=>t.X==tile.X && t.Z==tile.Z && t.Face==tile.Face);
            if(existing>=0){if(target.Paint[existing].Colour==tile.Colour)return;target.Paint[existing]=tile;}
            else {if(target.Paint.Count>=MaxPaintTiles || pieces.Sum(p=>p.Paint.Count)>=MaxWorldPaintTiles)return;target.Paint.Add(tile);}
            brush.PaintCharge--;RebuildPaint(target);crewRevision++;Feedback(.045f);
        }

        void TransferCutPaint(SiteObject old,SiteObject left,SiteObject right,float cut,float leftX,float rightX)
        {
            if(old.Paint.Count==0)return;
            foreach(var tile in old.Paint){
                float x=Mathf.Min((tile.X+.5f)*PaintCell,old.Extents.x-.001f)-old.Extents.x*.5f;
                var piece=x<cut?left:right;
                int index=PaintIndex(x-(x<cut?leftX:rightX),piece.Extents.x);
                if(piece.Paint.Any(t=>t.X==index && t.Z==tile.Z && t.Face==tile.Face))continue;
                piece.Paint.Add(new PaintTile{X=index,Z=tile.Z,Face=tile.Face,Colour=tile.Colour});
            }
            RebuildPaint(left);RebuildPaint(right);
        }

        void RestorePaint(SiteObject item,List<PaintTile> state)
        {
            if(item.Paint.Count==(state?.Count??0) && item.Paint.Zip(state??item.Paint,(a,b)=>a.X==b.X && a.Z==b.Z && a.Face==b.Face && a.Colour==b.Colour).All(x=>x))return;
            item.Paint.Clear();
            if(state!=null)item.Paint.AddRange(state);
            RebuildPaint(item);
        }

        void RebuildPaint(SiteObject item)
        {
            if(!item.PaintMesh){
                if(item.Paint.Count==0)return;
                var view=new GameObject("Brush paint");
                view.transform.SetParent(item.transform,false);
                item.PaintMesh=view.AddComponent<PaintVisual>().Mesh;
                var renderer=view.GetComponent<MeshRenderer>();
                renderer.sharedMaterials=new[]{PaintMaterial(0),PaintMaterial(1),PaintMaterial(2)};
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            var verts=new List<Vector3>(item.Paint.Count*4);
            var normals=new List<Vector3>(item.Paint.Count*4);
            var triangles=new[]{new List<int>(),new List<int>(),new List<int>()};
            var size=item.Extents;
            foreach(var t in item.Paint){
                float x=t.X*PaintCell-size.x*.5f,z=t.Z*PaintCell-size.z*.5f;
                float xmax=Mathf.Min(x+PaintCell,size.x*.5f),zmax=Mathf.Min(z+PaintCell,size.z*.5f);
                float y=t.Face*(size.y*.5f+.00075f);
                int a=verts.Count;
                verts.Add(new(x,y,z));verts.Add(new(x,y,zmax));verts.Add(new(xmax,y,zmax));verts.Add(new(xmax,y,z));
                for(int j=0;j<4;j++)normals.Add(Vector3.up*t.Face);
                triangles[t.Colour].AddRange(t.Face>0?new[]{a,a+1,a+2,a,a+2,a+3}:new[]{a,a+2,a+1,a,a+3,a+2});
            }
            var mesh=item.PaintMesh;mesh.Clear();mesh.SetVertices(verts);mesh.SetNormals(normals);mesh.subMeshCount=3;
            for(int i=0;i<3;i++)mesh.SetTriangles(triangles[i],i);
            mesh.RecalculateBounds();
        }
    }
}
