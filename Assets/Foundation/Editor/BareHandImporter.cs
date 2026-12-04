using System;
using System.IO;
using System.Linq;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace Freezer.Foundation.Editor
{
    // Imports the two pinned, single-primitive Godot hand glTFs into ordinary Unity skinned meshes.
    // There is no glTF parsing or CPU vertex deformation in the player.
    [ScriptedImporter(1,"xrhand")]
    public sealed class BareHandImporter : ScriptedImporter
    {
#pragma warning disable 0649
        [Serializable] class Document { public Buffer[] buffers; public View[] bufferViews; public Accessor[] accessors; public Node[] nodes; public SourceMesh[] meshes; public Skin[] skins; }
        [Serializable] class Buffer { public string uri; }
        [Serializable] class View { public int buffer,byteOffset,byteStride; }
        [Serializable] class Accessor { public int bufferView,byteOffset,componentType,count; public string type; }
        [Serializable] class Node { public string name; }
        [Serializable] class SourceMesh { public Primitive[] primitives; }
        [Serializable] class Primitive { public Attributes attributes; public int indices; }
        [Serializable] class Attributes { public int POSITION,NORMAL,TEXCOORD_0,JOINTS_0,WEIGHTS_0; }
        [Serializable] class Skin { public int inverseBindMatrices; public int[] joints; }
#pragma warning restore 0649

        public override void OnImportAsset(AssetImportContext ctx)
        {
            var doc=JsonUtility.FromJson<Document>(File.ReadAllText(ctx.assetPath));
            string uri=doc.buffers.Single().uri;
            var data=Convert.FromBase64String(uri.Substring(uri.IndexOf(',')+1));
            var prim=doc.meshes.Single().primitives.Single();
            var skin=doc.skins.Single();
            var attrs=prim.attributes;
            var handedness=Path.GetFileNameWithoutExtension(ctx.assetPath);
            int Offset(int id,int count,string type,int component)
            {
                var a=doc.accessors[id];
                var v=doc.bufferViews[a.bufferView];
                if(a.type!=type || a.componentType!=component || a.count!=count || v.buffer!=0 || v.byteStride!=0)
                    throw new InvalidDataException("Unexpected hand asset accessor "+id);
                return v.byteOffset+a.byteOffset;
            }
            float F(int offset)=>BitConverter.ToSingle(data,offset);
            Vector3 ReadVector(int offset)=>new Vector3(F(offset),F(offset+4),-F(offset+8));
            int boneCount=skin.joints.Length;
            int matrixOffset=Offset(skin.inverseBindMatrices,boneCount,"MAT4",5126);
            var bindPoints=new Vector3[boneCount];
            var indices=new int[boneCount];
            for(int i=0;i<boneCount;i++)
            {
                string n=doc.nodes[skin.joints[i]].name;
                string id=n.Substring(0,n.Length-2).Replace("_","");
                indices[i]=Enum.Parse<XRHandJointID>(id).ToIndex();
                var matrix=new Matrix4x4();
                for(int k=0;k<16;k++)matrix[k]=F(matrixOffset+64*i+4*k);
                Vector3 p=matrix.inverse.MultiplyPoint3x4(Vector3.zero);
                bindPoints[indices[i]]=new Vector3(p.x,p.y,-p.z);
            }

            Vector3 Joint(XRHandJointID id)=>bindPoints[id.ToIndex()];
            var wrist=Joint(XRHandJointID.Wrist);
            var forward=(Joint(XRHandJointID.MiddleProximal)-wrist).normalized;
            var radial=Joint(XRHandJointID.IndexProximal)-Joint(XRHandJointID.LittleProximal);
            var right=handedness=="Left"?radial:-radial;
            var basis=Quaternion.Inverse(Quaternion.LookRotation(forward,Vector3.Cross(forward,right)));
            int nverts=doc.accessors[attrs.POSITION].count;
            int pv=Offset(attrs.POSITION,nverts,"VEC3",5126),pn=Offset(attrs.NORMAL,nverts,"VEC3",5126);
            int pt=Offset(attrs.TEXCOORD_0,nverts,"VEC2",5126),pj=Offset(attrs.JOINTS_0,nverts,"VEC4",5121);
            int pw=Offset(attrs.WEIGHTS_0,nverts,"VEC4",5126);
            var vertices=new Vector3[nverts];var normals=new Vector3[nverts];var uv=new Vector2[nverts];var weights=new BoneWeight[nverts];
            for(int i=0;i<nverts;i++)
            {
                vertices[i]=basis*(ReadVector(pv+12*i)-wrist);
                normals[i]=basis*ReadVector(pn+12*i);
                uv[i]=new Vector2(F(pt+8*i),1-F(pt+8*i+4));
                weights[i]=new BoneWeight {
                    boneIndex0=indices[data[pj+4*i]], boneIndex1=indices[data[pj+4*i+1]],
                    boneIndex2=indices[data[pj+4*i+2]], boneIndex3=indices[data[pj+4*i+3]],
                    weight0=F(pw+16*i), weight1=F(pw+16*i+4), weight2=F(pw+16*i+8), weight3=F(pw+16*i+12)
                };
            }
            var triangles=new int[doc.accessors[prim.indices].count];
            int ix=Offset(prim.indices,triangles.Length,"SCALAR",5123);
            for(int i=0;i<triangles.Length;i+=3)
            {
                triangles[i]=BitConverter.ToUInt16(data,ix+i*2);
                triangles[i+1]=BitConverter.ToUInt16(data,ix+i*2+4);
                triangles[i+2]=BitConverter.ToUInt16(data,ix+i*2+2);
            }
            var bindposes=new Matrix4x4[boneCount];
            for(int i=0;i<boneCount;i++)bindposes[i]=Matrix4x4.Translate(-(basis*(bindPoints[i]-wrist)));
            var mesh=new Mesh {name=handedness+" bare hand",vertices=vertices,normals=normals,uv=uv,
                triangles=triangles,bindposes=bindposes,boneWeights=weights};
            mesh.RecalculateBounds();
            ctx.AddObjectToAsset("Skin",mesh);
            ctx.SetMainObject(mesh);
        }
    }
}