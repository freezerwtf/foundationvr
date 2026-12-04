#if FOUNDATION_CREW_TEST
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        // The existing rackhost/rackguest harness names are retained for launch compatibility.
        bool rackSmokeGrip;
        IEnumerator RackHostSmoke()
        {
            EnterTestWorld();OpenOnlineTest();Press("HOST ONLINE");
            yield return Await(()=>crewCode.Length==20,"materials invite");
            File.WriteAllText(Path.Combine(crewTestRoom,"invite"),crewCode);
            yield return Await(()=>authenticated && hasPose,"materials Viewer joined");
            yield return Await(()=>TestSignalled("viewer-material-denied"),"Viewer denial");
            Require(pieces.Count==0,"Viewer created materials");
            int rejected=CrewRejected;nextEdit=0;
            FromGuest(new Packet{kind="edit",tool="materialOrder",code=Guid.NewGuid().ToString("N"),badge=0,version=2,quantity=4,epoch=crewEpoch,revision=crewRevision});
            Require(CrewRejected>rejected && pieces.Count==0,"Host accepted Viewer order");
            Press("CHANGE ROLE");yield return Await(()=>crewEditor,"Editor grant");
            rejected=CrewRejected;nextEdit=0;
            FromGuest(new Packet{kind="edit",tool="materialPlace",code=Guid.NewGuid().ToString("N"),badge=0,version=2,quantity=1,epoch=crewEpoch,revision=crewRevision});
            Require(CrewRejected>rejected && pieces.Count==0,"Host accepted unvalidated Editor placement");
            var platform=GameObject.CreatePrimitive(PrimitiveType.Cube);
            platform.transform.position=new Vector3(-6,.68f,-5);
            platform.transform.localScale=new Vector3(1,.10f,1);
            var originalHead=peerHead;var originalHand=peerRackRight;
            var originalTracked=peerRackRightTracked;var originalTime=peerRackPoseTime;
            var hit=platform.transform.position+Vector3.up*.05f;
            peerHead=hit+new Vector3(0,1.42f,0);peerRackRight=hit+new Vector3(0,.95f,.30f);
            peerRackRightTracked=true;peerRackPoseTime=CrewTime;Physics.SyncTransforms();
            var edit=new Packet{kind="edit",tool="materialPlace",version=3,stock=0,variant=2,epoch=crewEpoch,revision=crewRevision,point=hit};
            var obstruction=GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstruction.transform.position=hit+Vector3.up*.036f+Vector3.right*.50f;
            obstruction.transform.localScale=new Vector3(.15f,.062f,.12f);Physics.SyncTransforms();
            Require(!ApplyGuestMaterialPlacement(edit) && pieces.Count==0,"Overlapping timber placement accepted");
            obstruction.GetComponent<Collider>().enabled=false;Destroy(obstruction);
            Require(ApplyGuestMaterialPlacement(edit) && pieces.Count==1 && Mathf.Abs(pieces[0].Extents.x-1.6f)<.001f &&
                Vector3.Distance(pieces[0].transform.position,hit+Vector3.up*.0395f)<.01f,"Valid Editor wrist placement, size or pose failed");
            Require(!ApplyGuestMaterialPlacement(edit) && pieces.Count==1,"A stale placement duplicated timber");
            peerHead=originalHead;peerRackRight=originalHand;peerRackRightTracked=originalTracked;peerRackPoseTime=originalTime;
            platform.GetComponent<Collider>().enabled=false;Destroy(platform);
            TestSignal("material-host-editor-placed");yield return Await(()=>TestSignalled("material-guest-editor-saw-stock"),"Editor received host stock");
            Press("CHANGE ROLE");yield return Await(()=>!crewEditor,"Editor demoted");
            rejected=CrewRejected;nextEdit=0;
            FromGuest(new Packet{kind="edit",tool="materialPlace",code=Guid.NewGuid().ToString("N"),badge=1,version=0,quantity=1,epoch=crewEpoch,revision=crewRevision});
            Require(CrewRejected>rejected && pieces.Count==1,"Demoted Editor created stock");
            TestSignal("material-host-demoted");yield return Await(()=>TestSignalled("material-guest-demoted"),"Guest demotion check");
            Debug.Log("[Foundation] Host accepted one valid Editor placement and rejected stale or out-of-role placement.");
        }
        IEnumerator RackGuestSmoke()
        {
            yield return Await(()=>File.Exists(Path.Combine(crewTestRoom,"invite")),"materials invite file");
            Press("ONLINE");foreach(char c in File.ReadAllText(Path.Combine(crewTestRoom,"invite")))Press(c.ToString());Press("JOIN ONLINE");
            yield return Await(()=>authenticated && !relayAwaitingSite,"materials Viewer site");
            CloseMenuUI();OpenSpawnPalette();Require(!SpawnPaletteOpen,"Viewer opened placement");TestSignal("viewer-material-denied");
            yield return Await(()=>crewEditor && crewEpoch>1,"materials Editor role");
            CloseMenuUI();OpenSpawnPalette();Require(SpawnPaletteOpen,"Editor could not open the wrist palette");
            Press("MATERIAL 0");Press("LENGTH 2");
            Require(spawnSelected && spawnGhostStock==StockKind.Timber && spawnGhostSize.x>1.5f,"Editor could not choose a timber length");
            yield return Await(()=>TestSignalled("material-host-editor-placed") && pieces.Count==1,"Host stock replicated to Editor");
            TestSignal("material-guest-editor-saw-stock");
            yield return Await(()=>TestSignalled("material-host-demoted") && !crewEditor,"materials demotion");
            OpenSpawnPalette();Require(!SpawnPaletteOpen,"Demoted guest opened placement");TestSignal("material-guest-demoted");
            Debug.Log("[Foundation] Guest saw host-validated stock, and Viewer and demoted controls stayed closed.");
        }
    }
}
#endif
