using System;
using System.Globalization;
using System.Linq;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR && FOUNDATION_META_IDENTITY
using Oculus.Platform;
#endif

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const string FoundationMetaAppId = "1407756639095581";
        [Serializable] sealed class MetaLinkRequest
        {
            public int version=2;
            public string type="profile", operation="meta_link", key, playerName, metaUserId, metaNonce;
            public int shirt, pants;
        }
        [Serializable] sealed class MetaProfileFlags
        {
            public bool metaLinked=false;
        }
        bool crewMetaLinked, crewMetaProofPending, crewMetaLinkRequest;
        int crewMetaProofGeneration;
        float crewMetaProofUntil;
        string crewMetaId="", crewMetaNonce="", crewMetaName="";
        bool CrewProfileRequestBusy => crewMetaProofPending || crewProfileWire!=null;
#if UNITY_ANDROID && !UNITY_EDITOR && FOUNDATION_META_IDENTITY
        const bool FoundationMetaLinkAvailable=true;
        Action<bool> metaPlatformListeners;
        float metaPlatformDeadline;
        int metaPlatformGeneration;
        void WithFoundationMetaPlatform(Action<bool> listener)
        {
            try {
                if(Core.IsInitialized() && metaPlatformListeners==null){listener(true);return;}
                if(metaPlatformListeners!=null){metaPlatformListeners+=listener;return;}
                metaPlatformListeners=listener;metaPlatformDeadline=CrewTime+12f;
                int id=++metaPlatformGeneration;
                if(PlatformSettings.MobileAppID!=FoundationMetaAppId){FinishFoundationMetaPlatform(id,false);return;}
                var start=Core.AsyncInitialize();
                if(start==null){FinishFoundationMetaPlatform(id,false);return;}
                start.OnComplete(result=>FinishFoundationMetaPlatform(id,!result.IsError));
            } catch(Exception) {
                if(metaPlatformListeners!=null)FinishFoundationMetaPlatform(metaPlatformGeneration,false);
                else listener(false);
            }
        }
        void FinishFoundationMetaPlatform(int id,bool ready)
        {
            if(id!=metaPlatformGeneration || metaPlatformListeners==null)return;
            var listeners=metaPlatformListeners;metaPlatformListeners=null;
            foreach(Action<bool> listener in listeners.GetInvocationList()){
                try{listener(ready);}catch(Exception){/* UI requests also have their own deadlines. */}
            }
        }
        void RequestFoundationMetaProof(int generation)
        {
            const string failure="Could not verify the Meta account on this headset. Open Foundation from your eligible Meta installation and try again.";
            WithFoundationMetaPlatform(ready=>{
                if(!CurrentCrewMetaProof(generation))return;
                if(!ready){FailCrewMetaProof(generation,failure);return;}
                try {
                    var entitled=Entitlements.GetIsViewerEntitled();
                    if(entitled==null){FailCrewMetaProof(generation,failure);return;}
                    entitled.OnComplete(result=>{
                        if(!CurrentCrewMetaProof(generation))return;
                        if(result.IsError){FailCrewMetaProof(generation,failure);return;}
                        try {
                            var user=Users.GetLoggedInUser();
                            if(user==null){FailCrewMetaProof(generation,failure);return;}
                            user.OnComplete(viewer=>{
                                if(!CurrentCrewMetaProof(generation))return;
                                if(viewer.IsError || viewer.Data==null || viewer.Data.ID==0){FailCrewMetaProof(generation,failure);return;}
                                try {
                                    string id=viewer.Data.ID.ToString(CultureInfo.InvariantCulture);
                                    var proof=Users.GetUserProof();
                                    if(proof==null){FailCrewMetaProof(generation,failure);return;}
                                    proof.OnComplete(value=>{
                                        if(!CurrentCrewMetaProof(generation))return;
                                        if(value.IsError || value.Data==null){FailCrewMetaProof(generation,failure);return;}
                                        CompleteCrewMetaProof(generation,id,value.Data.Value);
                                    });
                                }catch(Exception){FailCrewMetaProof(generation,failure);}
                            });
                        }catch(Exception){FailCrewMetaProof(generation,failure);}
                    });
                }catch(Exception){FailCrewMetaProof(generation,failure);}
            });
        }
#else
        const bool FoundationMetaLinkAvailable=false;
        void RequestFoundationMetaProof(int generation) =>
            FailCrewMetaProof(generation,"Meta account linking is not enabled in this build.");
#endif
        bool CurrentCrewMetaProof(int generation) => this && crewMetaProofPending && crewMetaProofGeneration==generation;
        void BeginCrewMetaProof(bool choosingName)
        {
            if(!FoundationMetaLinkAvailable || CrewProfileRequestBusy || crewRenaming || crewMetaLinked)return;
            if(Application.internetReachability==NetworkReachability.NotReachable){
                crewProfileMessage="Go online to link your Meta account.";DrawMenuPage();return;
            }
            if(choosingName && !SafeCrewName(crewNameInput)){
                crewProfileMessage="Enter a valid player name before linking.";DrawMenuPage();return;
            }
            // The current Meta user must consent via the explicit profile button. Never send a handle.
            crewMetaName=choosingName?crewNameInput:"";
            crewMetaProofPending=true;crewMetaProofUntil=CrewTime+20f;
            crewProfileMessage="Verifying the Meta account on this headset...";
            DrawMenuPage();
            RequestFoundationMetaProof(++crewMetaProofGeneration);
        }
        void TickCrewMetaProof()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && FOUNDATION_META_IDENTITY
            if(metaPlatformListeners!=null && CrewTime>=metaPlatformDeadline)
                FinishFoundationMetaPlatform(metaPlatformGeneration,false);
#endif
            if(crewMetaProofPending && CrewTime>=crewMetaProofUntil)
                FailCrewMetaProof(crewMetaProofGeneration,"Meta verification timed out. Try again for a fresh proof.");
        }
        void FailCrewMetaProof(int generation,string message)
        {
            if(!CurrentCrewMetaProof(generation))return;
            ClearCrewMetaRequest();crewProfileMessage=message;
            if(IsMainMenuOpen())DrawMenuPage();
        }
        void CompleteCrewMetaProof(int generation,string id,string nonce)
        {
            if(!CurrentCrewMetaProof(generation))return;
            if(string.IsNullOrEmpty(id) || id.Length>20 || id.Any(c=>c<'0' || c>'9') ||
                string.IsNullOrEmpty(nonce) || nonce.Length>1800 || nonce.Any(c=>c<'!' || c>'~')){
                FailCrewMetaProof(generation,"Meta returned an unusable account proof. Try again.");return;
            }
            crewMetaProofPending=false;crewMetaLinkRequest=true;crewMetaId=id;crewMetaNonce=nonce;
            StartCrewProfileRequest(false);
            if(crewProfileWire==null)ClearCrewMetaRequest();
        }
        void ClearCrewMetaRequest()
        {
            crewMetaProofGeneration++;crewMetaProofPending=false;crewMetaLinkRequest=false;
            crewMetaId=crewMetaNonce=crewMetaName="";
        }
        string CrewProfilePayload()
        {
            if(!crewMetaLinkRequest)
                return JsonUtility.ToJson(new RelayMessage{type="profile",version=2,
                    playerName=crewRecovering?null:crewNameInput,key=pendingCrewSecret,shirt=crewShirt,pants=crewPants,
                    operation=crewRecovering?"lookup":crewRenaming?"rename":null});
            var request=new MetaLinkRequest{key=pendingCrewSecret,playerName=string.IsNullOrEmpty(crewMetaName)?null:crewMetaName,metaUserId=crewMetaId,
                metaNonce=crewMetaNonce,shirt=crewShirt,pants=crewPants};
            // This proof is one-time. No storage, retries, or diagnostic logging.
            crewMetaId=crewMetaNonce="";
            return JsonUtility.ToJson(request);
        }
    }
}
