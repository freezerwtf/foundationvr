using System;

using System.IO;

using UnityEngine;



namespace Freezer.Foundation

{

    public sealed partial class FoundationWorld

    {

        Transform remoteWorkerRoot;
        RiggedWorkshopBody remoteWorker;
        Renderer remoteJacket;
        MaterialPropertyBlock remoteJacketTint;

        void ApplyPeerPose(Packet p)

        {

            if(!FinitePoint(p.head)||!Unit(p.rotation)||!InSite(p.head)||

                (p.left && !FinitePoint(p.lh))||(p.right && !FinitePoint(p.rh)))throw new InvalidDataException();

            peerHead=p.head;hasPose=true;peerRackPoseTime=CrewTime;peerRackLeftTracked=p.left;peerRackRightTracked=p.right;peerRackLeft=p.lh;peerRackRight=p.rh;

            if(!remoteBody)BuildPeerAvatar();

            var facing=Facing(p.rotation);

            remoteBody.transform.SetPositionAndRotation(p.head,Quaternion.LookRotation(facing));

            remoteHead.rotation=p.rotation;

            PlaceHand(remoteLeft,p.left,p.lh);PlaceHand(remoteRight,p.right,p.rh);
            if(remoteWorkerRoot && remoteWorker!=null){
                float fit=float.IsFinite(p.avatarCalibratedHeight) && p.avatarCalibratedHeight>=.45f &&
                    p.avatarCalibratedHeight<=2.5f?p.avatarCalibratedHeight:DefaultStandingHeight;
                float eyeHeight=float.IsFinite(p.avatarEyeHeight) && p.avatarEyeHeight>=.30f &&
                    p.avatarEyeHeight<=2.7f?p.avatarEyeHeight:fit;
                remoteWorkerRoot.localPosition=Vector3.down*eyeHeight;
                remoteWorker.Pose(eyeHeight,fit,p.avatarSeated,p.lh,p.rh,
                    remoteLeft.gameObject.activeSelf,remoteRight.gameObject.activeSelf,p.rotation);
            }

            if(p.badge<0 || p.badge>=Callsigns.Length)throw new InvalidDataException();

            string label=(string.IsNullOrEmpty(remotePlayerName)?Callsigns[p.badge]:RemoteCrewLabel)+"  /  "+(!Hosting?"Admin":crewEditor?"Editor":"Viewer");

            if(crewTag.text!=label)crewTag.text=label;

        }

        void ApplyRemoteCrewClothes()
        {
            remoteWorker?.SetClothingColours(CrewColours[remoteShirt],CrewColours[remotePants]);
            if(remoteWorker!=null || !remoteJacket)return;
            remoteJacketTint??=new MaterialPropertyBlock();
            remoteJacketTint.SetColor("_Color",remoteShirt==0?red.color:CrewColours[remoteShirt]);
            remoteJacket.SetPropertyBlock(remoteJacketTint);
        }

        void DestroyPeerAvatar()
        {
            remoteWorker?.ReleaseVisualResources();remoteWorker=null;remoteJacket=null;
            if(remoteBody){remoteBody.SetActive(false);Destroy(remoteBody);}
            remoteBody=null;
        }

        void PlaceHand(Transform hand,bool tracked,Vector3 point)

        {

            bool visible=tracked && (point-peerHead).sqrMagnitude<2.25f;

            if(hand.gameObject.activeSelf!=visible)hand.gameObject.SetActive(visible);

            if(visible)hand.position=point;

        }

        void BuildPeerAvatar()

        {

            remoteBody=new GameObject("Crew colleague");

            Transform Part(string name,PrimitiveType shape,Vector3 at,Vector3 size,Material mat)

            {

                var go=GameObject.CreatePrimitive(shape);

                go.name=name;go.transform.SetParent(remoteBody.transform,false);

                go.transform.localPosition=at;go.transform.localScale=size;

                var c=go.GetComponent<Collider>();c.enabled=false;Destroy(c);

                go.GetComponent<Renderer>().sharedMaterial=mat;

                return go.transform;

            }

            remoteHead=Part("Hard hat",PrimitiveType.Sphere,new Vector3(0,.025f,0),new Vector3(.22f,.23f,.23f),cream);

            var jacket=Part("Work jacket",PrimitiveType.Capsule,new Vector3(0,-.39f,0),new Vector3(.37f,.24f,.24f),red);

            remoteLeft=Part("Left glove",PrimitiveType.Sphere,Vector3.zero,new Vector3(.10f,.12f,.11f),dark);

            remoteRight=Part("Right glove",PrimitiveType.Sphere,Vector3.zero,new Vector3(.10f,.12f,.11f),dark);

            remoteJacket=jacket.GetComponent<Renderer>();
            remoteWorkerRoot=new GameObject("Remote worker floor reference").transform;
            remoteWorkerRoot.SetParent(remoteBody.transform,false);
            remoteWorker=RiggedWorkshopBody.TryCreate(remoteWorkerRoot,false);
            ApplyRemoteCrewClothes();
            if(remoteWorker!=null){
                foreach(var placeholder in new[]{remoteHead,jacket,remoteLeft,remoteRight})
                    placeholder.GetComponent<Renderer>().forceRenderingOff=true;
            }
            remoteLabel=new GameObject("Crew nametag").transform;remoteLabel.SetParent(remoteBody.transform,false);

            remoteLabel.localPosition=Vector3.up*.28f;

            crewTag=remoteLabel.gameObject.AddComponent<TextMesh>();crewTag.anchor=TextAnchor.MiddleCenter;

            crewTag.fontSize=64;crewTag.characterSize=.017f;crewTag.color=Color.white;

        }



        static string ReadableCode(string code)

        {

            if(code.Length==0)return "Enter the host's 16 digits";

            string result="";

            for(int i=0;i<code.Length;i++){if(i>0 && i%4==0)result+="  ";result+=code[i];}

            return result;

        }

        void HostFromMenu()

        {

#if FOUNDATION_CREW_TEST

            if(crewTestSide=="host"){HostCrew(System.Net.IPAddress.Loopback);return;}

#endif

            HostCrew(null);

        }

        void DrawCrew()
        {
            if(crewProfileOpen){DrawCrewProfile();return;}
            Fill(menuPage,"Online background",0,0,800,438,UiInk);
            Label(menuPage,"Heading",atTitle?"Join a world":"Players",25,18,560,55,36,UiCream,FontStyle.Bold);
            UiButton(menuPage,"BACK",650,24,120,43,()=>{menuTab=0;DrawMenuPage();},display:"Back");
            if(relay!=null && relayHost){
                Label(menuPage,"Room code",string.IsNullOrEmpty(crewCode)?"Creating room...":"Join code  "+crewCode,27,87,740,39,23,UiCream);
                Label(menuPage,"You",LocalCrewLabel+"  /  Admin",27,130,740,41,21,UiCream);
                Label(menuPage,"Status",authenticated?RemoteCrewLabel+(crewEditor?"  /  Editor":"  /  Viewer"):"Waiting for a player",27,177,740,40,20,UiMute);
                if(authenticated){
                    UiButton(menuPage,"CHANGE ROLE",27,221,215,45,ChangeCrewRole,display:crewEditor?"Make Viewer":"Make Editor");
                    UiButton(menuPage,"KICK",255,221,170,45,()=>RelayModerate("kick"),display:"Kick");
                    UiButton(menuPage,"BAN SESSION",438,221,220,45,()=>RelayModerate("ban"),display:"Ban player");
                }
                UiButton(menuPage,"ROTATE CODE",27,283,240,48,RegenerateCrewJoinCode,display:"New join code");
                if(CrewProtocol>=2)UiButton(menuPage,"PROFILE",280,283,240,48,OpenCrewProfile,display:"Player profile");
#if FOUNDATION_CREW_TEST
                if(CrewProtocol==1)UiButton(menuPage,"END SESSION",280,283,240,48,()=>CloseCrew(false),display:"End session");
#endif
                return;
            }
            if(CrewGuest){
                Label(menuPage,"Guest status",authenticated?LocalCrewLabel+(crewEditor?"  /  Editor":"  /  Viewer"):"Connecting...",27,82,740,43,23,UiCream);
                if(!atTitle && authenticated)Label(menuPage,"Host status",RemoteCrewLabel+"  /  Admin",27,128,740,34,20,UiMute);
                if(authenticated && crewEditor){
                    for(int i=0;i<CrewTools.Length;i++){
                        int index=i;
                        UiButton(menuPage,CrewTools[i],27+(i%5)*145,185+(i/5)*52,135,43,()=>{crewTool=index;CloseMenuUI();Tell("Crew tool: "+CrewTools[index]);},i==crewTool);
                    }
                }
                UiButton(menuPage,"LEAVE SESSION",27,325,250,50,()=>{
                    relayToken="";
                    if(atTitle){CloseCrew(true);DrawMenuPage();}else ReturnToTitle();
                },display:atTitle?"Cancel connection":"Leave session");
                if(!atTitle && CrewProtocol>=2)UiButton(menuPage,"PROFILE",290,325,245,50,OpenCrewProfile,display:"Player profile");
                return;
            }
            if(!Uri.TryCreate(RelayAddress(),UriKind.Absolute,out var endpoint) ||
                !(endpoint.Scheme=="wss" || (endpoint.Scheme=="ws" && endpoint.IsLoopback))){
                Label(menuPage,"Unavailable","Online multiplayer is unavailable in this build.",27,105,740,54,24,UiCream);
                Label(menuPage,"Offline help","You can continue playing your worlds offline.",27,173,740,46,19,UiMute);return;
            }
#if FOUNDATION_CREW_TEST
            if(!atTitle && CrewProtocol==1)
                UiButton(menuPage,"HOST ONLINE",290,256,340,50,()=>BeginRelay(true),display:"Host this world");
#endif
            if(!string.IsNullOrEmpty(relayToken) && (atTitle || lastRelayHost))
                UiButton(menuPage,"RECONNECT",523,366,251,45,()=>BeginRelay(lastRelayHost,relayCode,true),display:"Reconnect session");
            if(!atTitle){
                if(!workshopPracticeActive){
                    Label(menuPage,"Room status",CrewJoinCodeLabel,27,105,740,54,23,UiCream);
                    if(CrewProtocol>=2){
                        UiButton(menuPage,"PROFILE",27,185,245,48,OpenCrewProfile,display:"Player profile");
                        if(crewPlayerKey.Length>0)
                            UiButton(menuPage,"RETRY ONLINE",286,185,245,48,()=>{crewAutoPending=false;BeginRelay(true);},display:"Retry online");
                    }
                    if(CrewRelayNeedsUpgrade)Label(menuPage,"Online compatibility",RelayVersionHelp,27,251,746,55,19,UiMute);
                }
                return;
            }
            bool legacy=CrewProtocol==1;
            int length=legacy?20:6;
            Label(menuPage,"Invite",typedCode.Length==0?(legacy?"Enter the older 20-character code":"Enter the 6-character join code"):typedCode,27,76,740,46,25,UiCream);
            string alphabet=legacy?"0123456789ABCDEF":"ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            for(int i=0;i<alphabet.Length;i++){
                char character=alphabet[i];
                UiButton(menuPage,character.ToString(),27+(i%8)*94,128+(i/8)*45,84,38,()=>{
                    if(typedCode.Length<length)typedCode+=character;DrawMenuPage();
                },compact:true);
            }
            UiButton(menuPage,"ERASE",27,316,150,40,()=>{if(typedCode.Length>0)typedCode=typedCode.Substring(0,typedCode.Length-1);DrawMenuPage();},display:"Erase");
            UiButton(menuPage,"JOIN ONLINE",501,311,273,48,()=>{
                if(typedCode.Length==length)BeginRelay(false,typedCode);
                else {relayError="Enter the complete join code.";DrawMenuPage();}
            },true,display:"Join world");
            if(!string.IsNullOrEmpty(relayError))Label(menuPage,"Connection error",relayError,27,365,482,58,17,UiMute);
        }

    }
}