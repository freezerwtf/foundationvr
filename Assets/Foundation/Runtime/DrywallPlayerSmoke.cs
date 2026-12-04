#if FOUNDATION_CREW_TEST
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        IEnumerator DrywallSmoke()
        {
            EnterTestWorld();ResetWorkshop();yield return null;
            var source=FindObjectsByType<RackPickup>(FindObjectsSortMode.None).Single(r=>r.Slot==7);
            Require(source.Stock==StockKind.Drywall,"Drywall rack missing");
            var knife=tools.Single(t=>t.Tool==ToolKind.UtilityKnife);
            Require(knife.GetComponent<Collider>() && knife.GetComponentsInChildren<MeshFilter>().Length>0,"Utility knife asset missing");
            var board=Spawn(StockKind.Drywall,new Vector3(1.20f,.0125f,.60f),new Vector3(-5,1,-4),Quaternion.identity);
            Physics.SyncTransforms();
            void Tip(float x,float z){knife.transform.SetPositionAndRotation(board.transform.TransformPoint(new Vector3(x,board.Extents.y*.5f,z))-Vector3.right*.075f,Quaternion.identity);}
            Tip(.15f,0);ScoreDrywall(knife);Require(!board.DrywallScored,"Middle-only score was accepted");
            for(int i=0;i<=12;i++){Tip(.15f,-.30f+i*.05f);ScoreDrywall(knife);}
            Require(board.DrywallScored && Mathf.Abs(board.DrywallScoreX-.15f)<.001f,"Continuous edge-to-edge score failed");
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false),"Scored sheet save/load failed");
            board=pieces.Single(p=>p.Stock==StockKind.Drywall);
            Require(board.DrywallScored && Mathf.Abs(board.DrywallScoreX-.15f)<.001f,"Score was not restored");
            Take(board,ref held);rightAnchor.position=board.transform.position;leftAnchor.position=board.transform.TransformPoint(new Vector3(-.30f,-.05f,0));
            UpdateDrywall(held,null,rightAnchor,leftAnchor,true,true);
            leftAnchor.position=board.transform.TransformPoint(new Vector3(-.30f,.08f,0));
            UpdateDrywall(held,null,rightAnchor,leftAnchor,true,true);
            Require(pieces.Count==2 && pieces.All(p=>p.Stock==StockKind.Drywall && p.WasCut),"Two-hand flex did not snap the scored sheet");
            Require(Mathf.Abs(pieces.Sum(p=>p.Extents.x)-1.20f)<.001f,"Snap did not conserve sheet width");
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && pieces.Count==2,"Snapped pieces did not survive save/load");
            ResetWorkshop();
            var sheet=Spawn(StockKind.Drywall,new Vector3(1,.0125f,.60f),new Vector3(-5,1,-4),Quaternion.identity);
            var contact=sheet.transform.position+Vector3.up*.00625f;
            Physics.SyncTransforms();FastenDrywall(sheet,contact);Require(joints.Count==0,"Sheet fastened without a support");
            var stud=Spawn(StockKind.Timber,new Vector3(1,.05f,.10f),contact+Vector3.down*.040f,Quaternion.identity);
            Physics.SyncTransforms();FastenDrywall(sheet,contact);Require(joints.Count==1,"Sheet did not fasten to touching timber");
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false) && joints.Count==1,"Sheet fastening did not survive save/load");
            Debug.Log("[Foundation] Drywall scoring, snap, valid support and persistence smoke passed.");
        }
    }
}
#endif