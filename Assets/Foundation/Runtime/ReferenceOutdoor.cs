using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        // The horizon is a visual surround only. Never change the diggable TerrainData,
        // border colliders, slot storage, or the garage foundation from this art pass.
        void BuildReferenceOutdoor()
        {
            var panorama=Resources.Load<Texture2D>("WorkshopScans/WorkshopSky");
            var skyShader=Resources.Load<Shader>("WorkshopScans/ReferenceBlueSky");
            if(panorama && skyShader && skyShader.isSupported)
            {
                var sky=new Material(skyShader){name="Clear photographic workshop daylight"};
                sky.SetTexture("_Panorama",panorama);
                RenderSettings.skybox=sky;
            }

            var field=Resources.Load<Texture2D>("WorkshopScans/ReferenceFieldGrass");
            var mat=Mat(field?new Color32(158,170,111,255):new Color32(108,120,62,255),0f);
            mat.name="Distant grass field";
            if(field){mat.mainTexture=field;mat.mainTextureScale=Vector2.one/4f;}
            mat.SetFloat("_Glossiness",0f);
            float x0=groundOrigin.x, z0=groundOrigin.z;
            float x1=x0+soil.size.x, z1=z0+soil.size.z;
            float grade=groundOrigin.y+soil.size.y*.5f;
            const float spread=103f;
            // A flat four-piece surround with a recessed edge avoids touching terrain,
            // masking a trench, or changing the footprint of the playable plot.
            var vertices=new List<Vector3>(16);
            var indices=new List<int>(24);
            var uv=new List<Vector2>(16);
            void Strip(float a,float b,float c,float d)
            {
                int i=vertices.Count;
                vertices.Add(new(a,grade-.065f,c));vertices.Add(new(b,grade-.065f,c));
                vertices.Add(new(b,grade-.065f,d));vertices.Add(new(a,grade-.065f,d));
                uv.Add(new(a,c));uv.Add(new(b,c));uv.Add(new(b,d));uv.Add(new(a,d));
                indices.Add(i);indices.Add(i+2);indices.Add(i+1);indices.Add(i);indices.Add(i+3);indices.Add(i+2);
            }
            Strip(x0-spread,x0,z0-spread,z1+spread);
            Strip(x1,x1+spread,z0-spread,z1+spread);
            Strip(x0,x1,z0-spread,z0);
            Strip(x0,x1,z1,z1+spread);
            var fieldMesh=new Mesh{name="Level grass around the dirt site"};
            fieldMesh.SetVertices(vertices);fieldMesh.SetUVs(0,uv);fieldMesh.SetTriangles(indices,0);
            fieldMesh.RecalculateNormals();fieldMesh.RecalculateBounds();fieldMesh.UploadMeshData(true);
            var surround=OutdoorRender("Grass field beyond build area",fieldMesh,mat);

            // Sparse low silhouettes sit at the far edge of the field. One small mesh,
            // no objects to simulate, and no copied backdrop from a concept screenshot.
            vertices.Clear();indices.Clear();
            var standPoints=new[]{new Vector2(-63,-37),new Vector2(-68,-45),new Vector2(37,-77),
                new Vector2(48,-77),new Vector2(57,-78),new Vector2(75,29),new Vector2(82,37),
                new Vector2(-32,76),new Vector2(-40,77)};
            var random=new System.Random(4837);
            float Range(float min,float max)=>min+(float)random.NextDouble()*(max-min);
            void Bough(Vector3 root,float size)
            {
                const int sides=7;
                int n=vertices.Count;
                vertices.Add(root+Vector3.up*(size*.72f));
                for(int j=0;j<sides;j++)
                {
                    float angle=j*2*Mathf.PI/sides, span=size*Range(.58f,1.07f);
                    vertices.Add(root+new Vector3(Mathf.Cos(angle)*span,Range(-.16f,.20f)*size,Mathf.Sin(angle)*span));
                }
                vertices.Add(root-Vector3.up*(size*.65f));
                for(int j=0;j<sides;j++)
                {
                    int a=n+1+j,b=n+1+(j+1)%sides;
                    indices.Add(n);indices.Add(b);indices.Add(a);
                    indices.Add(n+1+sides);indices.Add(a);indices.Add(b);
                }
            }
            foreach(var point in standPoints)
            {
                float size=Range(.83f,1.55f);
                Bough(new Vector3(point.x,grade+size*.70f,point.y),size);
                for(int i=0;i<4;i++)Bough(new Vector3(point.x+Range(-.8f,.8f)*size,
                    grade+Range(.37f,.90f)*size,point.y+Range(-.6f,.6f)*size),size*Range(.37f,.67f));
            }
            var hedges=new Mesh{name="Distant field tree silhouettes"};
            hedges.SetVertices(vertices);hedges.SetTriangles(indices,0);hedges.RecalculateNormals();
            hedges.RecalculateBounds();hedges.UploadMeshData(true);
            var tree=OutdoorRender("Far field tree groups",hedges,Mat(new Color32(63,91,63,255),.02f));
            tree.transform.SetParent(surround.transform,false);
        }

        static GameObject OutdoorRender(string label,Mesh mesh,Material material)
        {
            var visual=new GameObject(label){isStatic=true};
            visual.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=visual.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            return visual;
        }
    }
}
