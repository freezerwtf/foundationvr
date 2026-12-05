using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        static int SpawnPaintIndex(int kind,int variant)=>kind==15?PlasterFinish:variant<3?variant:variant+1;
        static int SpawnOptionCount(int kind)=>kind switch{
            0 or 1 or 5 or 7 or 10 or 12 or 13 or 14 =>5,
            3 or 16 or 19 or 20 =>4,
            26=>3,
            21=>2,
            11=>PaintOptionLabels.Length,
            2 or 8 or 9 or 15 or 17 or 18 or 22 or EmptyBucketMaterialId or SandBucketMaterialId or WaterBucketMaterialId or DirtBucketMaterialId or ExcavatorMaterialId or DumpTruckMaterialId or ConeMaterialId or BarrierMaterialId or ScaffoldMaterialId=>1,
            _=>PlusWorkshopStockOptionCount(kind)
        };
        static readonly string[] PaintOptionLabels={"Linen","Workshop green","Oxide red","Slate blue","Charcoal","Safety yellow","Walnut","Ivory"};
        static readonly string[] SpawnLengths={"0.6 m","1.2 m","1.6 m","2.4 m","3.0 m"};
        static string ExpandedSpawnLabel(int kind)=>kind switch{
            26=>"OSB sheet",19=>"Cinder block",20=>"Steel pipe",21=>"Climbing ladder",22=>"Door hinge",EmptyBucketMaterialId=>"Empty bucket",SandBucketMaterialId=>"Sand bucket",WaterBucketMaterialId=>"Water bucket",DirtBucketMaterialId=>"Dirt bucket",ExcavatorMaterialId=>"Excavator",DumpTruckMaterialId=>"Dump truck",ConeMaterialId=>"Traffic cone",BarrierMaterialId=>"Site barrier",ScaffoldMaterialId=>"Scaffold bay",
            _=>IsPlusWorkshopStock(kind)?PlusWorkshopStockLabel(kind):SpawnMaterialLabels[kind]
        };
        static readonly string[] SpawnMaterialLabels={"Timber board","Steel bar","Brick","Plasterboard","","Nail","","Screw","Gravel bucket","Survey stake","Sheet metal","Paint","Timber stud","Timber post","Flat steel bar","Mixing plaster","Plywood sheet","Mortar pail","90\u00b0 angle bracket"};
        static string[] ExpandedSpawnOptions(int kind)=>kind switch{
            0 or 1 or 12 or 13 or 14=>SpawnLengths,
            3=>new[]{"1.2 x 0.6 m","2.4 x 1.2 m","0.6 x 0.6 m","2.4 m fire board"},
            5=>new[]{"65 mm","100 mm","140 mm","180 mm","220 mm"},
            7=>new[]{"65 mm","90 mm","120 mm","160 mm","200 mm"},
            10=>new[]{"0.65 x 0.45 m","1.2 x 0.6 m","1.8 x 0.9 m","2.4 x 1.2 m","3.0 x 1.5 m"},
            11=>PaintOptionLabels,
            26=>new[]{"Half sheet - 9 mm","Full sheet - 18 mm","Floor sheet - 22 mm"},
            16=>new[]{"1.22 x 0.61 m","2.44 x 1.22 m","0.61 x 0.61 m","2.44 m thick ply"},
            19=>new[]{"100 mm deep","140 mm deep","190 mm deep","Half block"},
            20=>new[]{"1 m / 25 mm","1.5 m / 40 mm","2 m / 60 mm","3 m / 89 mm"},
            21=>new[]{"2.1 m","3.0 m"},
            _=>PlusWorkshopStockOptions(kind)
        };
        static Vector3 DrywallStockSize(int v)=>v switch{0=>new(1.20f,.0125f,.60f),1=>new(2.40f,.0125f,1.20f),2=>new(.60f,.0125f,.60f),_=>new(2.40f,.015f,1.20f)};
        static Vector3 PlywoodStockSize(int v)=>v switch{0=>new(1.22f,.018f,.61f),1=>new(2.44f,.018f,1.22f),2=>new(.61f,.018f,.61f),_=>new(2.44f,.024f,1.22f)};
        static Vector3 CinderBlockSize(int v)=>v switch{0=>new(.39f,.19f,.10f),1=>new(.39f,.19f,.14f),2=>new(.39f,.19f,.19f),_=>new(.19f,.19f,.19f)};
        static Vector3 MetalPipeSize(int v)=>v switch{0=>new(1f,.025f,.025f),1=>new(1.5f,.040f,.040f),2=>new(2f,.060f,.060f),_=>new(3f,.089f,.089f)};
        static Vector3 LadderSize(int v)=>v switch{0=>new(.47f,2.10f,.19f),_=>new(.55f,3f,.21f)};
        static readonly Vector3 HingeSize=new(.10f,.064f,.018f);
        static Vector3 OsbStockSize(int option)=>option switch{
            0=>new(1.22f,.009f,.61f),1=>new(2.44f,.018f,1.22f),2=>new(2.44f,.022f,1.22f),_=>Vector3.zero
        };
        static bool ValidExpandedStock(PieceData p)
        {
            if(SitePropModel(p.Stock)!=null)
                return p.SupplyUnits==0 && SitePropLoaded(p.Stock) &&
                    ((p.Size-SitePropSize(p.Stock)).sqrMagnitude<1e-6f ||
                     (p.Stock==StockKind.TrafficCone && (p.Size-LegacyConeSize).sqrMagnitude<1e-6f));
            if(p.Stock==StockKind.OSB){
                if(p.SupplyUnits!=0)return false;
                for(int i=0;i<3;i++){
                    var profile=OsbStockSize(i);
                    if((p.Size-profile).sqrMagnitude<1e-6f ||
                       (p.WasCut && p.Size.x>=.025f && p.Size.x<profile.x+.001f &&
                        Mathf.Abs(p.Size.y-profile.y)<.001f && Mathf.Abs(p.Size.z-profile.z)<.001f))return true;
                }
                return false;
            }
            int options=p.Stock switch{StockKind.CinderBlock=>4,StockKind.MetalPipe=>4,StockKind.Ladder=>2,StockKind.Hinge=>1,_=>0};
            if(options==0)return true;
            if(p.SupplyUnits!=0)return false;
            if(p.Stock==StockKind.MetalPipe && p.WasCut && p.Size.x>=.089f && p.Size.x<=3.001f){
                for(int i=0;i<4;i++){var profile=MetalPipeSize(i);if(Mathf.Abs(p.Size.y-profile.y)<.001f && Mathf.Abs(p.Size.z-profile.z)<.001f)return true;}
            }
            for(int i=0;i<options;i++){
                Vector3 expected=p.Stock switch{
                    StockKind.CinderBlock=>CinderBlockSize(i),StockKind.MetalPipe=>MetalPipeSize(i),
                    StockKind.Ladder=>LadderSize(i),_=>HingeSize};
                if((p.Size-expected).sqrMagnitude<1e-6f)return true;
            }
            return false;
        }
        Material cinderBlockMaterial;
        bool BuildExpandedStock(Transform root,StockKind stock,Vector3 size,bool collision)
        {
            switch(stock){
                case StockKind.TrafficCone:case StockKind.StreetBarrier:case StockKind.Scaffold:return BuildSiteProp(root,stock,size,collision);
                case StockKind.Wheelbarrow:return BuildWheelbarrow(root,size,collision);
                case StockKind.Excavator:case StockKind.DumpTruck:return BuildWorkshopVehicle(root,stock,size,collision);
                case StockKind.CinderBlock:
                    if(!cinderBlockMaterial)cinderBlockMaterial=Surface("concrete_block_wall_02",new Color(.48f,.48f,.46f),.06f,0,Vector2.one);
                    var mat=cinderBlockMaterial?cinderBlockMaterial:concrete;
                    float wall=.022f;
                    ExpandedBox(root,"Long wall",new(0,0,(size.z-wall)*.5f),new(size.x,size.y,wall),mat,collision);
                    ExpandedBox(root,"Long wall",new(0,0,-(size.z-wall)*.5f),new(size.x,size.y,wall),mat,collision);
                    ExpandedBox(root,"End web",new((size.x-wall)*.5f,0,0),new(wall,size.y,size.z-2*wall),mat,collision);
                    ExpandedBox(root,"End web",new(-(size.x-wall)*.5f,0,0),new(wall,size.y,size.z-2*wall),mat,collision);
                    if(size.x>.25f)ExpandedBox(root,"Centre web",Vector3.zero,new(wall,size.y,size.z-2*wall),mat,collision);
                    return true;
                case StockKind.MetalPipe:
                    ExpandedTube(root,"Open steel pipe",size.x,size.y*.5f,size.y*.33f,steel,collision);
                    return true;
                case StockKind.Hinge:
                    ExpandedBox(root,"Hinge leaf",new(-.027f,0,0),new(.041f,size.y,.0035f),steel,collision);
                    ExpandedBox(root,"Hinge leaf",new(.027f,0,0),new(.041f,size.y,.0035f),steel,collision);
                    var barrel=new GameObject("Pin barrel");barrel.transform.SetParent(root,false);barrel.transform.localRotation=Quaternion.Euler(0,0,90);
                    ExpandedTube(barrel.transform,"Pin",size.y,.007f,.002f,steel,collision);
                    return true;
                case StockKind.Ladder:return BuildSectionedLadder(root,size,collision);
                default:return false;
            }
        }
        void ExpandedBox(Transform root,string label,Vector3 centre,Vector3 size,Material material,bool collision)
        {
            var obj=Box(label,centre,size,material,root);
            if(!collision){var collider=obj.GetComponent<Collider>();collider.enabled=false;Destroy(collider);}
        }
        static void ExpandedCollider(Transform root,Vector3 centre,Vector3 size)
        {
            var collider=root.gameObject.AddComponent<BoxCollider>();collider.center=centre;collider.size=size;
            collider.contactOffset=.0025f;
        }
        Mesh ExpandedTubeMesh(float length,float radius,float innerRadius)
        {
            const int segments=18;
            var v=new List<Vector3>(segments*16);var uv=new List<Vector2>(segments*16);var tri=new List<int>(segments*24);
            for(int i=0;i<segments;i++){
                float a=i*Mathf.PI*2/segments,b=(i+1)*Mathf.PI*2/segments;
                Vector2 an=new(Mathf.Cos(a),Mathf.Sin(a)),bn=new(Mathf.Cos(b),Mathf.Sin(b));
                Vector3 Pt(float x,Vector2 n,float r)=>new(x,n.x*r,n.y*r);
                float x=length*.5f;
                void Quad(Vector3 p,Vector3 q,Vector3 r,Vector3 s){
                    int start=v.Count;v.Add(p);v.Add(q);v.Add(r);v.Add(s);
                    uv.Add(new(0,0));uv.Add(new(1,0));uv.Add(new(1,1));uv.Add(new(0,1));
                    tri.Add(start);tri.Add(start+1);tri.Add(start+2);tri.Add(start);tri.Add(start+2);tri.Add(start+3);
                }
                Quad(Pt(-x,an,radius),Pt(-x,bn,radius),Pt(x,bn,radius),Pt(x,an,radius));
                Quad(Pt(-x,bn,innerRadius),Pt(-x,an,innerRadius),Pt(x,an,innerRadius),Pt(x,bn,innerRadius));
                Quad(Pt(x,an,radius),Pt(x,bn,radius),Pt(x,bn,innerRadius),Pt(x,an,innerRadius));
                Quad(Pt(-x,bn,radius),Pt(-x,an,radius),Pt(-x,an,innerRadius),Pt(-x,bn,innerRadius));
            }
            var mesh=new Mesh { name="Open circular stock" };mesh.SetVertices(v);mesh.SetTriangles(tri,0);mesh.SetUVs(0,uv);mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
        }
        readonly Dictionary<Vector3,Mesh> expandedTubeMeshes=new();
        void ExpandedTube(Transform root,string title,float length,float radius,float innerRadius,Material material,bool collision)
        {
            var obj=new GameObject(title);obj.transform.SetParent(root,false);
            var key=new Vector3(length,radius,innerRadius);
            if(!expandedTubeMeshes.TryGetValue(key,out Mesh mesh))expandedTubeMeshes.Add(key,mesh=ExpandedTubeMesh(length,radius,innerRadius));
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;obj.AddComponent<MeshRenderer>().sharedMaterial=material;
            if(!collision)return;
            var capsule=obj.AddComponent<CapsuleCollider>();capsule.direction=0;capsule.height=length;capsule.radius=radius;capsule.contactOffset=.0025f;
        }
    }
}
