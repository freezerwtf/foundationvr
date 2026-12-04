using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        bool exactGarageActive;
        Material exactGarageLamp;
        Color exactGarageLampOn;
        bool TryBuildExactGarage()
        {
            var source=Resources.Load<TextAsset>("ExactGarage/Geometry");
            if(!source)return false;
            var standard=Shader.Find("Standard");
            if(!standard)return false;
            var bay=new GameObject("Foundation garage / Daniel's reference");
            bay.SetActive(false);bay.isStatic=true;
            var owned=new List<UnityEngine.Object>();
            try{
                var photos=new Texture2D[5];
                for(int i=0;i<photos.Length;i++){
                    photos[i]=Resources.Load<Texture2D>("ExactGarage/Photo"+i);
                    if(!photos[i])throw new InvalidDataException("Reference garage texture missing.");
                }
                using var stream=new MemoryStream(source.bytes,false);
                using var r=new BinaryReader(stream,Encoding.UTF8);
                if(r.ReadUInt32()!=0x31524746)throw new InvalidDataException("Reference garage header.");
                string Name(){
                    int n=r.ReadInt32();
                    if(n<1 || n>200)throw new InvalidDataException("Reference garage label.");
                    var raw=r.ReadBytes(n);
                    if(raw.Length!=n)throw new EndOfStreamException();
                    return Encoding.UTF8.GetString(raw);
                }
                float Value(){
                    float v=r.ReadSingle();
                    if(!float.IsFinite(v))throw new InvalidDataException("Invalid garage coordinate.");
                    return v;
                }
                Vector3 Point()=>new(Value(),Value(),Value());
                int count=r.ReadInt32(), totalVertices=0,totalIndices=0;
                if(count<1 || count>30)throw new InvalidDataException("Reference garage surfaces.");
                for(int group=0;group<count;group++){
                    string label=Name();
                    var color=new Color(Value(),Value(),Value(),Value());
                    float metal=Value(),rough=Value();
                    var emission=new Color(Value(),Value(),Value(),1);
                    int photo=r.ReadInt32(),nv=r.ReadInt32(),ni=r.ReadInt32();
                    if(photo < -1 || photo>=photos.Length || nv<3 || nv>150000 || ni<3 || ni>250000 || ni%3!=0)
                        throw new InvalidDataException("Reference garage surface dimensions.");
                    totalVertices+=nv;totalIndices+=ni;
                    if(totalVertices>150000 || totalIndices>250000)
                        throw new InvalidDataException("Reference garage outside headset geometry budget.");
                    var vertices=new Vector3[nv];var normals=new Vector3[nv];var coordinates=new Vector2[nv];var indices=new int[ni];
                    for(int i=0;i<nv;i++){vertices[i]=Point(); normals[i]=Point();coordinates[i]=new Vector2(Value(),Value());}
                    for(int i=0;i<ni;i++){int j=r.ReadInt32();if(j<0 || j>=nv)throw new InvalidDataException("Reference garage face.");indices[i]=j;}
                    var mesh=new Mesh{name=label,indexFormat=nv>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                    owned.Add(mesh);
                    mesh.vertices=vertices;mesh.normals=normals;mesh.uv=coordinates;mesh.triangles=indices;mesh.RecalculateBounds();mesh.UploadMeshData(true);
                    // glTF base-color factors are linear; this Quest project renders in gamma.
                    var diffuse=color.gamma;diffuse.a=color.a;
                    var material=new Material(standard){name=label,color=diffuse};
                    owned.Add(material);
                    if(photo>=0)material.mainTexture=photos[photo];
                    material.SetFloat("_Metallic",Mathf.Clamp01(metal)*.75f);
                    material.SetFloat("_Glossiness",Mathf.Clamp01(1-rough)*.85f);
                    if(emission.maxColorComponent>.01f){
                        material.EnableKeyword("_EMISSION");material.SetColor("_EmissionColor",emission);
                    }
                    if(label=="LED diffuser"){exactGarageLamp=material;exactGarageLampOn=emission;}
                    var child=new GameObject(label);child.isStatic=true;child.transform.SetParent(bay.transform,false);
                    child.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var render=child.AddComponent<MeshRenderer>();render.sharedMaterial=material;
                    render.lightProbeUsage=LightProbeUsage.Off;render.reflectionProbeUsage=ReflectionProbeUsage.Off;
                }
                int walls=r.ReadInt32();
                if(walls<9 || walls>60)throw new InvalidDataException("Reference garage colliders.");
                bool main=false,side=false;
                for(int i=0;i<walls;i++){
                    string label=Name();var centre=Point();var size=Point();
                    if(size.x<=0 || size.y<=0 || size.z<=0)
                        throw new InvalidDataException("Reference garage collider size.");
                    main|=label=="Heavy worktop";side|=label=="Machine bench top";
                    var physical=new GameObject(label+" collider");physical.isStatic=true;physical.transform.SetParent(bay.transform,false);
                    var box=physical.AddComponent<BoxCollider>();box.center=centre;box.size=size;
                }
                if(!main || !side || stream.Position!=stream.Length)
                    throw new InvalidDataException("Reference garage bench layout invalid.");
                bay.SetActive(true);
                Debug.Log("[Foundation] Loaded authored garage: "+count+" batches, "+(totalIndices/3)+" triangles.");
                return true;
            }catch(Exception error){
                exactGarageLamp=null;
                foreach(var asset in owned)Destroy(asset);
                Destroy(bay);
                Debug.LogWarning("[Foundation] Authored garage unavailable; using the safe fallback. "+error.Message);
                return false;
            }
        }
    }
}