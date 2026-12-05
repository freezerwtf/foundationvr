using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int RemoteCarryMemberLimit=32;
        float peerMetalPoweredUntil;
        static bool IsGuestMetalTool(SiteObject item)=>item && item.IsTool && item.PaletteManaged &&
            (item.Tool==ToolKind.AngleGrinder || item.Tool==ToolKind.Welder);
        bool CanPresentGuestMetalTool(SiteObject item)=>CrewGuest && authenticated && crewEditor &&
            IsGuestMetalTool(item) && item.Id==guestRackItem && !(relay!=null && relayAwaitingSite);
        SiteObject ActivePeerMetalTool(ToolKind tool)=>Hosting && authenticated && crewEditor &&
            hasPose && CrewTime<=peerMetalPoweredUntil && CrewTime-peerRackPoseTime<=.45f &&
            IsGuestMetalTool(peerRackItem) && peerRackItem.Tool==tool ? peerRackItem:null;
        SiteObject peerRackItem;
        string peerRackRequest="",pendingRackGrant="",pendingRackRevoke="",guestRackRequest="",guestRackItem="";
        bool peerRackUsingLeft,guestRackLeft,peerRackLeftTracked,peerRackRightTracked,peerRackExisting;
        Vector3 peerRackLeft,peerRackRight;
        float peerRackPoseTime,peerRackDeadline,peerRackMoveTime,nextGuestRackSend,guestRackExpires;
        readonly HashSet<string> seenRackRequests=new();
        readonly RaycastHit[] rackSweepHits=new RaycastHit[32];
        readonly Collider[] rackDestinationHits=new Collider[32];
        readonly Collider[] guestCarryHits=new Collider[32];

        SiteObject FindSharedCarryItem(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length>100) return null;
            if (CrewGuest && replica.TryGetValue(id,out var replicaItem)) return replicaItem;
            if (id.StartsWith("palette-tool:",StringComparison.Ordinal))
                return tools.FirstOrDefault(t=>t && t.PaletteManaged && t.Id==id && t.gameObject.activeInHierarchy);
            return !CrewGuest ? pieces.Find(p=>p && p.Id==id) : null;
        }

        bool EligibleSharedCarry(SiteObject item)
        {
            return item && item.gameObject.activeInHierarchy && item.Body && item!=held && item!=leftHeld &&
                item!=peerSaw && item!=peerRackItem && (UsesContactCarry(item) || IsGuestMetalTool(item)) &&
                item.Body.constraints==RigidbodyConstraints.None && !IsAssemblyFollower(item) && !assemblies.ContainsKey(item) &&
                CanTakeFromSoil(item) && !HasWorkshopHinge(item) &&
                !IsProvisionallyBracketParked(item) && (!item.IsTool || item.PaletteManaged) &&
                (EarthworkJointFree(item) || TryCollectAssembly(item,out _,CrewGuest,RemoteCarryMemberLimit));
        }

        SiteObject GuestCarryNearest(Vector3 hand)
        {
            if (!CrewGuest || !authenticated || !crewEditor || (relay!=null && relayAwaitingSite) ||
                !string.IsNullOrEmpty(guestRackRequest)) return null;
            SiteObject closest=null;
            float radius=.16f;
            int count=Physics.OverlapSphereNonAlloc(hand,radius,guestCarryHits,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var shape=guestCarryHits[i];
                if(!shape)continue;
                var item=shape.GetComponentInParent<SiteObject>();
                if (!EligibleSharedCarry(item) || !TryFindCarryContact(item,hand,radius,out var point)) continue;
                closest=item;
                radius=(hand-point).magnitude;
            }
            return closest;
        }

        bool GuestCarryNear(Transform hand)=>hardwareXR && hand && GuestCarryNearest(hand.position);

        bool TryGuestWorkshopGrab(Transform hand, bool left)
        {
            if (!hardwareXR || !hand || (left?leftHeld:held) || (left==guestSawLeft && !string.IsNullOrEmpty(guestSawRequest))) return false;
            var item=GuestCarryNearest(hand.position);
            if (!item) return false;
            string request=Guid.NewGuid().ToString("N");
            if (!Send(new Packet{kind="edit",tool="rackGrab",version=4,token=item.Id,code=request,left=left,
                point=hand.position,epoch=crewEpoch,revision=replicaRevision})) return false;
            guestRackRequest=request;guestRackItem="";guestRackLeft=left;guestRackExpires=CrewTime+4f;
            return true;
        }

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
                if (p.version==4)
                {
                    var item=FindSharedCarryItem(p.token);
                    bool seenHand=p.left?peerRackLeftTracked:peerRackRightTracked;
                    var sample=p.left?peerRackLeft:peerRackRight;
                    // Only nearby stock or a validated rigid assembly can be leased; the host keeps world authority.
                    if (seenRackRequests.Count>=400 || (peerSaw && peerSawLeft==p.left) || !EligibleSharedCarry(item) ||
                        peerRackItem || !seenHand || !FinitePoint(p.point) || (p.point-sample).sqrMagnitude>.35f*.35f ||
                        (p.point-peerHead).sqrMagnitude>1.5f*1.5f || !TryFindCarryContact(item,p.point,.19f,out _))
                    { CrewRejected++;return; }
                    seenRackRequests.Add(p.code);peerRackRequest=p.code;peerRackUsingLeft=p.left;
                    if(!EarthworkJointFree(item))BeginAssemblyCarry(item);
                    peerRackItem=item;peerRackExisting=true;
                    if(!item.Body.isKinematic){item.Body.linearVelocity=Vector3.zero;item.Body.angularVelocity=Vector3.zero;}
                    item.Body.isKinematic=true;
                    peerRackDeadline=CrewTime+2f;peerRackMoveTime=CrewTime;pendingRackGrant=p.code;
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
                peerRackItem=Spawn(source.Stock,source.Size,origin,Quaternion.Euler(0,90,0));peerRackExisting=false;
                peerRackItem.Body.isKinematic=true;peerRackDeadline=CrewTime+2f;peerRackMoveTime=CrewTime;
                pendingRackGrant=p.code;
#if FOUNDATION_CREW_TEST
                Debug.Log("[Foundation] Rack host created item and queued grant.");
#endif
                return;
            }
            if(!peerRackItem || p.code!=peerRackRequest)return;
            if(p.tool=="rackDrop"){DropPeerRack();return;}
            if(p.tool!="rackCarry" || !FinitePoint(p.point) || !FinitePoint(p.rh) || !Unit(p.rotation)){CrewRejected++;return;}
            bool contactCarry=p.version==4 && (peerRackExisting || UsesContactCarry(peerRackItem));
            if(p.left!=peerRackUsingLeft && (!contactCarry || (peerSaw && peerSawLeft==p.left))){CrewRejected++;return;}
            var lastHand=p.left?peerRackLeft:peerRackRight;
            if((p.left?!peerRackLeftTracked:!peerRackRightTracked) || (p.rh-lastHand).sqrMagnitude>.4f*.4f ||
                (p.rh-peerHead).sqrMagnitude>1.5f*1.5f){CrewRejected++;return;}
            if(contactCarry)
            {
                // Transform the proposed hand contact into the host's current body pose.
                // This supports end-grabs on long planks but still requires touching the object.
                var current=peerRackItem.transform;
                var probe=current.position+current.rotation*(Quaternion.Inverse(p.rotation)*(p.rh-p.point));
                if(!TryFindSupportContact(peerRackItem,probe,out _,.27f)){CrewRejected++;return;}
            }
            else if((p.point-p.rh).sqrMagnitude>.23f*.23f){CrewRejected++;return;}
            var delta=p.point-peerRackItem.transform.position;
            float distance=delta.magnitude,elapsed=Mathf.Clamp(CrewTime-peerRackMoveTime,.02f,.5f);
            if(!InSite(p.point) || distance>.18f+3f*elapsed || Quaternion.Angle(peerRackItem.Body.rotation,p.rotation)>45f+270f*elapsed){CrewRejected++;return;}
            if(!CheckRackBodyPose(peerRackItem,p.point,p.rotation)){CrewRejected++;return;}
            if(assemblies.TryGetValue(peerRackItem,out var members))
            {
                var scale=peerRackItem.transform.lossyScale;
                foreach(var part in members)
                {
                    if(!part.item || !CheckRackBodyPose(part.item,p.point+p.rotation*Vector3.Scale(part.offset,scale),p.rotation*part.rot))
                    { CrewRejected++;return; }
                }
            }
            peerRackItem.transform.SetPositionAndRotation(p.point,p.rotation);
            UpdateAssemblyCarry(peerRackItem);
            peerRackUsingLeft=p.left;
            // Accepted poses only. Expire quickly so a lost release packet cannot leave a live tool.
            peerMetalPoweredUntil=p.right && IsGuestMetalTool(peerRackItem)?CrewTime+.24f:0f;
            peerRackMoveTime=CrewTime;peerRackDeadline=CrewTime+2f;crewRevision++;
        }
        bool RackCollisionIgnored(Collider shape)
        {
            if (!shape || shape==walker || shape.GetComponent<RackPickup>())return true;
            var owner=shape.GetComponentInParent<SiteObject>();
            if(owner==peerRackItem)return true;
            if(!owner || !assemblies.TryGetValue(peerRackItem,out var group))return false;
            return group.Any(part=>part.item==owner);
        }

        bool CheckRackBodyPose(SiteObject item,Vector3 point,Quaternion rotation)
        {
            // Validate every member, including intermediate angular travel. Ignore only our
            // own assembly; other carried builds and the ground still obstruct the move.
            if(!InSite(point))return false;
            var extents=item.Extents*.45f;
            var current=item.transform.position;
            var currentRotation=item.transform.rotation;
            var delta=point-current;
            bool blocked(Vector3 centre,Quaternion rot)
            {
                int count=Physics.OverlapBoxNonAlloc(centre,extents,rackDestinationHits,rot,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if(count>=rackDestinationHits.Length)return true;
                for (int i=0;i<count;i++)if(!RackCollisionIgnored(rackDestinationHits[i]))return true;
                return false;
            }
            if(blocked(point,rotation))return false;
            if(Quaternion.Angle(currentRotation,rotation)>6f &&
                blocked((point+current)*.5f,Quaternion.Slerp(currentRotation,rotation,.5f)))return false;
            float distance=delta.magnitude;
            if(distance<.001f)return true;
            int sweeps=Physics.BoxCastNonAlloc(current,extents,delta/distance,rackSweepHits,currentRotation,distance,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(sweeps>=rackSweepHits.Length)return false;
            for(int i=0;i<sweeps;i++)if(!RackCollisionIgnored(rackSweepHits[i].collider))return false;
            return true;
        }
        void DropPeerRack()
        {
            if(peerRackItem){
                if(authenticated)pendingRackRevoke=peerRackRequest;
                EndAssemblyCarry(peerRackItem);
                peerRackItem.Body.isKinematic=false;peerRackItem.Body.detectCollisions=true;
                CorrectReleasedItemBelowFloor(peerRackItem,true);crewRevision++;
            }
            peerRackItem=null;peerRackRequest="";pendingRackGrant="";peerRackDeadline=0;peerRackExisting=false;peerMetalPoweredUntil=0;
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
            var item=FindSharedCarryItem(guestRackItem);
            if(!item) return;
            if(!(guestRackLeft?leftGrip:rightGrip)){EndGuestRack(guestRackLeft);return;}
            var hand=guestRackLeft?leftAnchor:rightAnchor;
            Vector3? point=null;
            if(hardwareXR && UsesContactCarry(item) && TryFindCarryContact(item,hand.position,.40f,out var contact))point=contact;
            if(guestRackLeft){if(!leftHeld)Take(item,ref leftHeld,point);}else if(!held)Take(item,ref held,point);
        }
        void UpdateGuestRack(bool metalLeft=false,bool metalRight=false)
        {
            if(!CrewGuest || string.IsNullOrEmpty(guestRackRequest))return;
            AttachGuestRack();
            if(string.IsNullOrEmpty(guestRackItem) && CrewTime>guestRackExpires){EndGuestRack(guestRackLeft);Tell("Rack pickup timed out. Try again.");return;}
            var item=guestRackLeft?leftHeld:held;var hand=guestRackLeft?leftAnchor:rightAnchor;
            if(!item || item.Id!=guestRackItem || CrewTime<nextGuestRackSend)return;
            if(!authenticated || !crewEditor || (relay!=null && relayAwaitingSite)){
                Send(new Packet{kind="edit",tool="rackDrop",code=guestRackRequest,epoch=crewEpoch});CancelGuestRack();return;
            }
            if(Send(new Packet{kind="edit",tool="rackCarry",version=hardwareXR&&UsesContactCarry(item)?4:0,code=guestRackRequest,left=guestRackLeft,
                right=IsGuestMetalTool(item) && (guestRackLeft?metalLeft:metalRight),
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
