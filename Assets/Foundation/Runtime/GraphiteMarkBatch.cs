using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Freezer.Foundation
{
    // A whole board's pencil strokes cost one extra draw, not one GameObject per dot.
    public sealed class GraphiteMarkBatch : MonoBehaviour
    {
        readonly List<Vector3> vertices=new(800);
        readonly List<int> indices=new(2400);
        readonly List<Vector3> normals=new(800);
        Mesh mesh;
        Vector3 size;

        public void Initialize(Material material,Vector3 boardSize)
        {
            size=boardSize;
            mesh=new Mesh { name="Workshop graphite strokes" };
            mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=true;
            renderer.lightProbeUsage=LightProbeUsage.Off;
        }

        public void Rebuild(IEnumerable<Vector3> points)
        {
            vertices.Clear();indices.Clear();normals.Clear();
            foreach(var point in points)Append(point);
            Upload();
        }
        public void Add(Vector3 point){Append(point);Upload();}
        void Append(Vector3 point)
        {
            var half=size*.5f;
            var dx=Mathf.Abs(Mathf.Abs(point.x)-half.x);
            var dy=Mathf.Abs(Mathf.Abs(point.y)-half.y);
            var dz=Mathf.Abs(Mathf.Abs(point.z)-half.z);
            var normal=dx<dy&&dx<dz?new Vector3(Mathf.Sign(point.x),0,0)
                :dy<dz?new Vector3(0,Mathf.Sign(point.y),0)
                :new Vector3(0,0,Mathf.Sign(point.z));
            var u=Vector3.Cross(normal,Mathf.Abs(normal.y)>.5f?Vector3.forward:Vector3.up)*.0046f;
            var v=Vector3.Cross(normal,u);
            var k=vertices.Count;
            vertices.Add(point-u-v);vertices.Add(point+u-v);vertices.Add(point+u+v);vertices.Add(point-u+v);
            indices.Add(k);indices.Add(k+1);indices.Add(k+2);
            indices.Add(k);indices.Add(k+2);indices.Add(k+3);
            // Both faces are required on some built-in shaders; do not rely on a
            // project-level culling override for the mark material.
            indices.Add(k+2);indices.Add(k+1);indices.Add(k);
            indices.Add(k+3);indices.Add(k+2);indices.Add(k);
            for(int i=0;i<4;i++)normals.Add(normal);
        }
        void Upload()
        {
            mesh.Clear();
            mesh.SetVertices(vertices);mesh.SetTriangles(indices,0);
            mesh.SetNormals(normals);
        }

        void OnDestroy(){if(mesh)Destroy(mesh);}
    }
}
