using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        SiteObject scoreTarget, snapTarget;
        float scoreX,scoreStartZ,scoreLastZ,snapStartY;
        int scoreFace;
        bool scoreFromPositive,snapUsesLeft;

        // Held stock has its collider disabled. Work in stock-local coordinates rather than
        // relying on a forward ray (which could miss the felt tip or hit the handle).
        bool FindKnifeContact(SiteObject knife,StockKind stock,float edgeMargin,float faceTolerance,
                              SiteObject excluded,out SiteObject board,out Vector3 local,out int face)
        {
            board=null;local=default;face=1;
            if(!knife || !knife.WorkingTip || !KnifeExtended(knife))return false;
            var tip=knife.WorkingTip.position;
            float nearest=float.PositiveInfinity;
            foreach(var part in pieces){
                if(!part || !part.gameObject.activeInHierarchy || part==excluded || part.IsTool ||
                    (part.Stock!=StockKind.Timber && part.Stock!=StockKind.Drywall))continue;
                var p=part.transform.InverseTransformPoint(tip);var h=part.Extents*.5f;
                                float margin=part.Stock==stock?edgeMargin:0f;
                if(Mathf.Abs(p.x)>h.x-margin || Mathf.Abs(p.z)>h.z+.027f)continue;
                int side=p.y>=0?1:-1;
                // Preserve the face of an in-progress stroke through a millimetre of hand jitter.
                if(part==scoreTarget && stock==StockKind.Drywall && Mathf.Abs(p.y)<h.y+.005f)side=scoreFace;
                if(part==carvingBoard && stock==StockKind.Timber && Mathf.Abs(p.y)<h.y+.005f)side=carvingFace;
                float normalGap=side*p.y-h.y;
                if(normalGap<-.018f || normalGap>faceTolerance)continue;
                float error=Mathf.Abs(normalGap)+2f*Mathf.Max(0,Mathf.Abs(p.z)-h.z);
                if(error>=nearest)continue;
                board=part;nearest=error;face=side;
                local=new Vector3(p.x,side*h.y,Mathf.Clamp(p.z,-h.z,h.z));
            }
            return board!=null && board.Stock==stock;
        }

        void SetDrywallScore(SiteObject board,float x)
        {
            board.DrywallScored=true;board.DrywallScoreX=x;
            // The save schema stores one score plane. Show the plane on both paper faces,
            // so a scored sheet can be turned over to snap it without losing the guide.
            foreach(int side in new[]{-1,1}){
                var line=new GameObject("Plasterboard score");line.transform.SetParent(board.transform,false);
                var renderer=line.AddComponent<LineRenderer>();renderer.useWorldSpace=false;renderer.positionCount=2;
                renderer.sharedMaterial=dark;renderer.startWidth=renderer.endWidth=.003f;
                float y=side*(board.Extents.y*.5f+.0012f);
                renderer.SetPosition(0,new Vector3(x,y,-board.Extents.z*.5f));
                renderer.SetPosition(1,new Vector3(x,y,board.Extents.z*.5f));
            }
        }

        void UpdateDrywall(SiteObject right,SiteObject left,Transform rightHand,Transform leftHand,bool rightDown,bool leftDown)
        {
            if(CrewGuest){scoreTarget=null;snapTarget=null;return;}
            var knife=right && right.IsTool && right.Tool==ToolKind.UtilityKnife?right:
                left && left.IsTool && left.Tool==ToolKind.UtilityKnife?left:null;
            if(knife)ScoreDrywall(knife);else scoreTarget=null;
            var board=right && !right.IsTool && right.Stock==StockKind.Drywall?right:
                left && !left.IsTool && left.Stock==StockKind.Drywall?left:null;
            bool freeLeft=board && board==right && !left && leftDown;
            bool freeRight=board && board==left && !right && rightDown;
            if(!board || !board.DrywallScored || (!freeLeft && !freeRight)){snapTarget=null;return;}
            var free=freeLeft?leftHand:rightHand;
            var local=board.transform.InverseTransformPoint(free.position);
            var half=board.Extents*.5f;
            bool continuing=snapTarget==board && snapUsesLeft==freeLeft;
            if(Mathf.Abs(local.x)>half.x+.12f || Mathf.Abs(local.z)>half.z+.12f ||
               Mathf.Abs(local.y)>(continuing?.38f:.15f) ||
               Mathf.Abs(local.x-board.DrywallScoreX)<.065f){snapTarget=null;return;}
            if(!continuing){snapTarget=board;snapUsesLeft=freeLeft;snapStartY=local.y;return;}
            if(Mathf.Abs(local.y-snapStartY)<.105f)return;
            var point=board.transform.TransformPoint(new Vector3(board.DrywallScoreX,0,0));
            if(right==board)Release(ref held);if(left==board)Release(ref leftHeld);
            snapTarget=null;Cut(board,point);
        }

        void ScoreDrywall(SiteObject knife)
        {
            if(!FindKnifeContact(knife,StockKind.Drywall,.075f,.032f,null,out var target,out var local,out int face) ||
               target.DrywallScored || joints.Any(j=>j.A==target.Id || j.B==target.Id)){
                scoreTarget=null;return;
            }
            float half=target.Extents.z*.5f;
            float edge=Mathf.Min(.065f,half*.24f);
            if(scoreTarget!=target || scoreFace!=face){
                scoreTarget=null;
                if(Mathf.Abs(local.z)<half-edge)return;
                scoreTarget=target;scoreFace=face;scoreX=local.x;
                scoreStartZ=scoreLastZ=local.z;scoreFromPositive=local.z>0;
                Feedback(.035f);return;
            }
            if(Mathf.Abs(local.x-scoreX)>.040f || Mathf.Abs(local.z-scoreLastZ)>.16f){
                scoreTarget=null;return;
            }
            scoreLastZ=local.z;
            if((scoreFromPositive && local.z>-half+edge)||(!scoreFromPositive && local.z<half-edge) ||
               Mathf.Abs(local.z-scoreStartZ)<2f*(half-edge))return;
            SetDrywallScore(target,scoreX);crewRevision++;scoreTarget=null;Feedback(.21f);RecordWorkshopPractice("knife");
            Tell("Score complete. Grip the sheet and bend the free side to snap it.");
        }

        void FastenDrywall(SiteObject sheet,Vector3 point)
        {
            if(CrewGuest || joints.Count>=2000 || TouchesUncured(sheet))return;
            var sheetCollider=sheet.GetComponentInChildren<Collider>();
            if(!sheetCollider || (sheetCollider.ClosestPoint(point)-point).sqrMagnitude>.01f*.01f)return;
            var localHit=sheet.transform.InverseTransformPoint(point);
            var face=localHit.y>=0?1f:-1f;
            if(Mathf.Abs(Mathf.Abs(localHit.y)-sheet.Extents.y*.5f)>.012f)return;
            foreach(var stud in pieces){
                if(stud.Stock!=StockKind.Timber || stud==held || stud==leftHeld || TouchesUncured(stud) ||
                   joints.Any(j=>(j.A==sheet.Id&&j.B==stud.Id)||(j.A==stud.Id&&j.B==sheet.Id)))continue;
                var collider=stud.GetComponentInChildren<Collider>();
                if(!collider || (collider.ClosestPoint(point)-point).sqrMagnitude>.045f*.045f)continue;
                // Support must be behind the drilled face, near the back of the sheet.
                var backPoint=sheet.transform.TransformPoint(new Vector3(localHit.x,-face*sheet.Extents.y*.5f,localHit.z));
                var supportPoint=sheet.transform.InverseTransformPoint(collider.ClosestPoint(backPoint));
                if(face*supportPoint.y>-.5f*sheet.Extents.y+.006f || Mathf.Abs(supportPoint.y+face*sheet.Extents.y*.5f)>.025f)continue;
                Link(sheet,stud);Feedback(.32f);Tell("Plasterboard fastened to timber.");return;
            }
            Tell("Place the sheet against timber before fastening.");
        }
    }
}