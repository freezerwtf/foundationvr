using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const string CrewNamePref="Foundation.Profile.Name", CrewKeyPref="Foundation.Profile.Key";
        string crewPlayerName="",crewPlayerKey="",crewNameInput="",crewProfileMessage="",crewOwnerInput="";
        string remotePlayerName="";
        bool crewProfileLoaded,crewProfileOpen,crewProfileSkipped,crewReturnToJoin,crewOwnerEntry,remoteOwnerBadge;
        int crewShirt,crewPants,remoteShirt,remotePants;
        RelayWire crewProfileWire;
        bool crewProfileSent,crewRenaming,crewVerificationSent,crewVerifiedOwner,crewVerifiedPlus,crewPlusBadgeOptIn;
        RelayWire crewVerificationWire;
        float crewVerificationDeadline,crewVerifyAt,crewVerificationValidUntil,crewPlusValidUntil;
        long crewNextRenameAt,remotePlusBadgeUntil;
        bool IsVerifiedFoundationOwner=>crewVerifiedOwner && CrewTime<crewVerificationValidUntil;
        bool IsVerifiedFoundationPlus=>IsVerifiedFoundationOwner || (crewVerifiedPlus && CrewTime<crewVerificationValidUntil && CrewTime<crewPlusValidUntil);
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
        bool EnsureCrewProfileOnTitle()
        {
            LoadCrewProfile();
#if FOUNDATION_CREW_TEST
            if(!string.IsNullOrEmpty(crewTestSide))return false;
#endif
            if(crewPlayerName.Length>0 || crewProfileSkipped)return false;
            DrawCrewProfile();return true;
        }
        void OpenCrewProfile()=>OpenCrewProfilePage();
        void OpenCrewProfilePage(bool returnToJoin=false)
        {
            LoadCrewProfile();crewNameInput=crewPlayerName;crewProfileMessage="";crewOwnerInput="";
            crewOwnerEntry=false;crewRenaming=false;crewProfileOpen=true;crewReturnToJoin=returnToJoin;
            menuTab=8;DrawMenuPage();
        }
        void CloseCrewProfile(bool back)
        {
            crewProfileWire?.Dispose();crewProfileWire=null;pendingCrewSecret="";crewOwnerInput="";
            crewProfileOpen=false;crewProfileSkipped=back;crewOwnerEntry=false;crewRenaming=false;
            menuTab=crewReturnToJoin && !back?8:0;crewReturnToJoin=false;DrawMenuPage();
        }
        void BeginCrewRename()
        {
            if(crewProfileWire!=null)return;
            crewNameInput="";crewRenaming=true;crewProfileMessage="";DrawMenuPage();
        }
        void CancelCrewRename()
        {
            if(crewProfileWire!=null)return;
            crewNameInput=crewPlayerName;crewRenaming=false;crewProfileMessage="";DrawMenuPage();
        }
        void SubmitCrewProfile()
        {
            if(crewProfileWire!=null)return;
            if(crewNameInput.Length<3){crewProfileMessage="Enter at least 3 characters.";DrawMenuPage();return;}
            if(crewOwnerEntry && crewOwnerInput.Length!=32){crewProfileMessage="Enter the 32-character studio setup key.";DrawMenuPage();return;}
            if(!Uri.TryCreate(RelayAddress(),UriKind.Absolute,out var address) ||
               !(address.Scheme=="wss" || (address.Scheme=="ws" && address.IsLoopback))) {
                crewProfileMessage="Online service is unavailable.";DrawMenuPage();return;
            }
            pendingCrewSecret=crewOwnerEntry?crewOwnerInput:crewPlayerKey.Length>0?crewPlayerKey:PlayerPrefs.GetString("Foundation.Profile.Pending","");
            if(pendingCrewSecret.Length==0){
                pendingCrewSecret=NewCrewCredential();
                if(saveDirectory==null){PlayerPrefs.SetString("Foundation.Profile.Pending",pendingCrewSecret);PlayerPrefs.Save();}
            }
            crewVerificationWire?.Dispose();crewVerificationWire=null;
            crewProfileWire=new RelayWire(address);crewProfileUntil=CrewTime+10f;crewProfileSent=false;
            crewProfileMessage="Checking username...";DrawMenuPage();
        }
        void TickCrewProfile()
        {
            TickCrewVerification();
            if(crewProfileWire==null)return;
            try{
                if(CrewTime>crewProfileUntil)throw new TimeoutException("Could not reach the profile service. Try again or continue offline.");
                if(!crewProfileSent){
                    if(!crewProfileWire.Connect.IsCompleted)return;
                    crewProfileWire.Connect.GetAwaiter().GetResult();
                    var request=new RelayMessage{type="profile",version=2,playerName=crewNameInput,key=pendingCrewSecret,shirt=crewShirt,pants=crewPants,operation=crewRenaming?"rename":null,plusBadgeOptIn=crewPlusBadgeOptIn};
                    if(!crewProfileWire.Send(JsonUtility.ToJson(request)))throw new IOException("Profile service is unavailable.");
                    crewProfileSent=true;
                }
                string raw=crewProfileWire.Read();
                if(raw==null){if(crewProfileWire.Failure!=null)throw new IOException("Profile service is unavailable.");return;}
                var msg=JsonUtility.FromJson<RelayMessage>(raw);
                if(msg!=null && msg.type=="error")throw new IOException(msg.message??"Could not save profile.");
                if(msg==null || msg.type!="profile" || !SafeCrewName(msg.playerName) || !SafeCrewAccountId(msg.accountId))throw new IOException("Invalid profile response.");
                bool renamed=crewRenaming;
                ApplyCrewEntitlement(msg);crewPlayerKey=pendingCrewSecret;
                if(saveDirectory==null){PlayerPrefs.SetString(CrewNamePref,crewPlayerName);PlayerPrefs.SetString(CrewKeyPref,crewPlayerKey);PlayerPrefs.DeleteKey("Foundation.Profile.Pending");
                PlayerPrefs.SetInt("Foundation.Profile.Shirt",crewShirt);PlayerPrefs.SetInt("Foundation.Profile.Pants",crewPants);PlayerPrefs.Save();}
                if(!atTitle && !workshopPracticeActive)QueueAutomaticRelay();
                if(renamed){
                    crewProfileWire.Dispose();crewProfileWire=null;pendingCrewSecret="";
                    crewRenaming=false;crewNameInput=crewPlayerName;
                    crewProfileMessage="Username changed.";DrawMenuPage();
                }else CloseCrewProfile(false);
            }catch(Exception e){
                crewProfileWire.Dispose();crewProfileWire=null;pendingCrewSecret="";
                InvalidateCrewEntitlement();crewVerifyAt=CrewTime+6f;
                crewProfileMessage=e is IOException || e is TimeoutException?e.Message:"Could not reach the profile service. Try again or continue offline.";
                if(IsMainMenuOpen())DrawMenuPage();
            }
        }
        void ApplyCrewEntitlement(RelayMessage msg)
        {
            // This method is only used for a private response to a profile credential on the relay, not game payloads.
            crewPlayerName=msg.playerName;crewNextRenameAt=msg.nextRenameAt;crewPlusBadgeOptIn=msg.plusBadgeOptIn;
            crewVerifiedOwner=msg.ownerBadge;crewVerifiedPlus=msg.verifiedPlus;
            crewVerificationValidUntil=CrewTime+150f;
            long remaining=msg.plusExpiresAt-DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            crewPlusValidUntil=CrewTime+(float)Math.Max(0,Math.Min(remaining/1000d,150d));
            crewVerifyAt=CrewTime+90f;
        }
        void InvalidateCrewEntitlement()
        {
            crewVerifiedOwner=crewVerifiedPlus=false;crewVerificationValidUntil=crewPlusValidUntil=0;
        }
        void TickCrewVerification()
        {
            if(!crewProfileLoaded || string.IsNullOrEmpty(crewPlayerKey))return;
            if(crewVerificationWire==null){
                if(crewProfileWire!=null || CrewTime<crewVerifyAt)return;
                if(!Uri.TryCreate(RelayAddress(),UriKind.Absolute,out var address) ||
                   !(address.Scheme=="wss" || (address.Scheme=="ws" && address.IsLoopback))){
                    InvalidateCrewEntitlement();crewVerifyAt=CrewTime+45f;return;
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
                var raw=crewVerificationWire.Read();if(raw==null)return;
                var msg=JsonUtility.FromJson<RelayMessage>(raw);
                if(msg==null || msg.type!="profile" || !SafeCrewName(msg.playerName) || !SafeCrewAccountId(msg.accountId))throw new IOException();
                string previous=crewPlayerName;bool oldOwner=IsVerifiedFoundationOwner,oldPlus=IsVerifiedFoundationPlus;
                ApplyCrewEntitlement(msg);
                if(saveDirectory==null && previous!=crewPlayerName){
                    PlayerPrefs.SetString(CrewNamePref,crewPlayerName);PlayerPrefs.Save();
                }
                crewVerificationWire.Dispose();crewVerificationWire=null;
                if(IsMainMenuOpen() && (crewProfileOpen || oldOwner!=IsVerifiedFoundationOwner || oldPlus!=IsVerifiedFoundationPlus))DrawMenuPage();
            }catch{
                InvalidateCrewEntitlement();crewVerifyAt=CrewTime+45f;
                crewVerificationWire.Dispose();crewVerificationWire=null;
                if(IsMainMenuOpen() && crewProfileOpen)DrawMenuPage();
            }
        }
        static bool SafeCrewAccountId(string id)=>id!=null && id.Length==32 && id.All(c=>(c>='0'&&c<='9')||(c>='a'&&c<='f'));
        static bool SafeCrewName(string username)
        {
            bool AlphaNumber(char c)=>(c>='a'&&c<='z')||(c>='A'&&c<='Z')||(c>='0'&&c<='9');
            return !string.IsNullOrEmpty(username) && username.Length>=3 && username.Length<=20 &&
                AlphaNumber(username[0]) && username.All(c=>AlphaNumber(c) || c=='-' || c=='_' || c=='.');
        }
        void SetRemoteCrewProfile(RelayMessage msg)
        {
            remotePlayerName=SafeCrewName(msg.playerName)?msg.playerName:"";
            remoteOwnerBadge=remotePlayerName.Length>0 && msg.ownerBadge;remotePlusBadgeUntil=msg.plusBadgeUntil;
            int shirt=Mathf.Clamp(msg.shirt,0,CrewColours.Length-1),pants=Mathf.Clamp(msg.pants,0,CrewColours.Length-1);
            if(shirt!=remoteShirt || pants!=remotePants){remoteShirt=shirt;remotePants=pants;ApplyRemoteCrewClothes();}
        }
        string LocalCrewLabel=> string.IsNullOrEmpty(crewPlayerName)?"You":crewPlayerName+(IsVerifiedFoundationOwner?"  [Owner]":"")+(IsVerifiedFoundationPlus && crewPlusBadgeOptIn?"  [Plus]":"")+"  (You)";
        string RemoteCrewLabel=>string.IsNullOrEmpty(remotePlayerName)?"Guest":remotePlayerName+(remoteOwnerBadge?"  [Owner]":"")+(remotePlusBadgeUntil>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()?"  [Plus]":"");
        void QueueAutomaticRelay()
        {
#if FOUNDATION_CREW_TEST
            if(!string.IsNullOrEmpty(crewTestSide) && crewTestSide!="relayv2host")return;
#endif
            if(workshopPracticeActive || atTitle || CrewGuest || Hosting)return;
            LoadCrewProfile();
            if(crewPlayerKey.Length==0)return;
            crewAutoPending=true;crewAutoAt=CrewTime+.4f;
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
            Hosting||crewAutoPending?"Creating room...":"Waiting for online service";
        void OpenPlayers(){menuTab=8;crewProfileOpen=false;DrawMenuPage();}
        void DrawCrewProfile()
        {
            Fill(menuPage,"Profile background",0,0,800,438,UiInk);
            Label(menuPage,"Profile heading",crewRenaming?"Change username":crewPlayerName.Length==0?"Choose a player name":"Player profile",24,14,565,56,31,UiCream,FontStyle.Bold);
            UiButton(menuPage,"PROFILE BACK",629,22,146,46,()=>{if(crewRenaming)CancelCrewRename();else CloseCrewProfile(true);},
                display:crewPlayerName.Length==0?"Play offline":"Back");
            if(crewPlayerName.Length>0 && !crewRenaming){
                Label(menuPage,"Profile name",LocalCrewLabel,24,86,750,50,26,UiCream);
                Label(menuPage,"Profile colour help","Change how your character appears to other players.",24,140,746,44,18,UiMute);
                DrawCrewColours();
                long daysRemaining=(long)Math.Ceiling((crewNextRenameAt-DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())/86_400_000d);
                if(daysRemaining<=0)UiButton(menuPage,"RENAME PLAYER",24,310,238,39,BeginCrewRename,display:"Change username");
                else Label(menuPage,"Rename availability","Next rename in "+daysRemaining+(daysRemaining==1?" day":" days"),24,305,360,48,19,UiMute);
                if(IsVerifiedFoundationPlus || crewPlusBadgeOptIn)
                    UiButton(menuPage,"SHOW PLUS BADGE",396,310,378,39,()=>{
                        if(crewProfileWire!=null)return;
                        crewPlusBadgeOptIn=!crewPlusBadgeOptIn;crewProfileMessage="Save profile to apply.";DrawMenuPage();
                    },display:crewPlusBadgeOptIn?"Plus badge: On":"Plus badge: Off");
            }else{
                string label=crewOwnerEntry?(crewOwnerInput.Length==0?"Private studio setup key":new string('*',crewOwnerInput.Length)):
                    (crewNameInput.Length==0?"3–20 characters":crewNameInput);
                Fill(menuPage,"Name field",24,83,751,47,UiLine);
                Label(menuPage,"Profile input",label,36,85,727,43,22,UiCream);
                string[] rows=crewOwnerEntry?new[]{"0123456789","ABCDEF"}:new[]{"1234567890","QWERTYUIOP","ASDFGHJKL","ZXCVBNM_.-"};
                for(int row=0;row<rows.Length;row++)for(int col=0;col<rows[row].Length;col++) {
                    char key=rows[row][col];
                    string character=crewOwnerEntry?key.ToString():char.ToLowerInvariant(key).ToString();
                    UiButton(menuPage,"PROFILE KEY "+key,24+75*col,137+41*row,68,35,()=>{
                        if(crewProfileWire!=null)return;
                        if(crewOwnerEntry){if(crewOwnerInput.Length<32)crewOwnerInput+=key;}
                        else if(crewNameInput.Length<20)crewNameInput+=character;
                        crewProfileMessage="";DrawMenuPage();
                    },compact:true,display:key.ToString());
                }
                UiButton(menuPage,"PROFILE ERASE",513,310,262,38,()=>{
                    if(crewProfileWire!=null)return;
                    if(crewOwnerEntry && crewOwnerInput.Length>0)crewOwnerInput=crewOwnerInput.Substring(0,crewOwnerInput.Length-1);
                    if(!crewOwnerEntry && crewNameInput.Length>0)crewNameInput=crewNameInput.Substring(0,crewNameInput.Length-1);
                    DrawMenuPage();
                },compact:true,display:"Backspace");
                if(!crewRenaming)UiButton(menuPage,"STUDIO SETUP",24,310,237,38,()=>{
                    if(crewProfileWire!=null)return;
                    crewOwnerEntry=!crewOwnerEntry;crewOwnerInput="";
                    crewNameInput=crewOwnerEntry?"Freezer.wtf":"";crewProfileMessage="";DrawMenuPage();
                },compact:true,display:crewOwnerEntry?"Use a regular username":"Studio account setup");
                if(crewRenaming)Label(menuPage,"Name schedule",IsVerifiedFoundationPlus?"Plus members can rename every 15 days.":"You can rename once every 30 days.",24,309,470,40,17,UiMute);
            }
            Label(menuPage,"Profile status",crewProfileMessage,24,365,510,53,18,UiMute);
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
