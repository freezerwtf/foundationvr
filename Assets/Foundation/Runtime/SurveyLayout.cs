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
        SiteObject surveyStart,desktopSurveyStart;
        bool surveyLeft;
        LineRenderer surveyPreview;
        Material surveyThread;

        void BuildSurveyStake(Transform mount,bool collider)
        {
            Box("Timber stake",Vector3.up*.019f,new(.050f,.606f,.050f),wood,mount,collider);
            var taper=Box("Set end",Vector3.down*.305f,new(.032f,.035f,.032f),wood,mount,false);
            taper.transform.localRotation=Quaternion.Euler(0,45,0);
            Box("High visibility marker band",Vector3.up*.266f,new(.053f,.045f,.053f),brass,mount,false);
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
            if(CrewGuest || !hardwareXR || surveyStart || !hand)return false;
            var stake=SurveyKnotNear(hand.position);if(!stake)return false;
            surveyStart=stake;surveyLeft=left;
            if(!surveyPreview)surveyPreview=MakeSurveyLine("Survey string preview");
            surveyPreview.gameObject.SetActive(true);
            PaintSurveySegment(surveyPreview,StakeKnot(stake),hand.position);
            Feedback(.10f);return true;
        }
        void UpdateSurveyGrip(bool cancel,bool gripRight,bool gripLeft)
        {
            if(cancel){CancelSurveyGrip();return;}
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
            if(!desktopSurveyStart){desktopSurveyStart=stake;Tell("Choose the other stake to tie the line.");return;}
            var start=desktopSurveyStart;desktopSurveyStart=null;
            if(start!=stake)ToggleSurveyLine(start,stake);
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
            CancelSurveyGrip();desktopSurveyStart=null;SetSurveyLines(null);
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
