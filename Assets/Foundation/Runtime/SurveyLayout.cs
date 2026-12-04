using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    [Serializable] public sealed class SurveyLineData { public string A,B; }

    public sealed partial class FoundationWorld
    {
        static readonly Vector3 StakeSize=new(.053f,.65f,.053f);
        const int MaxSurveyLines=120, MaxSurveyStakes=96;
        readonly List<SurveyLineData> surveyLines=new();
        readonly List<LineRenderer> surveyLineViews=new();
        SiteObject surveyStart,desktopSurveyStart,surveyPackStake;
        Vector3 surveyPackHandOrigin;
        bool surveyPackLeft;

        readonly struct DigRectangle
        {
            readonly Vector2[] corners;
            public DigRectangle(Vector2[] corners){this.corners=corners;}
            public bool Contains(Vector3 point){
                var p=new Vector2(point.x,point.z);
                // Check the planted polygon itself, not its world-axis bounding box.
                for(int i=0;i<4;i++){
                    var start=corners[i];var edge=corners[(i+1)%4]-start;var delta=p-start;
                    if(edge.x*delta.y-edge.y*delta.x < -.004f*edge.magnitude)return false;
                }
                return true;
            }
        }

        static bool TryDigRectangle(Vector3[] points,out DigRectangle bounds)
        {
            bounds=default;
            if(points==null || points.Length!=4)return false;
            Vector2 centre=Vector2.zero;
            var corners=new Vector2[4];
            for(int i=0;i<4;i++){corners[i]=new Vector2(points[i].x,points[i].z);centre+=corners[i];}
            centre*=.25f;
            Array.Sort(corners,(a,b)=>Mathf.Atan2(a.y-centre.y,a.x-centre.x).CompareTo(Mathf.Atan2(b.y-centre.y,b.x-centre.x)));
            var ab=corners[1]-corners[0];var ad=corners[3]-corners[0];
            float width=ab.magnitude,depth=ad.magnitude;
            if(width<.24f || depth<.24f)return false;
            // Allow modest placement error, but still clip each sample to the guides.
            if(Mathf.Abs(Vector2.Dot(ab/width,ad/depth))>.10f ||
               (corners[2]-(corners[0]+ab+ad)).sqrMagnitude>Mathf.Pow(.045f+Mathf.Min(width,depth)*.055f,2))return false;
            for(int i=0;i<4;i++){
                var edge=corners[(i+1)%4]-corners[i];
                var next=corners[(i+2)%4]-corners[(i+1)%4];
                if(edge.x*next.y-edge.y*next.x<=0)return false;
            }
            bounds=new DigRectangle(corners);return true;
        }

        List<DigRectangle> ActiveDigRectangles()
        {
            var stakes=pieces.Where(p=>p && p.Stock==StockKind.SurveyStake && p.gameObject.activeInHierarchy).ToArray();
            var result=new List<DigRectangle>();
            if(stakes.Length<4)return result;
            if(stakes.Length==4 && TryDigRectangle(stakes.Select(p=>p.transform.position).ToArray(),out var automatic)){
                result.Add(automatic);return result;
            }
            // With extra survey pegs, explicit closed four-stake strings mark separate plots.
            var byId=stakes.ToDictionary(p=>p.Id);
            var graph=stakes.ToDictionary(p=>p.Id,p=>new List<string>());
            foreach(var line in surveyLines)
                if(graph.TryGetValue(line.A,out var a) && graph.TryGetValue(line.B,out var b)){a.Add(line.B);b.Add(line.A);}
            var seen=new HashSet<string>();
            foreach(var stake in stakes){
                if(!seen.Add(stake.Id))continue;
                var cluster=new List<string>{stake.Id};
                for(int i=0;i<cluster.Count;i++)foreach(var id in graph[cluster[i]])if(seen.Add(id))cluster.Add(id);
                if(cluster.Count==4 && cluster.All(id=>graph[id].Count==2) &&
                   TryDigRectangle(cluster.Select(id=>byId[id].transform.position).ToArray(),out var marked))result.Add(marked);
            }
            return result;
        }

        SiteObject SurveyPackNear(Vector3 hand)
        {
            float nearest=.115f*.115f;SiteObject best=null;
            foreach(var stake in pieces){
                if(!stake || stake.Stock!=StockKind.SurveyStake || !stake.gameObject.activeInHierarchy)continue;
                var grip=stake.transform.InverseTransformPoint(hand);
                if(grip.y<-.055f || grip.y>.188f)continue;
                float d=new Vector2(grip.x,grip.z).sqrMagnitude;
                if(d<nearest){nearest=d;best=stake;}
            }
            return best;
        }

        void PackSurveyStake(SiteObject stake)
        {
            if(!stake || CrewGuest || stake.Stock!=StockKind.SurveyStake || !pieces.Remove(stake))return;
            if(surveyStart==stake)CancelSurveyGrip();
            if(desktopSurveyStart==stake)desktopSurveyStart=null;
            if(surveyPackStake==stake)surveyPackStake=null;
            surveyLines.RemoveAll(line=>line.A==stake.Id || line.B==stake.Id);
            stake.gameObject.SetActive(false);Destroy(stake.gameObject);
            RebuildSurveyViews();crewRevision++;Feedback(.18f);
            PlayWorkshopCue(WorkshopCue.StakePack,stake.transform.position);
            Tell("Stake packed away.");
        }
        bool surveyLeft;
        LineRenderer surveyPreview;
        Material surveyThread,surveyPullGripMaterial;

        void BuildSurveyStake(Transform mount,bool collider)
        {
            Box("Timber stake",Vector3.up*.019f,new(.050f,.606f,.050f),wood,mount,collider);
            var taper=Box("Set end",Vector3.down*.305f,new(.032f,.035f,.032f),wood,mount,false);
            taper.transform.localRotation=Quaternion.Euler(0,45,0);
            Box("High visibility marker band",Vector3.up*.266f,new(.053f,.045f,.053f),brass,mount,false);
            if(!surveyPullGripMaterial)surveyPullGripMaterial=Shaded("Hi-vis stake pull grip",new Color(.84f,.23f,.055f),.10f);
            Box("Orange pull grip",Vector3.up*.068f,new(.055f,.104f,.055f),
                surveyPullGripMaterial,mount,false);
        }
        static Vector3 StakeKnot(SiteObject stake)=>stake.transform.TransformPoint(Vector3.up*.267f);
        static (string First,string Second) SurveyPairKey(string a,string b)=>string.CompareOrdinal(a,b)<0?(a,b):(b,a);
        static bool SurveySpanOkay(float meters)=>meters>=.27f && meters<=12f;
        LineRenderer MakeSurveyLine(string name)
        {
            var line=new GameObject(name).AddComponent<LineRenderer>();
            if(!surveyThread)surveyThread=Shaded("Builder's orange string",new Color(.91f,.37f,.10f),.06f);
            line.sharedMaterial=surveyThread;line.startWidth=line.endWidth=.010f;
            line.positionCount=2;line.useWorldSpace=true;line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }
        void PaintSurveySegment(LineRenderer view,Vector3 a,Vector3 b){view.SetPosition(0,a);view.SetPosition(1,b);}
        SiteObject SurveyKnotNear(Vector3 hand,SiteObject exclude=null)
        {
            float nearest=.15f*.15f;SiteObject result=null;
            foreach(var stake in pieces){
                if(!stake || stake==exclude || stake.Stock!=StockKind.SurveyStake || !stake.gameObject.activeInHierarchy)continue;
                float sq=(StakeKnot(stake)-hand).sqrMagnitude;
                if(sq<nearest){result=stake;nearest=sq;}
            }
            return result;
        }
        bool TrySurveyGrip(bool left,Transform hand)
        {
            if(CrewGuest || !hardwareXR || surveyStart || surveyPackStake || !hand)return false;
            var shaft=SurveyPackNear(hand.position);
            if(shaft){
                surveyPackStake=shaft;surveyPackHandOrigin=hand.position;surveyPackLeft=left;
                Feedback(.10f);Tell("Lift the orange grip to pull this stake out.");return true;
            }
            var stake=SurveyKnotNear(hand.position);if(!stake)return false;
            surveyStart=stake;surveyLeft=left;
            if(!surveyPreview)surveyPreview=MakeSurveyLine("Survey string preview");
            surveyPreview.gameObject.SetActive(true);
            PaintSurveySegment(surveyPreview,StakeKnot(stake),hand.position);
            Feedback(.10f);return true;
        }
        void UpdateSurveyGrip(bool cancel,bool gripRight,bool gripLeft)
        {
            if(cancel){CancelSurveyGrip();surveyPackStake=null;return;}
            if(surveyPackStake){
                var packHand=surveyPackLeft?leftAnchor:rightAnchor;
                if(!packHand || CrewGuest || !(surveyPackLeft?leftTracked:rightTracked) ||
                   !(surveyPackLeft?gripLeft:gripRight)){surveyPackStake=null;return;}
                var motion=packHand.position-surveyPackHandOrigin;
                if(motion.y>=.13f && new Vector2(motion.x,motion.z).sqrMagnitude<=.22f*.22f)PackSurveyStake(surveyPackStake);
                else if(motion.sqrMagnitude>.65f*.65f)surveyPackStake=null;
                return;
            }
            if(!surveyStart)return;
            var hand=surveyLeft?leftAnchor:rightAnchor;
            if(!hand || !(surveyLeft?leftTracked:rightTracked) || CrewGuest){CancelSurveyGrip();return;}
            var end=SurveyKnotNear(hand.position,surveyStart);
            if(!(surveyLeft?gripLeft:gripRight)){
                if(end)ToggleSurveyLine(surveyStart,end);
                CancelSurveyGrip();return;
            }
            var start=StakeKnot(surveyStart);
            var to=end?StakeKnot(end):hand.position;
            var gap=to-start;
            if(gap.sqrMagnitude>144f){CancelSurveyGrip();return;}
            PaintSurveySegment(surveyPreview,start,to);
        }
        void CancelSurveyGrip()
        {
            surveyStart=null;
            if(surveyPreview)surveyPreview.gameObject.SetActive(false);
        }
        void UseDesktopSurveyStake(SiteObject stake)
        {
            if(CrewGuest || hardwareXR || !stake)return;
            if(!desktopSurveyStart){desktopSurveyStart=stake;Tell("Choose another stake to tie string, or this stake again to pack it.");return;}
            var start=desktopSurveyStart;desktopSurveyStart=null;
            if(start==stake)PackSurveyStake(stake);else ToggleSurveyLine(start,stake);
        }
        bool ToggleSurveyLine(SiteObject a,SiteObject b)
        {
            if(CrewGuest || !a || !b || a==b || a.Stock!=StockKind.SurveyStake || b.Stock!=StockKind.SurveyStake)return false;
            var key=SurveyPairKey(a.Id,b.Id);
            int at=surveyLines.FindIndex(line=>SurveyPairKey(line.A,line.B)==key);
            if(at>=0){surveyLines.RemoveAt(at);RebuildSurveyViews();crewRevision++;Feedback(.14f);return true;}
            var start=StakeKnot(a);var end=StakeKnot(b);
            if(surveyLines.Count>=MaxSurveyLines || !SurveySpanOkay(Vector3.Distance(start,end)))return false;
            // Don't draw a guide through the garage or through a terrain ridge.
            for(int i=1;i<9;i++){
                var p=Vector3.Lerp(start,end,i/9f);
                if(!OutdoorDigCentre(p) || p.y<SoilElevation(p)+.025f)return false;
            }
            surveyLines.Add(new SurveyLineData{A=a.Id,B=b.Id});RebuildSurveyViews();crewRevision++;
            Feedback(.22f);return true;
        }
        void SetSurveyLines(List<SurveyLineData> saved)
        {
            surveyLines.Clear();
            if(saved!=null)surveyLines.AddRange(saved.Select(s=>new SurveyLineData{A=s.A,B=s.B}));
            RebuildSurveyViews();
        }
        void ApplySurveyReplica(List<SurveyLineData> saved)
        {
            if(saved==null && surveyLines.Count==0)return;
            if(saved!=null && surveyLines.Count==saved.Count && !surveyLines.Where((l,i)=>l.A!=saved[i].A || l.B!=saved[i].B).Any())return;
            SetSurveyLines(saved);
        }
        void RebuildSurveyViews()
        {
            foreach(var line in surveyLineViews)if(line){line.gameObject.SetActive(false);Destroy(line.gameObject);}
            surveyLineViews.Clear();
            if(surveyLines.Count==0)return;
            var byId=pieces.Where(p=>p && p.Stock==StockKind.SurveyStake).ToDictionary(p=>p.Id);
            foreach(var saved in surveyLines){
                if(!byId.TryGetValue(saved.A,out var a) || !byId.TryGetValue(saved.B,out var b))continue;
                var line=MakeSurveyLine("Builder's string");
                PaintSurveySegment(line,StakeKnot(a),StakeKnot(b));surveyLineViews.Add(line);
            }
        }
        void ResetSurvey()
        {
            CancelSurveyGrip();desktopSurveyStart=surveyPackStake=null;SetSurveyLines(null);
        }
        static void ValidateSurvey(WorldData w)
        {
            var stakes=w.Pieces.Where(p=>p.Stock==StockKind.SurveyStake).ToDictionary(p=>p.Id);
            if(stakes.Count>MaxSurveyStakes)throw new InvalidDataException("Too many survey stakes.");
            if(w.SurveyLines==null)return;
            if(w.SurveyLines.Count>MaxSurveyLines)throw new InvalidDataException("Too many survey lines.");
            var seen=new HashSet<(string,string)>();
            foreach(var line in w.SurveyLines){
                if(line==null || string.IsNullOrEmpty(line.A) || string.IsNullOrEmpty(line.B) || line.A==line.B ||
                   !stakes.TryGetValue(line.A,out var a) || !stakes.TryGetValue(line.B,out var b) ||
                   !SurveySpanOkay(Vector3.Distance(a.Position,b.Position)) || !seen.Add(SurveyPairKey(line.A,line.B)))
                    throw new InvalidDataException("Invalid survey line.");
            }
        }
    }
}
