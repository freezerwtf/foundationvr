#if FOUNDATION_CREW_TEST
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        IEnumerator StationaryTitleSmoke()
        {
            yield return null;
            Require(atTitle && IsMainMenuOpen() && titleSceneShowing,"Separate title did not start");
            Require(view.cullingMask==((1<<31)|(1<<30)) && view.clearFlags==CameraClearFlags.SolidColor,"Title camera rendered other layers");
            Require(!suit.gameObject.activeSelf,"Title rendered a local avatar");
            Require(workMenu.GetComponentsInChildren<Transform>(true).All(t=>t.gameObject.layer==31),
                "Title hierarchy strayed outside the menu layer");
            var original=walker.transform.position;var heading=walker.transform.rotation;
            var eye=eyes.rotation;
            rightTracked=true;
            UpdateStationaryTitle(Vector2.zero,false,false,false,false);
            walkingVelocity=new Vector3(1,0,1);verticalVelocity=3;
            SiteAction get(string label)=>workMenu.GetComponentsInChildren<SiteAction>().Single(a=>a.Caption==label);
            Physics.SyncTransforms();
            var settings=get("OPTIONS").GetComponent<Collider>().bounds.center;
            eyes.rotation=Quaternion.LookRotation(settings-eyes.position);
            UpdateStationaryTitle(Vector2.one,true,false,true,false);
            Require(menuTab==3,"Title controller ray could not select Settings");
            Require((walker.transform.position-original).sqrMagnitude<.000001f && Quaternion.Angle(walker.transform.rotation,heading)<.001f &&
                walkingVelocity==Vector3.zero && verticalVelocity==0,"Input or retained velocity moved the title rig");

            bool previousHardware=hardwareXR, previousPose=poseReady, previousFit=titleFitConfirmed, previousRight=rightTracked,previousLeft=leftTracked;
            hardwareXR=true;poseReady=true;rightTracked=false;leftTracked=true;titleFitConfirmed=true;
            menuTab=4;DrawMenuPage();
            Require(get("SET STANDING") && get("SET SEATED"),"Height calibration posture buttons are missing");
            Physics.SyncTransforms();
            var back=get("BACK").GetComponent<Collider>().bounds.center;
            leftAim.SetPositionAndRotation(eyes.position,Quaternion.LookRotation(back-eyes.position));
            UpdateStationaryTitle(Vector2.zero,false,true,false,true);
            Require(menuTab==0 && leftMenuRay.enabled && !rayLine.enabled,"Left title pointer could not return from height calibration");
            hardwareXR=previousHardware;poseReady=previousPose;titleFitConfirmed=previousFit;rightTracked=previousRight;leftTracked=previousLeft;
            eyes.rotation=eye;
            atTitle=false;ShowTitleScene(false);
            Require(!titleSceneShowing && view.cullingMask==worldCameraMask && view.clearFlags==worldCameraClear,
                "Game camera settings did not restore from title");
            ReturnToTitle();
            Require(atTitle && IsMainMenuOpen() && view.cullingMask==((1<<31)|(1<<30)),"Return did not reopen the isolated title");

            Debug.Log("[Foundation] Stationary title passed: isolated layers and no avatar, body and rig stationary under input, both menu rays reachable, height controls and world camera restore.");
        }
    }
}
#endif
