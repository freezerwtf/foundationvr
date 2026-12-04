using System;

using System.IO;

using UnityEngine;



namespace Freezer.Foundation

{

    public sealed partial class FoundationWorld

    {

        Transform remoteWorkerRoot;
        RiggedWorkshopBody remoteWorker;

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

            string label=Callsigns[p.badge]+"  /  "+(!Hosting?"Admin":crewEditor?"Editor":"Viewer");

            if(crewTag.text!=label)crewTag.text=label;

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

            remoteWorkerRoot=new GameObject("Remote worker floor reference").transform;
            remoteWorkerRoot.SetParent(remoteBody.transform,false);
            remoteWorker=RiggedWorkshopBody.TryCreate(remoteWorkerRoot,false);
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
            Fill(menuPage,"Online background",0,0,800,438,UiInk);
            Label(menuPage,"Heading","Online workshop",25,18,560,55,36,UiCream,FontStyle.Bold);
            UiButton(menuPage,"BACK",650,24,120,43,()=>{menuTab=0;DrawMenuPage();},display:"Back");
            if(relay!=null && relayHost){
                Label(menuPage,"Room code",string.IsNullOrEmpty(crewCode)?"Creating room...":"Join code  "+crewCode,27,100,740,48,23,UiCream);
                Label(menuPage,"Status",authenticated?(crewEditor?"Guest - Editor":"Guest - Viewer"):"Waiting for a guest",27,157,700,38,20,UiMute);
                if(authenticated){
                    UiButton(menuPage,"CHANGE ROLE",27,211,215,45,ChangeCrewRole,display:crewEditor?"Make Viewer":"Make Editor");
                    UiButton(menuPage,"KICK",255,211,170,45,()=>RelayModerate("kick"),display:"Kick");
                    UiButton(menuPage,"BAN SESSION",438,211,220,45,()=>RelayModerate("ban"),display:"Revoke session");
                }
                UiButton(menuPage,"ROTATE CODE",27,280,240,48,()=>RelayModerate("rotate"),display:"New join code");
                UiButton(menuPage,"END SESSION",280,280,240,48,()=>CloseCrew(false),display:"End session");return;
            }
            if(CrewGuest){
                Label(menuPage,"Guest status",authenticated?(crewEditor?"Connected as Editor":"Connected as Viewer"):"Connecting...",27,100,740,50,23,UiCream);
                if(authenticated && crewEditor){
                    for(int i=0;i<CrewTools.Length;i++){
                        int index=i;
                        UiButton(menuPage,CrewTools[i],27+(i%5)*145,185+(i/5)*52,135,43,()=>{crewTool=index;CloseMenuUI();Tell("Crew tool: "+CrewTools[index]);},i==crewTool);
                    }
                }
                UiButton(menuPage,"LEAVE SESSION",27,333,250,50,()=>{relayToken="";CloseCrew(true);},display:"Leave session");return;
            }
            // Do not offer a working-looking online flow when no supported service exists.
            // The test-only loopback endpoint remains available to the existing fixtures.
            if(!Uri.TryCreate(RelayAddress(),UriKind.Absolute,out var endpoint) ||
                !(endpoint.Scheme=="wss" || (endpoint.Scheme=="ws" && endpoint.IsLoopback)))
            {
                Label(menuPage,"Unavailable","Online multiplayer is unavailable in this build.",27,105,740,54,24,UiCream);
                Label(menuPage,"Offline help","You can continue playing your worlds offline.",27,173,740,46,19,UiMute);
                return;
            }
            Label(menuPage,"Invite",typedCode.Length==0?"Enter the host's join code":typedCode,27,84,740,42,23,UiCream);
            const string digits="0123456789ABCDEF";
            for(int i=0;i<digits.Length;i++){
                char digit=digits[i];
                UiButton(menuPage,digit.ToString(),27+(i%4)*62,136+(i/4)*51,54,44,()=>{if(typedCode.Length<20)typedCode+=digit;DrawMenuPage();});
            }
            UiButton(menuPage,"ERASE",290,136,195,44,()=>{if(typedCode.Length>0)typedCode=typedCode.Substring(0,typedCode.Length-1);DrawMenuPage();},display:"Erase");
            UiButton(menuPage,"JOIN ONLINE",290,194,340,50,()=>{if(typedCode.Length==20)BeginRelay(false,typedCode);else {relayError="Enter the complete join code.";DrawMenuPage();}},true,display:"Join world");
            if(!atTitle)UiButton(menuPage,"HOST ONLINE",290,256,340,50,()=>BeginRelay(true),display:"Host this world");
            if(!string.IsNullOrEmpty(relayToken))UiButton(menuPage,"RECONNECT",290,316,340,44,()=>BeginRelay(lastRelayHost,relayCode,true),display:"Reconnect session");
            if(!string.IsNullOrEmpty(relayError))Label(menuPage,"Connection error",relayError,290,365,460,52,16,UiMute);
        }
    }
}
