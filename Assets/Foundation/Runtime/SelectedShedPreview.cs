using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        // The untested source assets live outside Resources. A concrete, reviewable
        // preview prefab must be opted in explicitly. With either resource missing,
        // the current authored garage stays completely unchanged.
        bool selectedShedActive;
        Transform selectedShedHinge;
        Quaternion selectedShedClosed;
        Vector3 selectedShedX,selectedShedY,selectedShedOrigin,selectedShedNail,selectedShedWeld;
        float selectedShedOpenAngle,selectedShedHandStart;
        const float SelectedShedFloor=.0232f,SelectedShedFront=1.8006f;
        Vector3 ShedPoint(float x,float y,float z)=>selectedShedOrigin+selectedShedX*x+selectedShedY*y+Vector3.up*(z-SelectedShedFloor);
        static Transform ShedPart(GameObject root,string name)=>root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==name);
        static bool SelectedShedLayout(Vector3 nail,Vector3 weld,Vector3 entry,out Vector3 basisX,out Vector3 basisY)
        {
            basisY=(weld-nail)/2.53f;basisX=(entry-nail-.61f*basisY)/3.83f;
            var lenX=basisX.magnitude;var lenY=basisY.magnitude;
            return float.IsFinite(lenX) && float.IsFinite(lenY) && lenX>.0005f && lenX<150f && lenY>.0005f && lenY<150f &&
                Mathf.Abs(lenX/lenY-1)<.03f && Mathf.Abs(basisX.normalized.y)<.02f && Mathf.Abs(basisY.normalized.y)<.02f &&
                Mathf.Abs(Vector3.Dot(basisX.normalized,basisY.normalized))<.03f;
        }
        bool TryBuildSelectedShed()
        {
            if(!Resources.Load<TextAsset>("SelectedShedPreview/Enable"))return false;
            var prefab=Resources.Load<GameObject>("SelectedShedPreview/Workshop");
            if(!prefab)return false;
            var stage=new GameObject("Selected shed / preview");stage.SetActive(false);
            try{
                var model=Instantiate(prefab,stage.transform,false);
                var nail=ShedPart(model,"Bench_Nailing_Position");var weld=ShedPart(model,"Bench_Welding_Position");
                var entry=ShedPart(model,"EntryApproach");var hinge=ShedPart(model,"EntryDoorHinge");
                var handle=ShedPart(model,"EntryDoorHandle");var shell=ShedPart(model,"ShedShell");
                var chest=ShedPart(model,"Decor_ToolChest_Position");var offcuts=ShedPart(model,"Decor_Offcuts_Position");
                if(!nail || !weld || !entry || !hinge || !handle || !shell || !chest || !offcuts ||
                   !handle.IsChildOf(hinge) || !SelectedShedLayout(nail.position,weld.position,entry.position,out var x,out var y))
                    throw new InvalidDataException("The measured layout, wall shell or entry hinge does not match.");
                var doorMesh=hinge.GetComponent<MeshFilter>();
                var mainShell=shell.GetComponent<MeshFilter>();
                if(!doorMesh || !doorMesh.sharedMesh || !mainShell || !mainShell.sharedMesh)
                    throw new InvalidDataException("The shed shell or independent door mesh is missing.");
                model.transform.localScale*=2f/(x.magnitude+y.magnitude);
                stage.transform.rotation=Quaternion.FromToRotation(Vector3.ProjectOnPlane(x,Vector3.up),Vector3.back);
                if(!SelectedShedLayout(nail.position,weld.position,entry.position,out x,out y))
                    throw new InvalidDataException("The placed shed basis did not validate.");
                selectedShedX=x.normalized;selectedShedY=y.normalized;
                selectedShedOrigin=nail.position+x*1.28f+y*1.58f;
                var shift=new Vector3(.15f,.12f,.14f)-ShedPoint(SelectedShedFront,-.97f,SelectedShedFloor);
                stage.transform.position+=shift;selectedShedOrigin+=shift;
                selectedShedNail=nail.position;selectedShedWeld=weld.position;

                foreach(var c in model.GetComponentsInChildren<Collider>(true))c.enabled=false;
                Material previewLamp=null;
                foreach(var renderer in model.GetComponentsInChildren<Renderer>(true)){
                    renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                    var slots=renderer.sharedMaterials;
                    for(int i=0;i<slots.Length;i++){
                        var material=slots[i];if(!material)continue;
                        if(material.name.IndexOf("Bar light",StringComparison.OrdinalIgnoreCase)<0)continue;
                        if(!previewLamp)previewLamp=new Material(material){name="Selected shed lamp"};
                        slots[i]=previewLamp;renderer.sharedMaterials=slots;
                    }
                }
                void Solid(string label,float x,float y,float z,float dx,float dy,float dz){
                    var go=new GameObject(label);go.transform.SetParent(stage.transform,true);
                    go.transform.SetPositionAndRotation(ShedPoint(x,y,z),Quaternion.LookRotation(selectedShedX,Vector3.up));
                    var shape=go.AddComponent<BoxCollider>();shape.size=new Vector3(dy,dz,dx);shape.contactOffset=.007f;
                }
                // Preserve an unobstructed 1.2 m entry: only wall sides and lintel
                // are solid. Collisions use measured extents instead of 61K mesh faces.
                Solid("Concrete slab",0,-.07f,SelectedShedFloor-.061f,3.60f,5.40f,.122f);
                Solid("Shed rear wall",-1.799f,-.07f,1.20f,.10f,5.40f,2.35f);
                Solid("Shed left wall",0,-2.770f,1.20f,3.60f,.10f,2.35f);
                Solid("Shed right wall",0,2.630f,1.20f,3.60f,.10f,2.35f);
                Solid("Shed lower entry wall",SelectedShedFront,-2.17f,1.20f,.11f,1.20f,2.35f);
                Solid("Shed upper entry wall",SelectedShedFront,1.13f,1.20f,.11f,3f,2.35f);
                Solid("Shed entry lintel",SelectedShedFront,-.97f,2.36f,.12f,1.20f,.25f);

                void BenchBox(string name){
                    var part=ShedPart(model,name);var mesh=part?part.GetComponent<MeshFilter>():null;
                    if(!mesh || !mesh.sharedMesh)throw new InvalidDataException("A measured worktop was missing.");
                    var bounds=mesh.sharedMesh.bounds;
                    var box=part.gameObject.AddComponent<BoxCollider>();
                    box.center=bounds.center;box.size=Vector3.Max(bounds.size,new(.02f,.02f,.02f));box.contactOffset=.004f;
                }
                BenchBox("Nailing bench worktop");BenchBox("Welding bench worktop");BenchBox("Tool cabinet case");
                var leafBounds=doorMesh.sharedMesh.bounds;
                var leaf=doorMesh.gameObject.AddComponent<BoxCollider>();
                leaf.center=leafBounds.center;leaf.size=Vector3.Max(leafBounds.size,new(.027f,.027f,.027f));leaf.contactOffset=.005f;
                var handleHit=new GameObject("Shed door handle");
                handleHit.transform.SetParent(handle,false);
                // Cancel FBX's nested import scale so the radius is in game metres.
                var hs=handle.lossyScale;handleHit.transform.localScale=new(1f/Mathf.Max(.001f,Mathf.Abs(hs.x)),
                    1f/Mathf.Max(.001f,Mathf.Abs(hs.y)),1f/Mathf.Max(.001f,Mathf.Abs(hs.z)));
                handleHit.AddComponent<SphereCollider>().radius=.087f;
                var action=handleHit.AddComponent<SiteAction>();action.Caption="Shed door";
                action.Run=()=>{if(CrewGuest)return;float next=shutterTravel>.5f?0:1;
                    if(next>shutterTravel && SelectedShedDoorOccupied()){Tell("Move away from the door.");return;}
                    SetShutterTravel(next);crewRevision++;};
                var pivot=hinge.position;var lever=handle.position-pivot;
                float scorePositive=Vector3.Dot(Quaternion.AngleAxis(100,Vector3.up)*lever,selectedShedX);
                float scoreNegative=Vector3.Dot(Quaternion.AngleAxis(-100,Vector3.up)*lever,selectedShedX);
                if(Mathf.Abs(Vector3.ProjectOnPlane(lever,Vector3.up).magnitude-1.024f)>.12f || Mathf.Max(scorePositive,scoreNegative)<.7f)
                    throw new InvalidDataException("The marked handle cannot sweep into the outside apron.");
                selectedShedHinge=hinge;selectedShedClosed=hinge.rotation;
                selectedShedOpenAngle=scorePositive>scoreNegative?100f:-100f;
                shutterPanel=new GameObject("Selected shed door state");shutterPanel.transform.SetParent(stage.transform,false);
                shutterPull=handleHit.transform;shutterPullOutside=handleHit.transform;
                stand=entry.position-Vector3.up*.12f;
                ApplySelectedShedTravel(0);
                exactGarageLamp=previewLamp;exactGarageLampOn=new Color(1.4f,1.36f,1.24f);
                stage.SetActive(true);
                Debug.Log("[Foundation] Selected shed preview loaded, hinged entry and two authored worktops.");
                return true;
            }catch(Exception error){
                stage.SetActive(false);Destroy(stage);
                Debug.LogWarning("[Foundation] Selected shed preview invalid; the current workshop remains active. "+error.Message);
                return false;
            }
        }
        void ApplySelectedShedTravel(float travel)
        {
            if(!selectedShedHinge)return;
            selectedShedHinge.rotation=Quaternion.AngleAxis(selectedShedOpenAngle*(1f-travel),Vector3.up)*selectedShedClosed;
            if(shutterPanel)shutterPanel.SetActive(travel>.002f);
        }
        bool SelectedShedDoorOccupied()
        {
            bool InSweep(Vector3 at){
                var relative=at-selectedShedOrigin;
                float x=Vector3.Dot(relative,selectedShedX),y=Vector3.Dot(relative,selectedShedY);
                return x>=SelectedShedFront-.23f && x<=SelectedShedFront+1.28f && y>=-1.79f && y<=-.18f;
            }
            return (eyes && InSweep(eyes.position)) || (hasPose && InSweep(peerHead));
        }
        float SelectedShedHandleAngle(Vector3 point)
        {
            var offset=Vector3.ProjectOnPlane(point-selectedShedHinge.position,Vector3.up);
            return Vector3.SignedAngle(Vector3.forward,offset,Vector3.up);
        }
        void UpdateSelectedShedHandle(Transform hand)
        {
            if(!selectedShedHinge || !hand)return;
            float delta=desktopShutterGrip?Mathf.DeltaAngle(shutterGripPitch,eyes.eulerAngles.y):
                Mathf.DeltaAngle(selectedShedHandStart,SelectedShedHandleAngle(hand.position));
            float next=Mathf.Clamp01(shutterGripTravel-delta/selectedShedOpenAngle);
            if(next>shutterTravel && SelectedShedDoorOccupied()){Tell("Move away from the door.");return;}
            if(Mathf.Abs(next-shutterTravel)>.001f){SetShutterTravel(next);crewRevision++;}
        }
        Vector2[] SelectedShedLightAnchors()=>new[]{new Vector2(selectedShedNail.x,selectedShedNail.z-.65f),
            new Vector2(selectedShedWeld.x,selectedShedWeld.z-.65f)};
        void BuildGaragePaletteTool(ToolKind kind,Vector3 fallback)
        {
            if(!selectedShedActive){BuildPaletteTool(kind,fallback);return;}
            var p=kind==ToolKind.Welder || kind==ToolKind.AngleGrinder || kind==ToolKind.PlasteringFloat?selectedShedWeld:selectedShedNail;
            float spread=((int)kind%4-1.5f)*.10f;
            p+=Vector3.up*1.105f+selectedShedY*spread+selectedShedX*.02f;
            if(kind==ToolKind.Shovel)p=ShedPoint(1.18f,2.05f,.75f);
            BuildPaletteTool(kind,p);
        }
        void BuildSelectedShedSwitch()
        {
            var at=ShedPoint(1.66f,-1.88f,1.27f);
            var light=Box("Shed light switch",at,new(.095f,.135f,.041f),porcelain);
            var run=light.AddComponent<SiteAction>();run.Caption="Lights";
            run.Run=()=>{SetGaragePracticalLights(!lit);crewRevision++;};
        }
    }
}
