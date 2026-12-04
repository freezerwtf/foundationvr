using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Freezer.Foundation
{
    // The architectural fittings share a small set of draws. Texture coordinates are
    // measured in metres so a long wall uses the same brick size as a narrow pier.
    sealed class GarageFabrication
    {
        sealed class Faces
        {
            public readonly List<Vector3> Vertices = new();
            public readonly List<Vector2> UVs = new();
            public readonly List<int> Indices = new();
            public bool LongGrain;
        }

        readonly Dictionary<Material, Faces> surfaces = new();
        readonly GameObject root;

        public GarageFabrication(string name)
        {
            root = new GameObject(name);
            root.isStatic = true;
        }

        void Face(Faces batch, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int first = batch.Vertices.Count;
            batch.Vertices.Add(a); batch.Vertices.Add(b); batch.Vertices.Add(c); batch.Vertices.Add(d);
            float width = (b-a).magnitude, height = (d-a).magnitude;
            // Tile phase follows world position. Longitudinal stock and adjacent
            // building panels pick up continuous grain and mortar coursing.
            float u = Vector3.Dot(a,(b-a).normalized);
            float v = Vector3.Dot(a,(d-a).normalized);
            if(batch.LongGrain && height>width)
            {
                batch.UVs.Add(new(v,u));batch.UVs.Add(new(v,u+width));
                batch.UVs.Add(new(v+height,u+width));batch.UVs.Add(new(v+height,u));
            }
            else
            {
                batch.UVs.Add(new(u,v));batch.UVs.Add(new(u+width,v));
                batch.UVs.Add(new(u+width,v+height));batch.UVs.Add(new(u,v+height));
            }
            batch.Indices.Add(first); batch.Indices.Add(first+1); batch.Indices.Add(first+2);
            batch.Indices.Add(first); batch.Indices.Add(first+2); batch.Indices.Add(first+3);
        }

        public void Part(Material finish, Vector3 centre, Vector3 size, Quaternion rotation = default)
        {
            if (rotation.Equals(default(Quaternion))) rotation = Quaternion.identity;
            if (!surfaces.TryGetValue(finish,out var batch)) surfaces.Add(finish,batch=new Faces{LongGrain=finish.name=="Cut timber"});
            Vector3 x=rotation*Vector3.right*size.x*.5f;
            Vector3 y=rotation*Vector3.up*size.y*.5f;
            Vector3 z=rotation*Vector3.forward*size.z*.5f;
            var a=centre-x-y-z; var b=centre+x-y-z; var c=centre+x+y-z; var d=centre-x+y-z;
            var e=centre-x-y+z; var f=centre+x-y+z; var g=centre+x+y+z; var h=centre-x+y+z;
            Face(batch,b,a,d,c); Face(batch,e,f,g,h);
            Face(batch,a,e,h,d); Face(batch,f,b,c,g);
            Face(batch,d,h,g,c); Face(batch,a,b,f,e);
        }

        public void Detail(Material finish,Mesh mesh,Vector3 centre,Vector3 size)
        {
            if(!surfaces.TryGetValue(finish,out var batch))surfaces.Add(finish,batch=new Faces());
            int first=batch.Vertices.Count;
            foreach(var p in mesh.vertices)batch.Vertices.Add(centre+Vector3.Scale(p,size));
            batch.UVs.AddRange(mesh.uv);
            foreach(int i in mesh.triangles)batch.Indices.Add(first+i);
        }

        public void FrontPlate(Material finish, Vector3 centre, float width, float height)
        {
            if (!surfaces.TryGetValue(finish,out var batch)) surfaces.Add(finish,batch=new Faces{LongGrain=finish.name=="Cut timber"});
            var x=Vector3.right*width*.5f;
            var y=Vector3.up*height*.5f;
            Face(batch,centre+x-y,centre-x-y,centre-x+y,centre+x+y);
        }

        public void Strut(Material finish, Vector3 from, Vector3 to, float width, float height)
        {
            var delta=to-from;
            Part(finish,(from+to)*.5f,new(width,height,delta.magnitude),Quaternion.LookRotation(delta,Mathf.Abs(delta.normalized.y)>.98f?Vector3.forward:Vector3.up));
        }

        // Block walking and receive stock with simple boxes; the visual mesh can
        // contain many thin fittings without making them individual raycast targets.
        public void Solid(Vector3 centre, Vector3 size, string name = null)
        {
            var owner=root;
            if(name!=null){owner=new GameObject(name);owner.transform.SetParent(root.transform,false);}
            var box=owner.AddComponent<BoxCollider>();
            box.center=centre;box.size=size;
        }

        public void Finish()
        {
            foreach(var entry in surfaces)
            {
                var f=entry.Value;
                var mesh=new Mesh{name=root.name+" / "+entry.Key.name};
                mesh.SetVertices(f.Vertices);mesh.SetUVs(0,f.UVs);mesh.SetTriangles(f.Indices,0);
                mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                var go=new GameObject(mesh.name);go.transform.SetParent(root.transform,false);
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=entry.Key;
                renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            }
            surfaces.Clear();
        }
    }
}

