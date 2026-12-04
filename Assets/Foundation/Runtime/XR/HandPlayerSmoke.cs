#if FOUNDATION_CREW_TEST
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        System.Action handCaptureInput;

        IEnumerator HandPlayerSmoke()
        {
            if(menuTab!=0)Press("PLAY");
            Press("FREE BUILD");
            noticeUntil=0;
            var hammer=tools.Single(t=>t.Tool==ToolKind.Hammer);
            var foot=hammer.HomePosition+new Vector3(.13f,0,-1.55f);
            foot.y=.12f;
            LookFrom(foot,hammer.HomePosition+Vector3.down*.18f);
            yield return null;
            yield return new WaitForEndOfFrame();

            // Same pose, visual and pickup entry points used by the Quest controller path.
            void Controller(bool left,Vector3 eyeRelative,Quaternion angle,float squeeze,float pull)
            {
                var position=walker.transform.InverseTransformPoint(eyes.TransformPoint(eyeRelative));
                var rotation=Quaternion.Inverse(walker.transform.rotation)*eyes.rotation*angle;
                var hand=left?leftGlove:rightGlove;
                ApplyControllerPose(left?leftAnchor:rightAnchor,left?leftAim:rightAim,hand,position-Vector3.up*xrYOffset,rotation,squeeze,pull);
                hand.SetVisible(true);
            }
            void OpenLeft()=>Controller(true,new Vector3(-.16f,-.105f,.44f),Quaternion.Euler(4,7,11),.02f,0);
            handCaptureInput=()=>{
                OpenLeft();
                Controller(false,new Vector3(.135f,-.086f,.46f),Quaternion.Euler(7,-15,-8),.03f,0);
            };
            // Keep the simulated raw inputs active for complete player frames. An immediate
            // Camera.Render after changing bones can reuse a previously computed GPU skin.
            for(int f=0;f<4;f++)yield return null;
            yield return new WaitForEndOfFrame();
            var skins=walker.GetComponentsInChildren<SkinnedMeshRenderer>().Where(s=>s.name=="Left bare hand" || s.name=="Right bare hand").ToArray();
            Require(skins.Length==2 && skins.All(s=>s.bones.Length==26 && s.sharedMesh.GetIndexCount(0)==9156 &&
                s.sharedMaterial.mainTexture!=null),"Expected two textured 26-joint artisan hand meshes");
            void CheckFraming()
            {
                foreach(var skin in skins)
                {
                    foreach(var joint in new[]{XRHandJointID.Wrist,XRHandJointID.ThumbTip,XRHandJointID.IndexTip,XRHandJointID.LittleTip})
                    {
                        var v=view.WorldToViewportPoint(skin.bones[joint.ToIndex()].position);
                        Require(v.z>view.nearClipPlane+.03f && v.x>.02f && v.x<.98f && v.y>.02f && v.y<.98f,
                            "Hand cropped at "+skin.name+" "+joint+" "+v);
                    }
                }
            }
            CheckFraming();
            CaptureView("Hands-open");
            var pick=Aim(new Ray(eyes.position,hammer.GetComponentInChildren<Collider>().bounds.center-eyes.position));
            Require(pick.HasValue && pick.Value.collider.GetComponentInParent<SiteObject>()==hammer,"Workshop hammer obstructed at pegboard");
            TryGrab(pick,ref held);
            Require(held==hammer,"Could not pick up the hammer");
            handCaptureInput=()=>{
                OpenLeft();
                Controller(false,new Vector3(.12f,-.065f,.42f),Quaternion.Euler(2,-16,-8),.96f,.68f);
                bool originalXR=hardwareXR;hardwareXR=true;
                try{UpdateGrip(held,rightAnchor,.048f);}finally{hardwareXR=originalXR;}
            };
            for(int f=0;f<4;f++)yield return null;
            yield return new WaitForEndOfFrame();
            CheckFraming();
            var gripping=skins.Single(s=>s.name=="Right bare hand");
            var proximal=held.transform.InverseTransformPoint(gripping.bones[XRHandJointID.MiddleProximal.ToIndex()].position);
            var knuckle=held.transform.InverseTransformPoint(gripping.bones[XRHandJointID.MiddleIntermediate.ToIndex()].position);
            var distal=held.transform.InverseTransformPoint(gripping.bones[XRHandJointID.MiddleDistal.ToIndex()].position);
            var tip=held.transform.InverseTransformPoint(gripping.bones[XRHandJointID.MiddleTip.ToIndex()].position);
            Require(proximal.x>.012f && distal.x<-.012f && knuckle.z>.012f && tip.z<-.008f,
                "Hammer shaft is outside the curl: "+proximal+" "+knuckle+" "+distal+" "+tip);
            Require(riggedBody!=null,"Skinned local body failed to import");
            foreach(var skin in skins)
            {
                bool left=skin.name.StartsWith("Left");
                var wrist=skin.bones[XRHandJointID.Wrist.ToIndex()];
                Require(Vector3.Distance(riggedBody.TestWrist(left),wrist.position)<.16f,
                    "Body wrist did not follow the tracked hand: "+skin.name);
            }
            CaptureView("Hands-grip");
            handCaptureInput=null;
            Debug.Log("[Foundation] Windows Play > Free build: checked both hand skins, visible wrists and fingertips, hammer ray pickup and tracked grip pose. Controller samples simulated.");
        }
    }
}
#endif