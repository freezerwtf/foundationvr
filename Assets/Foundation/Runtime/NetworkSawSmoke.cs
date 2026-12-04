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
            var edge=FittedSawGeometry(saw,blade).EdgeMid;var center=saw.transform.TransformPoint(edge);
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
            Require(pieces.Count==1,"Lengthwise blade cut timber");
            saw.transform.SetPositionAndRotation(position,rotation);peerSawProgress.Reset();
            for(int i=0;i<8;i++)Pose(position+Vector3.forward*(i%2==0?.08f:-.08f),rotation);
            Require(pieces.Count==2 && pieces.All(p=>p.WasCut),"Valid repeated contact strokes did not cut timber");
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && pieces.Count==2,"Cut pieces did not survive host save/reload");
            crewEditor=false;TickPeerSaw();Require(!peerSaw,"Demotion did not release saw");
            rejected=CrewRejected;ReceiveSawCommand(new Packet{kind="edit",tool="sawPose",code=request,epoch=crewEpoch,badge=seq+1,point=position,rh=position,rotation=rotation});
            Require(CrewRejected>rejected && pieces.Count==2,"Viewer continued sawing after demotion");
            relayHost=false;authenticated=false;hasPose=false;Debug.Log("[Foundation] Host saw authority smoke passed.");
        }
    }
}
#endif