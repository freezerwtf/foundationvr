using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int CrewPort=46731;
        static readonly string[] Callsigns={"Atlas","Cedar","Flint","Juniper","Maple","Slate"};
        int badgeIndex;
        static readonly string[] CrewTools={"Brick","Timber","Steel","Mark","Join","Dig","Move"};
        [Serializable] sealed class Packet
        {
            public string kind,code,token,tool;
            public int version,epoch,revision,badge,quantity,stock,variant;
            public bool editor,left,right,lights,shutter;
            public Vector3 head,lh,rh,point;
            public Quaternion rotation;
            public WorldData world;
            public Movable[] motion;
            public MixerPoseData mixer;
            public float heading,avatarEyeHeight,avatarCalibratedHeight; public bool avatarSeated; public double poseTime;
        }
        [Serializable] sealed class Movable {public string id;public Vector3 p;public Quaternion q;}
        TcpListener listener;
        TcpClient connecting;
        Task connection;
        CrewWire wire;
        WorldData ownSite;
        bool CrewGuest=>ownSite!=null;
        bool authenticated,crewEditor,roleDirty;
        int crewRevision,sentRevision=-1,crewEpoch,crewTool,replicaRevision=-1;
        bool sentAccepted,ownLights,ownShutter,siteBorrowed;
        float nextSnapshot;
        int sentSigned;
        float deadline,nextPose,nextMotion,nextEdit,nextAccept,quotaAt;
        int quota;
        string crewCode="",typedCode="",resumeCode="",resumeToken="",peerToken="",pendingReply;
        readonly Dictionary<string,bool> permits=new();
        readonly Dictionary<string,SiteObject> replica=new();
        readonly Dictionary<string,Pose> sentMotion=new();
        GameObject remoteBody;
        Transform remoteHead,remoteLeft,remoteRight,remoteLabel;
        TextMesh crewTag;
        SiteObject selectedStock;
        float selectionUntil;
        Vector3 peerHead;
        Quaternion peerRotation;
        bool hasPose;
        internal int CrewRejected {get;private set;}

        static bool FinitePoint(Vector3 p)=>p.sqrMagnitude<=200f*200f;
        static bool Unit(Quaternion q)=>Mathf.Abs(Quaternion.Dot(q,q)-1)<.04f;
        static bool InSite(Vector3 p)=>Mathf.Abs(p.x)<=41 && p.z>=-39 && p.z<=43 && p.y>=DigTerrainBaseY && p.y<=12;
        float CrewTime=>Time.realtimeSinceStartup;
        void OpenCrew(){
            if(atTitle){LoadCrewProfile();if(CrewProtocol==2 && crewPlayerKey.Length==0){OpenCrewProfilePage(true);return;}}
            OpenPlayers();
        }
        void RefreshCrewUI(){if(IsMainMenuOpen() && (menuTab==8||menuTab==0))DrawMenuPage();}
        bool Send(Packet p)=>relay!=null?SendRelayGame(p):wire!=null && wire.Send(JsonUtility.ToJson(p));

        static IPAddress SiteAddress()
        {
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                if(nic.OperationalStatus!=OperationalStatus.Up || nic.NetworkInterfaceType==NetworkInterfaceType.Loopback)continue;
                foreach(var u in nic.GetIPProperties().UnicastAddresses)
                    if(CrewWire.Local(u.Address) && !IPAddress.IsLoopback(u.Address))return u.Address;
            }
            return IPAddress.Loopback;
        }

        void HostCrew(IPAddress address)
        {
            if(listener!=null||CrewGuest)return;
            try{
                address??=SiteAddress();
                var b=address.GetAddressBytes();
                uint addressNumber=((uint)b[0]<<24)|((uint)b[1]<<16)|((uint)b[2]<<8)|b[3];
                var random=Guid.NewGuid().ToByteArray();
                crewCode=addressNumber.ToString("D10")+(BitConverter.ToUInt32(random,0)%1000000).ToString("D6");
                listener=new TcpListener(address,CrewPort);listener.Start(2);
                RefreshCrewUI();Tell("Hosting this workshop on the LAN.");
            }catch(Exception e){CloseCrew(false);AlertMenu("Host unavailable: "+e.Message);}
        }

        void JoinCrew(string code)
        {
            if(listener!=null||CrewGuest || code.Length!=16 || code.Any(c=>c<'0'||c>'9') || !uint.TryParse(code.Substring(0,10),out uint n))return;
            var ip=new IPAddress(new[]{(byte)(n>>24),(byte)(n>>16),(byte)(n>>8),(byte)n});
            if(!CrewWire.Local(ip)){AlertMenu("Enter the private LAN code shown by the host.");return;}
            try{
                ownSite=CaptureWorkshop();ownLights=lit;ownShutter=shutterPanel.activeSelf;crewCode=code;
                if(saveDirectory==null && resumeCode!=code){resumeCode=PlayerPrefs.GetString("Foundation.crewRoom","");resumeToken=PlayerPrefs.GetString("Foundation.crewTicket","");}
                connecting=new TcpClient(AddressFamily.InterNetwork);
                connection=connecting.ConnectAsync(ip,CrewPort);
                deadline=CrewTime+8;RefreshCrewUI();
            }catch(Exception e){CloseCrew(true);AlertMenu("Could not join: "+e.Message);}
        }

        void DropPeer()
        {
            DropPeerRack();CancelGuestRack();DropPeerSaw();CancelGuestSaw();
            peerMixerLease=0;lastMixerCommand=0;sentMixer=null;mixerCorrection=mixerPosePending=false;
            wire?.Dispose();wire=null;authenticated=false;hasPose=false;
            selectedStock=null;pendingReply=null;crewEditor=false;peerToken="";sentRevision=-1;replicaRevision=-1;
            sentMotion.Clear();replica.Clear();
            DestroyPeerAvatar();
        }

        void CloseCrew(bool restore)
        {
            bool hadReplica=siteBorrowed;siteBorrowed=false;ClearRemoteWorkshopMaterialAccess();
            if(relay!=null){
                if(relayHost && RelaySend(new RelayMessage{type="end"}))relay.Finish();else relay.Dispose();
                relay=null;
            }
            relayHost=false;relayReady=false;relayPeer=""; remotePlayerName="";ClearRemoteCrewBadges();
            DropPeer();listener?.Stop();listener=null;connecting?.Close();connecting=null;connection=null;
            crewCode="";permits.Clear();seenRackRequests.Clear();seenSawRequests.Clear();pendingSawRevoke="";pendingRackRevoke="";roleDirty=false;
            var snapshot=ownSite;ownSite=null;
            if(restore && hadReplica && snapshot!=null){RestoreWorkshop(snapshot);SetCrewGarage(ownLights,ownShutter);SetShutterTravel(snapshot.Shutter!=null?snapshot.Shutter.Travel:(ownShutter?1f:0f));}
            RefreshCrewUI();
        }

        void UpdateCrew()
        {
            TickCrewProfile();TickAutomaticRelay();
            TickPeerRack();TickPeerSaw();TickRemoteWorkshopMaterialAccess();
            if(relay!=null){UpdateRelay();return;}
            if(listener==null&&!CrewGuest)return;
            try{
                if(listener!=null && wire==null && CrewTime>=nextAccept && listener.Pending())
                {
                    var tcp=listener.AcceptTcpClient();nextAccept=CrewTime+1;
                    if(!CrewWire.Local(((IPEndPoint)tcp.Client.RemoteEndPoint).Address)){tcp.Close();return;}
                    wire=new CrewWire(tcp,2048);deadline=CrewTime+5;quota=0;quotaAt=CrewTime+1;
                }
                if(connection!=null){
                    if(CrewTime>deadline)throw new TimeoutException();
                    if(!connection.IsCompleted)return;
                    connection.GetAwaiter().GetResult();connection=null;
                    wire=new CrewWire(connecting,8000000);connecting=null;
                    Send(new Packet{kind="hello",version=2,code=crewCode,token=resumeCode==crewCode?resumeToken:""});
                }
                if(wire==null)return;
                int budget=listener!=null?8192:262144;
                for(int i=0;i<16;i++){
                    var raw=wire.Read(ref budget);if(raw==null)break;
                    if(listener!=null){
                        if(CrewTime>=quotaAt){quotaAt=CrewTime+1;quota=0;}
                        if(++quota>45)throw new InvalidDataException("Too many crew messages.");
                    }
                    var p=JsonUtility.FromJson<Packet>(raw);
                    if(p==null)throw new InvalidDataException();
                    if(listener!=null)FromGuest(p);else FromHost(p);
                    deadline=CrewTime+15;
                }
                if(CrewTime>deadline)throw new TimeoutException();
                if(authenticated && wire.Idle)TransmitCrew();
                TickPeerAvatarVisual();
            }catch(Exception e){
                bool host=listener!=null;
                if(host){DropPeer();RefreshCrewUI();}else CloseCrew(true);
                AlertMenu(host?"Crew guest disconnected.": "Connection ended. Check the host code and Wi-Fi. Your solo site is active.");
                Debug.Log("[Foundation] LAN connection ended ("+e.GetType().Name+").");
            }
        }

        void FromGuest(Packet p,bool relayWorkshopAuthorized=false)
        {
            if(!authenticated){
                if(p.kind!="hello"||p.version!=2||p.code!=crewCode)throw new InvalidDataException();
                bool returning=p.token!=null && permits.TryGetValue(p.token,out crewEditor);
                if(!returning && permits.Count>=32)throw new InvalidDataException("Session guest limit reached.");
                peerToken=returning?p.token:Guid.NewGuid().ToString("N");
                permits[peerToken]=crewEditor;crewEpoch++;authenticated=true;
                Send(new Packet{kind="welcome",token=peerToken,epoch=crewEpoch,editor=crewEditor});
                RefreshCrewUI();return;
            }
            if(p.kind=="pose"){ApplyPeerPose(p);return;}
            if(p.kind=="mixer" || p.kind=="roll")return;
            if(p.kind!="edit")throw new InvalidDataException();
            if(p.tool=="rackGrab" || p.tool=="rackCarry" || p.tool=="rackDrop"){ReceiveRackCommand(p);return;}
            if(p.tool=="sawGrab" || p.tool=="sawPose" || p.tool=="sawDrop"){ReceiveSawCommand(p);return;}
            if(!crewEditor||p.epoch!=crewEpoch||p.revision!=crewRevision||!hasPose||CrewTime<nextEdit){
#if FOUNDATION_CREW_TEST
                Debug.Log($"[Foundation] Edit rejected: role={crewEditor} epoch={p.epoch}/{crewEpoch} revision={p.revision}/{crewRevision} pose={hasPose} rate={CrewTime<nextEdit}");
#endif
                CrewRejected++;pendingReply="Edit declined. Check your role and try again.";return;
            }
            nextEdit=CrewTime+.22f;
            if(p.tool=="materialOrder"){CrewRejected++;pendingReply="Use the wrist palette for materials.";return;}
            if(p.tool=="toolPlace"){
                if(ApplyGuestToolPlacement(p))pendingReply="Tool placed.";
                else{CrewRejected++;pendingReply="Tool placement declined. Check the clear space and your two-tool limit.";}return;
            }
            if(p.tool=="materialPlace"){
                if(ApplyGuestMaterialPlacement(p,relayWorkshopAuthorized))pendingReply="Material placed.";
                else{CrewRejected++;pendingReply="The host could not place that. Aim at a clear surface nearby.";}
                return;
            }
            if(!ApplyCrewEdit(p)){
#if FOUNDATION_CREW_TEST
                Debug.Log($"[Foundation] Edit geometry rejected: tool={p.tool} point={p.point} head={peerHead}");
#endif
                pendingReply="Move closer and aim at a suitable surface.";
            }else pendingReply=selectedStock?"Stock selected. Aim at a nearby surface to set it down.":"Site updated.";
        }

        void FromHost(Packet p)
        {
            if(!authenticated){
                if(p.kind!="welcome"||p.token==null||p.token.Length!=32)throw new InvalidDataException();
                resumeCode=crewCode;resumeToken=p.token;
                if(saveDirectory==null){PlayerPrefs.SetString("Foundation.crewRoom",resumeCode);PlayerPrefs.SetString("Foundation.crewTicket",resumeToken);PlayerPrefs.Save();}
                crewEpoch=p.epoch;crewEditor=p.editor;
                authenticated=true;RefreshCrewUI();return;
            }
            switch(p.kind){
                case "pose":ApplyPeerPose(p);break;
                case "role":if(!p.editor){if(SpawnPaletteOpen)CloseSpawnPalette();CancelGuestRack();CancelGuestSaw();mixerPosePending=false;StopMixerTransport();}crewEpoch=p.epoch;crewEditor=p.editor;RefreshCrewUI();Tell(crewEditor?"Editor access granted.":"Viewer access active.");break;
                case "site":RemoveRetiredWorkshopItems(p.world);ValidateWorkshop(p.world);siteBorrowed=true;ApplyReplica(p.world);SetCrewGarage(p.lights,p.shutter);SetShutterTravel(p.world.Shutter!=null?p.world.Shutter.Travel:(p.shutter?1f:0f));replicaRevision=p.revision;AttachGuestRack();RefreshCrewUI();break;
                case "sawGrant":GrantGuestSaw(p);break;
                case "sawRevoke":if(p.code==guestSawRequest)CancelGuestSaw();break;
                case "rackGrant":GrantGuestRack(p);break;
                case "rackRevoke":if(p.code==guestRackRequest)CancelGuestRack();break;
                case "move":

                    if(p.motion==null||p.motion.Length>400+tools.Count)throw new InvalidDataException();
                    foreach(var m in p.motion){
                        if(m==null||m.id==null||!FinitePoint(m.p)||!Unit(m.q))throw new InvalidDataException();
                        if(replica.TryGetValue(m.id,out var item)){if(item!=held && item!=leftHeld && !IsAssemblyFollower(item))item.transform.SetPositionAndRotation(m.p,m.q);}
                        else if(m.id.StartsWith("palette-tool:",StringComparison.Ordinal)){
                            var remoteTool=tools.FirstOrDefault(t=>t && t.PaletteManaged && t.Id==m.id);
                            if(remoteTool && remoteTool.gameObject.activeSelf && remoteTool!=guestSaw && remoteTool.Id!=guestRackItem){remoteTool.Body.isKinematic=true;remoteTool.transform.SetPositionAndRotation(m.p,m.q);}
                        }
                    }
                    break;
                case "mixerStop":break;
                case "reply":
                    if(string.IsNullOrEmpty(p.code) || p.code.Length>160)throw new InvalidDataException();
                    Tell(p.code);break;
                default:throw new InvalidDataException();
            }
        }

        void ChangeCrewRole()
        {
            if(!Hosting || !authenticated)return;
            if(relay!=null){RelaySend(new RelayMessage{type="role",peer=relayPeer,role=crewEditor?"viewer":"editor"});return;}
            selectedStock=null;peerMixerLease=0;DropPeerRack();DropPeerSaw();crewEditor=!crewEditor;permits[peerToken]=crewEditor;crewEpoch++;roleDirty=true;RefreshCrewUI();
        }

        void TransmitCrew()
        {
            if(Hosting){
                if(!string.IsNullOrEmpty(pendingSawRevoke)){if(Send(new Packet{kind="sawRevoke",code=pendingSawRevoke}))pendingSawRevoke="";return;}
                if(!string.IsNullOrEmpty(pendingSawGrant) && peerSaw){if(Send(new Packet{kind="sawGrant",code=pendingSawGrant,left=peerSawLeft,token=peerSaw.Id}))pendingSawGrant="";return;}
                if(!string.IsNullOrEmpty(pendingRackRevoke)){if(Send(new Packet{kind="rackRevoke",code=pendingRackRevoke}))pendingRackRevoke="";return;}
                if(!string.IsNullOrEmpty(pendingRackGrant) && peerRackItem){
                    if(Send(new Packet{kind="rackGrant",code=pendingRackGrant,token=peerRackItem.Id,left=peerRackUsingLeft})){
#if FOUNDATION_CREW_TEST
                        Debug.Log("[Foundation] Rack host sent grant.");
#endif
                        pendingRackGrant="";
                    }
                    return;
                }

                if(roleDirty){Send(new Packet{kind="role",editor=crewEditor,epoch=crewEpoch});roleDirty=false;return;}
                if(pendingReply!=null){Send(new Packet{kind="reply",code=pendingReply});pendingReply=null;return;}
                if(TryTransmitCrewPose())return;
                if(CrewTime>=nextSnapshot && (sentRevision!=crewRevision || sentAccepted!=orderAccepted || sentSigned!=signedOrders)){
                    nextSnapshot=CrewTime+.35f;
                    Send(new Packet{kind="site",world=CaptureWorkshop(),revision=crewRevision,lights=lit,shutter=shutterPanel.activeSelf});
                    sentRevision=crewRevision;sentAccepted=orderAccepted;sentSigned=signedOrders;
                    sentMotion.Clear();return;
                }
                if(CrewTime>=nextMotion){
                    nextMotion=CrewTime+.30f;
                    var changed=new List<Movable>();
                    foreach(var piece in pieces.Concat(tools).Where(p=>p && p.gameObject.activeSelf)){
                        var t=piece.transform;
                        if(sentMotion.TryGetValue(piece.Id,out var last) && (last.position-t.position).sqrMagnitude<.000025f && Quaternion.Angle(last.rotation,t.rotation)<.8f)continue;
                        var id=piece.Id;
                        sentMotion[id]=new Pose(t.position,t.rotation);
                        changed.Add(new Movable{id=id,p=t.position,q=t.rotation});
                    }
                    if(changed.Count>0){
                        Send(new Packet{kind="move",motion=changed.ToArray()});
                        return;
                    }
                }
            }
            if(!Hosting)TryTransmitCrewPose();
        }

        // Real-time pose traffic stays ahead of periodic world/rigid-body snapshots.
        // Critical grants, revokes and role changes above are still ordered first.
        bool TryTransmitCrewPose()
        {
            if(CrewTime<nextPose)return false;
            bool sent=Send(new Packet{kind="pose",badge=badgeIndex,head=eyes.position,rotation=eyes.rotation,left=leftTracked,right=rightTracked,
                lh=leftAnchor.position,rh=rightAnchor.position,avatarEyeHeight=Mathf.Clamp(HeadInRig.y,.30f,2.7f),
                avatarCalibratedHeight=calibratedHeight,avatarSeated=seated,poseTime=Time.realtimeSinceStartupAsDouble});
            if(sent)nextPose=CrewTime+1f/15f;
            return sent;
        }

        static bool CanAcceptCrewPlacement(bool hosting,bool signedIn,bool editor,bool pose,bool rightTracked,
           float poseAge,int count,int epoch,int revision,int requestedEpoch,int requestedRevision)
        {
            return hosting && signedIn && editor && pose && rightTracked && poseAge>=0 && poseAge<=1f &&
                   count<400 && epoch==requestedEpoch && revision==requestedRevision;
        }
        bool ApplyGuestToolPlacement(Packet p)
        {
            var kind=(ToolKind)p.stock;
            if(p.version!=3 || !CanAcceptCrewPlacement(Hosting,authenticated,crewEditor,hasPose,peerRackRightTracked,
                CrewTime-peerRackPoseTime,0,crewEpoch,crewRevision,p.epoch,p.revision) ||
                !FinitePoint(p.point) || !InSite(p.point) || (peerRackRight-peerHead).sqrMagnitude>1.45f*1.45f ||
                !PaletteToolKinds.Contains(kind) || AvailablePaletteSlot(kind,true)<0 || !PaletteToolAt(kind,0))return false;
            var template=PaletteToolAt(kind,0).GetComponent<BoxCollider>();
            var delta=p.point-peerRackRight;
            if(!template || delta.sqrMagnitude<.01f || delta.sqrMagnitude>3.2f*3.2f ||
                (p.point-peerHead).sqrMagnitude>3.2f*3.2f)return false;
            var hit=AimCrewSurface(peerRackRight,delta);
            return hit.HasValue && (hit.Value.point-p.point).sqrMagnitude<=.12f*.12f &&
                CheckSpawnClearance(hit.Value,template.size,peerHead,3.2f,null,out var position,true) &&
                PlacePaletteTool(kind,true,position-template.center);
        }
        bool ApplyGuestMaterialPlacement(Packet p,bool relayWorkshopAuthorized=false)
        {
            if(p.version!=3 || !CanAcceptCrewPlacement(Hosting,authenticated,crewEditor,hasPose,peerRackRightTracked,
               CrewTime-peerRackPoseTime,pieces.Count,crewEpoch,crewRevision,p.epoch,p.revision) ||
               (peerRackRight-peerHead).sqrMagnitude>1.45f*1.45f ||
               !CanCrewPlaceSharedStock(p.stock,p.variant,relayWorkshopAuthorized) || !FinitePoint(p.point) || !InSite(p.point) ||
               !ResolveSpawnSelection(p.stock,p.variant,out var stock,out var size))return false;
            int quantity=p.quantity==0?1:p.quantity;
            if(quantity<1 || quantity>PaletteBatchLimit(stock) || pieces.Count+quantity>400)return false;
            var delta=p.point-peerRackRight;
            if(delta.sqrMagnitude<.01f || delta.sqrMagnitude>3.2f*3.2f ||
               (p.point-peerHead).sqrMagnitude>3.2f*3.2f)return false;
            Physics.SyncTransforms();
            var rayHit=AimCrewSurface(peerRackRight,delta);
            if(!rayHit.HasValue || (rayHit.Value.point-p.point).sqrMagnitude>.12f*.12f ||
               !CheckSpawnClearance(rayHit.Value,PaletteStackBox(size,quantity),peerHead,3.2f,null,out var centre,true))return false;
            var position=PaletteStackBase(centre,size,quantity);
            for(int i=0;i<quantity;i++)Spawn(stock,size,position+Vector3.up*PaletteStackStep(size)*i,Quaternion.identity);
            return true;
        }

        bool ApplyCrewEdit(Packet p)
        {
            if(!FinitePoint(p.point)||!InSite(p.point))return false;
            var delta=p.point-peerHead;
            if(delta.magnitude>3.2f || delta.sqrMagnitude<.01f)return false;
            var nearest=AimCrewSurface(peerHead,delta);
            if(!nearest.HasValue || (nearest.Value.point-p.point).sqrMagnitude>.04f)return false;
            var hit=nearest.Value;
            var target=hit.collider.GetComponentInParent<SiteObject>();
            if(target && (target.IsTool||target==held||target==leftHeld))return false;
            if(p.tool!="Move")selectedStock=null;
            switch(p.tool){
                case "Move":
                    if(!selectedStock || CrewTime>=selectionUntil){
                        selectedStock=null;
                        if(!CanGrab(target) || target.IsTool)return false;
                        selectedStock=target;selectionUntil=CrewTime+10;return true;
                    }
                    var stockToMove=selectedStock;selectedStock=null;
                    if(stockToMove==target || !CanGrab(stockToMove) || !pieces.Contains(stockToMove) ||
                        (stockToMove.transform.position-peerHead).sqrMagnitude>12.25f || hit.normal.y<.75f || OverUncuredFooting(hit.point))return false;
                    stockToMove.Body.position=hit.point+Vector3.up*(stockToMove.Extents.y*.5f+.015f);
                    stockToMove.Body.rotation=Quaternion.LookRotation(Facing(peerRotation));
                    stockToMove.Body.linearVelocity=Vector3.zero;stockToMove.Body.angularVelocity=Vector3.zero;
                    crewRevision++;return true;
                case "Brick":case "Timber":case "Steel":
                    if(pieces.Count>=400 || hit.normal.y<.75f || hit.collider==walker || OverUncuredFooting(hit.point))return false;
                    StockKind stock=p.tool=="Brick"?StockKind.Brick:p.tool=="Steel"?StockKind.Steel:StockKind.Timber;
                    var size=stock==StockKind.Brick?new Vector3(.2f,.065f,.1f):new Vector3(1.2f,.055f,.12f);
                    Spawn(stock,size,hit.point+Vector3.up*(size.y*.5f+.009f),Quaternion.identity);return true;
                case "Mark":return MarkAt(hit);
                case "Join":
                    if(!target)return false;

                    if(target.Stock==StockKind.Timber || IsSteelStock(target.Stock))return false; // No client shortcut around physical joining.
                    int links=joints.Count;JoinNear(target);return links<joints.Count;
                case "Dig":return hit.collider is TerrainCollider && Excavate(hit.point);
                default:return false;
            }
        }

        RaycastHit? AimCrewSurface(Vector3 origin,Vector3 delta)
        {
            int count=Physics.RaycastNonAlloc(origin,delta.normalized,rayBuffer,delta.magnitude+.14f,
                Physics.DefaultRaycastLayers & ~(1<<5),QueryTriggerInteraction.Ignore);
            RaycastHit? nearest=null;
            if(count==rayBuffer.Length)return null;
            for(int i=0;i<count;i++){
                var hit=rayBuffer[i];
                if(hit.collider!=walker && (!nearest.HasValue||hit.distance<nearest.Value.distance))nearest=hit;
            }
            return nearest;
        }
        void RequestCrewBuild(RaycastHit hit)
        {
            if(!authenticated || !crewEditor){Tell("Viewer access. The host can grant editing.");return;}

            if(!Send(new Packet{kind="edit",tool=CrewTools[crewTool],epoch=crewEpoch,revision=replicaRevision,point=hit.point}))
                Tell("Connection busy. Try that action again.");
        }

        void ApplyReplica(WorldData w)
        {
            if(replicaRevision<0)ResetWorkshop();
            SyncReplicaPaletteTools(w.PlacedTools);
            var present=new HashSet<string>();
            foreach(var p in w.Pieces){
                present.Add(p.Id);
                if(replica.TryGetValue(p.Id,out var old) && (old.Stock!=p.Stock || old.Extents!=p.Size || !SameCutFootprint(old.CutFootprint,p.CutFootprint) || !SameMetalCut(old.MetalCut,p.MetalCut) || old.Marks.Count>p.Marks.Count || !old.Marks.SequenceEqual(p.Marks.Take(old.Marks.Count)))){
                    RemoveReplica(old);old=null;
                }
                if(!old){
                    old=Spawn(p.Stock,p.Size,p.Position,p.Rotation,p.Id);ApplyCutFootprint(old,p.CutFootprint);ApplyMetalCut(old,p.MetalCut);
                    replica[p.Id]=old;old.Body.isKinematic=true;
                }
                if(old!=held && old!=leftHeld && !IsAssemblyFollower(old))old.transform.SetPositionAndRotation(p.Position,p.Rotation);old.WasCut=p.WasCut;
                old.SupplyUnits=p.SupplyUnits;old.BucketSoil=p.BucketSoil;old.MortarUnits=p.MortarUnits;RefreshMortarBucket(old);RefreshBrickMortar(old);RefreshAggregateFill(old);RestoreWheelbarrowCargo(old,p);RestoreWorkshopMachineCargo(old,p);old.PaintColour=p.PaintColour;RefreshPaintPot(old);RestorePaint(old,p.Paint);RestoreIncisions(old,p.Incisions);
                if(p.DrywallScored && !old.DrywallScored)SetDrywallScore(old,p.DrywallScoreX);
                for(int i=old.Marks.Count;i<p.Marks.Count;i++)AddMark(old,p.Marks[i]);
            }
            foreach(var removed in pieces.Where(p=>!present.Contains(p.Id)).ToArray())RemoveReplica(removed);
            joints.Clear();joints.AddRange(w.Joints);SyncReplicaWeldSeams(replica);
            int incomingDeposits=w.SoilDeposits?.Count??0;
            bool depositPrefix=soilDeposits.Count==0 || (w.SoilDeposits!=null &&
                soilDeposits.SequenceEqual(w.SoilDeposits.Take(soilDeposits.Count)));
            bool depositBeforeKnownCut=w.SoilDeposits!=null && incomingDeposits>soilDeposits.Count &&
                w.SoilDeposits[soilDeposits.Count].AfterExcavations<digs.Count;
            if(digs.Count>w.Excavations.Count || !digs.SequenceEqual(w.Excavations.Take(digs.Count)) ||
               !depositPrefix || !SurveyEarthworkPrefixMatches(w) || depositBeforeKnownCut || (digs.Count>0 && legacyEarthworkCuts!=LegacyEarthworkCount(w))){
                int res=soil.heightmapResolution;var h=new float[res,res];
                for(int z=0;z<res;z++)for(int x=0;x<res;x++)h[z,x]=.5f;
                soil.SetHeights(0,0,h);digs.Clear();ResetEarthwork();
            }
            ReplayEarthwork(w);
            ApplySurveyReplica(w.SurveyLines);

            signedOrders=w.SignedOrders;orderAccepted=w.OrderAccepted;
        }

        void SyncReplicaPaletteTools(List<ToolPlacementData> placements)
        {
            if(placements!=null)foreach(var saved in placements)PaletteToolAt(saved.Kind,saved.Slot,true);
            foreach(var tool in tools){
                if(!tool || !tool.PaletteManaged)continue;
                int slot=PaletteSlotOf(tool);
                var saved=placements?.Find(p=>p.Kind==tool.Tool && p.Slot==slot);
                if(saved==null){
                    if(tool==guestSaw)CancelGuestSaw();
                    tool.gameObject.SetActive(false);continue;
                }
                if(tool==guestSaw || tool.Id==guestRackItem)continue;
                tool.Body.isKinematic=true;tool.Body.detectCollisions=true;
                tool.transform.SetPositionAndRotation(saved.Position,saved.Rotation);
                tool.gameObject.SetActive(true);
            }
        }

        void SetCrewGarage(bool lights,bool closed)
        {
            SetGaragePracticalLights(lights);
            SetShutterTravel(closed?1f:0f);
        }

        void RemoveReplica(SiteObject item)
        {
            if(item.Id==guestRackItem || IsAssemblyFollower(item))CancelGuestRack();
            replica.Remove(item.Id);pieces.Remove(item);item.gameObject.SetActive(false);Destroy(item.gameObject);
        }
    }
}