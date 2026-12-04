using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using XR = UnityEngine.XR;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const float DefaultStandingHeight=1.65f;
        readonly List<XR.XRInputSubsystem> inputSubsystems=new();
        readonly List<XRHandSubsystem> handSubsystems=new();
        readonly Collider[] nearGrabColliders=new Collider[24];
        readonly RaycastHit[] landingHits=new RaycastHit[14];
        readonly Collider[] landingOverlaps=new Collider[16];
        readonly Collider[] bodyOverlaps=new Collider[32];
        readonly Vector3[] jumpArc=new Vector3[25];
        readonly List<XR.XRDisplaySubsystem> displaySubsystems=new();
        bool displayRunning,attemptedLoaderRecovery;
        float retryBackendAfter=8f;
        XR.XRInputSubsystem inputSubsystem;
        XRHandSubsystem handSubsystem;
        WorkshopGlove rightGlove,leftGlove;
        Transform rightAnchor,leftAnchor;
        LineRenderer teleportArc;
        GameObject landingMark;
        float nextXRCheck, verticalVelocity, xrYOffset=DefaultStandingHeight;
        bool xrOriginReady, snapReady=true, teleportAiming, teleportWasOptical, _handMenuPressed;
        bool rightTracked,leftTracked,rightIsOptical,leftIsOptical;
        bool rightIndex,rightMiddle,rightRing,leftIndex,leftMiddle,leftRing;
        bool opticalActionWasPressed;
        Vector3 landingPoint;
        bool canLand,menuTeleportEnabled;
        bool virtualCrouched,jumpQueued,jumpHeld,crouchHeld;
        float virtualCrouchOffset;
        const float WorkshopJumpSpeed=2.5f;

        void UpdateJumpAndCrouch(bool jumpPressed,bool crouchPressed)
        {
            if(crouchPressed && !crouchHeld)virtualCrouched=!virtualCrouched;
            if(jumpPressed && !jumpHeld)jumpQueued=true;
            jumpHeld=jumpPressed;crouchHeld=crouchPressed;
        }

        void ResetMovementActions(bool standing=false)
        {
            jumpQueued=false;
            if(standing)virtualCrouched=false;
        }

        void EaseVirtualCrouch(float dt)
        {
            float amount=seated?.20f:.43f;
            virtualCrouchOffset=Mathf.MoveTowards(virtualCrouchOffset,virtualCrouched?-amount:0,Mathf.Max(0,dt)*1.50f);
        }

        Transform eyeOffset;
        TrackedPoseDriver headDriver;
        Vector3 HeadInRig => walker.transform.InverseTransformPoint(eyes.position);

        static InputActionProperty HmdAction(string control)
        {
            return new InputActionProperty(new InputAction(control,InputActionType.Value,"<XRHMD>/"+control));
        }

        void BuildPlayerRig()
        {
            var rig=new GameObject("Foundation XR Origin");
            rig.transform.position=stand+Vector3.up*.085f;
            walker=rig.AddComponent<CharacterController>();
            walker.height=1.69f;
            walker.radius=.237f;
            walker.center=new Vector3(0,.85f,0);
            walker.slopeLimit=48f; walker.stepOffset=.22f; walker.skinWidth=.024f; walker.minMoveDistance=0f;
            var headCam=new GameObject("Foundation Camera");
            eyes=headCam.transform; eyeOffset=new GameObject("Eye height offset").transform;
            eyeOffset.SetParent(rig.transform,false); eyes.SetParent(eyeOffset,false); eyes.localPosition=Vector3.up*DefaultStandingHeight;
            view=headCam.AddComponent<Camera>(); view.nearClipPlane=.045f; view.farClipPlane=100f;
            headDriver=headCam.AddComponent<TrackedPoseDriver>();
            headDriver.enabled=false;
            headDriver.positionInput=HmdAction("centerEyePosition");
            headDriver.rotationInput=HmdAction("centerEyeRotation");
            headDriver.trackingStateInput=HmdAction("trackingState");
            headDriver.updateType=TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            headDriver.enabled=Application.platform==RuntimePlatform.Android;
            headCam.tag="MainCamera"; headCam.AddComponent<AudioListener>();
            Transform Child(string name){var t=new GameObject(name).transform;t.SetParent(rig.transform,false);return t;}
            rightAim=Child("Right interaction ray"); leftAim=Child("Left interaction ray");
            rightAnchor=Child("Right hand grip"); leftAnchor=Child("Left hand grip");
            BuildWorkSuit();
            rightGlove=new WorkshopGlove(rig.transform,false); leftGlove=new WorkshopGlove(rig.transform,true);
            teleportArc=new GameObject("Teleport arc").AddComponent<LineRenderer>();
            teleportArc.useWorldSpace=true; teleportArc.positionCount=jumpArc.Length;
            teleportArc.widthMultiplier=.018f; teleportArc.numCapVertices=3;
            teleportArc.sharedMaterial=new Material(Shader.Find("Sprites/Default"));
            teleportArc.enabled=false;
            landingMark=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            landingMark.name="Teleport landing";
            if(landingMark.TryGetComponent<Collider>(out var c)){c.enabled=false;Destroy(c);}
            landingMark.transform.localScale=new Vector3(.43f,.006f,.43f);
            landingMark.GetComponent<MeshRenderer>().sharedMaterial=teleportArc.sharedMaterial;
            landingMark.SetActive(false);
        }

        void RefreshXRSubsystems()
        {
            if(Time.unscaledTime<nextXRCheck && xrOriginReady)return;
            if(Time.unscaledTime<nextXRCheck)return;
            nextXRCheck=Time.unscaledTime+.75f;
            if(Application.platform==RuntimePlatform.Android)
            {
                SubsystemManager.GetSubsystems(displaySubsystems);
                displayRunning=false;
                foreach(var display in displaySubsystems)if(display.running){displayRunning=true;break;}
                var manager=UnityEngine.XR.Management.XRGeneralSettings.Instance?.Manager;
                if(!displayRunning && manager!=null && manager.activeLoader==null && !attemptedLoaderRecovery &&
                    Application.isFocused && Time.realtimeSinceStartup>=retryBackendAfter){
                    attemptedLoaderRecovery=true;
                    Debug.Log("[Foundation] Retrying Quest XR loader after startup.");
                    manager.InitializeLoaderSync();
                    if(manager.activeLoader!=null)manager.StartSubsystems();
                }
            }
            SubsystemManager.GetSubsystems(inputSubsystems);
            var previous=inputSubsystem;
            inputSubsystem=null;
            foreach(var s in inputSubsystems) if(s.running){inputSubsystem=s;break;}
            if(previous!=inputSubsystem)
            {
                if(previous!=null)previous.trackingOriginUpdated-=OriginChanged;
                if(inputSubsystem!=null)inputSubsystem.trackingOriginUpdated+=OriginChanged;
                originKnown=false;
            }
            xrOriginReady=inputSubsystem!=null;
            if(inputSubsystem!=null)
            {
                var mode=inputSubsystem.GetTrackingOriginMode();
                if((mode & XR.TrackingOriginModeFlags.Floor)==0 &&
                    (inputSubsystem.GetSupportedTrackingOriginModes() & XR.TrackingOriginModeFlags.Floor)!=0)
                {
                    inputSubsystem.TrySetTrackingOriginMode(XR.TrackingOriginModeFlags.Floor);
                    mode=inputSubsystem.GetTrackingOriginMode();
                }

            }
            SubsystemManager.GetSubsystems(handSubsystems);
            handSubsystem=null;
            foreach(var s in handSubsystems) if(s.running){handSubsystem=s;break;}
        }

        void OnApplicationFocus(bool focused)
        {
            if(!focused || Application.platform!=RuntimePlatform.Android)return;
            attemptedLoaderRecovery=false;
            retryBackendAfter=Time.realtimeSinceStartup+8f;
            nextXRCheck=0;
        }

        void OriginChanged(XR.XRInputSubsystem subsystem)
        {
            originKnown=false; roomHeadKnown=false; walkingVelocity=Vector3.zero;ResetMovementActions();
            if(IsMainMenuOpen())menuNeedsPose=true;
        }

        void OnDestroy()
        {
            CloseCrew(false);
            if(titleBackdropCamera)Destroy(titleBackdropCamera.gameObject);
            if(titleBackdropTexture){titleBackdropTexture.Release();Destroy(titleBackdropTexture);}
            if(inputSubsystem!=null)inputSubsystem.trackingOriginUpdated-=OriginChanged;
        }

        void RefreshHeadReference()
        {
            if(!headDriver.enabled)headDriver.enabled=true;
            var tracking=headDriver.trackingStateInput.action;
            var position=headDriver.positionInput.action;
            poseReady=xrOriginReady && (Application.platform!=RuntimePlatform.Android || displayRunning) && tracking.activeControl!=null && (tracking.ReadValue<int>()&3)==3
                && position.controls.Count>0 && headDriver.rotationInput.action.controls.Count>0;
            if(!poseReady)return;
            bool floor=(inputSubsystem.GetTrackingOriginMode() & XR.TrackingOriginModeFlags.Floor)!=0;
            SetHeadReference(floor,position.ReadValue<Vector3>().y);
        }

        void SetHeadReference(bool floor,float rawHeight)
        {
            if(!originKnown || floor!=floorOrigin)
            {
                originKnown=true; roomHeadKnown=false;
                floorOrigin=floor;
                deviceReference=rawHeight;
                if(IsMainMenuOpen())menuNeedsPose=true;
            }
            rawHeadHeight=rawHeight;
            EaseVirtualCrouch(Mathf.Min(Time.deltaTime,.055f));
            xrYOffset=(floor?0:calibratedHeight-deviceReference)+virtualCrouchOffset;
            eyeOffset.localPosition=Vector3.up*xrYOffset;
        }

        static Vector2 Stick(XR.InputDevice d)
        {
            if(!d.TryGetFeatureValue(XR.CommonUsages.primary2DAxis,out var v))return default;
            float n=v.magnitude;
            return n>.20f ? v/n*Mathf.InverseLerp(.20f,1f,n):default;
        }
        static float Analog(XR.InputDevice d,XR.InputFeatureUsage<float> usage)
            =>d.TryGetFeatureValue(usage,out var value)?Mathf.Clamp01(value):0f;
        static bool Digital(XR.InputDevice d,XR.InputFeatureUsage<bool> usage)
            =>d.TryGetFeatureValue(usage,out var value)&&value;

        bool ControllerPose(XR.InputDevice device,Transform grip,Transform aim,WorkshopGlove glove)
        {
            if(!device.isValid||!device.TryGetFeatureValue(XR.CommonUsages.devicePosition,out var p)||
                !device.TryGetFeatureValue(XR.CommonUsages.deviceRotation,out var q))
                return false;
            if(device.TryGetFeatureValue(XR.CommonUsages.isTracked,out var tracked)&&!tracked)return false;
            ApplyControllerPose(grip,aim,glove,p,q,Analog(device,XR.CommonUsages.grip),Analog(device,XR.CommonUsages.trigger));
            return true;
        }

        void ApplyControllerPose(Transform grip,Transform aim,WorkshopGlove glove,Vector3 p,Quaternion q,float squeeze,float pull)
        {
            grip.SetLocalPositionAndRotation(p+Vector3.up*xrYOffset,q);
            aim.SetLocalPositionAndRotation(grip.localPosition,grip.localRotation);
            glove.ApplyController(grip,squeeze,pull);
        }

        static bool Pinch(XRHand hand,Vector3 thumb,XRHandJointID tip,bool previous)
        {
            if(!WorkshopGlove.TryPosition(hand,tip,out var p))return false;
            float threshold=previous?.034f:.023f;
            return (p-thumb).sqrMagnitude < threshold*threshold;
        }

        bool OpticalPose(XRHand hand,MetaAimHand meta,Transform grip,Transform aim,WorkshopGlove glove,
            ref bool index,ref bool middle,ref bool ring)
        {
            if(!hand.isTracked || !WorkshopGlove.TryPosition(hand,XRHandJointID.ThumbTip,out var thumb)
                || !WorkshopGlove.TryPosition(hand,XRHandJointID.IndexTip,out var indexTip) ||
                !WorkshopGlove.TryPosition(hand,XRHandJointID.IndexProximal,out var knuckle) ||
                !WorkshopGlove.TryPosition(hand,XRHandJointID.Wrist,out var wrist) ||
                !hand.GetJoint(XRHandJointID.Palm).TryGetPose(out var palm) || !glove.ApplyTracking(hand,xrYOffset))
            {index=middle=ring=false;return false;}
            var cameraOffset=Vector3.up*xrYOffset;
            var tipVector=(indexTip-knuckle).normalized;
            var armVector=(knuckle-wrist).normalized;
            var sight=Vector3.Slerp(armVector,tipVector,.67f);
            if(sight.sqrMagnitude<.002f)sight=Vector3.forward;
            var rayRotation=Quaternion.LookRotation(sight,Mathf.Abs(sight.y)<.96f?Vector3.up:Vector3.right);
            var rayPosition=Vector3.Lerp(knuckle,indexTip,.45f);
            if(meta!=null && meta.isTracked.isPressed)
            {
                var flags=(MetaAimFlags)meta.aimFlags.ReadValue();
                if((flags & MetaAimFlags.Valid)!=0)
                {
                    rayPosition=meta.devicePosition.ReadValue();
                    rayRotation=meta.deviceRotation.ReadValue();
                }
            }
            aim.SetLocalPositionAndRotation(rayPosition+cameraOffset,rayRotation);
            grip.SetLocalPositionAndRotation(Vector3.Lerp(palm.position,(thumb+indexTip)*.5f,.72f)+cameraOffset,rayRotation);
            index=Pinch(hand,thumb,XRHandJointID.IndexTip,index);
            middle=Pinch(hand,thumb,XRHandJointID.MiddleTip,middle);
            ring=Pinch(hand,thumb,XRHandJointID.RingTip,ring);
            return true;
        }

        void UpdateXRHands(XR.InputDevice right, XR.InputDevice left)
        {
            rightIsOptical=handSubsystem!=null&&OpticalPose(handSubsystem.rightHand,MetaAimHand.right,rightAnchor,rightAim,
                rightGlove, ref rightIndex,ref rightMiddle,ref rightRing);
            leftIsOptical=handSubsystem!=null&&OpticalPose(handSubsystem.leftHand,MetaAimHand.left,leftAnchor,leftAim,
                leftGlove, ref leftIndex,ref leftMiddle,ref leftRing);
            if(!rightIsOptical)rightIndex=rightMiddle=rightRing=false;
            if(!leftIsOptical)leftIndex=leftMiddle=leftRing=false;
            rightTracked=rightIsOptical||ControllerPose(right,rightAnchor,rightAim,rightGlove);
            leftTracked=leftIsOptical||ControllerPose(left,leftAnchor,leftAim,leftGlove);
            rightGlove.SetTrackingVisibility(rightTracked,eyes.position);
            leftGlove.SetTrackingVisibility(leftTracked,eyes.position);
        }

        Vector3 walkingVelocity;
        bool roomHeadKnown;
        Vector2 previousRoomHead;

        void MovePlayer(Vector2 move,float speed)=>StepWalking(move,speed,Mathf.Min(Time.deltaTime,.055f));

        void StepWalking(Vector2 move,float speed,float dt)
        {
            if(!hardwareXR){
                EaseVirtualCrouch(dt);
                eyeOffset.localPosition=Vector3.up*virtualCrouchOffset;
            }
            bool wantsJump=jumpQueued;jumpQueued=false;
            var local=HeadInRig;
            float height=Mathf.Clamp(local.y-.07f,Mathf.Max(.65f,walker.radius*2f+.03f),1.97f);
            if(Mathf.Abs(walker.height-height)>.003f)walker.height=height;
            var roomHead=new Vector2(local.x,local.z);
            // Physical headset motion remains under the player's control. When their
            // tracked body overlaps a solid, do not ask CharacterController.Move to
            // depenetrate the rig: that moves the tracked view unexpectedly.
            Vector3 center=new Vector3(local.x,height*.5f+.023f,local.z);
            if((walker.center-center).sqrMagnitude>.0000001f)walker.center=center;
            previousRoomHead=roomHead;
            roomHeadKnown=true;
            if(hardwareXR && TrackedBodyObstructed(height,center)){
                walkingVelocity=Vector3.zero;verticalVelocity=0;return;
            }
            var heading=Facing(eyes.rotation);
            var side=Vector3.Cross(Vector3.up,heading);
            bool onGround=walker.isGrounded;
            verticalVelocity=onGround && verticalVelocity<=0?-.60f:Mathf.Max(-8f,verticalVelocity-12f*dt);
            if(wantsJump && onGround && !virtualCrouched &&
               (!hardwareXR || local.y>=calibratedHeight-(seated?.11f:.24f)))verticalVelocity=WorkshopJumpSpeed;
            var step=onGround && verticalVelocity<=0 && !virtualCrouched?.22f:0f;
            if(Mathf.Abs(walker.stepOffset-step)>.001f)walker.stepOffset=step;
            var target=Vector3.ClampMagnitude(heading*move.y+side*move.x,1f)*speed;
            // Ease speed changes without moving or rotating the tracked headset pose.
            bool braking=Vector3.Dot(walkingVelocity,target-walkingVelocity)<0;
            float rate=braking?8.4f:4.2f;
            walkingVelocity=Vector3.MoveTowards(walkingVelocity,target,dt*rate);
            var hit=walker.Move((walkingVelocity+Vector3.up*verticalVelocity)*dt);
            if(verticalVelocity<=0 && (hit&CollisionFlags.Below)!=0)verticalVelocity=-.6f;
            if(verticalVelocity>0 && (hit&CollisionFlags.Above)!=0)verticalVelocity=0;
            if(walker.transform.position.y<-2.3f)TeleportTo(stand+Vector3.up*.08f);
        }

        bool TrackedBodyObstructed(float height,Vector3 center)
        {
            float radius=Mathf.Max(.05f,walker.radius-.015f);
            Vector3 baseCenter=walker.transform.TransformPoint(center-new Vector3(0,height*.5f,0));
            Vector3 bottom=baseCenter+Vector3.up*(radius+.08f);
            Vector3 top=baseCenter+Vector3.up*Mathf.Max(radius+.08f,height-radius);
            int n=Physics.OverlapCapsuleNonAlloc(bottom,top,radius,bodyOverlaps,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++){
                var c=bodyOverlaps[i];
                if(!c || c==walker || c.transform.IsChildOf(walker.transform))continue;
                return true;
            }
            // A full buffer is treated as obstructed, never as a clear path.
            return n>=bodyOverlaps.Length;
        }

        void HandleSnap(Vector2 stick)=>StepTurn(stick,Mathf.Min(Time.deltaTime,.055f));

        void StepTurn(Vector2 stick,float dt)
        {
            float angle;
            if(menuSmoothTurn)
            {
                if(Mathf.Abs(stick.x)<.12f || Mathf.Abs(stick.y)>.58f)return;
                angle=48f*Mathf.Sign(stick.x)*Mathf.InverseLerp(.12f,1f,Mathf.Abs(stick.x))*dt;
            }
            else
            {
                if(Mathf.Abs(stick.x)<.28f)snapReady=true;
                if(!snapReady||Mathf.Abs(stick.x)<.73f||Mathf.Abs(stick.y)>.52f)return;
                snapReady=false;
                angle=Mathf.Sign(stick.x)*Mathf.Clamp(menuSnapAngle,15f,45f);
            }
            walker.transform.RotateAround(eyes.position,Vector3.up,angle);
            walkingVelocity=Quaternion.AngleAxis(angle,Vector3.up)*walkingVelocity;
        }

        bool HandleTeleport(bool heldGesture, Transform aim, bool pointerTracked)
        {
            if(!menuTeleportEnabled || !pointerTracked)
            {
                teleportAiming=canLand=false;teleportArc.enabled=false;landingMark.SetActive(false);
                return false;
            }
            if(!heldGesture)
            {
                bool finished=teleportAiming;
                if(teleportAiming&&canLand)TeleportTo(landingPoint);
                teleportAiming=canLand=false;teleportArc.enabled=false;landingMark.SetActive(false);
                return finished;
            }
            teleportAiming=true;
            canLand=false;
            Vector3 start=aim.position, prev=start, point=start;
            Vector3 velocity=aim.forward*6.3f;
            float t=0;
            jumpArc[0]=start;
            int written=1;
            for(int i=1;i<jumpArc.Length;i++)
            {
                t+=.0625f;
                point=start+velocity*t+Vector3.down*(4.90f*t*t);
                var d=point-prev;
                int n=Physics.RaycastNonAlloc(prev,d.normalized,landingHits,d.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                RaycastHit? first=null;
                float best=d.magnitude+.001f;
                for(int j=0;j<n;j++)
                {
                    var h=landingHits[j];
                    if(h.distance>=best||h.collider==walker||
                        h.collider.GetComponentInParent<SiteObject>()||h.collider.GetComponentInParent<SiteAction>())continue;
                    best=h.distance;first=h;
                }
                if(first.HasValue)
                {
                    var h=first.Value;
                    jumpArc[written++]=h.point;
                    landingPoint=h.point;
                    canLand=h.normal.y>.80f &&
                        (h.collider is TerrainCollider||h.collider.name.IndexOf("slab",System.StringComparison.OrdinalIgnoreCase)>=0)
                        && LandingClear(landingPoint);
                    break;
                }
                jumpArc[written++]=point; prev=point;
            }
            teleportArc.positionCount=written;
            for(int i=0;i<written;i++)teleportArc.SetPosition(i,jumpArc[i]);
            teleportArc.startColor=teleportArc.endColor=canLand?new Color(.35f,1f,.62f):new Color(1f,.37f,.29f);
            teleportArc.enabled=true;
            landingMark.SetActive(canLand);
            if(canLand)landingMark.transform.position=landingPoint+Vector3.up*.013f;
            return true;
        }

        bool LandingClear(Vector3 p)
        {
            int n=Physics.OverlapCapsuleNonAlloc(p+Vector3.up*.26f,p+Vector3.up*1.43f,.22f,landingOverlaps,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
                if(landingOverlaps[i]!=walker) return false;
            return true;
        }

        void TeleportTo(Vector3 destination)
        {
            var offset=walker.transform.TransformVector(new Vector3(eyes.localPosition.x,0,eyes.localPosition.z));
            walker.enabled=false;
            walker.transform.position=destination-offset+Vector3.up*.045f;
            walker.enabled=true;
            verticalVelocity=0; walkingVelocity=Vector3.zero; roomHeadKnown=false;ResetMovementActions();
        }

        bool TryMixerGrip(bool left,Transform anchor,RaycastHit? target)
        {
            var aimed=target?.collider.GetComponentInParent<MixerControl>();
            bool hitHandle=aimed && aimed.ActionKey=="roll";
            if(!hitHandle && hardwareXR)
            {
                int count=Physics.OverlapSphereNonAlloc(anchor.position,.12f,nearGrabColliders,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Collide);
                for(int i=0;i<count;i++)
                {
                    var control=nearGrabColliders[i].GetComponentInParent<MixerControl>();
                    if(control && control.ActionKey=="roll"){hitHandle=true;break;}
                }
            }
            if(!hitHandle)return false;
            // Consume the pinch even when permission is denied. It must not also toggle the control.
            BeginMixerGrip(left);
            return true;
        }

        void TryNearGrab(Transform anchor,RaycastHit? target,ref SiteObject slot)
        {
            if(hardwareXR)
            {
                if(TryGrabSeatedFastener(anchor,ref slot))return;
                int count=Physics.OverlapSphereNonAlloc(anchor.position,.14f,nearGrabColliders,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                float closest=float.PositiveInfinity;
                SiteObject result=null;
                for(int i=0;i<count;i++)
                {
                    var c=nearGrabColliders[i];
                    var o=c.GetComponentInParent<SiteObject>();
                    if(!CanGrab(o))continue;
                    bool useGrip=o.IsTool && o.HasGripLocal;
                    Vector3 contact=useGrip?o.transform.TransformPoint(o.GripLocal):c.ClosestPoint(anchor.position);
                    float d=(contact-anchor.position).sqrMagnitude;
                    if(useGrip && d>.15f*.15f)continue;
                    if(d<closest){result=o;closest=d;}
                }
                // XR grip is a physical hand grab; a distant pointer must not pull a tool through the room.
                if(result)Take(result,ref slot);
                return;
            }
            TryGrab(target,ref slot);
        }
    }
}
