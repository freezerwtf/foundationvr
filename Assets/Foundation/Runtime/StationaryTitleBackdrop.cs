using UnityEngine;
using UnityEngine.Rendering;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int TitleBackdropLayer=29;
        const int StationaryTitleMask=(1<<31)|(1<<30)|(1<<TitleBackdropLayer);
        static readonly Vector3 TitleWorkshopObservation=new(0f,0f,1.20f);
        Transform stationaryTitleBackdrop;

        void ShowStationaryTitleBackdrop(bool show)
        {
            if(show && !stationaryTitleBackdrop)BuildStationaryTitleBackdrop();
            if(stationaryTitleBackdrop)stationaryTitleBackdrop.gameObject.SetActive(show);
        }

        void OrientStationaryTitleBackdrop(Vector3 facing)
        {
            if(!titleSceneShowing || !stationaryTitleBackdrop || !walker || !eyes || facing.sqrMagnitude<.01f)return;
            // Anchor the stage only on the same event that positions the title menu.
            // Ordinary head rotation/roomscale motion does not drag the stage.
            var floor=new Vector3(eyes.position.x,walker.transform.position.y,eyes.position.z);
            stationaryTitleBackdrop.SetPositionAndRotation(floor,Quaternion.LookRotation(facing,Vector3.up));
        }

        void BuildStationaryTitleBackdrop()
        {
            var stage=new GameObject("Stationary title workshop vignette");
            stage.layer=TitleBackdropLayer;
            stationaryTitleBackdrop=stage.transform;
            stationaryTitleBackdrop.SetParent(transform,false);
            GameObject authored=exactGarageActive?GameObject.Find("Foundation garage / Daniel's reference"):null;
            int copied=0;
            if(authored){
                foreach(var source in authored.GetComponentsInChildren<MeshRenderer>()){
                    var filter=source.GetComponent<MeshFilter>();
                    if(!source.enabled || !filter || !filter.sharedMesh)continue;
                    var item=new GameObject("Title geometry / "+source.gameObject.name);
                    item.layer=TitleBackdropLayer;
                    item.transform.SetParent(stationaryTitleBackdrop,false);
                    item.transform.SetLocalPositionAndRotation(source.transform.position-TitleWorkshopObservation,source.transform.rotation);
                    item.transform.localScale=source.transform.lossyScale;
                    item.AddComponent<MeshFilter>().sharedMesh=filter.sharedMesh;
                    var render=item.AddComponent<MeshRenderer>();render.sharedMaterials=source.sharedMaterials;
                    render.shadowCastingMode=ShadowCastingMode.Off;
                    render.lightProbeUsage=LightProbeUsage.Off;
                    render.reflectionProbeUsage=ReflectionProbeUsage.Off;
                    copied++;
                }
            }
            void Scenery(string name,Vector3 point,Vector3 size,Material material)
            {
                var prop=GameObject.CreatePrimitive(PrimitiveType.Cube);
                prop.name=name;prop.layer=TitleBackdropLayer;prop.transform.SetParent(stationaryTitleBackdrop,false);
                prop.transform.localPosition=point;prop.transform.localScale=size;
                if(prop.TryGetComponent<Collider>(out var collider)){collider.enabled=false;Destroy(collider);}
                var render=prop.GetComponent<MeshRenderer>();render.sharedMaterial=material;
                render.shadowCastingMode=ShadowCastingMode.Off;
                render.lightProbeUsage=LightProbeUsage.Off;
                render.reflectionProbeUsage=ReflectionProbeUsage.Off;
            }
            Scenery("Title yard ground",new(0,-.215f,0),new(48,.20f,48),cement?cement:concrete);
            if(copied<4){
                // Keep the same camera composition even when a save picks another shed
                // or the reference asset is unavailable; no active world is rendered.
                Scenery("Title workshop slab",new(0,-.05f,2.45f),new(8.1f,.16f,6.6f),cement);
                Scenery("Title back wall",new(0,1.64f,5.6f),new(8.1f,3.4f,.16f),paint);
                Scenery("Title side wall",new(-4.02f,1.64f,2.4f),new(.16f,3.4f,6.5f),paint);
                Scenery("Title roof",new(0,3.33f,2.4f),new(8.1f,.16f,6.5f),millwork);
                Scenery("Title bench top",new(-1.8f,.98f,4.94f),new(3.0f,.14f,.72f),benchTimber);
                for(int side=-1;side<=1;side+=2){
                    Scenery("Title bench frame",new(-1.8f+side*1.37f,.45f,4.94f),new(.14f,.88f,.65f),iron);
                    Scenery("Title roof beam",new(side*2.2f,3.16f,2.4f),new(.18f,.18f,6.5f),millwork);
                    Scenery("Title practical strip",new(side*1.7f,3.17f,3.2f),new(.16f,.07f,2.1f),lampLens);
                }
                for(int shelf=0;shelf<3;shelf++)
                    Scenery("Title storage shelf",new(2.36f,.48f+shelf*.54f,5.12f),new(2.1f,.12f,.61f),benchTimber);
            }
        }
    }
}