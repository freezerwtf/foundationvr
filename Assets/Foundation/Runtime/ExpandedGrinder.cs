using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        readonly Collider[] grinderContactHits=new Collider[28];
        SiteObject grinderWorkpiece;
        Vector3 grinderLast,grinderSurfaceLocal;
        float grinderContactSeconds,grinderNextSpark,grinderNextFeedback;
        Vector2 grinderCutPlane;
        ParticleSystem grinderSparks;
        Material grinderDiscMaterial,grinderScuffMaterial;
        Mesh grinderScuffMesh,grinderIndexMesh;
        Material grinderIndexMaterial;
        SiteObject poweredGrinder;
        Transform spinningGrinderDisc;
        AudioSource grinderMotor,grinderLoad;
        bool grinderTouching;
        readonly GameObject[] grinderScuffs=new GameObject[96];
        SiteObject grinderScuffOwner;
        Vector3 grinderLastScuff;
        int grinderScuffIndex;
        float grinderNextScuff;
        static bool ValidCutSheetSteel(PieceData p)=>p.WasCut && p.Size.x<3.001f && p.Size.z<=1.501f &&
            Mathf.Abs(p.Size.y-SheetSteelThickness)<.001f &&
            (HasCutFootprint(p.CutFootprint)?ValidCutFootprint(p):p.Size.x>=.089f && p.Size.z>=.089f);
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
            AddGrinderDiscIndices(disc.transform);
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
                StopExpandedGrinder();return;
            }
            var disc=tool.WorkingTip;Vector3 position=disc.position;
            if(poweredGrinder!=tool){
                StopExpandedGrinder();poweredGrinder=tool;
                spinningGrinderDisc=disc.Find("Abrasive disc");
            }
            int count=Physics.OverlapSphereNonAlloc(position,.075f,grinderContactHits,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            SiteObject piece=null;Vector3 surface=default;float nearest=.1f;
            for(int i=0;i<count;i++){
                var collider=grinderContactHits[i];var item=collider.GetComponentInParent<SiteObject>();
                if(!item || item.IsTool || !GrindableWorkshopStock(item.Stock) || !pieces.Contains(item))continue;
                var p=collider.ClosestPoint(position);
                float distance=Vector3.Distance(position,p);
                float depth=Mathf.Abs(Vector3.Dot(p-position,disc.up));
                if(depth>.029f || distance>.061f || distance>nearest)continue;
                nearest=distance;surface=p;piece=item;
            }
            UpdateGrinderDrive(position,piece!=null,dt);
            if(!piece){grinderWorkpiece=null;grinderContactSeconds=0;return;}
            if(Time.unscaledTime>=grinderNextSpark){grinderNextSpark=Time.unscaledTime+.075f;EmitExpandedGrinderSparks(surface,disc.forward);}
            if(Time.unscaledTime>=grinderNextFeedback){
                grinderNextFeedback=Time.unscaledTime+.23f;Feedback(.12f);RecordWorkshopPractice("grinder");
            }
            var surfaceLocal=piece.transform.InverseTransformPoint(surface);
            AddGrinderScuff(piece,surface,position-surface,disc.forward);
            var localNormal=piece.transform.InverseTransformDirection(disc.up);
            var normal=Xz(localNormal);
            if(normal.sqrMagnitude<.25f || piece==held || piece==leftHeld || !CanSplitStock(piece)){
                grinderWorkpiece=null;grinderContactSeconds=0;return;
            }
            normal.Normalize();
            if(normal.x<-.00001f || (Mathf.Abs(normal.x)<=.00001f && normal.y<0))normal=-normal;
            // Round profiles preserve their hollow transverse cross-section. Flat and solid
            // steel use a real oblique outline through the thickness when angled.
            if(piece.Stock==StockKind.MetalPipe){
                if(Mathf.Abs(normal.x)<.50f){grinderWorkpiece=null;grinderContactSeconds=0;return;}
                normal=Vector2.right;
            }
            if(grinderWorkpiece==piece && Vector2.Dot(normal,grinderCutPlane)<0)normal=-normal;
            if(grinderWorkpiece==piece && Vector2.Dot(normal,grinderCutPlane)>.98f)normal=grinderCutPlane;
            int axis=Mathf.Abs(normal.y)>Mathf.Abs(normal.x)?2:0;
            bool prism=piece.Stock!=StockKind.MetalPipe &&
                (HasCutFootprint(piece.CutFootprint) || Mathf.Abs(normal.x*normal.y)>.001f);
            if(!prism && Mathf.Abs(surfaceLocal[axis])>=piece.Extents[axis]*.5f-.09f){
                grinderWorkpiece=null;grinderContactSeconds=0;return;
            }
            if(grinderWorkpiece!=piece || Vector2.Dot(normal,grinderCutPlane)<.98f ||
               Mathf.Abs(Vector2.Dot(normal,Xz(grinderSurfaceLocal-surfaceLocal)))>.045f ||
               (grinderLast-position).sqrMagnitude>.16f*.16f){
                grinderWorkpiece=piece;grinderContactSeconds=0;grinderSurfaceLocal=surfaceLocal;grinderCutPlane=normal;
            }
            float motion=Mathf.Clamp((grinderLast-position).magnitude,0,.03f);
            grinderLast=position;grinderContactSeconds+=Mathf.Min(dt,.04f)*(1f+motion*18f);
            if(grinderContactSeconds<Mathf.Lerp(.53f,1.18f,Mathf.Clamp01(piece.Extents.y/.08f)))return;
            grinderWorkpiece=null;grinderContactSeconds=0;
            if(prism){
                if(TryCutStockPrism(piece,normal,Vector2.Dot(normal,Xz(grinderSurfaceLocal)))){
                    EmitExpandedGrinderSparks(surface,disc.forward);Feedback(.24f);RecordWorkshopPractice("grinder");
                }
                return;
            }
            var size=piece.Extents;float cut=grinderSurfaceLocal[axis];
            float a=cut+size[axis]*.5f,b=size[axis]-a;
            if(a<.09f || b<.09f)return;
            var sa=size;var sb=size;sa[axis]=a;sb[axis]=b;
            var offsetA=Vector3.zero;var offsetB=Vector3.zero;
            offsetA[axis]=-b*.5f-.003f;offsetB[axis]=a*.5f+.003f;
            var pa=piece.transform.TransformPoint(offsetA);var pb=piece.transform.TransformPoint(offsetB);
            var orientation=piece.transform.rotation;var stock=piece.Stock;
            var velocity=Vector3.ClampMagnitude(piece.Body.linearVelocity,2f);
            var first=Spawn(stock,sa,pa,orientation);var second=Spawn(stock,sb,pb,orientation);
            TransferCutPaint(piece,first,second,cut,-b*.5f,a*.5f,axis);
            first.WasCut=second.WasCut=true;
            var separation=orientation*AxisVector(axis)*.035f;
            first.Body.linearVelocity=velocity-separation;second.Body.linearVelocity=velocity+separation;
            pieces.Remove(piece);piece.gameObject.SetActive(false);Destroy(piece.gameObject);
            EmitExpandedGrinderSparks(surface,disc.forward);Feedback(.24f);RecordWorkshopPractice("grinder");
        }
        void AddGrinderDiscIndices(Transform disc)
        {
            // Small asymmetric paint stripes on both faces make rotation visible without rotating the guard or contact frame.
            if(!grinderIndexMesh){
                grinderIndexMesh=new Mesh{name="Abrasive disc index stripes"};
                grinderIndexMesh.vertices=new[]{
                    new Vector3(.25f,.54f,-.032f),new Vector3(.42f,.54f,-.019f),new Vector3(.42f,.54f,.026f),new Vector3(.25f,.54f,.041f),
                    new Vector3(.25f,-.54f,-.032f),new Vector3(.42f,-.54f,-.019f),new Vector3(.42f,-.54f,.026f),new Vector3(.25f,-.54f,.041f)};
                grinderIndexMesh.triangles=new[]{0,2,1,0,3,2,4,5,6,4,6,7};
                grinderIndexMesh.RecalculateNormals();
            }
            grinderIndexMaterial??=Shaded("Faded abrasive wheel paint",new Color(.69f,.37f,.17f),.16f);
            var stripes=new GameObject("Abrasive disc index paint");stripes.transform.SetParent(disc,false);
            stripes.AddComponent<MeshFilter>().sharedMesh=grinderIndexMesh;
            var renderer=stripes.AddComponent<MeshRenderer>();renderer.sharedMaterial=grinderIndexMaterial;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void EnsureGrinderDriveAudio()
        {
            if(grinderMotor && grinderLoad)return;
            const int rate=24000;
            var motor=new float[rate];var load=new float[rate];var noise=new System.Random(5913);
            float low=0;
            for(int i=0;i<rate;i++){
                float phase=(2f*Mathf.PI/rate)*i;
                motor[i]=(.28f*Mathf.Sin(247*phase)+.14f*Mathf.Sin(494*phase)+
                           .10f*Mathf.Sin(988*phase)+.055f*Mathf.Sin(1729*phase))*(.89f+.11f*Mathf.Sin(31*phase));
                float white=(float)noise.NextDouble()*2f-1f;
                low=Mathf.Lerp(low,white,.23f);
                // Taper the random texture very briefly at the wrap, avoiding a click.
                float taper=Mathf.Clamp01(Mathf.Min(i,rate-1-i)/96f);
                load[i]=(white*.19f+low*.40f+.065f*Mathf.Sin(653f*phase))*(.76f+.24f*Mathf.Sin(37f*phase))*taper;
            }
            grinderMotor=ToolSpeaker("Angle grinder motor");grinderMotor.loop=true;
            grinderMotor.clip=AudioClip.Create("Angle grinder unloaded motor loop",rate,1,rate,false);
            grinderMotor.clip.SetData(motor,0);
            grinderLoad=ToolSpeaker("Angle grinder cutting load");grinderLoad.loop=true;
            grinderLoad.clip=AudioClip.Create("Angle grinder metal contact loop",rate,1,rate,false);
            grinderLoad.clip.SetData(load,0);
        }

        void UpdateGrinderDrive(Vector3 position,bool touching,float dt)
        {
            // Stroboscopic visual speed deliberately below the audio shaft rate, so a headset can see movement.
            if(spinningGrinderDisc && float.IsFinite(dt) && dt>0)
                spinningGrinderDisc.Rotate(Vector3.up,(touching?570f:820f)*Mathf.Min(dt,.05f),Space.Self);
            EnsureGrinderDriveAudio();
            grinderMotor.transform.position=position;
            grinderMotor.pitch=touching?.83f:1f;grinderMotor.volume=touching?.20f:.23f;
            if(!grinderMotor.isPlaying)grinderMotor.Play();
            if(touching){
                grinderLoad.transform.position=position;grinderLoad.volume=.28f;
                if(!grinderLoad.isPlaying)grinderLoad.Play();
            }else if(grinderTouching){
                grinderLoad.Stop();
                if(grinderSparks)grinderSparks.Clear();
            }
            grinderTouching=touching;
        }

        void StopExpandedGrinder()
        {
            if(grinderMotor && grinderMotor.isPlaying)grinderMotor.Stop();
            if(grinderLoad && grinderLoad.isPlaying)grinderLoad.Stop();
            if((poweredGrinder || grinderTouching) && grinderSparks)grinderSparks.Clear();
            grinderTouching=false;poweredGrinder=null;spinningGrinderDisc=null;
            grinderWorkpiece=null;grinderContactSeconds=0;
        }

        void AddGrinderScuff(SiteObject piece,Vector3 surface,Vector3 outward,Vector3 preferred)
        {
            // ClosestPoint can equal the query position inside a collider. Wait for a real exterior sample.
            float now=Time.unscaledTime;
            if(now<grinderNextScuff || outward.sqrMagnitude<.000001f)return;
            var local=piece.transform.InverseTransformPoint(surface);
            var normal=outward.normalized;
            bool same=piece==grinderScuffOwner;
            var advance=local-grinderLastScuff;
            if(same && advance.sqrMagnitude<.012f*.012f)return;
            var along=Vector3.ProjectOnPlane(same && advance.sqrMagnitude<.10f*.10f?
                piece.transform.TransformDirection(advance):preferred,normal).normalized;
            if(along.sqrMagnitude<.1f)along=Vector3.Cross(normal,Mathf.Abs(normal.y)>.9f?Vector3.right:Vector3.up).normalized;
            grinderScuffOwner=piece;grinderLastScuff=local;grinderNextScuff=now+.105f;
            grinderScuffMaterial??=Shaded("Freshly abraded bright steel",new Color(.54f,.57f,.62f),.15f);
            if(!grinderScuffMesh){
                grinderScuffMesh=new Mesh{name="Tapered abrasive scratch"};
                grinderScuffMesh.vertices=new[]{
                    new Vector3(-.013f,0,0),new Vector3(-.004f,-.0014f,0),new Vector3(.008f,-.0011f,0),
                    new Vector3(.013f,0,0),new Vector3(.006f,.0014f,0),new Vector3(-.009f,.0012f,0)};
                grinderScuffMesh.triangles=new[]{0,1,2,0,2,3,0,3,4,0,4,5};
                grinderScuffMesh.RecalculateNormals();
            }
            int index=grinderScuffIndex++%grinderScuffs.Length;
            var stripe=grinderScuffs[index];
            if(!stripe){
                stripe=new GameObject("Grinder scuff");grinderScuffs[index]=stripe;
                stripe.AddComponent<MeshFilter>().sharedMesh=grinderScuffMesh;
                var renderer=stripe.AddComponent<MeshRenderer>();renderer.sharedMaterial=grinderScuffMaterial;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows=false;
            }
            stripe.transform.SetParent(piece.transform,false);
            stripe.transform.SetPositionAndRotation(surface+normal*.0015f,Quaternion.LookRotation(normal,Vector3.Cross(normal,along)));
        }

        void ClearGrinderScuffs()
        {
            StopExpandedGrinder();
            for(int i=0;i<grinderScuffs.Length;i++){
                if(grinderScuffs[i])Destroy(grinderScuffs[i]);
                grinderScuffs[i]=null;
            }
            grinderScuffOwner=null;grinderScuffIndex=0;grinderNextScuff=0;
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
