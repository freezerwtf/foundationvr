#if FOUNDATION_CREW_TEST
using System.Collections;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        IEnumerator MixerHandleSmoke()
        {
            CloseMenuUI();ResetMixerPose();
            var grip=MixerControlFor("roll");
            void Approach()
            {
                var foot=MixerPosition-mixerFrame.forward*1.59f;
                LookFrom(foot,grip.position);
                Physics.SyncTransforms();
            }
            void UseGrip()
            {
                var hit=Aim(new Ray(eyes.position,(grip.position-eyes.position).normalized));
                Require(hit.HasValue && hit.Value.collider.GetComponent<MixerControl>()?.ActionKey=="roll","Handle obstructed from normal approach");
                Use(hit);
            }
            Approach();UseGrip();Require(MixerHandleInUse,"Handle selection did not attach");
            var oldRotation=eyes.rotation;var start=MixerPosition;
            // Exercise the same CharacterController walking and handle transport
            // steps used by the visible desktop/controller entry points.
            for(int i=0;i<12;i++){StepWalking(Vector2.up,1.0f,.035f);StepMixerHandle(eyes.position,.035f);}
            Require(Vector3.Dot(MixerPosition-start,Vector3.forward)>.20f,"Walking did not roll mixer forward");
            float before=MixerHeading;
            for(int i=0;i<9;i++){StepWalking(Vector2.right,.75f,.035f);StepMixerHandle(eyes.position,.035f);}
            Require(Mathf.Abs(Mathf.DeltaAngle(MixerHeading,before))>3,"Sideways walking did not steer axle");
            Require(Quaternion.Angle(eyes.rotation,oldRotation)<.01f,"Steering rotated the player's camera");
            UseGrip();Require(!MixerHandleInUse,"Second handle selection did not park");
            ResetMixerPose();Approach();
            Require(BeginMixerGrip(true),"Left controller/hand grip did not attach");EndMixerGrip(false);
            Require(MixerHandleInUse,"Wrong hand parked the mixer");EndMixerGrip(true);
            Require(!MixerHandleInUse,"Releasing the capturing hand did not park mixer");
            UseGrip();var parked=MixerPosition;
            TeleportTo(walker.transform.position+Vector3.left*2.0f);
            StepMixerHandle(eyes.position,.035f);
            Require(!MixerHandleInUse&&Vector3.Distance(parked,MixerPosition)<.001f,"Teleport dragged the cart");
            Approach();UseGrip();
            Require(!HeadInputAvailable(false)&&!MixerHandleInUse,"Tracking loss kept handle engaged");
            HeadInputAvailable(true);awaitingTrackingRelease=false;menuNeedsPose=false;
            var stop=new GameObject("Handle regression contact");
            var block=stop.AddComponent<BoxCollider>();block.size=new(1.2f,1.2f,.08f);
            stop.transform.position=MixerPosition+new Vector3(0,.68f,.71f);
            Physics.SyncTransforms();parked=MixerPosition;
            Require(!TryMoveMixer(parked+Vector3.forward*.33f,MixerHeading)&&Vector3.Distance(parked,MixerPosition)<.001f,"Cart passed through obstruction");
            stop.SetActive(false);Destroy(stop);
            Require(!TryMoveMixer(parked+Vector3.forward*3f,0)&&!TryMoveMixer(parked,90),"Unsafe jump or snap accepted");
            ResetMixerPose();Approach();
            Debug.Log("[Foundation] Physical mixer handle select, actual walking, two-wheel steering, left/right ownership, release, wall obstruction, teleport and tracking-loss parking passed.");
            yield break;
        }
    }
}
#endif

