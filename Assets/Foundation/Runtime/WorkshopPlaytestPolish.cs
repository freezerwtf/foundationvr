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
        const float IntroDuration=1.60f;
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
        AudioClip hammerImpact;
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
        void UpdateDrillAudio(SiteObject drill)
        {
            if(!drillSpeaker)return;
            bool running=drill && drill.IsTool && drill.Tool==ToolKind.Drill;
            if(running){drillSpeaker.transform.position=drill.transform.position;if(!drillSpeaker.isPlaying)drillSpeaker.Play();}
            drillSpeaker.volume=Mathf.MoveTowards(drillSpeaker.volume,running?.24f:0,Time.unscaledDeltaTime*3.8f);
            if(!running && drillSpeaker.volume<=0 && drillSpeaker.isPlaying)drillSpeaker.Stop();
        }
        bool IsToolSolidStock(Collider c,SiteObject tool)
        {
            var part=c.GetComponentInParent<SiteObject>();
            if(!part)return c!=walker && (c.name.Contains("wall",System.StringComparison.OrdinalIgnoreCase) || c.name.Contains("bench",System.StringComparison.OrdinalIgnoreCase) || c.name.Contains("worktop",System.StringComparison.OrdinalIgnoreCase));
            return part!=tool && !part.IsTool &&
                (IsTimberStock(part.Stock) || IsSteelStock(part.Stock) || part.Stock==StockKind.Brick ||
                 part.Stock==StockKind.Drywall || part.Stock==StockKind.Concrete);
        }
        void KeepToolBodyOutsideStock(SiteObject tool,ref Vector3 pos,ref Quaternion rot)
        {
            var box=tool.GetComponent<BoxCollider>();if(!box)return;
            // The shortened shell blocks the body while leaving the active nose or edge room to contact stock.
            var ext=box.size*.33f;
            var bodyCenter=box.center;
            if(tool.Tool==ToolKind.HandSaw && tool.HasGripLocal){
                // Let the blade enter its kerf. Only the thick handle blocks hand motion.
                bodyCenter=tool.GripLocal;
                ext=new Vector3(box.size.x*.105f,box.size.y*.26f,box.size.z*.42f);
            }
            Vector3 start=tool.transform.TransformPoint(bodyCenter),end=pos+rot*bodyCenter;
            var travel=end-start;float d=travel.magnitude;
            if(d>.001f){
                var dir=travel/d;float safe=d;
                int hits=Physics.BoxCastNonAlloc(start,ext,dir,heldToolCasts,tool.transform.rotation,d,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int i=0;i<hits;i++)if(IsToolSolidStock(heldToolCasts[i].collider,tool))
                    safe=Mathf.Min(safe,Mathf.Max(0,heldToolCasts[i].distance-.002f));
                if(safe<d)pos-=dir*(d-safe);
            }
            int overlaps=Physics.OverlapBoxNonAlloc(pos+rot*bodyCenter,ext,heldToolOverlaps,rot,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<overlaps;i++)if(IsToolSolidStock(heldToolOverlaps[i],tool)){rot=tool.transform.rotation;break;}
        }
    }
}