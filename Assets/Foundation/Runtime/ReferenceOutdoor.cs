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
            OutdoorRender("Grass field beyond build area",fieldMesh,mat);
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
