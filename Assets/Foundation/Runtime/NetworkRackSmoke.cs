#if FOUNDATION_CREW_TEST
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        bool rackSmokeGrip;
        IEnumerator RackHostSmoke()
        {
            EnterTestWorld();OpenOnlineTest();Press("HOST ONLINE");
            yield return Await(()=>crewCode.Length==20,"rack invite");
            File.WriteAllText(Path.Combine(crewTestRoom,"invite"),crewCode);
            yield return Await(()=>authenticated && hasPose,"rack Viewer joined");
            yield return Await(()=>TestSignalled("viewer-rack-denied"),"Viewer rack denied");
            Require(pieces.Count==0 && !peerRackItem,"Viewer created stock");
            int rejectedBefore=CrewRejected;
            ReceiveRackCommand(new Packet{kind="edit",tool="rackGrab",code=Guid.NewGuid().ToString("N"),badge=2,point=peerHead,epoch=crewEpoch,revision=crewRevision});
            Require(CrewRejected>rejectedBefore && pieces.Count==0,"Host accepted Viewer rack command");
            Press("CHANGE ROLE");yield return Await(()=>crewEditor,"rack Editor grant");
            yield return Await(()=>peerRackItem && pieces.Count==1,"Editor rack item");
            string first=peerRackItem.Id;Vector3 initialRackPosition=peerRackItem.transform.position;File.WriteAllText(Path.Combine(crewTestRoom,"first-id"),first);
            yield return Await(()=>TestSignalled("first-held"),"guest holding canonical item");
            Require(pieces.Count==1 && peerRackItem && peerRackItem.Id==first,"Duplicate request created another item");
            int staleBefore=CrewRejected;
            ReceiveRackCommand(new Packet{kind="edit",tool="rackDrop",code=peerRackRequest,epoch=crewEpoch-1});
            Require(CrewRejected>staleBefore && peerRackItem && peerRackItem.Id==first,"Stale role command revoked the current lease");
            yield return Await(()=>peerRackItem && Vector3.Distance(initialRackPosition,peerRackItem.transform.position)>.02f,"host accepted physical carry motion");
            TestSignal("host-moved");
            yield return Await(()=>TestSignalled("first-release") && !peerRackItem,"Editor release");
            yield return new WaitForSecondsRealtime(.7f);
            Require(pieces.Count==1 && TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && pieces.Single().Id==first,"Released item lost on host reload");
            File.WriteAllText(Path.Combine(crewTestRoom,"saved-position"),JsonUtility.ToJson(pieces.Single().transform.position));
            TestSignal("host-saved");yield return Await(()=>TestSignalled("guest-agrees"),"guest agrees after reload");
            yield return Await(()=>peerRackItem && pieces.Count==2 && TestSignalled("second-held"),"second Editor pickup");
            Require(peerRackItem.Stock==StockKind.Steel && Mathf.Abs(peerRackItem.Extents.x-1.60f)<.001f,"Steel rack granted wrong stock");
            Press("CHANGE ROLE");yield return Await(()=>!crewEditor && !peerRackItem,"demotion drops item");
            TestSignal("host-demoted");yield return Await(()=>TestSignalled("guest-demoted"),"guest released on demotion");
            Press("CHANGE ROLE");yield return Await(()=>crewEditor,"Editor regrant");
            yield return Await(()=>peerRackItem && pieces.Count==3,"third Editor pickup");
            Require(peerRackItem.Stock==StockKind.Brick,"Brick stack granted wrong stock");
            yield return Await(()=>!authenticated && !peerRackItem,"disconnect drops item");
            Require(pieces.Count==3 && TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && pieces.Count==3,"Disconnect lost carried stock");
            TestSignal("host-disconnect-saved");
            yield return Await(()=>authenticated && TestSignalled("guest-rejoined"),"guest rejoined saved world");
            Debug.Log("[Foundation] Rack host verified Viewer denial, duplicate request, release, reload, demotion and disconnect.");
        }
        IEnumerator RackGuestSmoke()
        {
            yield return Await(()=>File.Exists(Path.Combine(crewTestRoom,"invite")),"rack invite file");
            Press("ONLINE");foreach(char c in File.ReadAllText(Path.Combine(crewTestRoom,"invite")))Press(c.ToString());Press("JOIN ONLINE");
            yield return Await(()=>authenticated && !relayAwaitingSite,"rack Viewer site");
            var source=FindObjectsByType<RackPickup>(FindObjectsSortMode.None).Single(r=>r.Slot==2);
            eyes.localPosition=Vector3.up*1.45f;yaw=90f;pitch=0;eyes.localRotation=Quaternion.Euler(0,90,0);TeleportTo(new Vector3(2.65f,.08f,source.transform.position.z));
            yield return new WaitForSecondsRealtime(.6f);
            yield return Await(()=>WireIdle,"Viewer rack probe");
            Send(new Packet{kind="edit",tool="rackGrab",code=Guid.NewGuid().ToString("N"),badge=2,point=rightAnchor.position,epoch=crewEpoch,revision=replicaRevision});
            yield return Await(()=>relayError=="Viewer access","relay Viewer rack denial");relayError="";TestSignal("viewer-rack-denied");
            yield return Await(()=>crewEditor && crewEpoch>1,"rack Editor role");yield return new WaitForSecondsRealtime(.4f);
            var simulatedHand=new GameObject("Simulated rack hand").transform;simulatedHand.position=source.transform.position+Vector3.left*.12f;
            void Pickup(){
                handCaptureInput=()=>{
                    handCaptureInput=null;
                    Send(new Packet{kind="pose",head=eyes.position,rotation=eyes.rotation,right=true,rh=simulatedHand.position});
                    rackSmokeGrip=true;bool previous=hardwareXR;hardwareXR=true;TryRackGrab(simulatedHand,null,ref held);hardwareXR=previous;
                };
            }
            Pickup();yield return null;string request=guestRackRequest;
            Require(!string.IsNullOrEmpty(request),"Editor pickup request not queued");
            Send(new Packet{kind="edit",tool="rackGrab",code=request,badge=2,point=simulatedHand.position,epoch=crewEpoch,revision=replicaRevision});
            yield return Await(()=>held && held.Id==guestRackItem && !string.IsNullOrEmpty(guestRackItem),"canonical rack grant and grab");
            yield return Await(()=>File.Exists(Path.Combine(crewTestRoom,"first-id")),"host canonical id");
            Require(held.Id==File.ReadAllText(Path.Combine(crewTestRoom,"first-id")),"Host and guest disagree on item id");TestSignal("first-held");
            yield return Await(()=>TestSignalled("host-moved"),"host confirmed carry movement");
            var first=held;EndGuestRack(false);Release(ref held);first.Body.isKinematic=true;rackSmokeGrip=false;TestSignal("first-release");
            yield return Await(()=>TestSignalled("host-saved"),"host saved signal");
            var savedPosition=JsonUtility.FromJson<Vector3>(File.ReadAllText(Path.Combine(crewTestRoom,"saved-position")));
            yield return Await(()=>replica.ContainsKey(first.Id) && Vector3.Distance(replica[first.Id].transform.position,savedPosition)<.20f,"saved host item position received");
            Require(replica.Count==1 && replica[first.Id].Stock==StockKind.Timber,"Guest disagrees after save/reload");TestSignal("guest-agrees");
            source=FindObjectsByType<RackPickup>(FindObjectsSortMode.None).Single(r=>r.Slot==5);
            TeleportTo(new Vector3(2.65f,.08f,source.transform.position.z));simulatedHand.position=source.transform.position+Vector3.left*.12f;
            yield return new WaitForSecondsRealtime(.5f);Pickup();yield return null;
            yield return Await(()=>held && held.Id==guestRackItem && !string.IsNullOrEmpty(guestRackItem),"second pickup");
            Require(held.Stock==StockKind.Steel && Mathf.Abs(held.Extents.x-1.60f)<.001f,"Guest received wrong steel stock");TestSignal("second-held");
            yield return Await(()=>TestSignalled("host-demoted") && !crewEditor,"rack demotion received");
            Require(!held && string.IsNullOrEmpty(guestRackRequest),"Demotion left item held");rackSmokeGrip=false;TestSignal("guest-demoted");
            yield return Await(()=>crewEditor,"rack Editor restored");
            source=FindObjectsByType<RackPickup>(FindObjectsSortMode.None).Single(r=>r.Slot==6);
            TeleportTo(new Vector3(2.20f,.08f,source.transform.position.z));simulatedHand.position=source.transform.position+Vector3.left*.12f;
            yield return new WaitForSecondsRealtime(.5f);Pickup();yield return null;
            yield return Await(()=>held && held.Id==guestRackItem && !string.IsNullOrEmpty(guestRackItem),"third pickup");
            Require(held.Stock==StockKind.Brick,"Guest received wrong brick stock");
            relay.InterruptForTest();yield return Await(()=>!CrewGuest,"rack disconnect");rackSmokeGrip=false;
            yield return Await(()=>TestSignalled("host-disconnect-saved"),"host saved disconnected item");
            yield return new WaitForSecondsRealtime(.5f);OpenOnlineTest();Press("RECONNECT");
            yield return Await(()=>authenticated && !relayAwaitingSite && replica.Count==3,"rejoin after disconnect");TestSignal("guest-rejoined");
            Debug.Log("[Foundation] Rack guest verified Viewer denial, pickup, release, reload, demotion, disconnect and rejoin.");
        }
    }
}
#endif
