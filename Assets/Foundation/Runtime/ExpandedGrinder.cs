using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        readonly Collider[] grinderContactHits=new Collider[28];
        SiteObject grinderWorkpiece;
        Vector3 grinderLast,grinderSurfaceLocal;
        float grinderContactSeconds,grinderNextSpark;
        ParticleSystem grinderSparks;
        Material grinderDiscMaterial;
        static bool ValidCutSheetSteel(PieceData p)=>p.WasCut && p.Size.x>=.089f && p.Size.x<3.001f &&
            Mathf.Abs(p.Size.y-SheetSteelThickness)<.001f && p.Size.z>=.449f && p.Size.z<=1.501f;
        static bool GrindableWorkshopStock(StockKind stock)=>stock==StockKind.Steel || stock==StockKind.SheetSteel || stock==StockKind.MetalPipe;
        void ConfigureExpandedGrinder(SiteObject tool,Bounds fit)
        {
            tool.HasGripLocal=true;tool.GripLocal=fit.center-Vector3.forward*fit.size.z*.22f;
            var spindle=new GameObject("Grinding disc spindle").transform;spindle.SetParent(tool.transform,false);
            spindle.localPosition=new Vector3(fit.center.x,fit.min.y-.010f,fit.max.z-fit.size.z*.12f);
            tool.WorkingTip=spindle;
            grinderDiscMaterial??=Shaded("Abrasive cutting disc",new Color(.055f,.052f,.050f),.08f);
            var disc=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name="Abrasive disc";disc.transform.SetParent(spindle,false);
            disc.transform.localScale=new(.115f,.003f,.115f);
            var dummy=disc.GetComponent<Collider>();dummy.enabled=false;Destroy(dummy);
            disc.GetComponent<Renderer>().sharedMaterial=grinderDiscMaterial;
            var shield=new GameObject("Disc guard");shield.transform.SetParent(spindle,false);
            var solid=shield.AddComponent<MeshFilter>();
            var vertices=new Vector3[40];var triangles=new int[114];
            for(int i=0;i<20;i++){
                float radians=Mathf.PI*(.5f+i/19f);
                var edge=new Vector3(Mathf.Sin(radians),0,Mathf.Cos(radians));
                vertices[2*i]=edge*.060f+Vector3.up*.007f;
                vertices[2*i+1]=edge*.037f+Vector3.up*.007f;
                if(i==19)continue;
                int s=i*6,j=i*2;
                triangles[s]=j;triangles[s+1]=j+2;triangles[s+2]=j+1;
                triangles[s+3]=j+2;triangles[s+4]=j+3;triangles[s+5]=j+1;
            }
            var guard=new Mesh{name="Half-disc guard"};guard.vertices=vertices;guard.triangles=triangles;guard.RecalculateNormals();
            solid.sharedMesh=guard;shield.AddComponent<MeshRenderer>().sharedMaterial=steel;
        }
        void UpdateExpandedGrinder(SiteObject tool,bool powered,float dt)
        {
            if(!tool || !tool.IsTool || tool.Tool!=ToolKind.AngleGrinder || !tool.WorkingTip || !powered || CrewGuest){
                grinderWorkpiece=null;grinderContactSeconds=0;return;
            }
            var disc=tool.WorkingTip;Vector3 position=disc.position;
            int count=Physics.OverlapSphereNonAlloc(position,.075f,grinderContactHits,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            SiteObject piece=null;Vector3 surface=default;float nearest=.1f;
            for(int i=0;i<count;i++){
                var collider=grinderContactHits[i];var item=collider.GetComponentInParent<SiteObject>();
                if(!item || item==held || item==leftHeld || item.IsTool || !GrindableWorkshopStock(item.Stock) ||
                    !pieces.Contains(item) || HasWorkshopHinge(item) || joints.Any(j=>j.A==item.Id || j.B==item.Id) ||
                    placedNails.Values.Any(n=>n.Board==item || n.Backing==item))continue;
                var p=collider.ClosestPoint(position);var local=item.transform.InverseTransformPoint(p);
                if(Mathf.Abs(local.x)>item.Extents.x*.5f-.10f)continue;
                if(Mathf.Abs(Vector3.Dot(item.transform.right,disc.up))<.55f)continue;
                float distance=Vector3.Distance(position,p);
                float depth=Mathf.Abs(Vector3.Dot(p-position,disc.up));
                if(depth>.029f || distance>.061f || distance>nearest)continue;
                nearest=distance;surface=p;piece=item;
            }
            if(!piece){grinderWorkpiece=null;grinderContactSeconds=0;return;}
            var surfaceLocal=piece.transform.InverseTransformPoint(surface);
            if(grinderWorkpiece!=piece || Mathf.Abs(grinderSurfaceLocal.x-surfaceLocal.x)>.035f || (grinderLast-position).sqrMagnitude>.16f*.16f){
                grinderWorkpiece=piece;grinderContactSeconds=0;grinderSurfaceLocal=surfaceLocal;
            }
            grinderLast=position;grinderContactSeconds+=Mathf.Min(dt,.04f);
            if(Time.unscaledTime>=grinderNextSpark){grinderNextSpark=Time.unscaledTime+.075f;EmitExpandedGrinderSparks(surface,disc.forward);}
            if(grinderContactSeconds<Mathf.Lerp(.34f,.84f,Mathf.Clamp01(piece.Extents.y/.08f)))return;
            grinderWorkpiece=null;grinderContactSeconds=0;
            if(pieces.Count>=400){Tell("Clear a space before cutting more stock.");return;}
            var size=piece.Extents;float cut=grinderSurfaceLocal.x;
            float a=cut+size.x*.5f,b=size.x-a;
            if(a<.09f || b<.09f)return;
            var sa=new Vector3(a,size.y,size.z);var sb=new Vector3(b,size.y,size.z);
            var pa=piece.transform.TransformPoint(new Vector3(-b*.5f-.003f,0,0));
            var pb=piece.transform.TransformPoint(new Vector3(a*.5f+.003f,0,0));
            var orientation=piece.transform.rotation;var stock=piece.Stock;
            pieces.Remove(piece);piece.gameObject.SetActive(false);Destroy(piece.gameObject);
            var first=Spawn(stock,sa,pa,orientation);var second=Spawn(stock,sb,pb,orientation);
            first.WasCut=second.WasCut=true;first.Body.AddForce(-(orientation*Vector3.right)*.05f,ForceMode.Impulse);
            second.Body.AddForce(orientation*Vector3.right*.05f,ForceMode.Impulse);
            EmitExpandedGrinderSparks(surface,disc.forward);Feedback(.24f);Tell("Metal cut.");RecordWorkshopPractice("grinder");
        }
        void EmitExpandedGrinderSparks(Vector3 at,Vector3 direction)
        {
            if(!grinderSparks){
                var obj=new GameObject("Grinder sparks");obj.transform.SetParent(transform,false);
                grinderSparks=obj.AddComponent<ParticleSystem>();grinderSparks.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var main=grinderSparks.main;main.playOnAwake=false;main.loop=false;main.duration=1;
                main.startLifetime=new ParticleSystem.MinMaxCurve(.11f,.22f);main.startSpeed=new ParticleSystem.MinMaxCurve(.8f,2.8f);
                main.startSize=new ParticleSystem.MinMaxCurve(.007f,.015f);main.startColor=new Color(1,.54f,.13f,.95f);
                main.simulationSpace=ParticleSystemSimulationSpace.World;main.maxParticles=84;
                var emission=grinderSparks.emission;emission.enabled=false;
                var shape=grinderSparks.shape;shape.shapeType=ParticleSystemShapeType.Cone;shape.angle=14;shape.radius=.0015f;
                grinderSparks.GetComponent<ParticleSystemRenderer>().material=new Material(Shader.Find("Sprites/Default"));
            }
            grinderSparks.transform.SetPositionAndRotation(at,Quaternion.LookRotation(direction));grinderSparks.Emit(6);
        }
    }
}
