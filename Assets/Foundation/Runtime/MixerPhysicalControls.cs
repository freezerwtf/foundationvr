using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        Transform mixerStartPaddle,mixerWashLever;
        bool mixRightArmed,mixLeftArmed,washGripped,washLeft,washFired;
        float mixPressUntil,washStartY,groundPourHold;
        bool groundPourFired;

        static bool MotorPressReady(float depth,float y,float z)=>depth>=.065f && depth<=.14f && Mathf.Abs(y)<=.046f && Mathf.Abs(z)<=.051f;
        static bool MotorPressContact(float depth,float y,float z)=>depth>=-.025f && depth<=.025f && Mathf.Abs(y)<=.046f && Mathf.Abs(z)<=.051f;
        static bool WashPullReady(float travel,float offset)=>travel>=.075f && travel<=.22f && offset<=.13f;
        static bool GroundPourAngle(float tilt)=>tilt>=64f && tilt<=80f;

        void ResetMixerContacts()
        {
            mixRightArmed=mixLeftArmed=washGripped=washFired=false;
            mixPressUntil=0;
        }

        bool StepMixerStart(Transform hand,Transform start,ref bool armed)
        {
            if(!hand){armed=false;return false;}
            var p=mixerFrame.InverseTransformPoint(hand.position)-start.localPosition;
            float depth=p.x*Mathf.Sign(start.localPosition.x);
            if(MotorPressReady(depth,p.y,p.z)){armed=true;return false;}
            if(Mathf.Abs(p.y)>.046f || Mathf.Abs(p.z)>.051f || depth<-.025f || depth>.14f){armed=false;return false;}
            if(!armed || !MotorPressContact(depth,p.y,p.z))return false;
            armed=false;
            if(Time.unscaledTime<mixPressUntil)return false;
            mixPressUntil=Time.unscaledTime+.22f;
            RequestMixerAction("mix",start.position);
            Feedback(.18f);return true;
        }
        bool TryMixerWashGrip(bool left,Transform hand)
        {
            var control=MixerControlFor("washout");
            if(!hardwareXR || !control || !hand || washGripped || holdingMixer || mixerTiltGrip)return false;
            var local=mixerFrame.InverseTransformPoint(hand.position)-control.localPosition;
            if(local.sqrMagnitude>.095f*.095f)return false;
            washGripped=true;washFired=false;washLeft=left;washStartY=local.y;
            return true;
        }
        void UpdateMixerContacts(bool cancel,bool rightFree,bool leftFree,bool rightGripDown,bool leftGripDown)
        {
            if(!hardwareXR || !mixerFrame)return;
            var start=MixerControlFor("mix");var wash=MixerControlFor("washout");
            if(!start || !wash)return;
            if(cancel || holdingMixer || mixerTiltGrip){ResetMixerContacts();}
            else{
                StepMixerStart(rightFree && !rightGripDown?rightAnchor:null,start,ref mixRightArmed);
                StepMixerStart(leftFree && !leftGripDown?leftAnchor:null,start,ref mixLeftArmed);
            }
            float washTravel=0f;
            if(washGripped){
                var hand=washLeft?leftAnchor:rightAnchor;
                bool valid=washLeft?leftFree && leftGripDown:rightFree && rightGripDown;
                if(!hand || !valid)washGripped=false;
                else{
                    var local=mixerFrame.InverseTransformPoint(hand.position)-wash.localPosition;
                    washTravel=washStartY-local.y;
                    float offset=new Vector2(local.x,local.z).magnitude;
                    if(offset>.13f || Mathf.Abs(washTravel)>.22f)washGripped=false;
                    else if(!washFired && WashPullReady(washTravel,offset)){
                        washFired=true;
                        RequestMixerAction("washout",wash.position);Feedback(.20f);
                    }
                }
            }
            if(mixerWashLever)mixerWashLever.localRotation=Quaternion.Euler(washGripped?-300f*Mathf.Clamp(washTravel,0f,.13f):0f,0f,0f);
            if(mixerStartPaddle){
                var shift=mixPressUntil>Time.unscaledTime?-.013f*Mathf.Sign(start.localPosition.x):0f;
                mixerStartPaddle.localPosition=start.localPosition+Vector3.right*shift;
            }
        }

        bool BucketUnderMixerSpout(SiteObject bucket)
        {
            if(!bucket || !bucket.IsTool || bucket.Tool!=ToolKind.ConcreteBucket || bucket.transform.up.y<=.60f)return false;
            var delta=BucketAperture(bucket)-MixerSpout;
            return delta.y<-.03f && delta.y>-.42f && delta.x*delta.x+delta.z*delta.z<.18f*.18f;
        }
        void ResetMixerGroundPour(){groundPourFired=false;groundPourHold=0;}
        void UpdateMixerGroundPour(SiteObject right,SiteObject left,float dt)
        {
            if(!hardwareXR || CrewGuest || !mixerTiltGrip || tiltAngle<36f){ResetMixerGroundPour();return;}
            if(groundPourFired || MixerRunning || readyCharges==0 || !GroundPourAngle(tiltAngle) ||
                BucketUnderMixerSpout(right) || BucketUnderMixerSpout(left)){groundPourHold=0;return;}
            groundPourHold+=Mathf.Clamp(dt,0f,.10f);
            if(groundPourHold<.35f)return;
            groundPourFired=true;
            MixerAction("pour",MixerSpout); // Normal trench/site validation owns the actual transfer.
        }
    }
}
