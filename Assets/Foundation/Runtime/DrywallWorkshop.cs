using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        SiteObject scoreTarget, snapTarget;
        float scoreX, scoreStartZ, scoreLastZ, snapStartY;
        bool scoreFromPositive, snapUsesLeft;

        void SetDrywallScore(SiteObject board,float x)
        {
            board.DrywallScored=true;board.DrywallScoreX=x;
            var line=new GameObject("Plasterboard score");line.transform.SetParent(board.transform,false);
            var renderer=line.AddComponent<LineRenderer>();renderer.useWorldSpace=false;renderer.positionCount=2;
            renderer.sharedMaterial=dark;renderer.startWidth=renderer.endWidth=.002f;
            renderer.SetPosition(0,new Vector3(x,board.Extents.y*.5f+.001f,-board.Extents.z*.5f));
            renderer.SetPosition(1,new Vector3(x,board.Extents.y*.5f+.001f,board.Extents.z*.5f));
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
            if(Mathf.Abs(local.x)>half.x+.12f || Mathf.Abs(local.z)>half.z+.12f || Mathf.Abs(local.y)>.15f ||
               Mathf.Abs(local.x-board.DrywallScoreX)<.075f){snapTarget=null;return;}
            if(snapTarget!=board || snapUsesLeft!=freeLeft){snapTarget=board;snapUsesLeft=freeLeft;snapStartY=local.y;return;}
            if(Mathf.Abs(local.y-snapStartY)<.12f)return;
            var point=board.transform.TransformPoint(new Vector3(board.DrywallScoreX,0,0));
            if(right==board)Release(ref held);if(left==board)Release(ref leftHeld);
            snapTarget=null;Cut(board,point);
        }

        void ScoreDrywall(SiteObject knife)
        {
            // A real blade-tip calibration is required for the imported knife model.
            var tip=knife.transform.TransformPoint(new Vector3(.075f,0,0));
            SiteObject target=null;Vector3 local=default;
            foreach(var candidate in pieces){
                if(candidate.Stock!=StockKind.Drywall || candidate.DrywallScored || joints.Any(j=>j.A==candidate.Id || j.B==candidate.Id))continue;
                var p=candidate.transform.InverseTransformPoint(tip);var h=candidate.Extents*.5f;
                if(Mathf.Abs(p.x)>h.x-.075f || Mathf.Abs(p.y-h.y)>.025f || Mathf.Abs(p.z)>h.z+.045f)continue;
                target=candidate;local=p;break;
            }
            if(!target){scoreTarget=null;return;}
            var half=target.Extents.z*.5f;
            if(scoreTarget!=target){
                if(Mathf.Abs(local.z)<half-.055f)return;
                scoreTarget=target;scoreX=local.x;scoreStartZ=scoreLastZ=local.z;scoreFromPositive=local.z>0;return;
            }
            if(Mathf.Abs(local.x-scoreX)>.025f || Mathf.Abs(local.z-scoreLastZ)>.18f){scoreTarget=null;return;}
            scoreLastZ=local.z;
            if((scoreFromPositive && local.z> -half+.055f)||(!scoreFromPositive && local.z<half-.055f) || Mathf.Abs(local.z-scoreStartZ)<target.Extents.z-.11f)return;
            SetDrywallScore(target,scoreX);crewRevision++;scoreTarget=null;Feedback(.16f);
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