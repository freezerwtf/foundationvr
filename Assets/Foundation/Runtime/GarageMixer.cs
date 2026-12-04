using System.Collections.Generic;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed class MixerControl : MonoBehaviour
    {
        public string ActionKey;
    }

    public sealed partial class FoundationWorld
    {
        static readonly Vector3 MixerHome=new(3.55f,0,-2.35f);
        readonly Dictionary<string,Transform> mixerControls=new();
        readonly Collider[] mixerHits=new Collider[48];
        Transform mixerFrame,mixerYoke,mixerDrum,mixerLeftWheel,mixerRightWheel,mixerTiltWheel,mixerLoad,mixerWater;
        Quaternion restYoke,restDrum,restTilt,restLeftWheel,restRightWheel;
        bool holdingMixer,heldByGrip,heldByLeft;
        bool mixerTiltGrip,mixerTiltGripLeft; float mixerTiltStart,mixerTiltStartAngle,manualMixerTilt;
        Vector3 previousDriver,previousMixerLocation;
        float tiltAngle,drumAngle,wheelAngle;
        Material mixerRubber,mixerOrange,mixerMetal,mixerStone,mixerBinder,mixerLiquid;
        ParticleSystem mixerParticles;
        Mesh wetStream;
        MeshRenderer wetStreamRenderer;
        GameObject bucketFillVisual; Vector3 bucketPourOrigin;
        readonly Vector3[] streamRings=new Vector3[9*9];
        int lastCement,lastAggregate,lastWater;
        bool tippedLastFrame;
        public bool MixerHandleInUse=>holdingMixer;
        public Vector3 MixerPosition=>mixerFrame?mixerFrame.position:MixerHome;
        public float MixerHeading=>mixerFrame?mixerFrame.eulerAngles.y:0;
        public Vector3 MixerSpout=>mixerFrame?mixerFrame.TransformPoint(new Vector3(0,.78f,.59f)):MixerHome+new Vector3(0,.78f,.59f);
        public Transform MixerControlFor(string key)=>key!=null&&mixerControls.TryGetValue(key,out var t)?t:null;

        GameObject MixerPart(PrimitiveType shape,string name,Vector3 centre,Vector3 scale,Material finish,Transform parent=null)
        {
            var obj=GameObject.CreatePrimitive(shape);
            obj.name=name;obj.transform.SetParent(parent?parent:mixerFrame,false);
            obj.transform.localPosition=centre;obj.transform.localScale=scale;
            var collider=obj.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
            obj.GetComponent<Renderer>().sharedMaterial=finish;
            return obj;
        }

        void MixerSwitch(string key,string caption,Vector3 p,Vector3 size)
        {
            var o=new GameObject(caption);o.transform.SetParent(mixerFrame,false);o.transform.localPosition=p;
            o.AddComponent<BoxCollider>().size=size;
            o.AddComponent<MixerControl>().ActionKey=key;
            var a=o.AddComponent<SiteAction>();a.Caption=caption;
            if(key=="roll")a.Run=ToggleMixerHandle;else a.Run=()=>RequestMixerAction(key,o.transform.position);
            mixerControls.Add(key,o.transform);
        }

        void BuildMixer()
        {
            mixerFrame=new GameObject("Portable site mixer").transform;
            mixerFrame.position=MixerHome;
            var driver=mixerFrame.gameObject.AddComponent<MixerAnimationDriver>();driver.World=this;
            mixerRubber=Shaded("Mixer rubber",new(.105f,.122f,.125f),.13f);
            mixerOrange=Surface("mixer_enamel",new(.69f,.362f,.105f),.23f,.22f,Vector2.one);
            mixerOrange.color=new(.92f,.88f,.84f);
            mixerMetal=Shaded("Satin galvanised mixer trim",new(.51f,.56f,.58f),.32f);
            var mixerGripAmber=Shaded("Safety amber mixer controls",new(.96f,.63f,.13f),.30f);
            var mixerStarterGreen=Shaded("Green motor start cap",new(.13f,.66f,.35f),.34f);
            mixerBinder=new Material(concrete){name="Measured cement powder",color=new(.91f,.90f,.87f),mainTextureScale=new(.45f,.45f)};
            mixerStone=Surface("workshop_yard",new(.42f,.406f,.36f),.055f,0,new(.55f,.55f));
            mixerStone.color=new(.85f,.88f,.84f);
            mixerLiquid=Shaded("Water at the measure",new(.27f,.57f,.65f),.46f);
            var model=Resources.Load<GameObject>("WorkshopModels/portable_mixer/Mesh");
            if(!model)throw new System.InvalidOperationException("The licensed mixer FBX is missing.");
            var source=Instantiate(model,mixerFrame,false);
            var parts=source.GetComponentsInChildren<Transform>(true);
            Transform Joint(string name)
            {
                foreach(var part in parts)if(part.name==name)return part;
                throw new System.InvalidOperationException("Mixer source joint missing: "+name);
            }
            mixerYoke=Joint("yoke");mixerDrum=Joint("drum");mixerTiltWheel=Joint("handwheel");
            mixerLeftWheel=Joint("wheel-l");mixerRightWheel=Joint("wheel-r");
            // Loose display accessories included with the source should stay off
            // the chassis when it rolls. The playable shovel is already in the shop.
            foreach(var part in parts)if(part.name=="lead"||part.name=="spot-board"||part.name=="mortar-board"||part.name=="shovel")part.gameObject.SetActive(false);
            foreach(var r in source.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n=r.name;
                var finish=n.EndsWith("_paint")?mixerOrange:n.EndsWith("_steel")?mixerMetal:
                    n.EndsWith("_mortar")?mixerOrange:n.EndsWith("_board")?wood:
                    n.EndsWith("_motor")?enamel:n.EndsWith("_rubber")||n.EndsWith("_lining")?mixerRubber:iron;
                if(r.transform.IsChildOf(mixerDrum))DressMixerDrum(r);
                if((r.transform==mixerTiltWheel || r.transform.IsChildOf(mixerTiltWheel)) &&
                    !n.EndsWith("_rubber") && !n.EndsWith("_lining"))finish=mixerGripAmber;
                var slots=r.sharedMaterials;for(int i=0;i<slots.Length;i++)slots[i]=finish;r.sharedMaterials=slots;
            }
            restYoke=mixerYoke.localRotation;restDrum=mixerDrum.localRotation;
            restTilt=mixerTiltWheel.localRotation;restLeftWheel=mixerLeftWheel.localRotation;restRightWheel=mixerRightWheel.localRotation;
            var guard=mixerFrame.gameObject.AddComponent<BoxCollider>();
            // The wheel carrier blocks walking. The open space above it allows
            // a seated or standing operator to point into each loading compartment.
            guard.center=new(0,.24f,.025f);guard.size=new(.74f,.43f,.66f);
            var bearing=mixerFrame.gameObject.AddComponent<BoxCollider>();
            bearing.center=new(0,.65f,.09f);bearing.size=new(.20f,.50f,.20f);

            // Two ingredient hoppers and a marked, cutaway water measure travel
            // with the mixer. A sturdy loading ledge separates them from the shaft.
            MixerPart(PrimitiveType.Cube,"Loading ledge",new(0,.51f,-.50f),new(.91f,.044f,.39f),iron);
            for(int i=0;i<2;i++)
            {
                float x=i==0?-.31f:0;
                MixerPart(PrimitiveType.Cube,"Hopper front",new(x,.628f,-.665f),new(.28f,.19f,.023f),mixerMetal);
                MixerPart(PrimitiveType.Cube,"Hopper back",new(x,.628f,-.343f),new(.28f,.19f,.018f),mixerMetal);
                foreach(float side in new[]{-.13f,.13f})MixerPart(PrimitiveType.Cube,"Hopper side",new(x+side,.628f,-.50f),new(.022f,.19f,.322f),mixerMetal);
                MixerPart(PrimitiveType.Sphere,"Measured dry ingredients",new(x,.682f,-.50f),new(.245f,.043f,.295f),i==0?mixerBinder:mixerStone);
            }
            // Geometry is in local metres; use one stationary mesh under the cart.
            var grains=new GameObject("Coarse aggregate surface").transform;grains.SetParent(mixerFrame,false);
            var sources=new List<CombineInstance>();
            var sphereMesh=new Mesh{name="Aggregate chip"};
            sphereMesh.vertices=new[]{Vector3.up*.5f,Vector3.right*.50f,Vector3.forward*.42f,Vector3.left*.42f,Vector3.back*.51f,Vector3.down*.41f};
            sphereMesh.triangles=new[]{0,2,1,0,3,2,0,4,3,0,1,4,5,1,2,5,2,3,5,3,4,5,4,1};sphereMesh.RecalculateNormals();
            for(int i=0;i<48;i++)
            {
                float a=i*2.39996f,r=Mathf.Sqrt((i+.5f)/48f);
                var p=new Vector3(Mathf.Cos(a)*r*.102f,.708f-.009f*r,-.50f+Mathf.Sin(a)*r*.124f);
                sources.Add(new CombineInstance{mesh=sphereMesh,transform=Matrix4x4.TRS(p,Quaternion.Euler(17*i,0,28*i),new Vector3(.030f,.026f,.033f))});
            }
            var stoneMesh=new Mesh{name="Mixer ballast dose"};stoneMesh.CombineMeshes(sources.ToArray());stoneMesh.UploadMeshData(true);
            grains.gameObject.AddComponent<MeshFilter>().sharedMesh=stoneMesh;grains.gameObject.AddComponent<MeshRenderer>().sharedMaterial=mixerStone;
            Destroy(sphereMesh);
            MixerPart(PrimitiveType.Cylinder,"Measuring jug base",new(.316f,.551f,-.50f),new(.187f,.019f,.187f),mixerMetal);
            mixerWater=MixerPart(PrimitiveType.Cylinder,"Water dose",new(.316f,.652f,-.50f),new(.159f,.077f,.159f),mixerLiquid).transform;
            foreach(float dx in new[]{-.085f,.085f})MixerPart(PrimitiveType.Cube,"Jug side rail",new(.316f+dx,.665f,-.50f),new(.017f,.216f,.02f),mixerMetal);
            for(int j=0;j<3;j++)MixerPart(PrimitiveType.Cube,"Graduation",new(.355f,.604f+j*.041f,-.579f),new(.047f,.008f,.011f),porcelain);
            foreach(float x in new[]{-.29f,.29f})MixerPart(PrimitiveType.Cube,"Rolling handle arm",new(x,.815f,-.638f),new(.029f,.031f,.36f),mixerMetal);
            MixerPart(PrimitiveType.Cube,"Rubber transport grip",new(0,.815f,-.797f),new(.63f,.048f,.049f),mixerRubber);
            foreach(float x in new[]{-.299f,.299f})
                MixerPart(PrimitiveType.Cube,"Amber transport grip end cap",new(x,.815f,-.797f),new(.035f,.052f,.054f),mixerGripAmber);
            MixerSwitch("roll","Roll or park mixer",new(0,.815f,-.798f),new(.63f,.14f,.11f));
            MixerSwitch("cement","Add 10 kg cement",new(-.31f,.699f,-.505f),new(.28f,.14f,.31f));
            MixerSwitch("aggregate","Add 20 kg aggregate",new(0,.699f,-.505f),new(.263f,.14f,.31f));
            MixerSwitch("water","Add 2.5 L water",new(.316f,.661f,-.51f),new(.199f,.23f,.22f));
            var tiltLocal=mixerFrame.InverseTransformPoint(mixerTiltWheel.position);
            float sideSign=tiltLocal.x<0?-1f:1f;
            MixerSwitch("pour","Tilt and discharge",tiltLocal+Vector3.right*(sideSign*.043f),new(.15f,.31f,.31f));
            var motor=new Vector3(-sideSign*.47f,.90f,-.045f);
            MixerPart(PrimitiveType.Cube,"Motor switch enclosure",motor,new(.14f,.16f,.24f),iron);
            var start=motor+new Vector3(-sideSign*.077f,.033f,0);
            MixerPart(PrimitiveType.Cube,"Satin start-switch bezel",start+Vector3.right*(sideSign*.020f),new(.022f,.088f,.096f),mixerMetal);
            mixerStartPaddle=MixerPart(PrimitiveType.Cube,"Green motor start switch",start,new(.035f,.065f,.072f),mixerStarterGreen).transform;
            MixerSwitch("mix","Start mixing",start,new(.09f,.115f,.154f));
            var flush=new Vector3(-sideSign*.46f,.46f,.25f);
            mixerWashLever=MixerPart(PrimitiveType.Cube,"Blue washout pull",flush,new(.085f,.083f,.16f),mixerLiquid).transform;
            MixerPart(PrimitiveType.Cube,"Washout grip pad",new Vector3(0,-.28f,.30f),new(.88f,.47f,.52f),mixerRubber,mixerWashLever);
            MixerSwitch("washout","Wash out drum",flush,new(.13f,.15f,.21f));
            mixerLoad=MixerPart(PrimitiveType.Cylinder,"Batch in drum",Vector3.zero,new(.42f,.011f,.42f),mixerStone,mixerFrame).transform;
            // A short steel discharge shoe bridges the tipped drum and the
            // stable outlet used by excavations, collision and network validation.
            var shoe=MixerPart(PrimitiveType.Cube,"Discharge shoe",new(0,.806f,.471f),new(.23f,.018f,.25f),mixerMetal);
            shoe.transform.localRotation=Quaternion.Euler(14,0,0);
            foreach(float x in new[]{-.113f,.113f})
            {
                var lip=MixerPart(PrimitiveType.Cube,"Discharge lip",new(x,.831f,.474f),new(.014f,.051f,.25f),mixerMetal);
                lip.transform.localRotation=Quaternion.Euler(14,0,0);
            }
            ConfigureMixerEffects();
            previousMixerLocation=MixerHome;ResetMixerPose();
        }
        static void DressMixerDrum(MeshRenderer renderer)
        {
            var filter=renderer.GetComponent<MeshFilter>();
            var original=filter.sharedMesh;
            if(!original.isReadable)return;
            var mesh=Instantiate(original);mesh.name=original.name+" workshop finish";
            var vertices=mesh.vertices;var normals=mesh.normals;var uv=new Vector2[vertices.Length];
            var smooth=new Dictionary<Vector3,List<Vector3>>();
            for(int i=0;i<vertices.Length;i++)
            {
                var p=vertices[i];var key=new Vector3(Mathf.Round(p.x*10000),Mathf.Round(p.y*10000),Mathf.Round(p.z*10000));
                if(!smooth.TryGetValue(key,out var at))smooth[key]=at=new List<Vector3>(4);
                at.Add(normals[i]);
            }
            var min=mesh.bounds.min;var max=mesh.bounds.max;
            for(int i=0;i<vertices.Length;i++)
            {
                var p=vertices[i];var q=new Vector3(Mathf.Round(p.x*10000),Mathf.Round(p.y*10000),Mathf.Round(p.z*10000));
                var sum=Vector3.zero;
                foreach(var adjacent in smooth[q])if(Vector3.Dot(normals[i],adjacent)>.62f)sum+=adjacent;
                if(sum.sqrMagnitude>.01f)normals[i]=sum.normalized;
                uv[i]=new(.5f+Mathf.Atan2(p.z,p.x)/(2*Mathf.PI),Mathf.InverseLerp(min.y,max.y,p.y));
            }
            mesh.uv=uv;mesh.normals=normals;mesh.RecalculateTangents();mesh.UploadMeshData(true);filter.sharedMesh=mesh;
        }

        float MixerGround(float x,float z)
        {
            var uv=new Vector2((x-groundOrigin.x)/soil.size.x,(z-groundOrigin.z)/soil.size.z);
            float h=groundOrigin.y+soil.GetInterpolatedHeight(uv.x,uv.y);
            return Mathf.Abs(x)<=4.20f && z>=-.15f&&z<=7.35f?Mathf.Max(.12f,h):h;
        }
        static bool FinitePose(Vector3 p,float heading)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z)&&float.IsFinite(heading);
        bool ClearMixerAt(Vector3 p,float yaw)
        {
            var rot=Quaternion.Euler(0,yaw,0);
            int n=Physics.OverlapBoxNonAlloc(p+rot*new Vector3(0,.69f,-.11f),new(.50f,.52f,.64f),mixerHits,rot,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(n>=mixerHits.Length)return false;
            for(int i=0;i<n;i++)
            {
                var c=mixerHits[i];
                if(!c || c.transform.IsChildOf(mixerFrame)||c is TerrainCollider||c.name=="Concrete slab")continue;
                return false;
            }
            float min=float.PositiveInfinity,max=float.NegativeInfinity;
            foreach(var offset in MixerFeet)
            {
                var foot=p+rot*offset;float y=MixerGround(foot.x,foot.z);
                min=Mathf.Min(min,y);max=Mathf.Max(max,y);
            }
            return max-min<=.165f;
        }
        static readonly Vector3[] MixerFeet={new(-.39f,0,-.38f),new(.39f,0,-.38f),new(-.28f,0,.33f),new(.28f,0,.33f)};
        public bool TryMoveMixer(Vector3 ground,float heading)
        {
            if(!mixerFrame||!FinitePose(ground,heading)||Mathf.Abs(ground.x)>38f||ground.z< -36f||ground.z>39f)return false;
            var start=MixerPosition;ground.y=MixerGround(ground.x,ground.z);
            float distance=Vector3.Distance(start,ground),angle=Mathf.Abs(Mathf.DeltaAngle(MixerHeading,heading));
            if(distance>.52f||angle>26f)return false;
            int steps=Mathf.Max(1,Mathf.CeilToInt(distance/.085f),Mathf.CeilToInt(angle/6f));
            for(int i=1;i<=steps;i++)
            {
                float t=i/(float)steps;var p=Vector3.Lerp(start,ground,t);p.y=MixerGround(p.x,p.z);
                if(!ClearMixerAt(p,Mathf.LerpAngle(MixerHeading,heading,t)))return false;
            }
            SetMixerPose(ground,heading);return true;
        }

        public void SetMixerPose(Vector3 ground,float heading)
        {
            if(!mixerFrame||!FinitePose(ground,heading))return;
            ground.y=MixerGround(ground.x,ground.z);
            mixerFrame.SetPositionAndRotation(ground,Quaternion.Euler(0,heading,0));
            Physics.SyncTransforms();
        }
        public void ResetMixerPose(){StopMixerTransport();ResetMixerContacts();ResetMixerGroundPour();SetMixerPose(MixerHome,0);}
        public void StopMixerTransport(){holdingMixer=false;heldByGrip=false;}
        bool BeginMixerHandle()
        {
            if(!MixerTransportAllowed||IsMainMenuOpen()||(hardwareXR&&!poseReady)||!eyes||Vector3.Distance(eyes.position,MixerControlFor("roll").position)>UseDistance+.16f)return false;
            if(held||leftHeld){Tell("Free a hand before moving the mixer.");return false;}
            holdingMixer=true;previousDriver=eyes.position;
            Tell("Walk to push or pull. Move sideways to steer. Release the handle to park.");return true;
        }
        void ToggleMixerHandle(){if(holdingMixer){StopMixerTransport();Tell("Mixer parked.");}else BeginMixerHandle();}
        bool BeginMixerGrip(bool left)
        {
            if(holdingMixer||!BeginMixerHandle())return false;
            heldByGrip=true;heldByLeft=left;return true;
        }
        void EndMixerGrip(bool left){if(heldByGrip&&heldByLeft==left)StopMixerTransport();}
        bool TryMixerTiltGrip(bool left,Transform hand)
        {
            var control=MixerControlFor("pour");
            if(!hand || !control || mixerTiltGrip || holdingMixer || !hardwareXR || IsMainMenuOpen())return false;
            var collider=control.GetComponent<Collider>();
            if(!collider || (collider.ClosestPoint(hand.position)-hand.position).sqrMagnitude>.12f*.12f)return false;
            if(CrewGuest){Tell("Only the host can tip the mixer physically.");return true;}
            mixerTiltGrip=true;mixerTiltGripLeft=left;mixerTiltStart=hand.position.y;mixerTiltStartAngle=tiltAngle;manualMixerTilt=tiltAngle;
            ResetMixerGroundPour();
            return true;
        }
        void UpdateMixerTiltGrip(Transform hand)
        {
            if(!mixerTiltGrip || !hand)return;
            manualMixerTilt=Mathf.Clamp(mixerTiltStartAngle+(mixerTiltStart-hand.position.y)*260f,0f,78f);
        }
        void EndMixerTiltGrip(bool left){if(mixerTiltGrip && mixerTiltGripLeft==left){mixerTiltGrip=false;ResetMixerGroundPour();}}

        public void StepMixerHandle(Vector3 driver,float dt)
        {
            if(!holdingMixer)return;
            if(!MixerTransportAllowed||IsMainMenuOpen()||(hardwareXR&&!poseReady)||!FinitePose(driver,dt)){StopMixerTransport();return;}
            var delta=driver-previousDriver;previousDriver=driver;
            if(delta.sqrMagnitude>.45f*.45f || Vector3.Distance(driver,MixerControlFor("roll").position)>UseDistance+.18f){StopMixerTransport();return;}
            delta.y=0;if(delta.sqrMagnitude<.0000001f)return;
            dt=Mathf.Clamp(dt,0,.12f);delta=Vector3.ClampMagnitude(delta,1.25f*dt);
            var basis=mixerFrame.rotation;
            float steer=-Mathf.Atan2(Vector3.Dot(delta,basis*Vector3.right),.68f)*Mathf.Rad2Deg;
            float heading=MixerHeading+Mathf.Clamp(steer,-75f*dt,75f*dt);
            var step=Quaternion.Euler(0,heading,0)*Vector3.forward*Vector3.Dot(delta,basis*Vector3.forward);
            RequestMixerTransport(MixerPosition+step,heading);
        }

        void ConfigureMixerEffects()
        {
            var obj=new GameObject("Batch feed and discharge");obj.transform.SetParent(mixerFrame,false);
            mixerParticles=obj.AddComponent<ParticleSystem>();
            var main=mixerParticles.main;main.playOnAwake=false;main.loop=false;main.maxParticles=90;
            main.simulationSpace=ParticleSystemSimulationSpace.World;main.gravityModifier=.90f;
            var emission=mixerParticles.emission;emission.enabled=false;
            var shape=mixerParticles.shape;shape.enabled=false;
            var r=mixerParticles.GetComponent<ParticleSystemRenderer>();
            var mask=new Texture2D(32,32,TextureFormat.RGBA32,false);
            var pixels=new Color32[32*32];
            for(int y=0;y<32;y++)for(int x=0;x<32;x++)
            {
                float length=new Vector2(x-15.5f,y-15.5f).magnitude;
                pixels[y*32+x]=new Color32(255,255,255,(byte)(255*Mathf.Clamp01((15.4f-length)*.42f)));
            }
            mask.SetPixels32(pixels);mask.Apply(false,true);mask.wrapMode=TextureWrapMode.Clamp;
            r.sharedMaterial=new Material(Shader.Find("Sprites/Default")){mainTexture=mask};r.renderMode=ParticleSystemRenderMode.Billboard;
            var core=new GameObject("Flow from tipping shoe");core.transform.SetParent(mixerFrame,false);
            wetStream=new Mesh{name="Wet concrete discharge"};wetStream.MarkDynamic();
            int[] indices=new int[8*9*6];var uvs=new Vector2[streamRings.Length];int ti=0;
            for(int row=0;row<9;row++)for(int col=0;col<9;col++)
            {
                int now=row*9+col;uvs[now]=new Vector2(col/9f,row*.15f);
                if(row==8)continue;
                int next=row*9+(col+1)%9;
                indices[ti++]=now;indices[ti++]=next;indices[ti++]=next+9;
                indices[ti++]=now;indices[ti++]=next+9;indices[ti++]=now+9;
            }
            wetStream.vertices=streamRings;wetStream.uv=uvs;wetStream.triangles=indices;
            core.AddComponent<MeshFilter>().sharedMesh=wetStream;wetStreamRenderer=core.AddComponent<MeshRenderer>();
            wetStreamRenderer.sharedMaterial=new Material(concrete){color=new(.95f,.98f,.97f)};
            wetStreamRenderer.enabled=false;
            mixerParticles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        void UpdateDischarge()
        {
            bool pouring=effectKey=="pour" && Time.unscaledTime<effectDeadline && tiltAngle>25;
            wetStreamRenderer.enabled=pouring;
            if(!pouring)return;
            float height=MixerSpout.y-MixerGround(MixerSpout.x,MixerSpout.z)-.08f;
            float flow=Mathf.Min(1f,(tiltAngle-25)/29f)*Mathf.Clamp01((effectDeadline-Time.unscaledTime)*8);
            for(int row=0;row<9;row++)
            {
                float t=row/8f;
                for(int col=0;col<9;col++)
                {
                    float angle=col*2*Mathf.PI/9f;
                    float radius=(.056f-.018f*t)*flow*(.90f+.12f*Mathf.Sin(5f*angle+12f*t-19f*Time.unscaledTime));
                    streamRings[row*9+col]=new(Mathf.Cos(angle)*radius,.78f-height*t,
                        .59f+.054f*Mathf.Sqrt(t)+Mathf.Sin(angle)*radius);
                }
            }
            wetStream.vertices=streamRings;wetStream.RecalculateNormals();wetStream.RecalculateBounds();
        }
        float effectTime,effectDeadline;
        string effectKey;
        void FeedEffect(string key,float duration)
        {
            effectKey=key;effectTime=0;effectDeadline=Time.unscaledTime+duration;
        }
        void EmitMaterial(float dt)
        {
            if(Time.unscaledTime>=effectDeadline||effectKey==null)return;
            effectTime+=dt;
            while(effectTime>=.025f)
            {
                effectTime-=.025f;bool bucketPour=effectKey=="bucket";bool pour=effectKey=="pour" || bucketPour;
                bool gravel=effectKey=="gravel";
                var start=bucketPour?bucketPourOrigin:pour?MixerSpout:effectKey=="cement" && Time.unscaledTime<physicalCementOriginUntil?physicalCementOrigin:effectKey=="water" && Time.unscaledTime<physicalWaterOriginUntil?physicalWaterOrigin:
                    gravel || (effectKey=="aggregate" && Time.unscaledTime<physicalAggregateOriginUntil)?physicalAggregateOrigin:MixerControlFor(effectKey).position+Vector3.up*.066f;
                var destination=gravel?gravelPourDestination:bucketPour?bucketPourOrigin+Vector3.down*.55f:pour?MixerSpout+Vector3.down*.72f:mixerYoke.position+Vector3.up*.25f+mixerFrame.forward*.13f;
                float travel=pour?.36f:.43f;
                var v=(destination-start)/travel-Physics.gravity*.9f*travel*.5f;
                var emit=new ParticleSystem.EmitParams{
                    position=start+Random.insideUnitSphere*.021f,velocity=v+Random.insideUnitSphere*.065f,
                    startLifetime=travel,startSize=pour?.021f:effectKey=="aggregate"?.020f:.023f,
                    startColor=effectKey=="water"?new Color(.31f,.53f,.61f,.79f):effectKey=="cement"?new Color(.53f,.52f,.47f):new Color(.38f,.37f,.34f)
                };
                mixerParticles.Emit(emit,pour?3:2);
            }
        }

        internal void TickMixer()
        {
            if(!eyes||!mixerFrame)return;
            if(!bucketFillVisual && mixerLoad){
                var bucket=tools.Find(t=>t && t.Tool==ToolKind.ConcreteBucket);
                var source=mixerLoad.GetComponent<MeshFilter>();
                if(bucket && source && source.sharedMesh){
                    bucketFillVisual=new GameObject("Wet concrete in bucket");bucketFillVisual.transform.SetParent(bucket.transform,false);
                    bucketFillVisual.transform.localPosition=Vector3.up*.075f;bucketFillVisual.transform.localScale=new Vector3(.18f,.006f,.18f);
                    bucketFillVisual.AddComponent<MeshFilter>().sharedMesh=source.sharedMesh;
                    bucketFillVisual.AddComponent<MeshRenderer>().sharedMaterial=concrete;
                }
            }
            if(bucketFillVisual){
                bucketFillVisual.SetActive(bucketCharges>0);
                bucketFillVisual.transform.localPosition=Vector3.up*Mathf.Lerp(-.064f,.075f,BucketFillFraction);
            }
            float dt=Mathf.Min(.10f,Time.unscaledDeltaTime);
            if(holdingMixer)StepMixerHandle(eyes.position,dt);
            var p=MixerPosition;var travel=p-previousMixerLocation;previousMixerLocation=p;
            if(travel.sqrMagnitude<.5f)wheelAngle+=Vector3.Dot(travel,mixerFrame.forward)*Mathf.Rad2Deg/.10f;
            mixerLeftWheel.localRotation=restLeftWheel*Quaternion.Euler(wheelAngle,0,0);
            mixerRightWheel.localRotation=restRightWheel*Quaternion.Euler(wheelAngle,0,0);
            tiltAngle=Mathf.MoveTowards(tiltAngle,mixerTiltGrip?manualMixerTilt:(MixerTipped?78f:0),dt*109f);
            if(MixerRunning)drumAngle=Mathf.Repeat(drumAngle+dt*105f,360f);
            mixerYoke.localRotation=restYoke*Quaternion.Euler(tiltAngle,0,0);
            mixerDrum.localRotation=restDrum*Quaternion.Euler(0,drumAngle,0);
            mixerTiltWheel.localRotation=restTilt*Quaternion.Euler(tiltAngle*2.6f,0,0);
            mixerLoad.gameObject.SetActive(MixerFill>.003f);
            var drumAxis=mixerDrum.up;
            mixerLoad.SetPositionAndRotation(mixerYoke.position+drumAxis*Mathf.Lerp(.054f,.24f,MixerFill),Quaternion.FromToRotation(Vector3.up,drumAxis));
            if(MixerCement>lastCement)FeedEffect("cement",.64f);
            if(MixerAggregate>lastAggregate)FeedEffect("aggregate",.65f);
            if(MixerWater>lastWater)FeedEffect("water",.74f);
            if(MixerTipped&&!tippedLastFrame)FeedEffect("pour",1.01f);
            float waterPulse=effectKey=="water"?Mathf.Clamp01((effectDeadline-Time.unscaledTime)/.74f):0;
            mixerWater.localScale=new(.159f,.077f*(1f-.68f*Mathf.Sin(waterPulse*Mathf.PI)),.159f);
            lastCement=MixerCement;lastAggregate=MixerAggregate;lastWater=MixerWater;tippedLastFrame=MixerTipped;
            EmitMaterial(dt);UpdateDischarge();
        }
    }

    sealed class MixerAnimationDriver : MonoBehaviour
    {
        internal FoundationWorld World;
        void LateUpdate(){if(World)World.TickMixer();}
    }
}

