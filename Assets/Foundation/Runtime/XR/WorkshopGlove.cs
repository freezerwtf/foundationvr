using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Hands;

namespace Freezer.Foundation
{
    // The authored skin uses one GPU-skinned draw per hand. The tracking and controller paths
    // share the same joint mapping; neither path rewrites mesh vertices or allocates per pose.
    internal sealed class WorkshopGlove
    {
        static readonly XRHandJointID[][] Digits = {
            new[]{XRHandJointID.ThumbMetacarpal,XRHandJointID.ThumbProximal,XRHandJointID.ThumbDistal,XRHandJointID.ThumbTip},
            new[]{XRHandJointID.IndexMetacarpal,XRHandJointID.IndexProximal,XRHandJointID.IndexIntermediate,XRHandJointID.IndexDistal,XRHandJointID.IndexTip},
            new[]{XRHandJointID.MiddleMetacarpal,XRHandJointID.MiddleProximal,XRHandJointID.MiddleIntermediate,XRHandJointID.MiddleDistal,XRHandJointID.MiddleTip},
            new[]{XRHandJointID.RingMetacarpal,XRHandJointID.RingProximal,XRHandJointID.RingIntermediate,XRHandJointID.RingDistal,XRHandJointID.RingTip},
            new[]{XRHandJointID.LittleMetacarpal,XRHandJointID.LittleProximal,XRHandJointID.LittleIntermediate,XRHandJointID.LittleDistal,XRHandJointID.LittleTip}
        };
        static Material skin;
        readonly Transform root;
        readonly SkinnedMeshRenderer renderer;
        readonly Transform[] bones;
        readonly Vector3[] bind, tracked;
        readonly bool[] hasJoint;
        readonly bool left;
        Vector3 palmForward,palmAcross;
        public Vector3 Wrist => bones[XRHandJointID.Wrist.ToIndex()].position;
        public Quaternion WristRotation => bones[XRHandJointID.Wrist.ToIndex()].rotation;
        bool intersectsHead;

        public WorkshopGlove(Transform rig,bool leftHand)
        {
            left=leftHand;
            string side=left?"Left":"Right";
            root=new GameObject(side+" bare hand").transform;
            root.SetParent(rig,false);
            var mesh=Resources.Load<Mesh>("Hands/"+side);
            if(!mesh)throw new System.InvalidOperationException("Missing imported "+side+" hand mesh.");
            var matrices=mesh.bindposes;
            bones=new Transform[matrices.Length];bind=new Vector3[bones.Length];tracked=new Vector3[bones.Length];hasJoint=new bool[bones.Length];
            for(int i=0;i<bones.Length;i++)
            {
                bind[i]=matrices[i].inverse.MultiplyPoint3x4(Vector3.zero);
                bones[i]=new GameObject(XRHandJointIDUtility.FromIndex(i).ToString()).transform;
                bones[i].SetParent(root,false);
                bones[i].localPosition=bind[i];
            }
            Join(XRHandJointID.Palm,XRHandJointID.Wrist);
            foreach(var digit in Digits)
            {
                Join(digit[0],XRHandJointID.Wrist);
                for(int j=1;j<digit.Length;j++)Join(digit[j],digit[j-1]);
            }
            palmForward=bind[XRHandJointID.MiddleProximal.ToIndex()]-bind[XRHandJointID.Wrist.ToIndex()];
            palmAcross=bind[XRHandJointID.IndexProximal.ToIndex()]-bind[XRHandJointID.LittleProximal.ToIndex()];
            if(!skin)
            {
                skin=new Material(Shader.Find("Standard")) {name="Workshop skin",mainTexture=Resources.Load<Texture2D>("Hands/Skin")};
                skin.color=new Color(.71f,.75f,.79f);
                skin.SetFloat("_Glossiness",.13f);
                skin.DisableKeyword("_GLOSSYREFLECTIONS_ON");
            }
            renderer=root.gameObject.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh=mesh;
            renderer.sharedMaterial=skin;
            renderer.bones=bones;
            renderer.rootBone=bones[XRHandJointID.Wrist.ToIndex()];
            renderer.quality=SkinQuality.Bone4;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.localBounds=new Bounds(new Vector3(0,0,.04f),new Vector3(.4f,.4f,.44f));
            SetVisible(false);
        }

        void Join(XRHandJointID child,XRHandJointID parent)=>bones[child.ToIndex()].SetParent(bones[parent.ToIndex()],true);

        public void SetFoundationGloveFinish(int style)
        {
            if(renderer)renderer.sharedMaterial=FoundationFabric.Glove(skin,style);
        }

        public void SetVisible(bool visible)
        {
            if(root.gameObject.activeSelf!=visible)root.gameObject.SetActive(visible);
        }

        public void SetTrackingVisibility(bool trackedNow,Vector3 eye)
        {
            // Hide a palm that physically intersects the headset. Input tracking stays live.
            float threshold=intersectsHead?.115f:.085f;
            var knuckles=bones[XRHandJointID.MiddleProximal.ToIndex()].position;
            intersectsHead=trackedNow && (Vector3.Lerp(Wrist,knuckles,.55f)-eye).sqrMagnitude<threshold*threshold;
            SetVisible(trackedNow && !intersectsHead);
        }

        void Pose(int id,Vector3 position,Quaternion rotation)
        {
            bones[id].SetPositionAndRotation(root.TransformPoint(position),root.rotation*rotation);
        }

        public static bool TryPosition(XRHand hand,XRHandJointID joint,out Vector3 position)
        {
            bool valid=hand.GetJoint(joint).TryGetPose(out var pose);
            position=pose.position;
            return valid;
        }

        public bool ApplyTracking(XRHand hand,float yOffset)
        {
            if(!hand.isTracked)return false;
            for(int i=0;i<bones.Length;i++)
                hasJoint[i]=TryPosition(hand,XRHandJointIDUtility.FromIndex(i),out tracked[i]);
            int wrist=XRHandJointID.Wrist.ToIndex();
            if(!hasJoint[wrist] || !hasJoint[XRHandJointID.Palm.ToIndex()] || !hasJoint[XRHandJointID.MiddleProximal.ToIndex()]
                || !hasJoint[XRHandJointID.IndexProximal.ToIndex()] || !hasJoint[XRHandJointID.LittleProximal.ToIndex()])return false;
            var forward=tracked[XRHandJointID.MiddleProximal.ToIndex()]-tracked[wrist];
            var across=tracked[XRHandJointID.IndexProximal.ToIndex()]-tracked[XRHandJointID.LittleProximal.ToIndex()];
            var normal=Vector3.Cross(forward,across)*(left?1:-1);
            if(forward.sqrMagnitude<.0001f || normal.sqrMagnitude<.00000001f)return false;
            var palmRotation=Quaternion.LookRotation(forward,normal)*
                Quaternion.Inverse(Quaternion.LookRotation(palmForward,Vector3.Cross(palmForward,palmAcross)*(left?1:-1)));
            root.localPosition=tracked[wrist]+Vector3.up*yOffset;
            root.localRotation=Quaternion.identity;
            Pose(wrist,Vector3.zero,palmRotation);
            int palm=XRHandJointID.Palm.ToIndex();
            Pose(palm,tracked[palm]-tracked[wrist],palmRotation);
            foreach(var digit in Digits)
            {
                var rotation=palmRotation;
                int parent=wrist;
                for(int j=0;j<digit.Length;j++)
                {
                    int i=digit[j].ToIndex();
                    // A brief occlusion of one joint should not remove the whole hand.
                    // Preserve this bone's anatomy and align to the next measured point.
                    if(!hasJoint[i])tracked[i]=tracked[parent]+rotation*(bind[i]-bind[parent]);
                    for(int n=j+1;n<digit.Length;n++)
                    {
                        int next=digit[n].ToIndex();
                        if(!hasJoint[next])continue;
                        var actual=tracked[next]-tracked[i];
                        if(actual.sqrMagnitude>.000001f)
                            rotation=Quaternion.FromToRotation(rotation*(bind[next]-bind[i]),actual)*rotation;
                        break;
                    }
                    Pose(i,tracked[i]-tracked[wrist],rotation);
                    parent=i;
                }
            }
            return true;
        }

        public void ApplyController(Transform grip,float squeeze,float pull)
        {
            // A held Touch controller presents its handle vertically. Rotate the palm toward
            // that handle as the remaining three fingers wrap, leaving the index independent.
            float mount=(left?1f:-1f)*Mathf.Lerp(8f,87f,Mathf.Clamp01(squeeze));
            ApplyController(grip.position,grip.rotation*Quaternion.AngleAxis(mount,Vector3.forward),squeeze,pull);
        }

        public void ApplyController(Vector3 gripPosition,Quaternion gripRotation,float squeeze,float pull)
        {
            // Grip position is the centre of the held handle. Place the wrist behind it and
            // leave space inside the curl for the handle. Local +Y is the back of the hand.
            float side=left?-1f:1f;
            root.SetPositionAndRotation(gripPosition+gripRotation*new Vector3(side*.012f,.023f,Mathf.Lerp(-.080f,-.048f,squeeze)),gripRotation);
            Pose(XRHandJointID.Wrist.ToIndex(),Vector3.zero,Quaternion.identity);
            Pose(XRHandJointID.Palm.ToIndex(),bind[XRHandJointID.Palm.ToIndex()],Quaternion.identity);
            foreach(var digit in Digits)
            {
                bool thumb=digit==Digits[0],index=digit==Digits[1];
                float curl=index?Mathf.Clamp01(pull+.36f*squeeze):Mathf.Clamp01(squeeze);
                float rest=thumb?.05f:index?.08f:.14f;
                curl=Mathf.Lerp(rest,1,curl);
                var rotation=Quaternion.identity;
                var point=bind[digit[0].ToIndex()];
                for(int j=0;j<digit.Length;j++)
                {
                    int i=digit[j].ToIndex();
                    if(thumb && j+1<digit.Length)
                    {
                        // The thumb opposes the four flexing fingers across the handle.
                        Vector3 goal=j==0?new Vector3(-side*.024f,-.014f,.035f):
                            j==1?new Vector3(side*.008f,-.019f,.037f):new Vector3(side*.022f,-.008f,.019f);
                        var straight=bind[digit[j+1].ToIndex()]-bind[i];
                        rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(straight,goal),curl);
                    }
                    else
                    {
                        float degrees=j==1?67f:j==2?76f:j==3?48f:0;
                        rotation*=Quaternion.AngleAxis(degrees*curl,Vector3.right);
                    }
                    Pose(i,point,rotation);
                    if(j+1<digit.Length)point+=rotation*(bind[digit[j+1].ToIndex()]-bind[i]);
                }
            }
        }
    }
}