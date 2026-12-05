using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const string CrewNamePref="Foundation.Profile.Name", CrewKeyPref="Foundation.Profile.Key", CrewPendingPref="Foundation.Profile.Pending";
        const string RelayVersionHelp="The multiplayer server is still on the older beta. Try again after the server is updated.";
        float crewRelayUpgradeUntil;
        bool CrewRelayNeedsUpgrade=>CrewTime<crewRelayUpgradeUntil;
        string crewPlayerName="",crewPlayerKey="",crewNameInput="",crewProfileMessage="";
        string remotePlayerName="";
        bool crewProfileLoaded,crewProfileOpen,crewLookupMissing,crewReturnToJoin,remoteOwnerBadge,remoteStaffBadge;
        int crewShirt,crewPants,remoteShirt,remotePants;
        RelayWire crewProfileWire;
        bool crewProfileSent,crewRecovering,crewRenaming,crewVerificationSent,crewVerifiedOwner;
        bool crewVerifiedStaff;
        RelayWire crewVerificationWire;
        float crewVerificationDeadline,crewVerifyAt,crewVerificationValidUntil;
        long crewNextRenameAt;
        bool IsVerifiedFoundationOwner=>crewVerifiedOwner && CrewTime<crewVerificationValidUntil &&
            Application.internetReachability!=NetworkReachability.NotReachable;
        bool IsVerifiedFoundationStaff=>crewVerifiedStaff && CrewTime<crewVerificationValidUntil &&
            Application.internetReachability!=NetworkReachability.NotReachable;
        float crewProfileUntil,crewAutoAt;
        bool crewAutoPending;
        static readonly string[] CrewColourNames={"Original","Brick red","Forest","Ocean","Slate","Sand"};
        static readonly Color[] CrewColours={Color.white,new Color(.92f,.31f,.24f),new Color(.38f,.77f,.44f),
            new Color(.40f,.65f,.96f),new Color(.57f,.60f,.66f),new Color(.97f,.78f,.51f)};
#if FOUNDATION_CREW_TEST
        int CrewProtocol=>string.IsNullOrEmpty(crewPlayerKey)?1:2;
#else
        const int CrewProtocol=2;
#endif
        void LoadCrewProfile()
        {
            if(crewProfileLoaded)return;
            crewProfileLoaded=true;
#if FOUNDATION_CREW_TEST
            if(!string.IsNullOrEmpty(crewTestSide))return;
#endif
            crewPlayerName=PlayerPrefs.GetString(CrewNamePref,"");
            crewPlayerKey=PlayerPrefs.GetString(CrewKeyPref,"");
            if(!SafeCrewCredential(crewPlayerKey))crewPlayerKey="";
            if(!SafeCrewName(crewPlayerName))crewPlayerName="";
            crewShirt=Mathf.Clamp(PlayerPrefs.GetInt("Foundation.Profile.Shirt"),0,CrewColours.Length-1);
            crewPants=Mathf.Clamp(PlayerPrefs.GetInt("Foundation.Profile.Pants"),0,CrewColours.Length-1);
            crewNameInput=crewPlayerName;
        }
        static string NewCrewCredential()
        {
            var secret=new byte[32];
            using(var random=RandomNumberGenerator.Create())random.GetBytes(secret);
            return BitConverter.ToString(secret).Replace("-","");
        }
        string pendingCrewSecret="";
        bool CrewTitleTestBypass
        {
            get {
#if FOUNDATION_CREW_TEST
                return !string.IsNullOrEmpty(crewTestSide);
#else
                return false;
#endif
            }
        }
        bool CrewProfileVerifiedForPlay => CrewTitleTestBypass ||
            (SafeCrewName(crewPlayerName) && SafeCrewCredential(crewPlayerKey) && CrewTime<crewVerificationValidUntil &&
             Application.internetReachability!=NetworkReachability.NotReachable);
        bool RequireCrewProfileForTitleWorld()
        {
            if(!atTitle || CrewProfileVerifiedForPlay)return true;
            menuTab=0;DrawMenuPage();return false;
        }
        bool EnsureCrewProfileOnTitle()
        {
            LoadCrewProfile();
            if(CrewProfileVerifiedForPlay)return false;
            if(crewLookupMissing || !SafeCrewName(crewPlayerName) || !SafeCrewCredential(crewPlayerKey)){
                DrawCrewProfile();return true;
            }
            Fill(menuPage,"Connection card",105,72,590,295,UiInk);
            Label(menuPage,"Online heading","Connect to Foundation",130,92,545,54,32,UiCream,FontStyle.Bold);
            string status=Application.internetReachability==NetworkReachability.NotReachable
                ?"Connect your headset to the internet to verify your username."
                : crewVerificationWire!=null?"Verifying "+crewPlayerName+"â€¦"
                : !string.IsNullOrEmpty(crewProfileMessage)?crewProfileMessage:
                "Your username must be verified online before you enter a world.";
            Label(menuPage,"Online status",status,130,153,530,86,19,UiMute);
            if(crewVerificationWire==null)UiButton(menuPage,"RETRY PROFILE",130,260,247,47,()=>{
                crewVerifyAt=CrewTime;crewProfileMessage="";TickCrewVerification();DrawMenuPage();
            },true,display:"Retry connection");
            UiButton(menuPage,"EXIT",436,260,224,47,Application.Quit,display:"Exit");
            return true;
        }
        void OpenCrewProfile()=>OpenCrewProfilePage();
        void OpenCrewProfilePage(bool returnToJoin=false)
        {
            LoadCrewProfile();crewNameInput=crewPlayerName;crewProfileMessage=CrewRelayNeedsUpgrade?RelayVersionHelp:"";
            ClearCrewMetaRequest();crewRecovering=false;crewRenaming=false;crewProfileOpen=true;crewReturnToJoin=returnToJoin;
            menuTab=8;DrawMenuPage();
        }
        void CloseCrewProfile(bool back)
        {
            crewProfileWire?.Dispose();crewProfileWire=null;pendingCrewSecret="";ClearCrewMetaRequest();
            crewProfileOpen=false;crewRecovering=false;crewRenaming=false;
            menuTab=crewReturnToJoin && !back?8:0;crewReturnToJoin=false;DrawMenuPage();
        }
        void BeginCrewRename()
        {
            if(CrewProfileRequestBusy)return;
            crewNameInput="";crewRenaming=true;crewProfileMessage="";DrawMenuPage();
        }
        void CancelCrewRename()
        {
            if(crewProfileWire!=null)return;
            crewNameInput=crewPlayerName;crewRenaming=false;crewProfileMessage="";DrawMenuPage();
        }
        static bool SafeCrewCredential(string key)=>key!=null && key.Length>=32 && key.Length<=64 &&
            key.All(c=>(c>='0' && c<='9') || (c>='A' && c<='F'));
        string LocalCrewRecoveryKey()=>SafeCrewCredential(crewPlayerKey)?crewPlayerKey:PlayerPrefs.GetString(CrewPendingPref,"");
        void RecoverCrewProfile()
        {
            if(CrewProfileRequestBusy || !SafeCrewCredential(LocalCrewRecoveryKey()))return;
            StartCrewProfileRequest(true);
        }
        void SubmitCrewProfile()
        {
            if(CrewProfileRequestBusy)return;
            if(!SafeCrewName(crewNameInput)){crewProfileMessage="Use 3-20 letters, numbers, dots, dashes or underscores. Start with a letter or number.";DrawMenuPage();return;}
            StartCrewProfileRequest(false);
        }
        void StartCrewProfileRequest(bool recover)
        {
            if(crewProfileWire!=null)return;
            if(!Uri.TryCreate(RelayAddress(),UriKind.Absolute,out var address) ||
               !(address.Scheme=="wss" || (!crewMetaLinkRequest && address.Scheme=="ws" && address.IsLoopback))) {
                crewProfileMessage="This build has no username server configured.";DrawMenuPage();return;
            }
            crewRecovering=recover;pendingCrewSecret=LocalCrewRecoveryKey();
            if(!SafeCrewCredential(pendingCrewSecret)){
                if(recover){crewRecovering=false;return;}
                pendingCrewSecret=NewCrewCredential();
                if(saveDirectory==null){PlayerPrefs.SetString(CrewPendingPref,pendingCrewSecret);PlayerPrefs.Save();}
            }
            crewVerificationWire?.Dispose();crewVerificationWire=null;
            crewProfileWire=new RelayWire(address);crewProfileUntil=CrewTime+10f;crewProfileSent=false;
            crewProfileMessage=crewMetaLinkRequest?"Linking to Foundation securely...":recover?"Recovering your profile...":"Checking username...";
            DrawMenuPage();
        }
        void TickCrewProfile()
        {
            TickCrewMetaProof();TickCrewVerification();
            if(crewProfileWire==null)return;
            try{
                if(CrewTime>crewProfileUntil)throw new TimeoutException("Could not reach the profile service.");
                if(!crewProfileSent){
                    if(!crewProfileWire.Connect.IsCompleted)return;
                    crewProfileWire.Connect.GetAwaiter().GetResult();
                    if(!crewProfileWire.Send(CrewProfilePayload()))throw new IOException("Profile service is unavailable.");
                    crewProfileSent=true;
                }
                string raw=crewProfileWire.Read();
                if(raw==null){if(crewProfileWire.Failure!=null)throw crewProfileWire.Failure;return;}
                var msg=JsonUtility.FromJson<RelayMessage>(raw);
                if(msg!=null && msg.type=="error")throw new ProfileRequestRejected(msg.message);
                if(msg==null || msg.type!="profile" || !SafeCrewName(msg.playerName) || !SafeCrewAccountId(msg.accountId))throw new IOException("Invalid profile response.");
                bool renamed=crewRenaming,linked=crewMetaLinkRequest;
                var meta=JsonUtility.FromJson<MetaProfileFlags>(raw);
                if(linked && (meta==null || !meta.metaLinked))throw new IOException("Account linking was not confirmed.");
                if(crewRecovering || linked){
                    crewShirt=Mathf.Clamp(msg.shirt,0,CrewColours.Length-1);crewPants=Mathf.Clamp(msg.pants,0,CrewColours.Length-1);
                }
                ApplyCrewEntitlement(msg,meta);
                crewPlayerKey=pendingCrewSecret;
                if(saveDirectory==null){PlayerPrefs.SetString(CrewNamePref,crewPlayerName);PlayerPrefs.SetString(CrewKeyPref,crewPlayerKey);PlayerPrefs.DeleteKey(CrewPendingPref);
                PlayerPrefs.SetInt("Foundation.Profile.Shirt",crewShirt);PlayerPrefs.SetInt("Foundation.Profile.Pants",crewPants);PlayerPrefs.Save();}
                if(!atTitle && !workshopPracticeActive)QueueAutomaticRelay();
                if(renamed || linked && crewProfileOpen){
                    crewProfileWire.Dispose();crewProfileWire=null;pendingCrewSecret="";ClearCrewMetaRequest();
                    crewRenaming=false;crewNameInput=crewPlayerName;
                    crewProfileMessage=linked?"Meta account linked.":"Username changed.";DrawMenuPage();
                }else CloseCrewProfile(false);
            }catch(Exception e){
                crewProfileWire.Dispose();crewProfileWire=null;pendingCrewSecret="";
                bool wasRecovering=crewRecovering,wasLinking=crewMetaLinkRequest;crewRecovering=false;ClearCrewMetaRequest();
                InvalidateCrewEntitlement();
                if(RelayWire.IsVersionMismatch(e)){NoteRelayVersionMismatch();crewProfileMessage=RelayVersionHelp;}
                else{
                    crewVerifyAt=CrewTime+6f;
                    crewProfileMessage=e is ProfileRequestRejected rejected
                        ? (wasRecovering && rejected.ServerMessage.StartsWith("Profile not found",StringComparison.Ordinal)
                            ?"No online profile was saved on this headset. Choose a username to continue.":
                            wasLinking && rejected.ServerMessage.StartsWith("Unsupported player profile",StringComparison.Ordinal)
                                ?"The username server has not enabled Meta account linking yet.":rejected.ServerMessage)
                        : RelayWire.ExplainFailure(e,"username server",Application.internetReachability!=NetworkReachability.NotReachable);
                }
                if(IsMainMenuOpen())DrawMenuPage();
            }
        }
        sealed class ProfileRequestRejected : Exception
        {
            public readonly string ServerMessage;
            public ProfileRequestRejected(string message)
            {
                if(string.IsNullOrWhiteSpace(message) || message.Length>180 || message.Any(char.IsControl))
                    ServerMessage="The server could not save this profile.";
                else ServerMessage=message;
            }
        }
        void NoteRelayVersionMismatch()
        {
            crewRelayUpgradeUntil=CrewTime+120f;
            crewVerifyAt=crewRelayUpgradeUntil;
        }
        void ApplyCrewEntitlement(RelayMessage msg,MetaProfileFlags meta)
        {
            // This method is only used for a private response to a profile credential on the relay, not game payloads.
            crewLookupMissing=false;crewProfileMessage="";crewRelayUpgradeUntil=0;crewPlayerName=msg.playerName;crewNextRenameAt=msg.nextRenameAt;
            crewMetaLinked=meta?.metaLinked==true;
            crewVerifiedOwner=crewMetaLinked && msg.ownerBadge;
            crewVerifiedStaff=crewMetaLinked && msg.staffBadge;
            crewVerificationValidUntil=CrewTime+150f;
            crewVerifyAt=CrewTime+90f;
        }
        void InvalidateCrewEntitlement()
        {
            crewVerifiedOwner=crewVerifiedStaff=crewMetaLinked=false;crewVerificationValidUntil=0;
        }
        void TickCrewVerification()
        {
            if(!crewProfileLoaded || crewLookupMissing || string.IsNullOrEmpty(crewPlayerKey))return;
            if(Application.internetReachability==NetworkReachability.NotReachable){
                bool wasVerified=crewVerificationValidUntil>CrewTime;
                InvalidateCrewEntitlement();
                crewVerificationWire?.Dispose();crewVerificationWire=null;crewVerifyAt=CrewTime;
                if(wasVerified && IsMainMenuOpen())DrawMenuPage();
                return;
            }
            if(crewVerificationWire==null){
                if(CrewProfileRequestBusy || CrewTime<crewVerifyAt)return;
                if(!Uri.TryCreate(RelayAddress(),UriKind.Absolute,out var address) ||
                   !(address.Scheme=="wss" || (address.Scheme=="ws" && address.IsLoopback))){
                InvalidateCrewEntitlement();crewVerifyAt=CrewTime+45f;crewProfileMessage="This build has no username server configured.";if(atTitle && IsMainMenuOpen())DrawMenuPage();return;
                }
                crewVerificationWire=new RelayWire(address);crewVerificationSent=false;crewVerificationDeadline=CrewTime+10f;
            }
            try{
                if(CrewTime>crewVerificationDeadline)throw new TimeoutException();
                if(!crewVerificationSent){
                    if(!crewVerificationWire.Connect.IsCompleted)return;
                    crewVerificationWire.Connect.GetAwaiter().GetResult();
                    if(!crewVerificationWire.Send(JsonUtility.ToJson(new RelayMessage{type="profile",version=2,operation="lookup",key=crewPlayerKey})))throw new IOException();
                    crewVerificationSent=true;
                }
                var raw=crewVerificationWire.Read();
                if(raw==null){if(crewVerificationWire.Failure!=null)throw crewVerificationWire.Failure;return;}
                var msg=JsonUtility.FromJson<RelayMessage>(raw);
                if(msg!=null && msg.type=="error")throw new ProfileRequestRejected(msg.message);
                if(msg==null || msg.type!="profile" || !SafeCrewName(msg.playerName) || !SafeCrewAccountId(msg.accountId))throw new IOException();
                bool wasVerified=CrewProfileVerifiedForPlay;
                string previous=crewPlayerName;bool oldOwner=IsVerifiedFoundationOwner,oldStaff=IsVerifiedFoundationStaff;
                ApplyCrewEntitlement(msg,JsonUtility.FromJson<MetaProfileFlags>(raw));
                if(saveDirectory==null && previous!=crewPlayerName){
                    PlayerPrefs.SetString(CrewNamePref,crewPlayerName);PlayerPrefs.Save();
                }
                crewVerificationWire.Dispose();crewVerificationWire=null;
                if(IsMainMenuOpen() && (atTitle && !wasVerified || crewProfileOpen || oldOwner!=IsVerifiedFoundationOwner || oldStaff!=IsVerifiedFoundationStaff))DrawMenuPage();
            }catch(Exception e){
                bool formerStaff=crewVerifiedStaff;
                InvalidateCrewEntitlement();
                if(RelayWire.IsVersionMismatch(e)){
                    NoteRelayVersionMismatch();crewProfileMessage=RelayVersionHelp;
                }else{
                    crewVerifyAt=CrewTime+45f;
                    crewLookupMissing=e is ProfileRequestRejected missing && missing.ServerMessage.StartsWith("Profile not found",StringComparison.Ordinal);
                    crewProfileMessage=crewLookupMissing?"This headset has no active online profile. Choose a username to continue.":e is ProfileRequestRejected refusedProfile?refusedProfile.ServerMessage:RelayWire.ExplainFailure(e,"username server",Application.internetReachability!=NetworkReachability.NotReachable);
                }
                crewVerificationWire.Dispose();crewVerificationWire=null;
                if(IsMainMenuOpen() && (atTitle || crewProfileOpen || formerStaff))DrawMenuPage();
            }
        }
        static bool SafeCrewAccountId(string id)=>id!=null && id.Length==32 && id.All(c=>(c>='0'&&c<='9')||(c>='a'&&c<='f'));
        static bool SafeCrewName(string username)
        {
            bool AlphaNumber(char c)=>(c>='a'&&c<='z')||(c>='A'&&c<='Z')||(c>='0'&&c<='9');
            return !string.IsNullOrEmpty(username) && username.Length>=3 && username.Length<=20 &&
                AlphaNumber(username[0]) && username.All(c=>AlphaNumber(c) || c=='-' || c=='_' || c=='.');
        }
        void ClearRemoteCrewBadges(){remoteOwnerBadge=false;remoteStaffBadge=false;}
        void SetRemoteCrewProfile(RelayMessage msg)
        {
            remotePlayerName=SafeCrewName(msg.playerName)?msg.playerName:"";
            remoteOwnerBadge=remotePlayerName.Length>0 && msg.ownerBadge;
            remoteStaffBadge=remotePlayerName.Length>0 && msg.staffBadge;
            int shirt=Mathf.Clamp(msg.shirt,0,CrewColours.Length-1),pants=Mathf.Clamp(msg.pants,0,CrewColours.Length-1);
            if(shirt!=remoteShirt || pants!=remotePants){remoteShirt=shirt;remotePants=pants;ApplyRemoteCrewClothes();}
        }
        string LocalCrewLabel=> string.IsNullOrEmpty(crewPlayerName)?"You":crewPlayerName+(IsVerifiedFoundationOwner?"  [Owner]":"")+(IsVerifiedFoundationStaff?"  [STAFF]":"")+"  (You)";
        string RemoteCrewLabel=>string.IsNullOrEmpty(remotePlayerName)?"Guest":remotePlayerName+(remoteOwnerBadge?"  [Owner]":"")+(remoteStaffBadge?"  [STAFF]":"");
        void QueueAutomaticRelay()
        {
#if FOUNDATION_CREW_TEST
            if(!string.IsNullOrEmpty(crewTestSide) && crewTestSide!="relayv2host")return;
#endif
            if(workshopPracticeActive || atTitle || CrewGuest || Hosting)return;
            LoadCrewProfile();
            if(crewPlayerKey.Length==0)return;
            crewAutoPending=true;crewAutoAt=Mathf.Max(CrewTime+.4f,crewRelayUpgradeUntil);
        }
        void TickAutomaticRelay()
        {
            if(atTitle || CrewGuest || workshopPracticeActive){crewAutoPending=false;return;}
            if(crewAutoPending && relay==null && !Hosting && CrewTime>=crewAutoAt){
                crewAutoPending=false;BeginRelay(true);
            }
        }
        void RegenerateCrewJoinCode()=>RelayModerate("rotate");
        bool CanRegenerateCrewJoinCode=>relayHost && !string.IsNullOrEmpty(crewCode);
        string CrewJoinCodeLabel=>CanRegenerateCrewJoinCode?crewCode:
            CrewGuest?"Visiting a workshop":workshopPracticeActive?"Practice is offline":crewPlayerKey.Length==0?"Choose an online username":
            CrewRelayNeedsUpgrade?"Server update needed":Hosting||crewAutoPending?"Creating room...":"Waiting for online service";
        void OpenPlayers(){menuTab=8;crewProfileOpen=false;DrawMenuPage();}
        void DrawCrewProfile()
        {
            Fill(menuPage,"Profile background",0,0,800,438,UiInk);
            bool choosingName=crewLookupMissing || !SafeCrewName(crewPlayerName) || !SafeCrewCredential(crewPlayerKey);
            Label(menuPage,"Profile heading",crewRenaming?"Change username":choosingName?"Choose a player name":"Player profile",24,14,565,56,31,UiCream,FontStyle.Bold);
            if(crewRenaming || (!atTitle || !choosingName && CrewProfileVerifiedForPlay) && crewProfileOpen)
                UiButton(menuPage,"PROFILE BACK",629,22,146,46,()=>{if(crewRenaming)CancelCrewRename();else CloseCrewProfile(true);},display:"Back");
            else if(atTitle && choosingName)
                UiButton(menuPage,"EXIT",629,22,146,46,Application.Quit,display:"Exit");
            if(!choosingName && !crewRenaming){
                Label(menuPage,"Profile name",LocalCrewLabel,24,86,750,50,26,UiCream);
                Label(menuPage,"Profile colour help","Change how your character appears to other players.",24,140,746,44,18,UiMute);
                DrawCrewColours();
                UiButton(menuPage,"OPEN WARDROBE",396,310,378,39,OpenFoundationWardrobe,display:"Wardrobe");
                long daysRemaining=(long)Math.Ceiling((crewNextRenameAt-DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())/86_400_000d);
                if(daysRemaining<=0)UiButton(menuPage,"RENAME PLAYER",24,310,238,39,BeginCrewRename,display:"Change username");
                else Label(menuPage,"Rename availability","Next rename in "+daysRemaining+(daysRemaining==1?" day":" days"),24,305,360,48,19,UiMute);
            }else{
                string label=crewNameInput.Length==0?"3-20 characters":crewNameInput;
                Fill(menuPage,"Name field",24,83,751,47,UiLine);
                Label(menuPage,"Profile input",label,36,85,727,43,22,UiCream);
                string[] rows={"1234567890","QWERTYUIOP","ASDFGHJKL","ZXCVBNM_.-"};
                for(int row=0;row<rows.Length;row++)for(int col=0;col<rows[row].Length;col++) {
                    char key=rows[row][col];
                    string character=char.ToLowerInvariant(key).ToString();
                    UiButton(menuPage,"PROFILE KEY "+key,24+75*col,137+41*row,68,35,()=>{
                        if(CrewProfileRequestBusy)return;
                        if(crewNameInput.Length<20)crewNameInput+=character;
                        crewProfileMessage="";DrawMenuPage();
                    },compact:true,display:key.ToString());
                }
                UiButton(menuPage,"PROFILE ERASE",513,310,262,38,()=>{
                    if(CrewProfileRequestBusy)return;
                    if(crewNameInput.Length>0)crewNameInput=crewNameInput.Substring(0,crewNameInput.Length-1);
                    DrawMenuPage();
                },compact:true,display:"Backspace");
                if(!crewRenaming && SafeCrewCredential(LocalCrewRecoveryKey()))
                    UiButton(menuPage,"PROFILE RECOVER",24,310,468,38,RecoverCrewProfile,compact:true,
                        display:"Recover the profile on this headset");
                if(crewRenaming)Label(menuPage,"Name schedule","Renames follow the cooldown shown in your profile.",24,309,470,40,17,UiMute);
            }
            bool offerMetaLink=FoundationMetaLinkAvailable && !crewRenaming && !crewMetaLinked && !CrewProfileRequestBusy;
            string status=string.IsNullOrEmpty(crewProfileMessage) && crewMetaLinked && !crewRenaming?"Meta account linked":crewProfileMessage;
            Label(menuPage,"Profile status",status,24,356,offerMetaLink?330:510,67,16,UiMute);
            if(offerMetaLink)
                UiButton(menuPage,"LINK META PROFILE",366,367,169,47,()=>BeginCrewMetaProof(choosingName),display:"Link Meta account");
            UiButton(menuPage,"SAVE PROFILE",545,367,230,47,SubmitCrewProfile,true,display:crewRenaming?"Change username":"Save profile");
        }
        void DrawCrewColours()
        {
            Label(menuPage,"Shirt heading","Shirt colour",24,191,170,39,20,UiCream);
            Label(menuPage,"Trousers heading","Trouser colour",24,250,170,39,20,UiCream);
            for(int i=0;i<CrewColours.Length;i++){
                int colour=i;
                UiButton(menuPage,"SHIRT "+i,195+97*i,191,92,39,()=>{crewShirt=colour;DrawMenuPage();},i==crewShirt,compact:true,display:CrewColourNames[i]);
                UiButton(menuPage,"PANTS "+i,195+97*i,250,92,39,()=>{crewPants=colour;DrawMenuPage();},i==crewPants,compact:true,display:CrewColourNames[i]);
            }
        }
    }
}
