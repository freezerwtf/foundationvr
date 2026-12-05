using System;
using System.IO;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        [Serializable] sealed class RelayMessage
        {
            public string type,code,resume,role,peer,payload,message,playerName,key,operation,accountId,worldId;
            public int version,generation,shirt,pants,workshopAccessMs;
            public bool hostOnline,ownerBadge,ownOwnerBadge,verifiedPlus,plusBadgeOptIn,staffBadge;
            public long expiresAt,nextRenameAt,plusExpiresAt,plusBadgeUntil;
        }
        RelayWire relay;
        bool relayHost,relayHandshake,relayReady,lastRelayHost,relayHostOnline,relayAwaitingSite;
        string relayPeer="", relayToken="", relayCode="", relayError="";
        float relayDeadline; int relayRetries;
        int relayGeneration,relayOwnerGeneration;
#if FOUNDATION_CREW_TEST
        int relayStaleDropped;
#endif
        bool Hosting=>listener!=null || relayHost;
        bool WireIdle=>relay!=null?relay.Idle:wire!=null&&wire.Idle;
        string RelayAddress()
        {
#if FOUNDATION_CREW_TEST
            var args=Environment.GetCommandLineArgs();
            int index=Array.IndexOf(args,"-foundationRelay");
            if(index>=0 && index+1<args.Length)return args[index+1];
#endif
            var config=Resources.Load<TextAsset>("RelayEndpoint");
            var value=config?config.text.Trim():string.Empty;
            // Keep the official relay available even if a cloud build omits the TextAsset.
            return Uri.TryCreate(value,UriKind.Absolute,out var endpoint) && endpoint.Scheme=="wss"
                ? value : "wss://relay.freezer.wtf/";
        }
        void BeginRelay(bool host,string invite="",bool resume=false)
        {
            if(relay!=null || listener!=null || CrewGuest || workshopPracticeActive || !RequireCrewProfileForTitleWorld())return;
            if(host && !resume)relayToken="";
            if(!Uri.TryCreate(RelayAddress(),UriKind.Absolute,out var address) ||
                !(address.Scheme=="wss" || (address.Scheme=="ws" && address.IsLoopback))) {
                relayError="This build has no multiplayer server configured.";DrawMenuPage();return;
            }
            if(!host){ownSite=CaptureWorkshop();ownLights=lit;ownShutter=shutterPanel.activeSelf;}
            relayHost=host;lastRelayHost=host;relayCode=invite;relayHandshake=false;relayReady=false;relayError="";
            relay=new RelayWire(address);relayDeadline=CrewTime+12;
            if(resume)relayHandshake=true; // tells UpdateRelay to use the held resume token
            RefreshCrewUI();
        }
        bool RelaySend(RelayMessage msg)=>relay!=null && relay.Send(JsonUtility.ToJson(msg));
        [Serializable] sealed class RelayGameFrame
        {
            public string type="game",payload;
        }
        [Serializable] sealed class RelayGuestPacket
        {
            // Unity materializes empty fields for non-nullable nested classes. Serialize only the
            // guest schema so absent world/animation snapshots cannot exceed the server's 2 KiB cap.
            public string kind,code,tool;
            public int version,epoch,revision,badge,quantity,stock,variant;
            public bool left,right,avatarSeated;
            public Vector3 head,lh,rh,point;
            public Quaternion rotation;
            public float heading,avatarEyeHeight,avatarCalibratedHeight;
            public RelayGuestPacket(Packet p)
            {
                kind=p.kind;code=p.code;tool=p.tool;version=p.version;epoch=p.epoch;revision=p.revision;
                badge=p.badge;quantity=p.quantity;stock=p.stock;variant=p.variant;
                left=p.left;right=p.right;avatarSeated=p.avatarSeated;
                head=p.head;lh=p.lh;rh=p.rh;point=p.point;rotation=p.rotation;
                heading=p.heading;avatarEyeHeight=p.avatarEyeHeight;avatarCalibratedHeight=p.avatarCalibratedHeight;
            }
        }
        bool SendRelayGame(Packet p)
        {
            if(relay==null || (!relayHost && (!relayHostOnline || relayAwaitingSite)))return false;
            var frame=new RelayGameFrame{payload=relayHost?JsonUtility.ToJson(p):JsonUtility.ToJson(new RelayGuestPacket(p))};
            string encoded=JsonUtility.ToJson(frame);
            if(!relayHost && System.Text.Encoding.UTF8.GetByteCount(encoded)>2048)return false;
            return relay.Send(encoded);
        }
        void UpdateRelay()
        {
            if(relay==null)return;
            try{
                if(relayDeadline>0 && CrewTime>relayDeadline)throw new TimeoutException("Online connection timed out");
                if(!relayReady){
                    if(CrewTime>relayDeadline)throw new TimeoutException("Online connection timed out");
                    if(!relay.Connect.IsCompleted)return;
                    relay.Connect.GetAwaiter().GetResult();
                    var handshake=relayHandshake?new RelayMessage{type="resume",version=CrewProtocol,key=crewPlayerKey,resume=relayToken}:
                        new RelayMessage{type=relayHost?"create":"join",version=CrewProtocol,key=crewPlayerKey,code=relayCode,worldId=relayHost && CrewProtocol>=2?EnsureMultiplayerWorldId():null};
                    if(!RelaySend(handshake))throw new IOException("Could not send room request");
                    relayReady=true;
                }
                for(int i=0;i<16;i++){
                    string raw=relay.Read();if(raw==null)break;
                    var msg=JsonUtility.FromJson<RelayMessage>(raw);
                    if(msg==null || string.IsNullOrEmpty(msg.type))throw new InvalidDataException("Malformed relay message");
                    switch(msg.type){
                        case "created":
                            if(!relayHost || string.IsNullOrEmpty(msg.resume) || string.IsNullOrEmpty(msg.code))throw new InvalidDataException();
                            relayToken=msg.resume;crewCode=msg.code;crewRelayUpgradeUntil=0;relayRetries=0;relayDeadline=0;RefreshCrewUI();break;
                        case "invite":
                            if(!relayHost || string.IsNullOrEmpty(msg.code))throw new InvalidDataException();
                            crewCode=msg.code;RefreshCrewUI();break;
                        case "joined":
                            if(relayHost || string.IsNullOrEmpty(msg.resume) || msg.role!="viewer" || msg.generation<=0)throw new InvalidDataException();
                            SetRemoteCrewProfile(msg);relayOwnerGeneration=msg.generation;relayHostOnline=true;relayAwaitingSite=true;relayToken=msg.resume;authenticated=true;crewEditor=false;replicaRevision=-1;relayDeadline=0;
                            if(atTitle){atTitle=false;ShowTitleScene(false);CloseMenuUI();}RefreshCrewUI();break;
                        case "resumed":
                            if(msg.role!="admin" && msg.role!="editor" && msg.role!="viewer")throw new InvalidDataException();
                            if(relayHost!=(msg.role=="admin"))throw new InvalidDataException();
                            if(!relayHost){SetRemoteCrewProfile(msg);if(msg.generation<=0)throw new InvalidDataException();relayOwnerGeneration=msg.generation;relayHostOnline=msg.hostOnline;relayAwaitingSite=true;}
                            authenticated=!relayHost && relayHostOnline;crewEditor=!relayHost && relayHostOnline && msg.role=="editor";relayDeadline=0;RefreshCrewUI();break;
                        case "peer_joined":
                            if(!relayHost || string.IsNullOrEmpty(msg.peer))throw new InvalidDataException();
                            if((msg.role!="viewer" && msg.role!="editor") || msg.generation<=0)throw new InvalidDataException();
                            SetRemoteCrewProfile(msg);relayGeneration=msg.generation;relayPeer=msg.peer;authenticated=true;crewEditor=msg.role=="editor";crewEpoch++;roleDirty=true;sentRevision=-1;RefreshCrewUI();break;
                        case "peer_left":
                            if(!relayHost)throw new InvalidDataException();
                            if(msg.peer!=relayPeer || msg.generation!=relayGeneration)break;
                            DropPeerRack();DropPeerSaw();authenticated=false;hasPose=false;crewEditor=false;relayPeer="";selectedStock=null;remotePlayerName="";ClearRemoteCrewBadges();
                            DestroyPeerAvatar();RefreshCrewUI();break;
                        case "role_changed":
                            if(!relayHost || msg.peer!=relayPeer || (msg.role!="editor" && msg.role!="viewer"))throw new InvalidDataException();
                            crewEditor=msg.role=="editor";if(!crewEditor){DropPeerRack();DropPeerSaw();}crewEpoch++;roleDirty=true;selectedStock=null;peerMixerLease=0;RefreshCrewUI();break;
                        case "role":
                            if(relayHost || (msg.role!="editor" && msg.role!="viewer"))throw new InvalidDataException();
                            crewEditor=msg.role=="editor";if(!crewEditor){CancelGuestRack();CancelGuestSaw();StopMixerTransport();}RefreshCrewUI();break;
                        case "game":
                            if(string.IsNullOrEmpty(msg.payload))throw new InvalidDataException();
                            if(!relayHost && (!relayHostOnline || msg.generation!=relayOwnerGeneration)){
#if FOUNDATION_CREW_TEST
                                relayStaleDropped++;Debug.Log("[Foundation] Stale host relay frame discarded.");
#endif
                                break;
                            }
                            var packet=JsonUtility.FromJson<Packet>(msg.payload);if(packet==null)throw new InvalidDataException();
                            if(relayHost){
                                if(!authenticated || msg.peer!=relayPeer || msg.generation!=relayGeneration){
#if FOUNDATION_CREW_TEST
                                    relayStaleDropped++;Debug.Log("[Foundation] Stale relay frame discarded.");
#endif
                                    break;
                                }
                                if(packet.kind=="pose")SetRemoteCrewProfile(msg);
                                FromGuest(packet,msg.workshopAccessMs>0 && msg.workshopAccessMs<=MaxWorkshopAccessMs);
                            }else{
                                if(packet.kind=="pose")SetRemoteCrewProfile(msg);FromHost(packet);if(packet.kind=="site")relayAwaitingSite=false;
                                ApplyRemoteWorkshopMaterialAccess(msg.workshopAccessMs);
                            }break;
                        case "host_reconnected":
                            if(relayHost || msg.generation<=relayOwnerGeneration)throw new InvalidDataException();
                            relayOwnerGeneration=msg.generation;relayHostOnline=true;relayAwaitingSite=true;authenticated=true;crewEditor=false;ClearRemoteWorkshopMaterialAccess();
                            Tell("Host reconnected. Synchronizing workshop.");RefreshCrewUI();break;
                        case "host_disconnected":
                            if(relayHost)throw new InvalidDataException();
                            if(msg.generation!=relayOwnerGeneration)break;
                            relayHostOnline=false;relayAwaitingSite=true;authenticated=false;ClearRemoteWorkshopMaterialAccess();hasPose=false;crewEditor=false;CancelGuestRack();CancelGuestSaw();StopMixerTransport();DestroyPeerAvatar();
                            Tell("Host disconnected. Your local site is preserved.");RefreshCrewUI();break;
                        case "error":relayError=msg.message??"Online request failed.";Tell(relayError);RefreshCrewUI();break;
                        case "kicked":case "banned":case "ended":
                            relayToken="";relayError="The host ended your session.";throw new IOException();
                        default:throw new InvalidDataException("Unknown relay event");
                    }
                }
                if(relay.Failure!=null)throw relay.Failure;
                if(authenticated && WireIdle){FlushMixerMotion();if(WireIdle)TransmitCrew();}
                if(remoteBody){
                    bool visible=(peerHead-eyes.position).sqrMagnitude>(remoteBody.activeSelf?.42f*.42f:.50f*.50f);
                    if(remoteBody.activeSelf!=visible)remoteBody.SetActive(visible);
                    if(visible)remoteLabel.rotation=Quaternion.LookRotation(remoteLabel.position-eyes.position);
                }
            }catch(Exception e){
                bool restore=!relayHost, upgrade=RelayWire.IsVersionMismatch(e);
                bool connected=relayReady && relayDeadline<=0;
                if(upgrade){NoteRelayVersionMismatch();relayError=RelayVersionHelp;}
                else if(string.IsNullOrEmpty(relayError))relayError=RelayWire.ExplainFailure(e,"multiplayer server",Application.internetReachability!=NetworkReachability.NotReachable,connected);
                CloseCrew(restore);
                if(!restore && CrewProtocol>=2 && !atTitle && !workshopPracticeActive){
                    crewAutoPending=true;relayRetries=Mathf.Min(3,relayRetries+1);
                    crewAutoAt=Mathf.Max(CrewTime+15*relayRetries,crewRelayUpgradeUntil);
                    if(relayRetries==1)Tell(relayError+" Your current world stays open.");
                }else AlertMenu(relayError);
                Debug.Log("[Foundation] Multiplayer connection: "+e.GetType().Name);
            }
        }
        void RelayModerate(string action)
        {
            if(!relayHost || relay==null)return;
            if(action=="rotate")RelaySend(new RelayMessage{type="rotate"});
            else if(!string.IsNullOrEmpty(relayPeer))RelaySend(new RelayMessage{type=action,peer=relayPeer});
        }
    }
}
