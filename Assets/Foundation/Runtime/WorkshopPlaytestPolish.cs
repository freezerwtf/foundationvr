using UnityEngine;
using UnityEngine.UI;
namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
#if FOUNDATION_CREW_TEST
        bool introComplete=true;
#else
        bool introComplete;
#endif
        float introStart=-1;
        RectTransform introSweep;
        CanvasGroup introWords;
        const float IntroDuration=5f;
        void DrawStudioIntro()
        {
            Fill(menuPage,"Studio intro background",-520,-310,1840,1120,new Color32(18,23,24,255));
            var card=UiRect(menuPage,"Studio title",90,95,620,250);
            introWords=card.gameObject.AddComponent<CanvasGroup>();introWords.alpha=0;introWords.blocksRaycasts=false;
            Label(card,"Foundation title","FOUNDATION",0,45,620,83,62,UiCream,FontStyle.Bold,TextAnchor.MiddleCenter);
            Label(card,"Freezer credit","Made by Freezer.wtf",0,129,620,44,24,UiMute,FontStyle.Normal,TextAnchor.MiddleCenter);
            Fill(card,"Track",165,193,290,4,UiLine);
            introSweep=Fill(card,"Sweep",165,193,1,4,UiGold).rectTransform;
        }
        void UpdateStudioIntro()
        {
            if(introComplete || !atTitle || !IsMainMenuOpen() || (hardwareXR&&!poseReady))return;
            if(introStart<0)introStart=Time.unscaledTime;
            float t=Mathf.Clamp01((Time.unscaledTime-introStart)/IntroDuration);
            if(introWords)introWords.alpha=Mathf.SmoothStep(0,1,t*5f)*Mathf.SmoothStep(0,1,(1-t)*5f);
            if(introSweep)introSweep.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,290f*t);
            if(t<1)return;
            introComplete=true;DrawMenuPage();
        }

        AudioSource impactSpeaker,drillSpeaker;
        AudioClip hammerImpact,sawDrag;
        readonly RaycastHit[] heldToolCasts=new RaycastHit[64];
        readonly Collider[] heldToolOverlaps=new Collider[48];
        AudioSource ToolSpeaker(string label)
        {
            var o=new GameObject(label);o.transform.SetParent(transform,false);
            var source=o.AddComponent<AudioSource>();source.playOnAwake=false;source.spatialBlend=1;source.rolloffMode=AudioRolloffMode.Logarithmic;
            source.minDistance=.22f;source.maxDistance=11;source.dopplerLevel=0;return source;
        }
        void CreateWorkshopToolAudio()
        {
            const int rate=24000;
            impactSpeaker=ToolSpeaker("Hammer impacts");drillSpeaker=ToolSpeaker("Drill motor");drillSpeaker.loop=true;
            hammerImpact=AudioClip.Create("Hammer on timber",3200,1,rate,false);
            var hammer=new float[3200];var noise=new System.Random(371);
            for(int i=0;i<hammer.Length;i++){
                float t=i/(float)rate;
                hammer[i]=Mathf.Clamp((.48f*Mathf.Sin(2*Mathf.PI*178*t)*Mathf.Exp(-43*t)+
                    .26f*Mathf.Sin(2*Mathf.PI*910*t)*Mathf.Exp(-92*t)+
                    ((float)noise.NextDouble()-.5f)*.7f*Mathf.Exp(-188*t))*Mathf.Min(1,i*.3f),-.9f,.9f);
            }
            hammerImpact.SetData(hammer,0);
            var saw=new float[3000];float previous=0f;
            for(int i=0;i<saw.Length;i++){
                float sample=(float)noise.NextDouble()*2f-1f;
                float t=i/(float)saw.Length;
                saw[i]=(sample-previous)*(.26f+.17f*Mathf.Sin(i*.039f))*Mathf.Sin(Mathf.PI*t);
                previous=sample;
            }
            sawDrag=AudioClip.Create("Saw teeth on wood",saw.Length,1,rate,false);
            sawDrag.SetData(saw,0);
            var drill=new float[rate];
            for(int i=0;i<drill.Length;i++){
                float t=i/(float)rate;
                float w=2*Mathf.PI*t;
                drill[i]=(.25f*Mathf.Sin(193*w)+.16f*Mathf.Sin(386*w)+.085f*Mathf.Sin(772*w)
                    +.06f*Mathf.Sin(1127*w))*(.8f+.2f*Mathf.Sin(42*w));
            }
            drillSpeaker.clip=AudioClip.Create("Drill motor loop",drill.Length,1,rate,false);
            drillSpeaker.clip.SetData(drill,0);drillSpeaker.volume=0;
        }
        void PlayHammerImpact(Vector3 at)
        {
            if(!impactSpeaker || !hammerImpact)return;
            impactSpeaker.transform.position=at;impactSpeaker.pitch=1+Mathf.Sin(Time.time*43f)*.06f;
            impactSpeaker.PlayOneShot(hammerImpact,.58f);
        }
        void PlaySawDrag(Vector3 at)
        {
            if(!impactSpeaker || !sawDrag)return;
            impactSpeaker.transform.position=at;impactSpeaker.pitch=1.0f;
            impactSpeaker.PlayOneShot(sawDrag,.28f);
        }

        void UpdateDrillAudio(SiteObject drill)
        {
            if(!drillSpeaker)return;
            bool running=drill && drill.IsTool && drill.Tool==ToolKind.Drill;
            if(running){drillSpeaker.transform.position=drill.transform.position;drillSpeaker.pitch=ToolAlternate(drill)?.86f:1f;if(!drillSpeaker.isPlaying)drillSpeaker.Play();}
            drillSpeaker.volume=Mathf.MoveTowards(drillSpeaker.volume,running?.24f:0,Time.unscaledDeltaTime*3.8f);
            if(!running && drillSpeaker.volume<=0 && drillSpeaker.isPlaying)drillSpeaker.Stop();
        }
        bool IsToolSolidStock(Collider c,SiteObject tool)
        {
            var part=c.GetComponentInParent<SiteObject>();
            if(!part)return c!=walker && (c.name.Contains("wall",System.StringComparison.OrdinalIgnoreCase) || c.name.Contains("bench",System.StringComparison.OrdinalIgnoreCase) || c.name.Contains("worktop",System.StringComparison.OrdinalIgnoreCase));
            return part!=tool && !part.IsTool &&
                (IsTimberStock(part.Stock) || IsSteelStock(part.Stock) || part.Stock==StockKind.Brick ||
                 part.Stock==StockKind.Drywall || part.Stock==StockKind.Concrete || part.Stock==StockKind.Nail ||
                 part.Stock==StockKind.Screw || part.Stock==StockKind.AngleBracket);
        }
        void KeepToolBodyOutsideStock(SiteObject tool,ref Vector3 pos,ref Quaternion rot)
        {
            var box=tool.GetComponent<BoxCollider>();if(!box)return;
            // Sweep the rigid body of each tool without pretending that its
            // work face, a cutting edge, or the long drill bit is a solid cuboid.
            var ext=box.size*.36f;
            var bodyCenter=box.center;
            if(tool.Tool==ToolKind.HandSaw && tool.HasGripLocal){
                bodyCenter=tool.GripLocal;
                ext=new Vector3(box.size.x*.105f,box.size.y*.26f,box.size.z*.42f);
            }else if(tool.Tool==ToolKind.Drill){
                ext=new Vector3(box.size.x*.42f,box.size.y*.38f,box.size.z*.30f);
                bodyCenter-=Vector3.forward*box.size.z*.065f;
            }
            ConstrainToolProxy(tool,bodyCenter,ext,ref pos,ref rot);
            if(tool.Tool==ToolKind.Drill && tool.WorkingTip)
                ConstrainToolProxy(tool,tool.WorkingTip.localPosition-Vector3.forward*.011f,
                    new Vector3(.003f,.003f,.007f),ref pos,ref rot);
            if(tool.Tool==ToolKind.HandSaw){
                // The spine cannot disappear into wood; keep a small working
                // depth below it so the teeth can make a physical saw stroke.
                ConstrainToolProxy(tool,box.center+Vector3.up*box.size.y*.20f,
                    new Vector3(box.size.x*.40f,box.size.y*.13f,Mathf.Min(.009f,box.size.z*.20f)),
                    ref pos,ref rot);
            }
            if(tool.Tool==ToolKind.Hammer){
                var face=FindToolMarker(tool,"FoundationHammerFace");
                if(face){
                    ConstrainToolProxy(tool,face.localPosition-Vector3.right*box.size.x*.14f,
                        new Vector3(box.size.x*.104f,box.size.y*.06f,box.size.z*.44f),ref pos,ref rot);
                    ConstrainHammerAgainstHeads(tool,face.localPosition,ref pos,rot);
                }
            }
        }

        void ConstrainToolProxy(SiteObject tool,Vector3 center,Vector3 ext,ref Vector3 pos,ref Quaternion rot)
        {
            Vector3 start=tool.transform.TransformPoint(center),end=pos+rot*center;
            var travel=end-start;float d=travel.magnitude;
            if(d>.001f){
                var dir=travel/d;float safe=d;
                int hits=Physics.BoxCastNonAlloc(start,ext,dir,heldToolCasts,tool.transform.rotation,d,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int i=0;i<hits;i++){
                    var hit=heldToolCasts[i];
                    if(hit.distance<=.0001f || !IsToolSolidStock(hit.collider,tool))continue;
                    safe=Mathf.Min(safe,Mathf.Max(0,hit.distance-.001f));
                }
                var other=tool==held?leftHeld:tool==leftHeld?held:null;
                if(other && !other.IsTool && (IsTimberStock(other.Stock) || IsSteelStock(other.Stock) ||
                    other.Stock==StockKind.Brick || other.Stock==StockKind.Drywall)){
                    // Held stock suppresses its Rigidbody collider. Check its
                    // local bounds directly so two-handed construction still collides.
                    var tr=other.transform;
                    var localStart=tr.InverseTransformPoint(start);
                    var localEnd=tr.InverseTransformPoint(end);
                    float padding=Mathf.Min(ext.x,Mathf.Min(ext.y,ext.z));
                    if(TryHeldStockEntry(localStart,localEnd,other.Extents*.5f+Vector3.one*padding,out var entry))
                        safe=Mathf.Min(safe,Mathf.Max(0,d*entry-.001f));
                }
                if(safe<d)pos-=dir*(d-safe);
            }
            int overlaps=Physics.OverlapBoxNonAlloc(pos+rot*center,ext,heldToolOverlaps,rot,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<overlaps;i++)if(IsToolSolidStock(heldToolOverlaps[i],tool)){
                // Re-evaluate with the last accepted orientation rather than
                // allowing controller rotation to tunnel through a surface.
                var orientation=tool.transform.rotation;
                var target=pos+rot*center;
                var adjusted=target-orientation*center;
                int test=Physics.OverlapBoxNonAlloc(adjusted+orientation*center,ext,heldToolOverlaps,orientation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                bool blocked=false;
                for(int j=0;j<test;j++)if(IsToolSolidStock(heldToolOverlaps[j],tool)){blocked=true;break;}
                if(!blocked){rot=orientation;pos=adjusted;}
                else if(Quaternion.Angle(rot,orientation)>.001f){rot=orientation;pos=tool.transform.position;}
                break;
            }
        }

        static bool TryHeldStockEntry(Vector3 from,Vector3 to,Vector3 half,out float entry)
        {
            entry=0;
            if(Mathf.Abs(from.x)<=half.x && Mathf.Abs(from.y)<=half.y && Mathf.Abs(from.z)<=half.z)return false;
            var travel=to-from;
            float exit=1;
            for(int i=0;i<3;i++){
                if(Mathf.Abs(travel[i])<.00001f){if(Mathf.Abs(from[i])>half[i])return false;continue;}
                float a=(-half[i]-from[i])/travel[i],b=(half[i]-from[i])/travel[i];
                entry=Mathf.Max(entry,Mathf.Min(a,b));exit=Mathf.Min(exit,Mathf.Max(a,b));
                if(exit<entry)return false;
            }
            return entry<=1 && exit>=0;
        }

        void ConstrainHammerAgainstHeads(SiteObject tool,Vector3 localFace,ref Vector3 pos,Quaternion rot)
        {
            var from=tool.transform.TransformPoint(localFace);
            var to=pos+rot*localFace;
            var movement=to-from;
            if(movement.sqrMagnitude<.00001f)return;
            float closest=1f;
            foreach(var nail in placedNails.Values){
                if(!nail.Board || !nail.Nail || nail.Nail.Stock!=StockKind.Nail || nail.Strikes>=3)continue;
                var head=FastenerHead(nail);var axis=FastenerAxis(nail);
                float old=Vector3.Dot(from-head,axis),advance=Vector3.Dot(movement,axis);
                if(old<=.001f || old>.22f || advance>=-.001f)continue;
                float t=(.001f-old)/advance;
                if(t<0 || t>=closest)continue;
                if((from+t*movement-head).sqrMagnitude>.021f*.021f)continue;
                closest=t;
            }
            if(closest<1f)pos-=movement*(1f-closest);
        }    }
}