using System.Collections.Generic;
using UnityEngine;

namespace Freezer.Foundation
{
    // Visual deflection only. Never assign these temporary meshes to colliders or world state.
    sealed class ElasticMetalVisual : MonoBehaviour
    {
        readonly List<Surface> surfaces = new();
        Vector3 localGripA, localSpan, bow;
        float target, angle, spanSq;
        int sampledFrame = -1;
        bool prepared;

        sealed class Surface
        {
            public MeshFilter Filter;
            public Mesh Original, Working;
            public Vector3[] Base, Deformed;
            public float[] Profile;
        }

        public void Sample(Vector3 gripA, Vector3 gripB, float displacement)
        {
            if (!float.IsFinite(displacement)) return;
            var span = gripB-gripA;
            if (span.sqrMagnitude < .012f) return;
            if (sampledFrame < 0 && Mathf.Abs(displacement) < .0002f) return;
            if (!prepared || (gripA-localGripA).sqrMagnitude > 1e-6f || (span-localSpan).sqrMagnitude > 1e-6f)
            {
                Restore();
                localGripA = gripA; localSpan = span; spanSq = span.sqrMagnitude;
                bow = Vector3.ProjectOnPlane(Vector3.up,span);
                if (bow.sqrMagnitude < .1f) bow = Vector3.ProjectOnPlane(Vector3.forward,span);
                bow.Normalize();
                Prepare();
            }
            sampledFrame = Time.frameCount;
            target = Mathf.Clamp(displacement,-.008f,.008f);
        }

        void LateUpdate()
        {
            if (sampledFrame != Time.frameCount) target = 0f;
            if (!prepared || Mathf.Abs(angle-target) < .000035f)
            {
                if (prepared && target == 0f) Restore();
                return;
            }
            angle = Mathf.Lerp(angle,target,1f-Mathf.Exp(-24f*Mathf.Min(Time.unscaledDeltaTime,.05f)));
            foreach(var s in surfaces)
            {
                if (!s.Filter || s.Filter.sharedMesh != s.Working) continue;
                // Convert a root-local deflection back into the render mesh's own coordinates.
                var localBow = s.Filter.transform.InverseTransformVector(transform.TransformVector(bow * angle));
                for (int i=0;i<s.Base.Length;i++) s.Deformed[i] = s.Base[i] + localBow*s.Profile[i];
                s.Working.vertices=s.Deformed;
                s.Working.RecalculateBounds();
            }
        }

        void Prepare()
        {
            prepared=true;
            foreach(var filter in GetComponentsInChildren<MeshFilter>())
            {
                if (filter.GetComponentInParent<SiteObject>() != GetComponent<SiteObject>() ||
                    !filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled) continue;
                var original=filter.sharedMesh;
                if (!original || !original.isReadable || original.subMeshCount!=1 || original.vertexCount>1800 ||
                    original.GetTopology(0)!=MeshTopology.Triangles) continue;
                var mesh=SubdivideOnce(original);
                if (!mesh) continue;
                mesh.MarkDynamic();
                var vertices=mesh.vertices;
                var s=new Surface{Filter=filter,Original=original,Working=mesh,Base=vertices,
                    Deformed=new Vector3[vertices.Length],Profile=new float[vertices.Length]};
                for (int i=0;i<vertices.Length;i++)
                {
                    var rootPoint=transform.InverseTransformPoint(filter.transform.TransformPoint(vertices[i]));
                    float t=Vector3.Dot(rootPoint-localGripA,localSpan)/spanSq;
                    s.Profile[i]=FlexProfile(t);
                }
                filter.sharedMesh=mesh;
                surfaces.Add(s);
            }
        }

        internal static float FlexProfile(float t)
        {
            t=Mathf.Clamp01(t);
            // A smooth bow, pinned at both grips and flat outside their span.
            float n=4f*t*(1f-t);
            return n*n;
        }

        static Mesh SubdivideOnce(Mesh source)
        {
            var p=source.vertices; var n=source.normals; var uv=source.uv; var tangents=source.tangents;
            var tris=source.GetTriangles(0);
            // Cube-based bars/sheets and pipes need real midpoint vertices. Bound the work on Quest.
            if (tris.Length==0 || tris.Length>3600) return null;
            var pp=new List<Vector3>(p); var nn=new List<Vector3>(n); var uu=new List<Vector2>(uv);
            var tt=new List<Vector4>(tangents);
            var output=new List<int>(tris.Length*4);
            var edges=new Dictionary<(int,int),int>();
            bool hasNormal=n.Length==p.Length,hasUv=uv.Length==p.Length,hasTangent=tangents.Length==p.Length;
            int Mid(int a,int b)
            {
                var key=a<b?(a,b):(b,a);
                if (edges.TryGetValue(key,out int index)) return index;
                index=pp.Count;edges.Add(key,index);
                pp.Add((p[a]+p[b])*.5f);
                if (hasNormal) nn.Add((n[a]+n[b]).normalized);
                if (hasUv) uu.Add((uv[a]+uv[b])*.5f);
                if (hasTangent) tt.Add((tangents[a]+tangents[b])*.5f);
                return index;
            }
            void Triangle(int a,int b,int c){output.Add(a);output.Add(b);output.Add(c);}
            for (int i=0;i<tris.Length;i+=3)
            {
                int a=tris[i],b=tris[i+1],c=tris[i+2],ab=Mid(a,b),bc=Mid(b,c),ca=Mid(c,a);
                Triangle(a,ab,ca);Triangle(ab,b,bc);Triangle(ca,bc,c);Triangle(ab,bc,ca);
            }
            var m=new Mesh{name=source.name+" elastic visual"};
            m.SetVertices(pp);
            m.SetTriangles(output,0);
            if (hasNormal) m.SetNormals(nn);
            if (hasUv) m.SetUVs(0,uu);
            if (hasTangent) m.SetTangents(tt);
            if (!hasNormal) m.RecalculateNormals();
            return m;
        }

        void Restore()
        {
            foreach(var s in surfaces)
            {
                if (s.Filter && s.Filter.sharedMesh==s.Working) s.Filter.sharedMesh=s.Original;
                if (s.Working) Destroy(s.Working);
            }
            surfaces.Clear();
            prepared=false;angle=target=0f;
        }

        void OnDisable()=>Restore();
        void OnDestroy()=>Restore();
    }
}
