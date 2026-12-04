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
            ToolUpdateSmoke();ExpandedWorkshopSmoke();yield return null;
            Require(!FindObjectsByType<RackPickup>(FindObjectsSortMode.None).Any(),"Old shelf stock pickup remains");
            materialKind=3;materialVariant=0;Require(SpawnSelection(out var sheetKind,out _) && sheetKind==StockKind.Drywall,"Plasterboard selection missing");
            foreach(var kind in new[]{ToolKind.Hammer,ToolKind.Pencil,ToolKind.HandSaw,ToolKind.Shovel,ToolKind.Trowel,ToolKind.Drill,ToolKind.UtilityKnife}){
                Require(ToolVisualSpec(kind,out var mesh,out _,out var dimensions,out _) &&
                    Resources.Load<GameObject>("WorkshopModels/"+mesh+"/Mesh") && dimensions.x>0 && dimensions.y>0 && dimensions.z>0,
                    "Licensed playable tool mesh or dimensions missing: "+kind);
            }
            if(ToolVisualSpec(ToolKind.NailGun,out var nailerMesh,out _,out _,out _))Require(Resources.Load<GameObject>("WorkshopModels/"+nailerMesh+"/Mesh"),"Nailer visual is missing");
            Require(tools.Count(t=>t && t.PaletteManaged)==PaletteToolKinds.Length &&
                PaletteToolKinds.All(k=>tools.Count(t=>t && t.PaletteManaged && t.Tool==k)==1),"Palette tools are not one per kind");
            foreach(var kind in PaletteToolKinds){
                var specimen=GameObject.Find(kind==ToolKind.UtilityKnife?"Utility knife display":kind+" display");
                Require(!specimen,"Tool-only dummy display remains: "+kind);
            }
            var legacy=CaptureWorkshop();legacy.PlacedTools=null;ValidateWorkshop(legacy);RestoreWorkshop(legacy);
            Require(PaletteToolKinds.All(k=>!tools.Single(t=>t && t.Tool==k).gameObject.activeSelf),"Legacy save activated a phantom palette tool");
            var duplicate=CaptureWorkshop();duplicate.PlacedTools=new System.Collections.Generic.List<ToolPlacementData>{
                new ToolPlacementData{Kind=ToolKind.UtilityKnife,Position=eyes.position,Rotation=Quaternion.identity},
                new ToolPlacementData{Kind=ToolKind.UtilityKnife,Position=eyes.position,Rotation=Quaternion.identity}};
            bool duplicateRejected=false;try{ValidateWorkshop(duplicate);}catch(System.IO.InvalidDataException){duplicateRejected=true;}
            Require(duplicateRejected,"Duplicate tool kinds accepted in saved data");
            var knife=tools.Single(t=>t.Tool==ToolKind.UtilityKnife);
            Require(knife.GetComponent<Collider>() && knife.GetComponentsInChildren<MeshFilter>(true).Length>0,"Utility knife asset missing");
            Require(knife.PaletteManaged && !knife.gameObject.activeSelf,"Knife did not start as an unplaced single instance");
            var display=GameObject.Find("Utility knife display");
            Require(!display,"Knife dummy display remains");
            CloseMenuUI();OpenSpawnPalette();Press("TOOLS");Press("TOOL UTILITY KNIFE");
            Require(spawnSelected && spawnGhostIsTool && !knife.gameObject.activeSelf,"Tool selection created an active knife");
            var surface=GameObject.CreatePrimitive(PrimitiveType.Cube);surface.transform.localScale=new Vector3(.6f,.1f,.6f);
            RaycastHit hit=default;bool found=false;
            foreach(float angle in new[]{0f,45f,-45f,90f,-90f,135f,-135f,180f}){
                surface.transform.position=eyes.position+Quaternion.Euler(0,angle,0)*Facing(eyes.rotation)*1.5f+Vector3.down*.75f;Physics.SyncTransforms();
                if(Physics.Raycast(new Ray(surface.transform.position+Vector3.up*.5f,Vector3.down),out hit,1f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && hit.collider.gameObject==surface && SpawnPlacement(hit,out _)){found=true;break;}
            }
            Require(found,"No clear tool placement fixture surface");UpdateSpawnGhost(hit);var expected=spawnGhostPosition-spawnGhostOffset;CommitSpawnGhost(hit);
            Require(knife.gameObject.activeSelf && Vector3.Distance(knife.transform.position,expected)<.001f && tools.Count(t=>t.Tool==ToolKind.UtilityKnife)==1,"Knife placement duplicated or missed preview");
            Require(SpawnPaletteOpen,"Palette closed after tool placement");UpdateSpawnGhost(hit);CommitSpawnGhost(hit);CloseSpawnPalette();
            Require(tools.Count(t=>t.Tool==ToolKind.UtilityKnife)==1 && knife.gameObject.activeSelf,"Second placement duplicated knife");
            surface.GetComponent<Collider>().enabled=false;Destroy(surface);Physics.SyncTransforms();
            Require(TrySaveWorkshop() && ReadWorkshop(workshopSlot,false),"Knife save/reload failed");
            knife=tools.Single(t=>t.Tool==ToolKind.UtilityKnife);
            Require(knife.gameObject.activeSelf && Vector3.Distance(knife.transform.position,expected)<.001f,"Knife position did not survive reload");
            var handProbe=new GameObject("Knife grab fixture").transform;handProbe.position=knife.GetComponent<Collider>().bounds.center;
            bool oldHardware=hardwareXR;hardwareXR=true;TryNearGrab(handProbe,null,ref held);hardwareXR=oldHardware;Destroy(handProbe.gameObject);
            Require(held==knife,"Placed knife could not be grabbed");
            var heldPosition=knife.transform.position;SelectSpawnTool(ToolKind.UtilityKnife);
            Require(!spawnSelected && knife==held && knife.transform.position==heldPosition,"Held knife could be relocated");
            int beforeRecall=tools.Count;Recall();
            Require(!held && tools.Count==beforeRecall && knife.gameObject.activeSelf && Vector3.Distance(knife.transform.position,knife.HomePosition)<.001f,"Recall duplicated, lost or failed to return the placed tool");
            Take(knife,ref held);
            var board=Spawn(StockKind.Drywall,new Vector3(1.20f,.0125f,.60f),new Vector3(-5,1,-4),Quaternion.identity);
            Physics.SyncTransforms();
            void Tip(float x,float z){knife.transform.SetPositionAndRotation(board.transform.TransformPoint(new Vector3(x,board.Extents.y*.5f,z))-knife.WorkingTip.localPosition,Quaternion.identity);}
            // Wrong held tool must not start a score even when a knife exists nearby.
            var hammer=tools.Single(t=>t.Tool==ToolKind.Hammer);
            Tip(.15f,-.30f);UpdateDrywall(hammer,null,rightAnchor,leftAnchor,true,false);
            Require(!board.DrywallScored && scoreTarget==null,"Wrong tool began a score");
            knife.transform.position=board.transform.position+Vector3.up;
            UpdateDrywall(knife,null,rightAnchor,leftAnchor,true,false);
            Require(!board.DrywallScored && scoreTarget==null,"Knife without contact began a score");
            for(int i=0;i<=12;i++){Tip(.15f,-.30f+i*.05f);ScoreDrywall(knife);}
            Require(!KnifeExtended(knife) && !board.DrywallScored && scoreTarget==null,"Retracted utility blade started scoring");
            ToggleToolSwitch(knife);Require(KnifeExtended(knife),"Blade slider did not extend");
            Tip(.15f,0);ScoreDrywall(knife);Require(!board.DrywallScored,"Middle-only score was accepted");
            for(int i=0;i<=4;i++){Tip(.15f,-.30f+i*.05f);ScoreDrywall(knife);}
            Require(!board.DrywallScored,"Partial scoring accepted as complete");
            knife.transform.position=board.transform.position+Vector3.up;ScoreDrywall(knife);
            Require(scoreTarget==null && !board.DrywallScored,"Lost blade contact did not cancel the partial score");
            for(int i=0;i<=12;i++){Tip(.15f,-.30f+i*.05f);UpdateDrywall(held,null,rightAnchor,leftAnchor,true,false);}
            Require(board.DrywallScored && Mathf.Abs(board.DrywallScoreX-.15f)<.001f,"Continuous edge-to-edge score failed");
            Release(ref held);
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
            ResetWorkshop();CloseMenuUI();
            knife=tools.Single(t=>t.Tool==ToolKind.UtilityKnife);knife.gameObject.SetActive(true);Take(knife,ref held);ToggleToolSwitch(knife);
            var stood=Spawn(StockKind.Drywall,new Vector3(1.20f,.0125f,.60f),new Vector3(-5,1,-4),Quaternion.Euler(47,16,12));
            Take(stood,ref leftHeld);
            var rotation=Quaternion.Euler(-27,79,36);
            void PointKnife(Vector3 local,SiteObject item){
                knife.transform.SetPositionAndRotation(item.transform.TransformPoint(local)-rotation*knife.WorkingTip.localPosition,rotation);
            }
            for(int z=0;z<=12;z++){
                PointKnife(new Vector3(.18f,-.00625f,-.30f+z*.05f),stood);
                UpdateDrywall(held,leftHeld,rightAnchor,leftAnchor,true,true);
            }
            Require(stood.DrywallScored && Mathf.Abs(stood.DrywallScoreX-.18f)<.002f,
                "Rotated drywall underside could not be scored while held in the opposite hand");
            Release(ref leftHeld);Release(ref held);ResetWorkshop();CloseMenuUI();
            knife=tools.Single(t=>t.Tool==ToolKind.UtilityKnife);knife.gameObject.SetActive(true);Take(knife,ref held);ToggleToolSwitch(knife);
            var boardOnEdge=Spawn(StockKind.Timber,new Vector3(1.20f,.055f,.135f),new Vector3(-5,1,-4),Quaternion.Euler(64,9,-12));
            Take(boardOnEdge,ref leftHeld);
            bool wasXR=hardwareXR;hardwareXR=true;
            try{
                PointKnife(new Vector3(-.15f,.20f,0),boardOnEdge);UpdatePhysicalCarving(held,leftHeld);
                Require(boardOnEdge.Incisions.Count==0,"Knife at a distance engraved timber");
                PointKnife(new Vector3(-.15f,-.0275f,0),boardOnEdge);UpdatePhysicalCarving(held,leftHeld);
                PointKnife(new Vector3(-.061f,-.0275f,0),boardOnEdge);UpdatePhysicalCarving(held,leftHeld);
                Require(boardOnEdge.Incisions.Count==2 && boardOnEdge.Incisions.All(i=>i.Face==-1 && ValidIncision(i,boardOnEdge.Extents)),
                    "A quick angled stroke did not engrave segmented, save-compatible cuts in held wood");
            }finally{hardwareXR=wasXR;Release(ref leftHeld);Release(ref held);}
            Debug.Log("[Foundation] Knife scored held rotated drywall and engraved held timber; score, snap and persistence fixture passed.");
        }
    }
}
#endif