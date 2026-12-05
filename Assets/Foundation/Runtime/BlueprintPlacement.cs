using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        void BeginBlueprintCapture()
        {
            if(!CanWriteBlueprintLibrary || blueprintLibrary==null)return;
            if(blueprintLibrary.entries.Count>=BlueprintLibraryLimit){
                blueprintStatus="Library full. Remove a blueprint to make room.";DrawMenuPage();return;
            }
            if(held || leftHeld){blueprintStatus="Put down held items before capturing a build.";DrawMenuPage();return;}
            blueprintSelected=null;blueprintAimMode=1;
            CloseMenuUI();Tell("Aim at your build and press the right trigger. Open Pause to cancel.");
        }

        void BeginBlueprintPlacement()
        {
            if(!CanUseBlueprints || !ValidBlueprint(blueprintSelected) || held || leftHeld)return;
            StopBlueprintAim();
            blueprintGhost=new GameObject("Blueprint placement preview"){layer=2};
            var shader=Shader.Find("Standard");
            if(!shader){StopBlueprintAim();blueprintStatus="Placement preview unavailable.";DrawMenuPage();return;}
            blueprintGhostMaterial=new Material(shader);
            blueprintGhostMaterial.SetFloat("_Mode",3);
            blueprintGhostMaterial.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            blueprintGhostMaterial.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            blueprintGhostMaterial.SetInt("_ZWrite",0);blueprintGhostMaterial.EnableKeyword("_ALPHABLEND_ON");
            blueprintGhostMaterial.renderQueue=3000;
            foreach(var part in blueprintSelected.parts)
            {
                bool prism=HasCutFootprint(part.footprint),metal=part.metalCut!=null;
                var cube=prism||metal?new GameObject("Cut blueprint preview"):GameObject.CreatePrimitive(PrimitiveType.Cube);
                if(prism)BuildCutPrismMesh(cube,part.footprint,part.size.y);
                if(metal)foreach(var cell in BuildMetalCutCells(part.stock,part.metalCut)){
                    var mesh=MetalCellMesh(cell,part.metalCut.Centre);if(!mesh)continue;
                    var node=new GameObject("Metal blueprint profile"){layer=2};node.transform.SetParent(cube.transform,false);
                    node.AddComponent<MeshFilter>().sharedMesh=mesh;
                    node.AddComponent<MeshRenderer>().sharedMaterial=blueprintGhostMaterial;
                    blueprintMetalPreviewMeshes.Add(mesh);
                }
                cube.layer=2;cube.transform.SetParent(blueprintGhost.transform,false);
                var collider=cube.GetComponent<Collider>();if(collider){collider.enabled=false;Destroy(collider);}
                if(cube.TryGetComponent<Renderer>(out var renderer))renderer.sharedMaterial=blueprintGhostMaterial;
                cube.transform.localScale=prism||metal?Vector3.one:part.size;blueprintGhostParts.Add(cube.transform);
            }
            blueprintAimMode=2;blueprintGhost.SetActive(false);
            CloseMenuUI();Tell("Aim at clear ground outside and press the right trigger. Open Pause to cancel.");
        }

        readonly List<Mesh> blueprintMetalPreviewMeshes=new();
        void StopBlueprintAim()
        {
            blueprintAimMode=0;blueprintNextClearance=0;blueprintPreviewClear=false;
            if(blueprintGhost){blueprintGhost.SetActive(false);Destroy(blueprintGhost);blueprintGhost=null;}
            if(blueprintGhostMaterial){Destroy(blueprintGhostMaterial);blueprintGhostMaterial=null;}
            blueprintGhostParts.Clear();
            foreach(var mesh in blueprintMetalPreviewMeshes)if(mesh)Destroy(mesh);
            blueprintMetalPreviewMeshes.Clear();
        }

        bool BlueprintCornerClear(Vector3 point)
        {
            return InSite(point) && !GarageFloorContains(point);
        }

        bool BlueprintPlacementClear(WorkshopBlueprint bp,RaycastHit hit,out Vector3 pivot)
        {
            pivot=hit.point+Vector3.up*.014f;
            if(bp==null || !CanUseBlueprints || !hit.collider || hit.collider==walker || !rightAim ||
                hit.normal.y<.83f || (hit.point-rightAim.position).sqrMagnitude>UseDistance*UseDistance ||
                !BlueprintCornerClear(hit.point) || OverUncuredFooting(hit.point) ||
                pieces.Count+bp.parts.Count>400 || joints.Count+bp.links.Count>2000)return false;
            var supportingItem=hit.collider.GetComponentInParent<SiteObject>();
            if(supportingItem && (supportingItem.IsTool || supportingItem.BuriedByEarthwork ||
                supportingItem==held || supportingItem==leftHeld || !pieces.Contains(supportingItem)))return false;
            if(hit.collider.attachedRigidbody is Rigidbody support && support &&
               !support.isKinematic && (support.linearVelocity.sqrMagnitude>.01f || support.angularVelocity.sqrMagnitude>.1f))return false;
            Physics.SyncTransforms();
            foreach(var part in bp.parts){
                BlueprintPose(part,pivot,blueprintTurns,blueprintMirrored,out var p,out var rot);
                Vector3 half=BlueprintHalfBounds(part.size,rot);
                Vector3 lo=p-half,hi=p+half;
                if(!InSite(lo) || !InSite(hi))return false;
                if(lo.x<4.24f && hi.x> -4.24f && lo.z<7.39f && hi.z>-.19f)return false;
                var box=new Bounds(p,half*2);
                if(box.SqrDistance(eyes.position)<.55f*.55f || (hasPose && box.SqrDistance(peerHead)<.65f*.65f))return false;
                var halfCollider=Vector3.Max(part.size*.5f-new Vector3(.001f,.001f,.001f),Vector3.one*.0008f);
                int count=Physics.OverlapBoxNonAlloc(p,halfCollider,blueprintHits,rot,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if(count!=0)return false;
            }
            return true;
        }

        bool CommitBlueprintPlacement(WorkshopBlueprint bp,RaycastHit hit)
        {
            if(!BlueprintPlacementClear(bp,hit,out var pivot) ||
                pieces.Count(p=>p && p.MetalCut!=null)+bp.parts.Count(p=>p.metalCut!=null)>MaxVolumeCutPieces)return false;
            int lastJoint=joints.Count;
            var newPieces=new List<SiteObject>(bp.parts.Count);
            try
            {
                foreach(var part in bp.parts){
                    BlueprintPose(part,pivot,blueprintTurns,blueprintMirrored,out var p,out var rot);
                    var item=Spawn(part.stock,part.size,p,rot);
                    newPieces.Add(item);
                    ApplyCutFootprint(item,blueprintMirrored?MirrorCutFootprint(part.footprint):part.footprint);
                    ApplyMetalCut(item,blueprintMirrored?MirrorMetalCut(part.metalCut):part.metalCut);
                    item.WasCut=part.wasCut;
                    if(item.WasCut)item.InspectionLabel+="   /   cut";
                }
                foreach(var e in bp.links)Link(newPieces[e.a],newPieces[e.b]);
                Physics.SyncTransforms();return true;
            }
            catch(Exception)
            {
                if(joints.Count>lastJoint)joints.RemoveRange(lastJoint,joints.Count-lastJoint);
                foreach(var item in newPieces)
                    if(item){pieces.Remove(item);item.gameObject.SetActive(false);Destroy(item.gameObject);}
                return false;
            }
        }

        bool UpdateBlueprintAim(RaycastHit? aimed,bool select,bool blocked)
        {
            if(blueprintAimMode==0)return false;
            if(blocked || !CanUseBlueprints){StopBlueprintAim();return true;}
            if(blueprintAimMode==1)
            {
                if(!select)return true;
                var item=aimed?.collider.GetComponentInParent<SiteObject>();
                if(!TryCaptureBlueprint(item,out var captured)){
                    Tell("Aim at timber, plywood, plasterboard, steel, sheet metal or dry brick that isn't linked to unsupported stock.");
                    return true;
                }
                StopBlueprintAim();blueprintDraft=captured;
                blueprintStatus="Check the materials and name your blueprint.";ShowBlueprintPage();
                return true;
            }
            if(blueprintAimMode!=2 || !blueprintGhost || blueprintSelected==null){StopBlueprintAim();return true;}
            if(!aimed.HasValue){blueprintGhost.SetActive(false);blueprintNextClearance=0;return true;}
            var pivot=aimed.Value.point+Vector3.up*.014f;
            if(Time.realtimeSinceStartup>=blueprintNextClearance){
                blueprintNextClearance=Time.realtimeSinceStartup+.085f;
                blueprintPreviewClear=BlueprintPlacementClear(blueprintSelected,aimed.Value,out _);
            }
            blueprintGhost.SetActive(true);
            for(int i=0;i<blueprintGhostParts.Count;i++){
                BlueprintPose(blueprintSelected.parts[i],pivot,blueprintTurns,blueprintMirrored,out var p,out var r);
                blueprintGhostParts[i].SetPositionAndRotation(p,r);
                if(HasCutFootprint(blueprintSelected.parts[i].footprint) || blueprintSelected.parts[i].metalCut!=null)
                    blueprintGhostParts[i].localScale=new Vector3(blueprintMirrored?-1f:1f,1f,1f);
            }
            blueprintGhostMaterial.color=blueprintPreviewClear?new Color(.28f,.72f,1f,.35f):new Color(1f,.27f,.19f,.33f);
            if(!select)return true;
            if(!CommitBlueprintPlacement(blueprintSelected,aimed.Value)){
                Tell("Not enough room here. Try a clear patch outside the garage.");return true;
            }
            StopBlueprintAim();
            Tell("Blueprint placed. Save the world to keep this build.");
            return true;
        }
    }
}
