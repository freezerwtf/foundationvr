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
        const int PlasterFinish=3;
        static readonly Vector3 PaintPotSize=new(.24f,.25f,.24f);
        static readonly Color[] PaintColours={new(.87f,.81f,.68f),new(.12f,.34f,.27f),new(.44f,.17f,.12f),new(.82f,.81f,.77f),
            new(.24f,.36f,.52f),new(.17f,.18f,.19f),new(.95f,.72f,.12f),new(.36f,.21f,.12f),new(.95f,.91f,.80f)};
        static bool ValidPaintColour(int c)=>c>=0 && c<PaintColours.Length;
        static bool Paintable(StockKind stock)=>stock==StockKind.Timber || stock==StockKind.Drywall || stock==StockKind.Brick || stock==StockKind.SheetSteel;
        static int PaintRefill(int available,int loaded)=>Math.Max(0,Math.Min(available,PaintBrushCapacity-loaded));
        static int PaintIndex(float coordinate,float size)=>Mathf.Clamp(Mathf.FloorToInt((coordinate+size*.5f)/PaintCell),0,Mathf.Max(0,Mathf.CeilToInt(size/PaintCell)-1));
        static bool PaintCellFits(PaintTile t,Vector3 size)=>t!=null && ValidPaintColour(t.Colour) && (t.Face==1 || t.Face==-1) &&
            t.X>=0 && t.Z>=0 && t.X*PaintCell<size.x && t.Z*PaintCell<size.z;
        static bool ValidPaintPiece(PieceData p)=>(p.Stock==StockKind.PaintPot?
            ValidPaintColour(p.PaintColour) && p.SupplyUnits>=0 && p.SupplyUnits<=PaintPotCapacity && (p.Size-PaintPotSize).sqrMagnitude<.000001f:
            p.PaintColour==0) && (p.Paint==null || p.Paint.Count==0 || (Paintable(p.Stock) && p.Paint.Count<=MaxPaintTiles &&
            p.Paint.All(t=>PaintCellFits(t,p.Size) && (t.Colour!=PlasterFinish || p.Stock==StockKind.Drywall)) && p.Paint.Select(t=>(t.X,t.Z,t.Face)).Distinct().Count()==p.Paint.Count));

        Material[] paintMaterials;
        SiteObject paintDip,paintSurface;
        int paintFace;
        Vector3 paintPrevious;
        Material PaintMaterial(int colour)
        {
            paintMaterials??=new Material[PaintColours.Length];
            return paintMaterials[colour] ??= Shaded(colour==PlasterFinish?"Plaster skim":"Workshop paint "+colour,PaintColours[colour],colour==PlasterFinish?.03f:.29f);
        }

        // The licensed pail's rim is at the top of its bounds. Its inner walls
        // taper roughly from 55% of the width at the base to 88% at the mouth.
        static float PailFillHeight(float fill)=>Mathf.Lerp(-.36f,.38f,Mathf.Clamp01(fill));
        static Vector3 PailFillScale(Vector3 dimensions,float fill)=>new(
            dimensions.x*Mathf.Lerp(.58f,.78f,Mathf.Clamp01(fill)),.004f,
            dimensions.z*Mathf.Lerp(.61f,.82f,Mathf.Clamp01(fill)));
        Transform MakePailFill(Transform pail,Bounds fit,string name,Material material)
        {
            var disk=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disk.name=name;disk.transform.SetParent(pail,false);
            disk.transform.localPosition=fit.center+Vector3.up*fit.size.y*PailFillHeight(1f);
            disk.transform.localScale=PailFillScale(fit.size,1f);
            var collider=disk.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
            disk.GetComponent<Renderer>().sharedMaterial=material;
            return disk.transform;
        }
        void SetPailFill(Transform fill,BoxCollider box,int amount,int capacity)
        {
            if(!fill || !box)return;
            fill.gameObject.SetActive(amount>0);
            float fraction=amount/(float)capacity;
            fill.localPosition=box.center+Vector3.up*box.size.y*PailFillHeight(fraction);
            fill.localScale=PailFillScale(box.size,fraction);
        }
        Transform PaintFillVisual(Transform pot,Bounds fit,int colour)=>
            MakePailFill(pot,fit,colour==PlasterFinish?"Plaster in pail":"Paint in pail",PaintMaterial(colour));

        void RefreshPaintPot(SiteObject pot)
        {
            if(!pot || pot.Stock!=StockKind.PaintPot || !pot.PaintFill)return;
            var box=pot.GetComponent<BoxCollider>();
            SetPailFill(pot.PaintFill,box,pot.SupplyUnits,PaintPotCapacity);
            pot.PaintFill.GetComponent<Renderer>().sharedMaterial=PaintMaterial(pot.PaintColour);
        }

        SiteObject colouredBrush;
        Renderer[] brushBristles;
        MaterialPropertyBlock bristleTint;
        int brushTintCharge=-1,brushTintColour=-1;
        void RefreshBrushColour(SiteObject brush)
        {
            if(!brush)return;
            if(colouredBrush!=brush){
                colouredBrush=brush;
                // The sourced FBX separates Beech handle, Steel ferrule, and
                // one Bristle bundle, so no paint touches its metal or handle.
                brushBristles=brush.GetComponentsInChildren<Renderer>(true).Where(r=>
                    r.name.IndexOf("bristle",StringComparison.OrdinalIgnoreCase)>=0).ToArray();
                brushTintCharge=-1;brushTintColour=-1;
            }
            if(brushTintCharge==brush.PaintCharge && brushTintColour==brush.PaintColour)return;
            brushTintCharge=brush.PaintCharge;brushTintColour=brush.PaintColour;
            bristleTint??=new MaterialPropertyBlock();
            foreach(var bristles in brushBristles){
                if(!bristles || !bristles.sharedMaterial)continue;
                bristles.GetPropertyBlock(bristleTint);
                var dry=bristles.sharedMaterial.color;
                float load=brush.PaintCharge/(float)PaintBrushCapacity;
                bool wet=brush.PaintCharge>0 && ValidPaintColour(brush.PaintColour);
                bristleTint.SetColor("_Color",wet?Color.Lerp(dry,PaintColours[brush.PaintColour],Mathf.Lerp(.55f,.99f,load)):dry);
                bristleTint.SetFloat("_Glossiness",wet?Mathf.Lerp(.26f,.49f,load):bristles.sharedMaterial.GetFloat("_Glossiness"));
                bristles.SetPropertyBlock(bristleTint);
            }
        }

        void UpdatePhysicalPaint(SiteObject right,SiteObject left)
        {
            var brush=right && right.IsTool && right.Tool==ToolKind.Paintbrush?right:
                left && left.IsTool && left.Tool==ToolKind.Paintbrush?left:null;
            if(!brush || !brush.WorkingTip || !hardwareXR || CrewGuest){paintDip=null;paintSurface=null;return;}
            RefreshBrushColour(brush);
            var tip=brush.WorkingTip.position;
            var bounds=brush.GetComponent<BoxCollider>();
            var axis=(tip-brush.transform.TransformPoint(bounds.center)).normalized;
            SiteObject pot=null;
            foreach(var p in pieces){
                if(!p || !p.PaintFill || p.PaintColour==PlasterFinish || p.SupplyUnits<=0 || Vector3.Dot(p.transform.up,Vector3.up)<.9f)continue;
                Vector3 local=p.PaintFill.InverseTransformPoint(tip);
                if(local.x*local.x+local.z*local.z>.18f || Mathf.Abs(tip.y-p.PaintFill.position.y)>.025f || Vector3.Dot(axis,p.transform.up)>-.45f)continue;
                pot=p;break;
            }
            if(pot){
                if(paintDip!=pot && (brush.PaintCharge==0 || brush.PaintColour==pot.PaintColour)){
                    int add=PaintRefill(pot.SupplyUnits,brush.PaintCharge);
                    if(add>0){
                        brush.PaintColour=pot.PaintColour;brush.PaintCharge+=add;pot.SupplyUnits-=add;
                        RefreshPaintPot(pot);RefreshBrushColour(brush);crewRevision++;Feedback(.12f);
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
            brush.PaintCharge--;RefreshBrushColour(brush);RebuildPaint(target);crewRevision++;Feedback(.045f);
            RecordWorkshopPractice("paint");
        }

        SiteObject plasterDip,plasterBoard,plasterLoadTool;
        Vector3 plasterPrevious;
        int plasterFace;
        Transform plasterLoadVisual;
        void RefreshPlasterLoad(SiteObject tool)
        {
            if(!tool)return;
            if(plasterLoadTool!=tool){
                if(plasterLoadVisual)Destroy(plasterLoadVisual.gameObject);
                plasterLoadTool=tool;plasterLoadVisual=null;
            }
            if(!plasterLoadVisual && tool.PaintCharge>0){
                var box=tool.GetComponent<BoxCollider>();if(!box)return;
                // This float applies material with the bottom of its broad plate.
                var cover=Box("Wet plaster on float",box.center+Vector3.down*(box.size.y*.52f),
                    new Vector3(box.size.x*.80f,.005f,box.size.z*.81f),PaintMaterial(PlasterFinish),tool.transform,false);
                var collision=cover.GetComponent<Collider>();if(collision)collision.enabled=false;
                plasterLoadVisual=cover.transform;
            }
            if(!plasterLoadVisual)return;
            plasterLoadVisual.gameObject.SetActive(tool.PaintCharge>0);
            var scale=plasterLoadVisual.localScale;
            scale.y=Mathf.Lerp(.002f,.010f,Mathf.Clamp01(tool.PaintCharge/12f));
            plasterLoadVisual.localScale=scale;
        }
        void TransferPlaster(SiteObject floatTool,Vector3 bladePoint)
        {
            RefreshPlasterLoad(floatTool);
            foreach(var pot in pieces){
                if(!pot || pot.Stock!=StockKind.PaintPot || pot.PaintColour!=PlasterFinish || !pot.PaintFill ||
                   pot.SupplyUnits<=0 || pot.transform.up.y<.75f || floatTool.transform.up.y<.42f)continue;
                var q=pot.PaintFill.InverseTransformPoint(bladePoint);
                if(q.x*q.x+q.z*q.z>.22f || Mathf.Abs(bladePoint.y-pot.PaintFill.position.y)>.047f)continue;
                if(plasterDip!=pot && floatTool.PaintCharge==0){
                    var dose=Mathf.Min(12,pot.SupplyUnits);
                    floatTool.PaintCharge=dose;pot.SupplyUnits-=dose;
                    RefreshPaintPot(pot);RefreshPlasterLoad(floatTool);crewRevision++;Feedback(.12f);
                }
                plasterDip=pot;plasterBoard=null;return;
            }
            plasterDip=null;
            if(floatTool.PaintCharge==0){plasterBoard=null;return;}
            foreach(var board in pieces){
                if(!board || board.Stock!=StockKind.Drywall)continue;
                var local=board.transform.InverseTransformPoint(bladePoint);var half=board.Extents*.5f;
                if(Mathf.Abs(local.x)>half.x || Mathf.Abs(local.z)>half.z || Mathf.Abs(Mathf.Abs(local.y)-half.y)>.046f)continue;
                int face=local.y>=0?1:-1;
                if(Vector3.Dot(floatTool.transform.up,board.transform.up*face)<.54f)continue;
                if(plasterBoard!=board || plasterFace!=face){
                    plasterBoard=board;plasterFace=face;plasterPrevious=local;return;
                }
                var step=local-plasterPrevious;step.y=0;
                if(step.sqrMagnitude<.028f*.028f)return;
                plasterPrevious=local;
                if(step.sqrMagnitude>.19f*.19f)return;
                // Cover a modest strip across the travel with the wide flat blade.
                var cross=Vector3.Cross(Vector3.up,step.normalized)*.048f;
                int added=0;
                for(int i=-1;i<=1 && floatTool.PaintCharge>0;i++){
                    var stroke=local+cross*i;
                    if(Mathf.Abs(stroke.x)>half.x || Mathf.Abs(stroke.z)>half.z)continue;
                    var tile=new PaintTile{X=PaintIndex(stroke.x,board.Extents.x),Z=PaintIndex(stroke.z,board.Extents.z),Face=face,Colour=PlasterFinish};
                    int existing=board.Paint.FindIndex(x=>x.X==tile.X && x.Z==tile.Z && x.Face==tile.Face);
                    if(existing>=0 && board.Paint[existing].Colour==PlasterFinish)continue;
                    if(existing>=0)board.Paint[existing]=tile;
                    else if(board.Paint.Count<MaxPaintTiles && pieces.Sum(o=>o.Paint.Count)<MaxWorldPaintTiles)board.Paint.Add(tile);
                    else break;
                    floatTool.PaintCharge--;added++;
                }
                if(added>0){RebuildPaint(board);RefreshPlasterLoad(floatTool);crewRevision++;Feedback(.045f);}
                return;
            }
            plasterBoard=null;
        }
        void TransferCutPaint(SiteObject old,SiteObject left,SiteObject right,float cut,float leftX,float rightX,int axis=0)
        {
            if(old.Paint.Count==0)return;
            foreach(var tile in old.Paint){
                float x=Mathf.Min(((axis==2?tile.Z:tile.X)+.5f)*PaintCell,old.Extents[axis]-.001f)-old.Extents[axis]*.5f;
                var piece=x<cut?left:right;
                int index=PaintIndex(x-(x<cut?leftX:rightX),piece.Extents[axis]);
                int px=axis==2?tile.X:index,pz=axis==2?index:tile.Z;
                if(piece.Paint.Any(t=>t.X==px && t.Z==pz && t.Face==tile.Face))continue;
                piece.Paint.Add(new PaintTile{X=px,Z=pz,Face=tile.Face,Colour=tile.Colour});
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
                renderer.sharedMaterials=Enumerable.Range(0,PaintColours.Length).Select(PaintMaterial).ToArray();
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            var verts=new List<Vector3>(item.Paint.Count*4);
            var normals=new List<Vector3>(item.Paint.Count*4);
            var triangles=Enumerable.Range(0,PaintColours.Length).Select(_=>new List<int>()).ToArray();
            var size=item.Extents;
            foreach(var t in item.Paint){
                float x=t.X*PaintCell-size.x*.5f,z=t.Z*PaintCell-size.z*.5f;
                float xmax=Mathf.Min(x+PaintCell,size.x*.5f),zmax=Mathf.Min(z+PaintCell,size.z*.5f);
                float y=t.Face*(size.y*.5f+.00075f);
                if(HasCutFootprint(item.CutFootprint)){
                    List<Vector2> tile=new(){new(x,z),new(xmax,z),new(xmax,zmax),new(x,zmax)};
                    var outline=item.CutFootprint;
                    for(int j=0;j<outline.Length && tile.Count>=3;j++){
                        var point=outline[j];var edge=(outline[(j+1)%outline.Length]-point).normalized;
                        var outside=new Vector2(edge.y,-edge.x);
                        tile=ClipFootprint(tile,outside,Vector2.Dot(outside,point));
                    }
                    if(tile.Count<3 || FootprintArea(tile)<1e-7f)continue;
                    int offset=verts.Count;
                    foreach(var point in tile){verts.Add(Xyz(point,y));normals.Add(Vector3.up*t.Face);}
                    for(int j=1;j<tile.Count-1;j++){
                        triangles[t.Colour].Add(offset);triangles[t.Colour].Add(offset+(t.Face>0?j+1:j));
                        triangles[t.Colour].Add(offset+(t.Face>0?j:j+1));
                    }
                    continue;
                }
                int a=verts.Count;
                verts.Add(new(x,y,z));verts.Add(new(x,y,zmax));verts.Add(new(xmax,y,zmax));verts.Add(new(xmax,y,z));
                for(int j=0;j<4;j++)normals.Add(Vector3.up*t.Face);
                triangles[t.Colour].AddRange(t.Face>0?new[]{a,a+1,a+2,a,a+2,a+3}:new[]{a,a+2,a+1,a,a+3,a+2});
            }
            var mesh=item.PaintMesh;mesh.Clear();mesh.SetVertices(verts);mesh.SetNormals(normals);mesh.subMeshCount=PaintColours.Length;
            for(int i=0;i<triangles.Length;i++)mesh.SetTriangles(triangles[i],i);
            mesh.RecalculateBounds();
        }
    }
}
