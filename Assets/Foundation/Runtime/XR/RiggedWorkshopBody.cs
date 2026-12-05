using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Freezer.Foundation
{
    // Visual-only local and remote rig. It never writes to the camera, tracking anchors or colliders.
    internal sealed class RiggedWorkshopBody
    {
        readonly Transform model,head,hips;
        readonly Transform[] upperArm=new Transform[2],forearm=new Transform[2],wrist=new Transform[2];
        readonly Transform[] thigh=new Transform[2],shin=new Transform[2],foot=new Transform[2];
        readonly Transform[] poseBones; readonly Quaternion[] restRotation; readonly Vector3 restModelPosition;
        readonly Vector3 modelScale; readonly float restEyeHeight; readonly bool localView;
        readonly GameObject instance;
        readonly List<Mesh> ownedMeshes=new List<Mesh>();
        Material clothBase,clothShirt,clothPants;

        RiggedWorkshopBody(Transform parent,GameObject prefab,bool limbsOnly)
        {
            localView=limbsOnly;instance=UnityEngine.Object.Instantiate(prefab,parent,false);instance.name="Skinned work clothes";model=instance.transform;
            foreach(var animator in instance.GetComponentsInChildren<Animator>(true))animator.enabled=false;
            foreach(var collider in instance.GetComponentsInChildren<Collider>(true))collider.enabled=false;
            var importedRenderers=instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if(importedRenderers.Length==0)throw new InvalidOperationException("Body has no skinned renderer.");
            string Normalize(string name)=>name.Replace(" ","").Replace(":","").Replace("_","");
            bool FacePart(string name){
                var n=Normalize(name);
                foreach(var token in new[]{"head","helmet","beard","facial","hair","eyelash","eyebrow","opacity"})
                    if(n.IndexOf(token,StringComparison.OrdinalIgnoreCase)>=0)return true;
                return false;
            }
            Transform Find(string name,string alternate=null){
                foreach(var renderer in importedRenderers)foreach(var bone in renderer.bones){
                    if(!bone)continue;string n=Normalize(bone.name);
                    if(n.EndsWith(name,StringComparison.OrdinalIgnoreCase) || (alternate!=null && n.EndsWith(alternate,StringComparison.OrdinalIgnoreCase)))return bone;
                }
                throw new InvalidOperationException("Body bone missing: "+name);
            }
            head=Find("Head");hips=Find("Hips","Pelvis");
            if(localView)foreach(var accessory in instance.GetComponentsInChildren<MeshRenderer>(true))
                if(accessory.transform==head || accessory.transform.IsChildOf(head) ||
                   FacePart(accessory.name) || Array.Exists(accessory.sharedMaterials,m=>m && FacePart(m.name)) || !accessory.transform.IsChildOf(model))
                    accessory.enabled=false;
            foreach(int i in new[]{0,1}){
                string side=i==0?"Left":"Right";
                string shortSide=i==0?"L":"R";
                upperArm[i]=Find(side+"Arm",shortSide+"UpperArm");forearm[i]=Find(side+"ForeArm",shortSide+"Forearm");wrist[i]=Find(side+"Hand",shortSide+"Hand");
                thigh[i]=Find(side+"UpLeg",shortSide+"Thigh");shin[i]=Find(side+"Leg",shortSide+"Calf");foot[i]=Find(side+"Foot",shortSide+"Foot");
            }
            // Restore only joints actually driven by this solver, not every finger
            // and accessory transform on every interpolated network render frame.
            poseBones=new[]{head,upperArm[0],upperArm[1],forearm[0],forearm[1],
                thigh[0],thigh[1],shin[0],shin[1],foot[0],foot[1]};
            restRotation=new Quaternion[poseBones.Length];
            for(int i=0;i<poseBones.Length;i++)restRotation[i]=poseBones[i].localRotation;
            restModelPosition=model.localPosition;
            modelScale=model.localScale;
            restEyeHeight=parent.InverseTransformPoint(head.position).y;
            if(!float.IsFinite(restEyeHeight)||restEyeHeight<.5f||restEyeHeight>2.5f)throw new InvalidOperationException("Unexpected body import scale.");
            var renderers=importedRenderers;
            var tex=Resources.Load<Texture2D>("Body/RocketboxAlbedo");if(!tex)throw new InvalidOperationException("Body texture missing.");
            var material=new Material(Shader.Find("Standard")){name="Clothed worker",mainTexture=tex};material.SetFloat("_Glossiness",.12f);
            var normal=Resources.Load<Texture2D>("Body/RocketboxNormal");if(normal){material.SetTexture("_BumpMap",normal);material.SetFloat("_BumpScale",.6f);material.EnableKeyword("_NORMALMAP");}
            clothBase=material;
            clothShirt=new Material(material){name="Worker shirt finish"};
            clothPants=new Material(material){name="Worker trousers finish"};
            int removedHead=0,removedLeft=0,removedRight=0,triangles=0,keptLimbs=0;
            foreach(var renderer in renderers){
                var source=renderer.sharedMesh;if(!source || !source.isReadable)throw new InvalidOperationException("Body skin is not readable.");
                var weights=source.boneWeights;var bones=renderer.bones;
                if(weights.Length!=source.vertexCount || bones.Length==0)throw new InvalidOperationException("Body skin has no usable weights.");
                bool[] excluded=new bool[bones.Length],limb=new bool[bones.Length];int[] group=new int[bones.Length];
                for(int i=0;i<bones.Length;i++){
                    var bone=bones[i];if(!bone)continue;
                    for(int side=0;side<2;side++)
                        if(bone==upperArm[side] || bone.IsChildOf(upperArm[side]) ||
                           bone==thigh[side] || bone.IsChildOf(thigh[side]))limb[i]=true;
                    if(bone==head || bone.IsChildOf(head) || Normalize(bone.name).EndsWith("Neck",StringComparison.OrdinalIgnoreCase)){excluded[i]=true;group[i]=1;}
                    else if(bone==wrist[0] || bone.IsChildOf(wrist[0])){excluded[i]=true;group[i]=2;}
                    else if(bone==wrist[1] || bone.IsChildOf(wrist[1])){excluded[i]=true;group[i]=3;}
                }
                int VertexGroup(int v){
                    var w=weights[v];
                    int Pick(int index,float weight)=>index>=0 && index<excluded.Length && excluded[index] && weight>(group[index]==1?.01f:.10f)?group[index]:0;
                    int result=Pick(w.boneIndex0,w.weight0);if(result!=0)return result;
                    result=Pick(w.boneIndex1,w.weight1);if(result!=0)return result;
                    result=Pick(w.boneIndex2,w.weight2);return result!=0?result:Pick(w.boneIndex3,w.weight3);
                }
                bool IsLimb(int v){
                    var w=weights[v];
                    float Part(int i,float influence)=>i>=0 && i<limb.Length && limb[i]?influence:0;
                    return Part(w.boneIndex0,w.weight0)+Part(w.boneIndex1,w.weight1)+
                           Part(w.boneIndex2,w.weight2)+Part(w.boneIndex3,w.weight3)>.56f;
                }
                var mesh=UnityEngine.Object.Instantiate(source);mesh.name=source.name+(localView?" first-person limbs":" remote body");
                ownedMeshes.Add(mesh);
                int sourceSlots=mesh.subMeshCount;
                List<int> shirtTriangles=new List<int>(), pantsTriangles=new List<int>();
                int ClothingVertex(int vertex){
                    var w=weights[vertex];
                    int Kind(int index){
                        if(index<0 || index>=bones.Length || excluded[index])return 0;
                        var b=bones[index];if(!b)return 0;
                        for(int side=0;side<2;side++){
                            if(b==thigh[side] || (b.IsChildOf(thigh[side]) && b!=foot[side] && !b.IsChildOf(foot[side])))return 2;
                            if(b==upperArm[side] || b==forearm[side] || (b.IsChildOf(upperArm[side]) && !b.IsChildOf(wrist[side])))return 1;
                        }
                        if(b==hips)return 2;
                        return Normalize(b.name).IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0?1:0;
                    }
                    int p0=Kind(w.boneIndex0),p1=Kind(w.boneIndex1),p2=Kind(w.boneIndex2),p3=Kind(w.boneIndex3);
                    float Influence(int wanted)=>(p0==wanted?w.weight0:0)+(p1==wanted?w.weight1:0)+(p2==wanted?w.weight2:0)+(p3==wanted?w.weight3:0);
                    if(Influence(2)>.5f)return 2;
                    if(Influence(1)>.5f)return 1;
                    return 0;
                }
                int[] colors=new int[source.vertexCount];
                for(int i=0;i<colors.Length;i++)colors[i]=ClothingVertex(i);
                for(int sub=0;sub<sourceSlots;sub++){
                    var input=source.GetTriangles(sub);triangles+=input.Length/3;var kept=new List<int>(input.Length);
                    var authoredMaterials=renderer.sharedMaterials;string materialName=sub<authoredMaterials.Length && authoredMaterials[sub]?authoredMaterials[sub].name:"";
                    if(localView && FacePart(materialName)){removedHead+=input.Length/3;mesh.SetTriangles(kept,sub,false);continue;}
                    if(materialName.IndexOf("tools",StringComparison.OrdinalIgnoreCase)>=0){mesh.SetTriangles(kept,sub,false);continue;}
                    for(int i=0;i+2<input.Length;i+=3){
                        int a=VertexGroup(input[i]),b=VertexGroup(input[i+1]),c=VertexGroup(input[i+2]);int g=a!=0?a:b!=0?b:c;
                        if(localView && g!=0){if(g==1)removedHead++;else if(g==2)removedLeft++;else removedRight++;continue;}
                        if(localView && !(IsLimb(input[i]) && IsLimb(input[i+1]) && IsLimb(input[i+2])))continue;
                        keptLimbs++;
                        var target=kept;
                        if(g==0){
                            int ga=colors[input[i]],gb=colors[input[i+1]],gc=colors[input[i+2]];
                            int majority=ga==gb||ga==gc?ga:gb==gc?gb:0;
                            if(majority==1)target=shirtTriangles;else if(majority==2)target=pantsTriangles;
                        }
                        target.Add(input[i]);target.Add(input[i+1]);target.Add(input[i+2]);
                    }
                    mesh.SetTriangles(kept,sub,false);
                }
                var slots=new Material[sourceSlots+2];
                for(int i=0;i<sourceSlots;i++)slots[i]=material;
                mesh.subMeshCount=slots.Length;mesh.SetTriangles(shirtTriangles,sourceSlots,false);mesh.SetTriangles(pantsTriangles,sourceSlots+1,false);
                slots[sourceSlots]=clothShirt;slots[sourceSlots+1]=clothPants;
                renderer.sharedMesh=mesh;renderer.sharedMaterials=slots;
                renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.updateWhenOffscreen=true;
            }
            if(triangles>16000 || keptLimbs<100 || (localView && (removedHead==0 || removedLeft==0 || removedRight==0)))
                throw new InvalidOperationException($"Body masking validation failed: source triangles={triangles}, head={removedHead}, left={removedLeft}, right={removedRight}.");
        }

        public static RiggedWorkshopBody TryCreate(Transform parent,bool limbsOnly=true)
        {
            var prefab=Resources.Load<GameObject>("Body/RocketboxWorker");if(!prefab){Debug.LogError("[Foundation] Worker body asset missing.");return null;}
            // Build under a temporary parent so any failed import remains invisible and does not block tracking.
            var staging=new GameObject("Body import staging");staging.SetActive(false);staging.transform.SetParent(parent,false);
            try{var body=new RiggedWorkshopBody(staging.transform,prefab,limbsOnly);body.model.SetParent(parent,false);UnityEngine.Object.Destroy(staging);return body;}
            catch(Exception e){Debug.LogError("[Foundation] Worker body unavailable: "+e.Message);UnityEngine.Object.Destroy(staging);return null;}
        }
        public void SetVisible(bool visible){if(instance && instance.activeSelf!=visible)instance.SetActive(visible);}
        public void SetClothingColours(Color shirt,Color pants)
        {
            if(clothShirt && clothShirt.color!=shirt)clothShirt.color=shirt;
            if(clothPants && clothPants.color!=pants)clothPants.color=pants;
        }
        public void SetFoundationClothingFinishes(int shirt,int trousers)
        {
            FoundationFabric.Apply(clothShirt,clothBase,true,shirt);
            FoundationFabric.Apply(clothPants,clothBase,false,trousers);
        }
        public void ReleaseVisualResources()
        {
            foreach(var mesh in ownedMeshes)if(mesh)UnityEngine.Object.Destroy(mesh);
            ownedMeshes.Clear();
            if(clothBase)UnityEngine.Object.Destroy(clothBase);
            if(clothShirt)UnityEngine.Object.Destroy(clothShirt);
            if(clothPants)UnityEngine.Object.Destroy(clothPants);
        }
#if FOUNDATION_CREW_TEST
        public Vector3 TestWrist(bool left)=>wrist[left?0:1].position;
        public Quaternion TestHeadRotation=>head.rotation;
        public Vector3 TestAnkle=>foot[0].position;
        public float TestLegLength=>Vector3.Distance(thigh[0].position,shin[0].position)+Vector3.Distance(shin[0].position,foot[0].position);
#endif

        public void Pose(float eyeHeight,float calibratedHeight,bool seated,Vector3 leftWrist,Vector3 rightWrist,bool leftTracked,bool rightTracked,Quaternion? trackedHead=null)
        {
            for(int i=0;i<poseBones.Length;i++)poseBones[i].localRotation=restRotation[i];
            model.localPosition=restModelPosition;
            var parent=model.parent;
            // Fit in metres using the actual imported bone spacing. A hard scale cap
            // compressed tall and short players into the same leg length.
            float calibratedEye=Mathf.Clamp(calibratedHeight,.45f,2.5f);
            float fit=Mathf.Min(2.5f,calibratedEye/(seated?.72f:1f));
            float scale=fit/restEyeHeight;
            if(model.localScale!=modelScale*scale)model.localScale=modelScale*scale;

            // Capture the model's authored neutral ankle and boot axes before shifting
            // the pelvis. A made-up fixed ankle height/stance bends standing knees.
            float drop=Mathf.Clamp(fit-eyeHeight-.015f*scale,0f,(seated?.54f:.38f)*scale);
            Vector3 leftAnkle=drop>0?parent.InverseTransformPoint(foot[0].position):default;
            Vector3 rightAnkle=drop>0?parent.InverseTransformPoint(foot[1].position):default;
            Quaternion leftBoot=drop>0?foot[0].rotation:default,rightBoot=drop>0?foot[1].rotation:default;
            float crouch=Mathf.InverseLerp(.045f*scale,.44f*scale,drop);
            model.localPosition-=Vector3.up*drop+Vector3.forward*((seated?.19f:.14f)*scale*crouch);

            for(int i=0;i<2;i++){
                bool tracked=i==0?leftTracked:rightTracked;
                if(tracked)AimChain(upperArm[i],forearm[i],wrist[i],i==0?leftWrist:rightWrist,model.TransformDirection(new Vector3(i==0?-.5f:.5f,-.8f,-.3f)));
                // Retain the imported upright stance until there's a real crouch.
                // Then bend forward over feet planted at their rest height.
                if(drop>.002f){
                    float side=i==0?-1f:1f;
                    var ankle=i==0?leftAnkle:rightAnkle;
                    if(seated)ankle.z+=.09f*scale*crouch;
                    var kneePole=(parent.forward+parent.right*(side*.12f)).normalized;
                    AimChain(thigh[i],shin[i],foot[i],parent.TransformPoint(ankle),kneePole,.57f);
                    foot[i].rotation=i==0?leftBoot:rightBoot;
                }
            }
            if(!localView && trackedHead.HasValue){
                // The FBX head joint is not an XR device coordinate frame. Apply
                // view motion as a delta to the authored bind rotation, not instead of it.
                Quaternion relative=Quaternion.Inverse(parent.rotation)*trackedHead.Value;
                var gaze=relative*Vector3.forward;
                float pitch=Mathf.Atan2(-gaze.y,new Vector2(gaze.x,gaze.z).magnitude)*Mathf.Rad2Deg;
                float yaw=Mathf.Atan2(gaze.x,gaze.z)*Mathf.Rad2Deg;
                var noRoll=Quaternion.Euler(pitch,yaw,0);
                float roll=Vector3.SignedAngle(noRoll*Vector3.up,relative*Vector3.up,gaze);
                var motion=Quaternion.Euler(Mathf.Clamp(pitch,-62f,67f),Mathf.Clamp(yaw,-65f,65f),Mathf.Clamp(roll,-24f,24f));
                head.rotation=parent.rotation*motion*Quaternion.Inverse(parent.rotation)*head.rotation;
            }
        }
        static void AimChain(Transform upper,Transform lower,Transform end,Vector3 goal,Vector3 preferredBend,float minimumReach=0f)
        {
            Vector3 a=upper.position,b=lower.position,c=end.position;float l1=Vector3.Distance(a,b),l2=Vector3.Distance(b,c);
            if(l1<.02f||l2<.02f)return;
            Vector3 to=goal-a;float distance=to.magnitude;if(distance<.001f)return;
            Vector3 axis=to/distance;
            distance=Mathf.Clamp(distance,Mathf.Max(Mathf.Abs(l1-l2)+.001f,(l1+l2)*minimumReach),l1+l2-.005f);
            var bend=Vector3.ProjectOnPlane(preferredBend,axis);if(bend.sqrMagnitude<.0001f)bend=Vector3.ProjectOnPlane(Vector3.up,axis);
            if(bend.sqrMagnitude<.0001f)return;bend.Normalize();
            float along=(l1*l1-l2*l2+distance*distance)/(2f*distance);
            Vector3 elbow=a+axis*along+bend*Mathf.Sqrt(Mathf.Max(0,l1*l1-along*along));
            upper.rotation=Quaternion.FromToRotation(b-a,elbow-a)*upper.rotation;
            b=lower.position;c=end.position;var target=a+axis*distance;
            if((c-b).sqrMagnitude>.0001f && (target-b).sqrMagnitude>.0001f)
                lower.rotation=Quaternion.FromToRotation(c-b,target-b)*lower.rotation;
        }
    }
}