#if FOUNDATION_CREW_TEST
using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        IEnumerator SawAuthoritySmoke()
        {
            EnterTestWorld();ResetWorkshop();yield return null;
            relayHost=true;authenticated=true;crewEditor=false;crewEpoch=11;hasPose=true;
            var guestMetal=tools.Single(t=>t.Tool==ToolKind.AngleGrinder);
            var fixtureAnchor=new Vector3(-8,2,-8);
            SetPaletteToolPose(guestMetal,fixtureAnchor,Quaternion.identity);
            Physics.SyncTransforms();
            peerRackRight=guestMetal.GetComponentInChildren<Collider>().bounds.center;
            peerHead=peerRackRight+Vector3.up*.62f;peerRackRightTracked=true;peerRackPoseTime=CrewTime;
            var metalRequest=Guid.NewGuid().ToString("N");
            Packet MetalGrab()=>new Packet{kind="edit",tool="rackGrab",version=4,token=guestMetal.Id,code=metalRequest,
                point=peerRackRight,epoch=crewEpoch,revision=crewRevision};
            Packet MetalPose(bool power)=>new Packet{kind="edit",tool="rackCarry",code=metalRequest,
                point=fixtureAnchor,rh=peerRackRight,rotation=Quaternion.identity,right=power,epoch=crewEpoch};
            ReceiveRackCommand(MetalGrab());Require(!peerRackItem,"Viewer acquired a metal tool");
            crewEditor=true;
            ReceiveRackCommand(MetalPose(true));Require(!ActivePeerMetalTool(ToolKind.AngleGrinder),"A trigger without a valid lease activated a tool");
            ReceiveRackCommand(MetalGrab());Require(peerRackItem==guestMetal,"Editor could not grip the host's grinder");
            ReceiveRackCommand(MetalPose(true));Require(ActivePeerMetalTool(ToolKind.AngleGrinder)==guestMetal,"Validated editor trigger did not activate");
            ReceiveRackCommand(MetalPose(false));Require(!ActivePeerMetalTool(ToolKind.AngleGrinder),"Editor release failed to turn off grinder");
            ReceiveRackCommand(MetalPose(true));peerMetalPoweredUntil=CrewTime-.001f;
            Require(!ActivePeerMetalTool(ToolKind.AngleGrinder),"Expired editor trigger still powered grinder");
            DropPeerRack();guestMetal.gameObject.SetActive(false);crewEditor=false;
            var saw=tools.Single(t=>t.Tool==ToolKind.HandSaw);
            Require(!saw.gameObject.activeSelf,"Unplaced saw unexpectedly active");
            SyncReplicaPaletteTools(new System.Collections.Generic.List<ToolPlacementData>{
                new ToolPlacementData{Kind=ToolKind.HandSaw,Position=new Vector3(-5,1,-4),Rotation=Quaternion.Euler(0,90,0)}
            });
            Require(saw.gameObject.activeSelf,"Host-placed saw did not activate");
            saw.transform.SetPositionAndRotation(new Vector3(-5,1,-4),Quaternion.Euler(0,90,0));
            var blade=saw.GetComponent<BoxCollider>();Require(blade,"Saw collider missing");
            Physics.SyncTransforms();
            peerHead=saw.transform.position+Vector3.up*.7f;peerRackRight=saw.transform.position;peerRackRightTracked=true;peerRackPoseTime=CrewTime;
            string request=Guid.NewGuid().ToString("N");
            Packet Grab()=>new Packet{kind="edit",tool="sawGrab",code=request,epoch=crewEpoch,revision=crewRevision,point=peerRackRight};
            int rejected=CrewRejected;ReceiveSawCommand(Grab());Require(!peerSaw && CrewRejected>rejected,"Viewer acquired saw");
            crewEditor=true;peerRackRight=peerHead+Vector3.right*2;peerRackPoseTime=CrewTime;rejected=CrewRejected;
            ReceiveSawCommand(Grab());Require(!peerSaw && CrewRejected>rejected,"Out-of-reach saw grant accepted");
            peerRackRight=saw.transform.position;peerRackPoseTime=CrewTime;ReceiveSawCommand(Grab());Require(peerSaw==saw,"Editor saw lease rejected");
            ReceiveSawCommand(Grab());Require(peerSaw==saw && pendingSawGrant==request,"Duplicate lease was not idempotent");
            var geometry=FittedSawGeometry(saw,blade);
            var sawOrientation=HardwareToolOrientation(saw);
            Require((sawOrientation*(geometry.EdgeMid-geometry.Handle)).z>.10f &&
                Vector3.Dot(sawOrientation*Vector3.up,Vector3.up)>.99f,"Held saw blade must face forward with teeth down");
            const float sawReach=.04f;
            var syntheticHammer=new GameObject("Hammer pose fixture").AddComponent<SiteObject>();
            syntheticHammer.IsTool=true;syntheticHammer.Tool=ToolKind.Hammer;
            void AttachMarker(string name,Vector3 local){
                var point=new GameObject(name).transform;
                point.SetParent(syntheticHammer.transform,false);point.localPosition=local;
            }
            AttachMarker("FoundationHammerFace",new Vector3(.075f,.18f,0));
            AttachMarker("FoundationHammerClaw",new Vector3(-.075f,.155f,0));
            AttachMarker("FoundationHammerGrip",new Vector3(0,-.048f,0));
            var hammerOrientation=HardwareToolOrientation(syntheticHammer);
            Require(Vector3.Dot(hammerOrientation*Vector3.right,Vector3.down)>.99f &&
                Vector3.Dot(hammerOrientation*Vector3.up,Vector3.forward)>.99f,
                "Hammer handle/face are reversed in the hand");
            bool previousXR=hardwareXR;
            hardwareXR=true;
            var gripProbe=new GameObject("Synthetic right hand").transform;
            gripProbe.SetPositionAndRotation(new Vector3(-6,2,-5),Quaternion.Euler(12,44,-17));
            var sawPosition=saw.transform.position;var sawRotation=saw.transform.rotation;
            UpdateGrip(saw,gripProbe,sawReach);
            Require(Vector3.Distance(saw.transform.TransformPoint(saw.GripLocal),
                gripProbe.position+gripProbe.forward*sawReach-gripProbe.up*.03f)<.001f,
                "Saw did not stay by the actual grip when rotating the controller");
            saw.transform.SetPositionAndRotation(sawPosition,sawRotation);
            hardwareXR=previousXR;Destroy(gripProbe.gameObject);Destroy(syntheticHammer.gameObject);
            var edge=geometry.EdgeMid;var center=saw.transform.TransformPoint(edge);
            var board=Spawn(StockKind.Timber,new Vector3(1,.10f,.20f),center,Quaternion.identity);
            Physics.SyncTransforms();int seq=0;
            void Pose(Vector3 position,Quaternion rotation){
                peerRackRight=position;peerRackPoseTime=CrewTime;peerHead=position+Vector3.up*.7f;
                ReceiveSawCommand(new Packet{kind="edit",tool="sawPose",code=request,epoch=crewEpoch,badge=++seq,point=position,rh=position,rotation=rotation});
            }
            var rotation=Quaternion.Euler(0,90,0);
            Vector3 position=center+Vector3.up*.05f-rotation*edge;
            for(int i=0;i<8;i++)Pose(position,rotation);
            Require(pieces.Count==1,"Stationary saw cut timber");
            rejected=CrewRejected;
            ReceiveSawCommand(new Packet{kind="edit",tool="sawPose",code=request,epoch=crewEpoch,badge=seq,point=position,rh=position,rotation=rotation});
            Require(CrewRejected>rejected && pieces.Count==1,"Replayed saw pose accepted");
            rejected=CrewRejected;
            ReceiveSawCommand(new Packet{kind="edit",tool="sawPose",code=request,epoch=crewEpoch,badge=seq+1,point=position+Vector3.right*5,rh=position,rotation=rotation});
            Require(CrewRejected>rejected && pieces.Count==1,"Out-of-reach blade accepted");
            // Rotate the host-owned tool outside of a stroke to model a new grip.
            saw.transform.rotation=Quaternion.identity;peerSawProgress.Reset();
            for(int i=0;i<8;i++)Pose(center+Vector3.up*.05f-edge+Vector3.forward*(i%2==0?.08f:-.08f),Quaternion.identity);
            Require(pieces.Count==1,"Sideways movement without a saw stroke cut timber");
            saw.transform.SetPositionAndRotation(position,rotation);peerSawProgress.Reset();
            for(int i=0;i<8;i++)Pose(position+Vector3.forward*(i%2==0?.08f:-.08f),rotation);
            Require(pieces.Count==2 && pieces.All(p=>p.WasCut),"Valid repeated contact strokes did not cut timber");
            var plywoodCentre=center+Vector3.right*1.75f;
            Spawn(StockKind.Plywood,new Vector3(1.1f,.022f,.48f),plywoodCentre,Quaternion.identity);
            var ripGrip=plywoodCentre+Vector3.up*.011f-edge;
            saw.transform.SetPositionAndRotation(ripGrip,Quaternion.identity);peerSawProgress.Reset();
            for(int i=0;i<8;i++)Pose(ripGrip+Vector3.right*(i%2==0?.08f:-.08f),Quaternion.identity);
            var ripped=pieces.Where(p=>p.Stock==StockKind.Plywood).ToArray();
            Require(ripped.Length==2 && ripped.All(p=>p.WasCut && p.Extents.z>.22f && p.Extents.z<.26f),
                "Lengthwise contact strokes did not rip the plywood");
            var repeat=ripped[0];
            var repeatGrip=repeat.transform.position+Vector3.up*.011f-rotation*edge;
            saw.transform.SetPositionAndRotation(repeatGrip,rotation);peerSawProgress.Reset();
            for(int i=0;i<8;i++)Pose(repeatGrip+Vector3.forward*(i%2==0?.08f:-.08f),rotation);
            Require(pieces.Count==5 && pieces.Count(p=>p.Stock==StockKind.Plywood && p.WasCut)==3,
                "Already-cut plywood could not be cut again");
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && pieces.Count==5,"Cut pieces did not survive host save/reload");
            crewEditor=false;TickPeerSaw();Require(!peerSaw,"Demotion did not release saw");
            rejected=CrewRejected;ReceiveSawCommand(new Packet{kind="edit",tool="sawPose",code=request,epoch=crewEpoch,badge=seq+1,point=position,rh=position,rotation=rotation});
            Require(CrewRejected>rejected && pieces.Count==5,"Viewer continued sawing after demotion");
            relayHost=false;authenticated=false;hasPose=false;
            var snapStock=Spawn(StockKind.Timber,new Vector3(.8f,.06f,.16f),new Vector3(-5,2,-6),Quaternion.identity);
            var cutFace=new Vector3(0,.03f,0);
            RecordTimberKerf(snapStock,0,0,cutFace,.68f,Time.unscaledTime);
            for(int i=0;i<7;i++)UpdateTwoHandTimberPressure(snapStock,Vector3.forward*.22f,.05f);
            Require(pieces.Contains(snapStock),"An across-kerf motion with no opening broke the stock");
            for(int i=0;i<7 && pieces.Contains(snapStock);i++)UpdateTwoHandTimberPressure(snapStock,Vector3.right*.22f,.05f);
            Require(!pieces.Contains(snapStock) && pieces.Count==7 &&
                pieces.Count(p=>p && p.transform.Find("Broken grain"))==2,"Two-hand pressure did not visibly snap the kerf");
            var weldTip=tools.Single(t=>t.Tool==ToolKind.Welder);weldTip.gameObject.SetActive(true);
            var seam=new Vector3(-7,2,-6);var vertical=Quaternion.Euler(0,0,90);
            var lower=Spawn(StockKind.MetalPipe,new Vector3(.48f,.04f,.04f),seam-Vector3.up*.24f,vertical);
            var upper=Spawn(StockKind.MetalPipe,new Vector3(.48f,.04f,.04f),seam+Vector3.up*.24f,vertical);
            weldTip.transform.position+=seam+Vector3.forward*.003f-weldTip.WorkingTip.position;
            Physics.SyncTransforms();
            for(int i=0;i<18;i++)UpdatePhysicalWeld(weldTip,true,.05f);
            Require(joints.Any(j=>j.HasWeld && SameFastenerPair(j,lower,upper)),"Torch did not weld touching vertical pipe ends");
            ResetWeldContact();
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && joints.Any(j=>j.HasWeld),
                "Pipe weld data did not survive save/reload");
            var angledBoard=Spawn(StockKind.Plywood,new Vector3(.80f,.022f,.50f),new Vector3(-2,2,-5),Quaternion.Euler(22,41,14));
            var angledSheet=Spawn(StockKind.SheetSteel,SheetSteelSize(0),new Vector3(-4,2,-5),Quaternion.Euler(17,63,24));
            var angledNormal=new Vector2(.63f,.78f).normalized;
            Require(TryCutStockPrism(angledBoard,angledNormal,.04f) && TryCutStockPrism(angledSheet,angledNormal,-.04f),
                "An oblique cut failed on tilted plywood or sheet steel");
            var angled=pieces.Where(p=>HasCutFootprint(p.CutFootprint)).ToArray();
            Require(angled.Length==4 && angled.All(p=>p.GetComponentInChildren<MeshCollider>() && !p.GetComponentInChildren<BoxCollider>()),
                "Diagonal stock did not receive an exact convex collision mesh");
            Require(angled.All(p=>p.CutFootprint.Select((v,i)=>v-p.CutFootprint[(i+1)%p.CutFootprint.Length])
                .Any(edge=>Mathf.Abs(edge.x)>.012f && Mathf.Abs(edge.y)>.012f)), "Oblique cuts silently snapped to a cardinal axis");
            float combined=angled.Where(p=>p.Stock==StockKind.Plywood).Sum(p=>FootprintArea(p.CutFootprint));
            Require(Mathf.Abs(combined-.40f)<.001f,"The two halves did not conserve the original sheet area");
            var crafted=angled.First(p=>p.Stock==StockKind.SheetSteel);
            var malformed=(Vector2[])crafted.CutFootprint.Clone();
            Array.Reverse(malformed);
            Require(!ValidCutFootprint(new PieceData{Stock=crafted.Stock,Size=crafted.Extents,WasCut=true,CutFootprint=malformed}),
                "Invalid clockwise net/save footprint was accepted");
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && pieces.Count(p=>HasCutFootprint(p.CutFootprint))==4,
                "Diagonal footprint was lost on save/reload");
            var wireWorld=JsonUtility.FromJson<WorldData>(JsonUtility.ToJson(CaptureWorkshop()));
            Require(wireWorld.Schema==3,"Diagonal snapshots did not require the new schema");
            wireWorld.Schema=2;
            bool acceptedLegacy=true;
            try{ValidateWorkshop(wireWorld);}catch(System.IO.InvalidDataException){acceptedLegacy=false;}
            Require(!acceptedLegacy,"Legacy schema accepted an incompatible shape");
            wireWorld.Schema=3;ValidateWorkshop(wireWorld);replicaRevision=-1;ApplyReplica(wireWorld);
            Require(pieces.Count(p=>HasCutFootprint(p.CutFootprint) && p.GetComponentInChildren<MeshCollider>())==4,
                "Diagonal geometry did not survive the multiplayer snapshot");
            var weldCutStock=Spawn(StockKind.Steel,new(.75f,.08f,.13f),new Vector3(-4,2,-7),Quaternion.Euler(8,27,41));
            var retainedMate=Spawn(StockKind.Steel,new(.36f,.08f,.13f),weldCutStock.transform.TransformPoint(new(-.555f,0,0)),weldCutStock.transform.rotation);
            var oldSteelId=weldCutStock.Id;
            Link(weldCutStock,retainedMate);DrawWeldSeam(weldCutStock,retainedMate,weldCutStock.transform.TransformPoint(new(-.375f,0,0)));
            Require(TryCutMetalVolume(weldCutStock,new Vector3(.78f,.41f,.47f).normalized,Vector3.zero),"A non-cardinal grinder plane did not cut welded stock.");
            Require(joints.All(j=>j.A!=oldSteelId && j.B!=oldSteelId) &&
                joints.Count(j=>j.HasWeld && (j.A==retainedMate.Id || j.B==retainedMate.Id))==1,
                "A cut away from the weld failed to retain the correct joined offcut.");
            var pipe=Spawn(StockKind.MetalPipe,MetalPipeSize(2),new Vector3(-3,2,-7),Quaternion.Euler(13,16,29));
            Require(TryCutMetalVolume(pipe,Vector3.up,Vector3.zero),"A lengthwise grinder plane did not split the hollow pipe.");
            var pipeHalf=pieces.First(p=>p && p.Stock==StockKind.MetalPipe && p.MetalCut!=null);
            var cells=BuildMetalCutCells(StockKind.MetalPipe,pipeHalf.MetalCut);
            Require(cells.Count>=6 && cells.SelectMany(c=>c.Faces).SelectMany(x=>x).All(p=>new Vector2(p.y,p.z).magnitude>pipeHalf.MetalCut.SourceSize.y*.22f),
                "The cut pipe lost its hollow cross-section.");
            Require(TryCutMetalVolume(pipeHalf,new Vector3(.87f,0,.49f).normalized,Vector3.zero),"A cut pipe could not be cut again.");
            var bracket=Spawn(StockKind.AngleBracket,AngleBracketSize,new Vector3(-5,2,-7),Quaternion.identity);
            Require(TryCutMetalVolume(bracket,Vector3.right,Vector3.zero),"The grinder could not cut the metal bracket.");
            var newWorld=JsonUtility.FromJson<WorldData>(JsonUtility.ToJson(CaptureWorkshop()));
            Require(newWorld.Schema==4 && newWorld.Pieces.Count(p=>p.MetalCut!=null)==7,"Workshop serialization did not preserve all volume cut metadata.");
            ValidateWorkshop(newWorld);
            replicaRevision=-1;ApplyReplica(newWorld);
            Require(pieces.Count(p=>p.MetalCut!=null && p.GetComponentInChildren<MeshCollider>())==7,
                "Metal volume cuts did not reconstruct on the replica.");
            Debug.Log("[Foundation] Saw authority, repeated cuts, timber snap, oblique metal volumes, joined cut and pipe weld smoke passed.");
        }
    }
}
#endif