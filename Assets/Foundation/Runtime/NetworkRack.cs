using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        SiteObject peerRackItem;
        string peerRackRequest="",pendingRackGrant="",pendingRackRevoke="",guestRackRequest="",guestRackItem="";
        bool peerRackUsingLeft,guestRackLeft,peerRackLeftTracked,peerRackRightTracked;
        Vector3 peerRackLeft,peerRackRight;
        float peerRackPoseTime,peerRackDeadline,peerRackMoveTime,nextGuestRackSend,guestRackExpires;
        readonly HashSet<string> seenRackRequests=new();
        readonly RaycastHit[] rackSweepHits=new RaycastHit[32];
        readonly Collider[] rackDestinationHits=new Collider[32];

        void RequestGuestRack(RackPickup rack,Transform hand,bool left)
        {
            if(!authenticated || !crewEditor || (left?leftHeld:held) || (relay!=null && relayAwaitingSite) || !string.IsNullOrEmpty(guestRackRequest)){
                Tell("Rack pickup is unavailable until the host grants editing.");return;
            }
            string request=Guid.NewGuid().ToString("N");
            if(Send(new Packet{kind="edit",tool="rackGrab",code=request,badge=rack.Slot,left=left,
                point=hand.position,epoch=crewEpoch,revision=replicaRevision})){
                guestRackRequest=request;guestRackItem="";guestRackLeft=left;guestRackExpires=CrewTime+4f;
            }else Tell("Connection busy. Try the rack again.");
        }
        void ReceiveRackCommand(Packet p)
        {
            if(!Hosting || !authenticated || !crewEditor || p.epoch!=crewEpoch || !hasPose ||
                CrewTime-peerRackPoseTime>1.0f || !Guid.TryParseExact(p.code,"N",out _)){
                // A delayed command from an earlier role or session cannot revoke a newer lease.
                CrewRejected++;return;
            }
            if(p.tool=="rackGrab"){
                if(seenRackRequests.Contains(p.code)){
                    if(peerRackItem && peerRackRequest==p.code)pendingRackGrant=p.code;
                    return;
                }
                if(seenRackRequests.Count>=400 || peerRackItem || (peerSaw && peerSawLeft==p.left) || p.revision!=crewRevision || p.badge<0 || p.badge>7 || pieces.Count>=400){
#if FOUNDATION_CREW_TEST
                    Debug.Log($"[Foundation] Rack request rejected: active={!!peerRackItem} revision={p.revision}/{crewRevision} slot={p.badge} count={pieces.Count}");
#endif
                    CrewRejected++;return;}
                var source=FindObjectsByType<RackPickup>(FindObjectsSortMode.None).FirstOrDefault(x=>x.Slot==p.badge);
                var tracked=p.left?peerRackLeftTracked:peerRackRightTracked;
                var actual=p.left?peerRackLeft:peerRackRight;
                if(!source || !tracked || !FinitePoint(p.point) || (p.point-actual).sqrMagnitude>.35f*.35f ||
                    (p.point-peerHead).sqrMagnitude>1.5f*1.5f ||
                    (source.GetComponent<Collider>().ClosestPoint(p.point)-p.point).sqrMagnitude>.16f*.16f){
#if FOUNDATION_CREW_TEST
                    Debug.Log($"[Foundation] Rack hand rejected: source={!!source} tracked={tracked} hand={p.point} last={actual} head={peerHead}");
#endif
                    CrewRejected++;return;}
                seenRackRequests.Add(p.code);peerRackRequest=p.code;peerRackUsingLeft=p.left;
                var origin=source.transform.position+Vector3.left*.31f;
                peerRackItem=Spawn(source.Stock,source.Size,origin,Quaternion.Euler(0,90,0));
                peerRackItem.Body.isKinematic=true;peerRackDeadline=CrewTime+2f;peerRackMoveTime=CrewTime;
                pendingRackGrant=p.code;
#if FOUNDATION_CREW_TEST
                Debug.Log("[Foundation] Rack host created item and queued grant.");
#endif
                return;
            }
            if(!peerRackItem || p.code!=peerRackRequest)return;
            if(p.tool=="rackDrop"){DropPeerRack();return;}
            if(p.tool!="rackCarry" || p.left!=peerRackUsingLeft || !FinitePoint(p.point) || !FinitePoint(p.rh) || !Unit(p.rotation)){CrewRejected++;return;}
            var lastHand=peerRackUsingLeft?peerRackLeft:peerRackRight;
            if((peerRackUsingLeft?!peerRackLeftTracked:!peerRackRightTracked) || (p.rh-lastHand).sqrMagnitude>.4f*.4f ||
                (p.rh-peerHead).sqrMagnitude>1.5f*1.5f || (p.point-p.rh).sqrMagnitude>.23f*.23f){CrewRejected++;return;}
            var delta=p.point-peerRackItem.transform.position;
            float distance=delta.magnitude,elapsed=Mathf.Clamp(CrewTime-peerRackMoveTime,.02f,.5f);
            if(!InSite(p.point) || distance>.18f+3f*elapsed || Quaternion.Angle(peerRackItem.Body.rotation,p.rotation)>45f+270f*elapsed){CrewRejected++;return;}
            int overlaps=Physics.OverlapBoxNonAlloc(p.point,peerRackItem.Extents*.45f,rackDestinationHits,p.rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(overlaps>=rackDestinationHits.Length){CrewRejected++;return;}
            for(int i=0;i<overlaps;i++){
                var c=rackDestinationHits[i];
                if(!c || c==walker || c.transform.IsChildOf(peerRackItem.transform) || c.GetComponent<RackPickup>())continue;
                CrewRejected++;return;
            }
            if(distance>.001f){
                int n=Physics.BoxCastNonAlloc(peerRackItem.transform.position,peerRackItem.Extents*.45f,delta/distance,rackSweepHits,
                    peerRackItem.transform.rotation,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if(n>=rackSweepHits.Length){CrewRejected++;return;}
                for(int i=0;i<n;i++){
                    var c=rackSweepHits[i].collider;
                    if(!c || c==walker || c.transform.IsChildOf(peerRackItem.transform) || c.GetComponent<RackPickup>())continue;
                    CrewRejected++;return;
                }
            }
            peerRackItem.Body.position=p.point;peerRackItem.Body.rotation=p.rotation;
            peerRackMoveTime=CrewTime;peerRackDeadline=CrewTime+2f;crewRevision++;
        }
        void DropPeerRack()
        {
            if(peerRackItem){if(authenticated)pendingRackRevoke=peerRackRequest;peerRackItem.Body.isKinematic=false;peerRackItem.Body.detectCollisions=true;crewRevision++;}
            peerRackItem=null;peerRackRequest="";pendingRackGrant="";peerRackDeadline=0;
        }
        void TickPeerRack(){if(peerRackItem && (!authenticated || !crewEditor || CrewTime>peerRackDeadline))DropPeerRack();}
        void GrantGuestRack(Packet p)
        {
#if FOUNDATION_CREW_TEST
            Debug.Log($"[Foundation] Rack guest received grant: requestMatches={p.code==guestRackRequest} tokenPresent={!string.IsNullOrEmpty(p.token)} handMatches={p.left==guestRackLeft} grip={rightGrip}/{leftGrip} replicas={replica.Count}");
#endif
            if(p.code!=guestRackRequest || string.IsNullOrEmpty(p.token) || p.left!=guestRackLeft)return;
            guestRackItem=p.token;AttachGuestRack();
        }
        void AttachGuestRack()
        {
            if(string.IsNullOrEmpty(guestRackItem) || !replica.TryGetValue(guestRackItem,out var item))return;
            if(!(guestRackLeft?leftGrip:rightGrip)){EndGuestRack(guestRackLeft);return;}
            if(guestRackLeft){if(!leftHeld)Take(item,ref leftHeld);}else if(!held)Take(item,ref held);
        }
        void UpdateGuestRack()
        {
            if(!CrewGuest || string.IsNullOrEmpty(guestRackRequest))return;
            AttachGuestRack();
            if(string.IsNullOrEmpty(guestRackItem) && CrewTime>guestRackExpires){EndGuestRack(guestRackLeft);Tell("Rack pickup timed out. Try again.");return;}
            var item=guestRackLeft?leftHeld:held;var hand=guestRackLeft?leftAnchor:rightAnchor;
            if(!item || item.Id!=guestRackItem || CrewTime<nextGuestRackSend)return;
            if(!authenticated || !crewEditor || (relay!=null && relayAwaitingSite)){
                Send(new Packet{kind="edit",tool="rackDrop",code=guestRackRequest,epoch=crewEpoch});CancelGuestRack();return;
            }
            if(Send(new Packet{kind="edit",tool="rackCarry",code=guestRackRequest,left=guestRackLeft,
                point=item.transform.position,rh=hand.position,rotation=item.transform.rotation,epoch=crewEpoch}))nextGuestRackSend=CrewTime+.10f;
        }
        void EndGuestRack(bool left)
        {
            if(string.IsNullOrEmpty(guestRackRequest) || left!=guestRackLeft)return;
            Send(new Packet{kind="edit",tool="rackDrop",code=guestRackRequest,epoch=crewEpoch});
#if FOUNDATION_CREW_TEST
            Debug.Log($"[Foundation] Rack guest ended request: left={left} grip={rightGrip}/{leftGrip}");
#endif
            guestRackRequest="";guestRackItem="";
        }
        void CancelGuestRack()
        {
#if FOUNDATION_CREW_TEST
            if(!string.IsNullOrEmpty(guestRackRequest))Debug.Log($"[Foundation] Rack guest cancel: editor={crewEditor} auth={authenticated} grip={rightGrip}/{leftGrip}");
#endif
            if(!string.IsNullOrEmpty(guestRackItem)){
                if(held && held.Id==guestRackItem){var item=held;Release(ref held);item.Body.isKinematic=true;}
                if(leftHeld && leftHeld.Id==guestRackItem){var item=leftHeld;Release(ref leftHeld);item.Body.isKinematic=true;}
            }
            guestRackRequest="";guestRackItem="";
        }
    }
}
