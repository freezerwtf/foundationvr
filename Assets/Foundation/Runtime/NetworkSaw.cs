using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        SiteObject peerSaw,guestSaw;
        string peerSawRequest="",pendingSawGrant="",pendingSawRevoke="",guestSawRequest="";
        bool peerSawLeft,guestSawLeft;
        int peerSawSequence,guestSawSequence;
        float peerSawDeadline,peerSawMoveTime,nextGuestSawSend,guestSawExpires;
        readonly HashSet<string> seenSawRequests=new();

        SiteObject SawNearest(Vector3 hand,bool checkOwnership)
        {
            SiteObject nearest=null;float limit=.18f*.18f;
            foreach(var saw in tools){
                if(!saw || !saw.gameObject.activeInHierarchy || saw.Tool!=ToolKind.HandSaw || (checkOwnership && (saw==held || saw==leftHeld)))continue;
                var c=saw.GetComponent<Collider>();if(!c)continue;
                float distance=(c.ClosestPoint(hand)-hand).sqrMagnitude;
                if(distance<=limit){nearest=saw;limit=distance;}
            }
            return nearest;
        }
        bool GuestSawNear(Transform hand)
        {
            if(!CrewGuest || !authenticated || !crewEditor || !hand)return false;
            return SawNearest(hand.position,false)!=null;
        }

        bool TryGuestSawGrab(Transform hand,RaycastHit? hit,bool left)
        {
            if(!CrewGuest || !authenticated || !crewEditor || (relay!=null && relayAwaitingSite) ||
               !string.IsNullOrEmpty(guestSawRequest) || (left?leftHeld:held))return false;
            var saw=SawNearest(hand.position,false);
            var collider=saw?saw.GetComponent<Collider>():null;
            if(!collider || (collider.ClosestPoint(hand.position)-hand.position).sqrMagnitude>.18f*.18f)return false;
            if(!hardwareXR && (!hit.HasValue || hit.Value.collider.GetComponentInParent<SiteObject>()!=saw))return false;
            string request=Guid.NewGuid().ToString("N");
            if(!Send(new Packet{kind="edit",tool="sawGrab",code=request,left=left,point=hand.position,epoch=crewEpoch,revision=replicaRevision}))return false;
            guestSawRequest=request;guestSawLeft=left;guestSawSequence=0;guestSawExpires=CrewTime+4f;return true;
        }

        void ReceiveSawCommand(Packet p)
        {
            if(!Hosting || !authenticated || !crewEditor || p.epoch!=crewEpoch || !hasPose ||
               CrewTime-peerRackPoseTime>1f || !Guid.TryParseExact(p.code,"N",out _)){CrewRejected++;return;}
            if(p.tool=="sawGrab"){
                if(seenSawRequests.Contains(p.code)){if(peerSaw && peerSawRequest==p.code)pendingSawGrant=p.code;return;}
                var saw=SawNearest(p.point,true);var collider=saw?saw.GetComponent<Collider>():null;
                bool tracked=p.left?peerRackLeftTracked:peerRackRightTracked;
                Vector3 hand=p.left?peerRackLeft:peerRackRight;
                if(seenSawRequests.Count>=128 || peerSaw || (peerRackItem && peerRackUsingLeft==p.left) || !saw || !collider || saw==held || saw==leftHeld ||
                   p.revision!=crewRevision || !tracked || !FinitePoint(p.point) ||
                   (p.point-hand).sqrMagnitude>.35f*.35f || (p.point-peerHead).sqrMagnitude>1.5f*1.5f ||
                   (collider.ClosestPoint(p.point)-p.point).sqrMagnitude>.18f*.18f){CrewRejected++;return;}
                seenSawRequests.Add(p.code);peerSaw=saw;peerSawRequest=p.code;peerSawLeft=p.left;
                peerSaw.Body.isKinematic=true;peerSaw.Body.detectCollisions=false;peerSawProgress.Reset();
                peerSawSequence=0;peerSawMoveTime=CrewTime;peerSawDeadline=CrewTime+2f;pendingSawGrant=p.code;return;
            }
            if(!peerSaw || p.code!=peerSawRequest)return;
            if(p.tool=="sawDrop"){DropPeerSaw();return;}
            if(p.tool!="sawPose" || p.badge<=peerSawSequence || p.badge-peerSawSequence>20 || p.left!=peerSawLeft || !FinitePoint(p.point) || !FinitePoint(p.rh) || !Unit(p.rotation)){CrewRejected++;return;}
            var handPosition=peerSawLeft?peerRackLeft:peerRackRight;
            if((peerSawLeft?!peerRackLeftTracked:!peerRackRightTracked) || (p.rh-handPosition).sqrMagnitude>.4f*.4f ||
               (p.rh-peerHead).sqrMagnitude>1.5f*1.5f || (p.point-p.rh).sqrMagnitude>.28f*.28f){CrewRejected++;peerSawProgress.Reset();return;}
            if(CrewTime-peerSawMoveTime>.35f)peerSawProgress.Reset();
            float elapsed=Mathf.Clamp(CrewTime-peerSawMoveTime,.02f,.5f);
            if(!InSite(p.point) || (p.point-peerSaw.transform.position).magnitude>.18f+3f*elapsed ||
               Quaternion.Angle(peerSaw.transform.rotation,p.rotation)>45f+270f*elapsed){CrewRejected++;peerSawProgress.Reset();return;}
            // The host supplies the blade geometry, contact test and stroke accumulator.
            // Packets contain only pose samples, never a target or completed-cut claim.
            peerSaw.transform.SetPositionAndRotation(p.point,p.rotation);
            peerSawSequence=p.badge;peerSawMoveTime=CrewTime;peerSawDeadline=CrewTime+2f;
            UpdatePhysicalSaw(peerSaw,peerSawProgress);
        }
        void DropPeerSaw()
        {
            if(peerSaw){if(authenticated)pendingSawRevoke=peerSawRequest;peerSaw.Body.detectCollisions=true;peerSaw.Body.isKinematic=false;}
            peerSaw=null;peerSawRequest="";pendingSawGrant="";peerSawDeadline=0;peerSawProgress.Reset();
        }
        void TickPeerSaw(){if(peerSaw && (!authenticated || !crewEditor || CrewTime>peerSawDeadline))DropPeerSaw();}
        void GrantGuestSaw(Packet p)
        {
            if(p.code!=guestSawRequest || p.left!=guestSawLeft || !(guestSawLeft?leftGrip:rightGrip) || !authenticated || !crewEditor)return;
            var saw=string.IsNullOrEmpty(p.token)?SawNearest((guestSawLeft?leftAnchor:rightAnchor).position,false):tools.FirstOrDefault(t=>t && t.gameObject.activeInHierarchy && t.Tool==ToolKind.HandSaw && t.Id==p.token);
            if(!saw || (guestSawLeft?leftHeld:held))return;
            guestSaw=saw;if(guestSawLeft)Take(saw,ref leftHeld);else Take(saw,ref held);
        }
        void UpdateGuestSaw()
        {
            if(!CrewGuest || string.IsNullOrEmpty(guestSawRequest))return;
            if(!guestSaw){if(CrewTime>guestSawExpires){EndGuestSaw(guestSawLeft);Tell("Saw pickup timed out.");}return;}
            if(!authenticated || !crewEditor || (relay!=null && relayAwaitingSite)){CancelGuestSaw();return;}
            if(CrewTime<nextGuestSawSend)return;
            var hand=guestSawLeft?leftAnchor:rightAnchor;
            if(Send(new Packet{kind="edit",tool="sawPose",code=guestSawRequest,badge=guestSawSequence+1,left=guestSawLeft,point=guestSaw.transform.position,
                rh=hand.position,rotation=guestSaw.transform.rotation,epoch=crewEpoch})){guestSawSequence++;nextGuestSawSend=CrewTime+.10f;}
        }
        void EndGuestSaw(bool left)
        {
            if(string.IsNullOrEmpty(guestSawRequest)||left!=guestSawLeft)return;
            Send(new Packet{kind="edit",tool="sawDrop",code=guestSawRequest,epoch=crewEpoch});
            guestSawRequest="";guestSaw=null;
        }
        void CancelGuestSaw()
        {
            if(guestSaw){
                if(held==guestSaw)Release(ref held);
                if(leftHeld==guestSaw)Release(ref leftHeld);
                guestSaw.Body.isKinematic=true;
            }
            guestSaw=null;guestSawRequest="";
        }
    }
}