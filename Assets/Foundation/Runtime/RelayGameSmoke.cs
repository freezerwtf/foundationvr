#if FOUNDATION_CREW_TEST
using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        void TestSignal(string name)=>File.WriteAllText(Path.Combine(crewTestRoom,name),"ready");
        bool TestSignalled(string name)=>File.Exists(Path.Combine(crewTestRoom,name));
        void EnterTestWorld()
        {
            Press("NEW WORLD");Press("SLOT 1");
            Require(!atTitle && !IsMainMenuOpen(),"Could not enter free world");
        }
        void OpenOnlineTest()
        {
            if(!IsMainMenuOpen())ToggleMenuUI();
            if(menuTab!=0)Press("BACK");Press("ONLINE");
        }
        IEnumerator RelayHostSmoke()
        {
            EnterTestWorld();
            Spawn(StockKind.Timber,new Vector3(1.2f,.06f,.13f),new Vector3(10,.2f,5),Quaternion.identity);
            OpenOnlineTest();Press("HOST ONLINE");
            yield return Await(()=>crewCode.Length==20,"relay invite");
            string invite=Path.Combine(crewTestRoom,"invite");
            File.WriteAllText(invite+".tmp",crewCode);File.Move(invite+".tmp",invite);
            yield return Await(()=>authenticated && hasPose,"relay guest and pose");
            yield return Await(()=>TestSignalled("viewer-denied"),"viewer refusal");
            Require(pieces.Count==1 && !crewEditor,"Viewer changed workshop");
            Press("CHANGE ROLE");
            yield return Await(()=>crewEditor,"relay Editor grant");
            yield return Await(()=>pieces.Count==2,"relay Editor placed brick");
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && pieces.Count==2,"Host save failed after Editor mutation");
            Press("CHANGE ROLE");yield return Await(()=>!crewEditor,"demotion to Viewer");
            TestSignal("demoted");yield return Await(()=>TestSignalled("demoted-denied"),"demoted edit rejected");
            Require(pieces.Count==2,"Demoted guest changed the workshop");
            Press("CHANGE ROLE");yield return Await(()=>crewEditor,"Editor regranted");
            string old=crewCode;Press("ROTATE CODE");
            yield return Await(()=>crewCode!=old,"invite rotation");
            TestSignal("rotated");
            yield return Await(()=>!authenticated,"guest connection interruption");
            if(Environment.GetEnvironmentVariable("FOUNDATION_RELAY_DELAY_MS")=="120")
                yield return Await(()=>relayStaleDropped>0,"delayed stale frame discarded");
            yield return Await(()=>authenticated && hasPose && crewEditor,"guest session resumed");
            Require(pieces.Count==2,"World changed on reconnect");
            yield return Await(()=>TestSignalled("resumed"),"guest restored snapshot");
            yield return Await(()=>WireIdle,"host stale probe send");
            Require(Send(new Packet{kind="pose",head=eyes.position,rotation=eyes.rotation}),"Could not send host stale probe");
            yield return new WaitForSecondsRealtime(.04f);
            relay.InterruptForTest();
            yield return Await(()=>relay==null,"host transport interruption");
            yield return Await(()=>TestSignalled("host-offline"),"guest saw host interruption");
            Spawn(StockKind.Timber,new Vector3(1.5f,.06f,.13f),new Vector3(1,.2f,1),Quaternion.identity);
            Require(pieces.Count==3,"Host world changed during interruption");
            OpenOnlineTest();Press("RECONNECT");
            yield return Await(()=>authenticated && crewEditor,"host resumed and retained Editor role");
            yield return Await(()=>TestSignalled("host-restored"),"guest received fresh host state");
            Require(pieces.Count==3 && crewEditor,"Guest overwrote host state or role on host resume");
            Press("KICK");
            yield return Await(()=>!authenticated,"guest kick");
            TestSignal("kicked");
            yield return Await(()=>TestSignalled("kick-confirmed"),"guest kick receipt");
            string invitation2=Path.Combine(crewTestRoom,"invite2");
            File.WriteAllText(invitation2+".tmp",crewCode);File.Move(invitation2+".tmp",invitation2);
            yield return Await(()=>authenticated && hasPose,"second guest join");
            yield return Await(()=>TestSignalled("joined2"),"guest received second snapshot");
            string beforeBan=crewCode;Press("BAN SESSION");
            yield return Await(()=>!authenticated && crewCode!=beforeBan,"session revocation and invite rotation");
            yield return Await(()=>TestSignalled("ban-confirmed"),"guest revocation receipt");
            Debug.Log("[Foundation] Relay host validated Viewer and demoted denial, Editor build and save, rotation, reconnect, kick and session revocation.");
        }
        IEnumerator RelayGuestSmoke()
        {
            yield return Await(()=>File.Exists(Path.Combine(crewTestRoom,"invite")),"relay invite file");
            Press("ONLINE");
            foreach(char c in File.ReadAllText(Path.Combine(crewTestRoom,"invite")))Press(c.ToString());
            Press("JOIN ONLINE");
            yield return Await(()=>authenticated && replica.Count==1 && remoteBody,"relay populated site");
            yield return Await(()=>WireIdle,"relay viewer send");
            Send(new Packet{kind="edit",epoch=crewEpoch,revision=replicaRevision,tool="Brick",point=eyes.position+Vector3.forward});
            yield return Await(()=>relayError=="Viewer access","relay viewer denied");
            relayError="";yield return Await(()=>WireIdle,"forged role attempt");
            RelaySend(new RelayMessage{type="role",peer="invented",role="editor"});
            yield return Await(()=>relayError=="Unsupported message","forged role rejected");
            TestSignal("viewer-denied");
            yield return Await(()=>crewEditor && crewEpoch>1,"relay Editor role");
            OpenOnlineTest();Press("Brick");
            TeleportTo(new Vector3(-6,.08f,-3));yield return new WaitForSecondsRealtime(.8f);
            var ground=FindFirstObjectByType<TerrainCollider>();
            Require(ground.Raycast(new Ray(eyes.position+Vector3.forward*.5f,Vector3.down),out var hit,4),"No construction ground");
            yield return Await(()=>WireIdle,"relay Editor input");Use(hit);
            yield return Await(()=>replica.Count==2,"relay replicated brick");
            yield return Await(()=>TestSignalled("demoted") && !crewEditor,"relay demotion");
            relayError="";yield return Await(()=>WireIdle,"demoted send");
            Send(new Packet{kind="edit",epoch=crewEpoch,revision=replicaRevision,tool="Brick",point=hit.point});
            yield return Await(()=>relayError=="Viewer access","demoted edit refused");
            TestSignal("demoted-denied");
            yield return Await(()=>crewEditor,"Editor restored");
            yield return Await(()=>TestSignalled("rotated"),"relay rotation");
            if(Environment.GetEnvironmentVariable("FOUNDATION_RELAY_DELAY_MS")=="120"){
                yield return Await(()=>WireIdle,"stale probe send");
                Require(Send(new Packet{kind="pose",head=eyes.position,rotation=eyes.rotation}),"Could not send delayed stale probe");
                yield return new WaitForSecondsRealtime(.04f);
            }
            relay.InterruptForTest();
            yield return Await(()=>!CrewGuest,"relay disconnected to own site");
            yield return new WaitForSecondsRealtime(.6f);
            OpenOnlineTest();Press("RECONNECT");
            yield return Await(()=>authenticated && crewEditor && replica.Count==2 && remoteBody,"relay resumed Editor and world");
            TestSignal("resumed");
            yield return Await(()=>!relayHostOnline,"host disconnect received");
            Require(!authenticated && !crewEditor && relayAwaitingSite && !MixerTransportAllowed,"Guest retained edit ability while host offline");
            Require(!SendRelayGame(new Packet{kind="edit",epoch=crewEpoch,revision=replicaRevision,tool="Brick"}),"Guest sent edit while host offline");
            TestSignal("host-offline");
            if(Environment.GetEnvironmentVariable("FOUNDATION_RELAY_DELAY_MS")=="120")
                yield return Await(()=>relayStaleDropped>0,"delayed stale host frame discarded");
            yield return Await(()=>relayHostOnline && authenticated && crewEditor && !relayAwaitingSite && replica.Count==3,"fresh site and Editor role after host reconnect");
            TestSignal("host-restored");
            yield return Await(()=>!CrewGuest,"relay host kick");
            Require(string.IsNullOrEmpty(relayToken),"Kicked token retained");
            TestSignal("kick-confirmed");
            yield return Await(()=>File.Exists(Path.Combine(crewTestRoom,"invite2")),"new invitation");
            OpenOnlineTest();while(typedCode.Length>0)Press("ERASE");
            foreach(char c in File.ReadAllText(Path.Combine(crewTestRoom,"invite2")))Press(c.ToString());
            Press("JOIN ONLINE");yield return Await(()=>authenticated && replica.Count==3,"second join");
            TestSignal("joined2");
            yield return Await(()=>!CrewGuest,"relay session revoked");
            Require(string.IsNullOrEmpty(relayToken),"Revoked token retained");TestSignal("ban-confirmed");
            Debug.Log("[Foundation] Relay guest validated Viewer and forged-role denial, Editor build, snapshot, reconnect, kick and session revocation.");
        }
    }
}
#endif
