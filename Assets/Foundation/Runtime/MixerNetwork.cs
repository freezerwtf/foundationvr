using System;
using System.IO;
using UnityEngine;

namespace Freezer.Foundation
{
    [Serializable]
    public sealed class MixerPoseData
    {
        public Vector3 Ground;
        public float Heading;
    }

    public sealed partial class FoundationWorld
    {
        MixerPoseData sentMixer;
        float nextMixerSend, lastMixerCommand, peerMixerLease;
        bool mixerCorrection,mixerPosePending;

        MixerPoseData CaptureMixerPose()=>new MixerPoseData{Ground=MixerPosition,Heading=MixerHeading};

        static void ValidateMixerPose(MixerPoseData pose)
        {
            if(pose==null)return; // Earlier workshop versions have no machine.
            if(!InSite(pose.Ground) || pose.Ground.y>3 || !float.IsFinite(pose.Heading) || Mathf.Abs(pose.Heading)>360)
                throw new InvalidDataException("Invalid mixer pose.");
        }

        bool MixerTransportAllowed=>CrewGuest ? authenticated && crewEditor && (relay==null || (relayHostOnline && !relayAwaitingSite)) : CrewTime>=peerMixerLease;

        void RequestMixerAction(string key,Vector3 point)
        {
            if(!CrewGuest){MixerAction(key,point);return;}
            if(!authenticated||!crewEditor){Tell("Viewer access. Ask the host for editing access.");return;}
            if(!Send(new Packet{kind="mixer",tool=key,point=point,epoch=crewEpoch,revision=replicaRevision}))
                Tell("Crew connection busy. Try that control again.");
        }

        bool RequestMixerTransport(Vector3 ground,float heading)
        {
            if(!MixerTransportAllowed||!InSite(ground)||!float.IsFinite(heading))return false;
            if(!TryMoveMixer(ground,heading))return false;
            if(CrewGuest){mixerPosePending=true;FlushMixerMotion();}
            return true;
        }

        void FlushMixerMotion()
        {
            if(!mixerPosePending || !CrewGuest || !crewEditor || !authenticated || CrewTime<nextMixerSend)return;
            if(!Send(new Packet{kind="roll",point=MixerPosition,heading=MixerHeading,epoch=crewEpoch,revision=replicaRevision}))return;
            nextMixerSend=CrewTime+.125f;
            mixerPosePending=false;
        }

        void SyncMixerPose(MixerPoseData pose,bool force=false)
        {
            ValidateMixerPose(pose);
            if(force){mixerPosePending=false;StopMixerTransport();}
            if(!MixerHandleInUse || force || (pose.Ground-MixerPosition).sqrMagnitude>.18f ||
                Mathf.Abs(Mathf.DeltaAngle(pose.Heading,MixerHeading))>24)
                SetMixerPose(pose.Ground,pose.Heading);
        }

        void ReceiveMixerCommand(Packet command)
        {
            bool rolling=command.kind=="roll";
            if(!crewEditor || !hasPose || command.epoch!=crewEpoch || command.revision!=crewRevision){
                RejectMixer(rolling,"Control declined. Check your role and the current site.");return;
            }
            string key=rolling?"roll":command.tool;
            if(key!="roll" && key!="cement" && key!="aggregate" && key!="water" && key!="mix" && key!="pour" && key!="washout"){
                RejectMixer(false,"Unknown mixer control.");return;
            }
            if(!rolling && (key=="roll" || CrewTime<nextEdit)){RejectMixer(false,"Wait a moment before using the next control.");return;}
            var control=MixerControlFor(key);
            if(!control){RejectMixer(rolling,"Mixer control unavailable.");return;}
            Vector3 contact=rolling ? control.position : command.point;
            if(!FinitePoint(contact) || !rolling && (control.GetComponent<Collider>().ClosestPoint(contact)-contact).sqrMagnitude>.0036f){
                RejectMixer(rolling,"Aim at the physical mixer control.");return;
            }
            var delta=contact-peerHead;
            var hit=AimCrewSurface(peerHead,delta);
            var marker=hit.HasValue ? hit.Value.collider.GetComponentInParent<MixerControl>() : null;
#if FOUNDATION_CREW_TEST
            Debug.Log($"[Foundation] Mixer ingress {key} head={peerHead} contact={contact} first={(hit.HasValue?hit.Value.collider.name:"none")} role={crewEditor}");
#endif
            if(delta.sqrMagnitude>5.76f || (!rolling || CrewTime>=peerMixerLease) && (!marker || marker.ActionKey!=key)){
                RejectMixer(rolling,"Stand beside the mixer and face the control.");return;
            }
            if(rolling){
                float elapsed=Mathf.Clamp(CrewTime-lastMixerCommand,.025f,.26f);
                float distance=1.4f*elapsed+.035f;
                if(CrewTime-lastMixerCommand<.08f || MixerHandleInUse || !InSite(command.point) || !float.IsFinite(command.heading) || Mathf.Abs(command.heading)>360 ||
                    (command.point-MixerPosition).sqrMagnitude>distance*distance ||
                    Mathf.Abs(Mathf.DeltaAngle(command.heading,MixerHeading))>82*elapsed+2 ||
                    !TryMoveMixer(command.point,command.heading)){
                    RejectMixer(true,"Mixer stopped. Check the wheels and clear the path.");return;
                }
                lastMixerCommand=CrewTime;peerMixerLease=CrewTime+.46f;
            }else{
                nextEdit=CrewTime+.23f;
                MixerAction(key,control.position);
                pendingReply=string.IsNullOrEmpty(MixerFeedback)?"Mixer updated.":MixerFeedback;
            }
        }

        void RejectMixer(bool rolling,string message)
        {
#if FOUNDATION_CREW_TEST
            Debug.Log("[Foundation] Mixer command rejected: "+message);
#endif
            CrewRejected++;
            if(rolling)mixerCorrection=true;
            pendingReply=message;
        }
    }
}
