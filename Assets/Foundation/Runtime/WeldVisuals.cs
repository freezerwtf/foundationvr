using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        readonly Dictionary<string,GameObject> weldSeams=new();
        readonly List<string> removedWelds=new();
        readonly HashSet<string> visibleWelds=new();
        const int MaxWeldSparks=14;
        const float WeldJoinGap=.003f;
        const int MaxSurfaceWeldBeads=128;
        readonly GameObject[] surfaceWeldBeads=new GameObject[MaxSurfaceWeldBeads];
        int surfaceWeldCursor;
        float nextSurfaceWeld;
        SiteObject lastSurfaceWeldOwner;
        Vector3 lastSurfaceWeldPoint;
        static bool WeldContactCanJoin(Vector3 a,Vector3 b,Vector3 tip,float reach) =>
            (a-b).sqrMagnitude<=WeldJoinGap*WeldJoinGap &&
            (a-tip).sqrMagnitude<=reach*reach && (b-tip).sqrMagnitude<=reach*reach;

        bool DrawSurfaceWeldBead(SiteObject owner,Vector3 point,Vector3 direction)
        {
            if(Time.unscaledTime<nextSurfaceWeld)return false;
            var local=owner.transform.InverseTransformPoint(point);
            if(owner==lastSurfaceWeldOwner && (local-lastSurfaceWeldPoint).sqrMagnitude<.017f*.017f)return false;
            var along=owner==lastSurfaceWeldOwner?(local-lastSurfaceWeldPoint).normalized:
                owner.transform.InverseTransformDirection(direction).normalized;
            nextSurfaceWeld=Time.unscaledTime+.095f;lastSurfaceWeldOwner=owner;lastSurfaceWeldPoint=local;
            int index=surfaceWeldCursor++%surfaceWeldBeads.Length;
            var bead=surfaceWeldBeads[index];
            if(!bead){
                bead=new GameObject("Surface weld bead");
                surfaceWeldBeads[index]=bead;
                bead.AddComponent<MeshFilter>().sharedMesh=WeldBeadMesh();
                var renderer=bead.AddComponent<MeshRenderer>();
                weldBead??=Shaded("Heat-darkened weld bead",new Color(.23f,.25f,.29f),.53f);
                renderer.sharedMaterial=weldBead;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            bead.transform.SetParent(owner.transform,false);
            bead.transform.localPosition=local;
            bead.transform.localRotation=Quaternion.FromToRotation(Vector3.right,along.sqrMagnitude>.01f?along:Vector3.right);
            bead.transform.localScale=new Vector3(.025f,.009f,.009f);
            return true;
        }
        LineRenderer[] weldSparkLines;
        readonly Vector3[] weldSparkPositions=new Vector3[MaxWeldSparks],weldSparkVelocity=new Vector3[MaxWeldSparks];
        readonly float[] weldSparkBirth=new float[MaxWeldSparks];
        float nextWeldSpark;
        int weldSparkIndex;
        Light weldArcLight;
        AudioSource weldArcSpeaker;
        Material weldSparkMaterial,weldBead;
        Mesh weldBeadMesh;

        void EnsureWeldArc()
        {
            if(weldArcLight)return;
            var fx=new GameObject("Welding arc effects");fx.transform.SetParent(transform,false);
            weldArcLight=fx.AddComponent<Light>();weldArcLight.type=LightType.Point;
            weldArcLight.range=.64f;weldArcLight.color=new Color(.58f,.78f,1);
            weldArcLight.intensity=.95f;weldArcLight.shadows=LightShadows.None;weldArcLight.enabled=false;
            weldArcSpeaker=ToolSpeaker("Welding arc crackle");weldArcSpeaker.loop=true;
            const int rate=24000;var samples=new float[rate];var random=new System.Random(7443);
            float envelope=0;
            for(int i=0;i<samples.Length;i++){
                if(random.NextDouble()<.018)envelope=.42f+(float)random.NextDouble()*.45f;
                envelope*=.971f;
                samples[i]=((float)random.NextDouble()*2f-1f)*envelope+.028f*Mathf.Sin(2f*Mathf.PI*132f*i/rate);
            }
            weldArcSpeaker.clip=AudioClip.Create("Shielded arc crackle",rate,1,rate,false);
            weldArcSpeaker.clip.SetData(samples,0);weldArcSpeaker.volume=.26f;
            weldSparkMaterial=Mat(new Color(1f,.48f,.10f),.04f);
            weldSparkMaterial.EnableKeyword("_EMISSION");weldSparkMaterial.SetColor("_EmissionColor",new Color(1.25f,.42f,.045f));
            weldSparkLines=new LineRenderer[MaxWeldSparks];
            for(int i=0;i<weldSparkLines.Length;i++){
                var spark=new GameObject("Weld spark");spark.transform.SetParent(transform,false);
                var line=spark.AddComponent<LineRenderer>();line.useWorldSpace=true;line.positionCount=2;
                line.startWidth=.0034f;line.endWidth=.0008f;line.sharedMaterial=weldSparkMaterial;line.enabled=false;
                line.shadowCastingMode=ShadowCastingMode.Off;line.receiveShadows=false;
                weldSparkLines[i]=line;weldSparkBirth[i]=-100f;
            }
        }

        void UpdateWeldArc(Vector3 seam,Vector3 up)
        {
            EnsureWeldArc();
            float now=Time.unscaledTime;
            weldArcLight.transform.position=seam+up*.014f;
            weldArcLight.enabled=true;
            weldArcSpeaker.transform.position=seam;
            if(!weldArcSpeaker.isPlaying)weldArcSpeaker.Play();
            if(now>=nextWeldSpark){
                nextWeldSpark=now+.034f;
                for(int n=0;n<3;n++){
                    int i=weldSparkIndex++%weldSparkLines.Length;
                    float phase=now*129f+i*2.399f;
                    var sideways=new Vector3(Mathf.Cos(phase),0,Mathf.Sin(phase))*(.70f+.40f*Mathf.Sin(phase*.27f));
                    weldSparkPositions[i]=seam;
                    weldSparkVelocity[i]=sideways+up*(.55f+.28f*Mathf.Sin(phase*.73f));
                    weldSparkBirth[i]=now;
                }
            }
            for(int i=0;i<weldSparkLines.Length;i++){
                float t=now-weldSparkBirth[i];
                var line=weldSparkLines[i];
                if(t>.16f){line.enabled=false;continue;}
                Vector3 head=weldSparkPositions[i]+weldSparkVelocity[i]*t+Vector3.down*(3f*t*t);
                line.SetPosition(0,head);line.SetPosition(1,head-weldSparkVelocity[i]*.018f);
                line.enabled=true;
            }
        }

        void StopWeldArc()
        {
            if(!weldArcLight || !weldArcLight.enabled)return;
            weldArcLight.enabled=false;weldArcSpeaker.Stop();
            for(int i=0;i<weldSparkLines.Length;i++){weldSparkLines[i].enabled=false;weldSparkBirth[i]=-100f;}
        }

        static string WeldKey(JointData j)=>j.A+"\n"+j.B;
        bool HasWeldSeam(SiteObject a,SiteObject b)=>joints.Exists(j=>j.HasWeld && SameFastenerPair(j,a,b));
        static bool ValidWeldData(JointData j)=>!j.HasWeld ||
            (FinitePoint(j.WeldPoint) && FinitePoint(j.WeldAlong) && j.WeldPoint.sqrMagnitude<=9f &&
             j.WeldAlong.sqrMagnitude>.8f && j.WeldAlong.sqrMagnitude<1.2f);

        void DrawWeldSeam(SiteObject first,SiteObject second,Vector3 seam)
        {
            var record=joints.Find(j=>SameFastenerPair(j,first,second));
            if(record==null)return;
            var owner=record.A==first.Id?first:second;
            var other=owner==first?second:first;
            var toward=owner.transform.InverseTransformDirection(other.transform.position-owner.transform.position).normalized;
            float x=owner.Extents.x*(1f-Mathf.Abs(toward.x)),y=owner.Extents.y*(1f-Mathf.Abs(toward.y)),z=owner.Extents.z*(1f-Mathf.Abs(toward.z));
            record.HasWeld=true;
            record.WeldPoint=owner.transform.InverseTransformPoint(seam);
            record.WeldAlong=x>=y && x>=z?Vector3.right:y>=z?Vector3.up:Vector3.forward;
            RestoreWeldSeam(record,owner);
        }

        void RestoreWeldSeam(JointData record,SiteObject owner)
        {
            if(!record.HasWeld || !ValidWeldData(record) || !owner)return;
            string key=WeldKey(record);
            if(weldSeams.TryGetValue(key,out var present) && present && present.transform.parent==owner.transform)return;
            if(present)Destroy(present);
            var seam=new GameObject("Cooled weld seam");seam.transform.SetParent(owner.transform,false);
            seam.transform.localPosition=record.WeldPoint;
            weldSeams[key]=seam;
            weldBead??=Shaded("Heat-darkened weld bead",new Color(.23f,.25f,.29f),.53f);
            int axis=record.WeldAlong.x>.5f?0:record.WeldAlong.y>.5f?1:2;
            float length=Mathf.Clamp(owner.Extents[axis]*.68f,.017f,.078f);
            seam.transform.localRotation=Quaternion.FromToRotation(Vector3.right,record.WeldAlong);
            seam.transform.localScale=new Vector3(length,.011f,.011f);
            seam.AddComponent<MeshFilter>().sharedMesh=WeldBeadMesh();
            var renderer=seam.AddComponent<MeshRenderer>();renderer.sharedMaterial=weldBead;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
        }

        Mesh WeldBeadMesh()
        {
            if(weldBeadMesh)return weldBeadMesh;
            const int segments=24, sides=6;
            var verts=new Vector3[(segments+1)*sides];var faces=new int[segments*sides*6];
            int at=0;
            for(int i=0;i<=segments;i++){
                float x=i/(float)segments-.5f;
                float radius=(.32f+.16f*Mathf.Cos(i*2.03f))*Mathf.Clamp01((.5f-Mathf.Abs(x))*38f);
                for(int s=0;s<sides;s++){
                    float angle=s*(2f*Mathf.PI/sides);
                    int a=i*sides+s;
                    verts[a]=new Vector3(x,Mathf.Cos(angle)*radius,Mathf.Sin(angle)*radius);
                    if(i==0)continue;
                    int b=i*sides+(s+1)%sides;
                    faces[at++]=a-sides;faces[at++]=b;faces[at++]=a;
                    faces[at++]=a-sides;faces[at++]=b-sides;faces[at++]=b;
                }
            }
            weldBeadMesh=new Mesh{name="Shared ripple weld bead",vertices=verts,triangles=faces};
            weldBeadMesh.RecalculateNormals();weldBeadMesh.RecalculateBounds();return weldBeadMesh;
        }
        void SyncReplicaWeldSeams(Dictionary<string,SiteObject> instanceById)
        {
            visibleWelds.Clear();
            foreach(var record in joints)
                if(record.HasWeld && instanceById.TryGetValue(record.A,out var owner) && owner){
                    visibleWelds.Add(WeldKey(record));
                    RestoreWeldSeam(record,owner);
                }
            removedWelds.Clear();
            foreach(var pair in weldSeams){
                if(visibleWelds.Contains(pair.Key))continue;
                if(pair.Value)Destroy(pair.Value);
                removedWelds.Add(pair.Key);
            }
            foreach(var key in removedWelds)weldSeams.Remove(key);
        }

        void ClearWeldSeams()
        {
            foreach(var pair in weldSeams)if(pair.Value)Destroy(pair.Value);
            weldSeams.Clear();
            for(int i=0;i<surfaceWeldBeads.Length;i++){
                if(surfaceWeldBeads[i])Destroy(surfaceWeldBeads[i]);
                surfaceWeldBeads[i]=null;
            }
            surfaceWeldCursor=0;nextSurfaceWeld=0;lastSurfaceWeldOwner=null;
        }
    }
}
