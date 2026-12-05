using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        // A positioning aid is not a joint and is never serialized. It only
        // supports the part where the player left it; it does not follow timber.
        readonly Dictionary<SiteObject,(SiteObject anchor,Vector3 position,Quaternion rotation)> bracketAids=new();
        readonly List<SiteObject> bracketAidScratch=new(),bracketInvalidScratch=new();
        float nextBracketAidCheck;

        bool IsProvisionallyBracketParked(SiteObject item)=>bracketAids.ContainsKey(item);
        bool HasBracketJoint(SiteObject item)=>joints.Any(j=>j.A==item.Id || j.B==item.Id);

        void AssistSingleBracketFlange(SiteObject bracket,ref Vector3 position,ref Quaternion rotation)
        {
            if(HasBracketJoint(bracket))return;
            float best=.049f*.049f;Vector3 chosen=position;Quaternion facing=rotation;
            for(int hole=0;hole<4;hole++){
                var localNormal=BracketHoleNormal(hole);
                var outer=BracketHoleCenters[hole]-localNormal*BracketGauge;
                Vector3 preferred=rotation*localNormal;
                if(!BracketMountSurface(position+rotation*outer,preferred,bracket,null,out var wood,out var surface,out var normal))continue;
                var aligned=Quaternion.FromToRotation(preferred,normal)*rotation;
                var candidate=position+normal*(Vector3.Dot(surface-position-aligned*outer,normal)+.0007f);
                var distance=(candidate-position).sqrMagnitude;
                if(distance>=best || FindAngleBracketBacking(candidate+aligned*BracketHoleCenters[hole],normal,bracket)!=wood)continue;
                best=distance;chosen=candidate;facing=aligned;
            }
            position=chosen;rotation=facing;
        }

        void AssistWoodToBracketGrip(SiteObject item,ref Vector3 position,ref Quaternion rotation)
        {
            if(CrewGuest || !item || item.IsTool || !IsTimberStock(item.Stock) || HasBracketJoint(item))return;
            if(FindAdjacentBracketForWood(item,position,rotation,.041f,out _,out var corrected,out var aligned)){
                position=corrected;rotation=aligned;
            }
        }

        bool FindAdjacentBracketForWood(SiteObject wood,Vector3 position,Quaternion rotation,float reach,
                                        out SiteObject selected,out Vector3 corrected,out Quaternion aligned)
        {
            selected=null;corrected=position;aligned=rotation;
            var half=wood.Extents*.5f;
            var rotationInverse=Quaternion.Inverse(rotation);
            float best=reach;
            foreach(var bracket in pieces){
                if(!bracket || bracket.Stock!=StockKind.AngleBracket || bracket==held || bracket==leftHeld || IsAssemblyFollower(bracket) ||
                    (!IsProvisionallyBracketParked(bracket) && !HasBracketJoint(bracket)))continue;
                if(bracketAids.TryGetValue(bracket,out var support) && support.anchor==wood)continue;
                for(int hole=0;hole<4;hole++){
                    var worldHole=bracket.transform.TransformPoint(BracketHoleCenters[hole]);
                    var dir=bracket.transform.TransformDirection(BracketHoleNormal(hole));
                    var other=FindAngleBracketBacking(worldHole,dir,bracket);
                    if(other && other!=wood)continue;
                    var flange=worldHole-dir*BracketGauge;
                    var local=rotationInverse*(flange-position);
                    var expected=rotationInverse*dir;
                    for(int i=0;i<3;i++){
                        float axisAlign=Mathf.Abs(expected[i]);if(axisAlign<.91f)continue;
                        var normal=Vector3.zero;normal[i]=Mathf.Sign(expected[i]);
                        var delta=Quaternion.FromToRotation(rotation*normal,dir)*rotation;
                        var relative=Quaternion.Inverse(delta)*(flange-position);
                        int j=(i+1)%3,k=(i+2)%3;
                        if(Mathf.Abs(relative[j])>half[j]-.002f || Mathf.Abs(relative[k])>half[k]-.002f)continue;
                        float gap=Vector3.Dot(flange-position,dir)-half[i];
                        float rank=Mathf.Abs(gap)+.018f*(1f-axisAlign);
                        if(rank>=best)continue;
                        best=rank;selected=bracket;corrected=position+dir*(gap-.0007f);aligned=delta;
                    }
                }
            }
            return selected;
        }

        void TryParkBracketPlacement(SiteObject item)
        {
            if(CrewGuest || !item || item.IsTool || !item.Body || HasBracketJoint(item))return;
            SiteObject parent=null;
            if(item.Stock==StockKind.AngleBracket){
                for(int hole=0;hole<4 && !parent;hole++){
                    var axis=item.transform.TransformDirection(BracketHoleNormal(hole));
                    parent=FindAngleBracketBacking(item.transform.TransformPoint(BracketHoleCenters[hole]),axis,item);
                }
            }else if(IsTimberStock(item.Stock)){
                if(FindAdjacentBracketForWood(item,item.transform.position,item.transform.rotation,.012f,
                    out parent,out var corrected,out var aligned))
                    item.transform.SetPositionAndRotation(corrected,aligned);
            }
            if(!parent || parent==held || parent==leftHeld || IsAssemblyFollower(parent) || WouldLoopBracketAid(item,parent))return;
            item.Body.linearVelocity=Vector3.zero;item.Body.angularVelocity=Vector3.zero;
            item.Body.isKinematic=true;
            bracketAids[item]=(parent,parent.transform.position,parent.transform.rotation);
        }

        bool WouldLoopBracketAid(SiteObject item,SiteObject parent)
        {
            for(int i=0;i<=bracketAids.Count;i++){
                if(item==parent)return true;
                if(!bracketAids.TryGetValue(parent,out var previous) || !previous.anchor)return false;
                parent=previous.anchor;
            }
            return true;
        }

        void StopBracketAid(SiteObject item)
        {
            if(!bracketAids.Remove(item))return;
            if(item && item.Body)item.Body.isKinematic=false;
        }

        void ReleaseBracketAidsInvolving(SiteObject item)
        {
            if(bracketAids.Count==0)return;
            bracketAidScratch.Clear();
            var actualParts=new HashSet<SiteObject>{item};
            if(item && HasBracketJoint(item)){
                var ids=new HashSet<string>{item.Id};
                bool grew;
                do{
                    grew=false;
                    foreach(var link in joints){
                        if(ids.Contains(link.A))grew|=ids.Add(link.B);
                        if(ids.Contains(link.B))grew|=ids.Add(link.A);
                    }
                }while(grew);
                foreach(var part in pieces)if(part && ids.Contains(part.Id))actualParts.Add(part);
            }
            foreach(var pair in bracketAids){
                var cursor=pair.Key;
                for(int depth=0;depth<=bracketAids.Count;depth++){
                    if(actualParts.Contains(cursor)){bracketAidScratch.Add(pair.Key);break;}
                    if(!bracketAids.TryGetValue(cursor,out var next) || !next.anchor)break;
                    cursor=next.anchor;
                }
            }
            foreach(var part in bracketAidScratch)StopBracketAid(part);
        }

        void UpdateBracketAids()
        {
            if(bracketAids.Count==0 || Time.unscaledTime<nextBracketAidCheck)return;
            nextBracketAidCheck=Time.unscaledTime+.12f;
            // Collect invalid roots before releasing any of them so traversal
            // can also drop everything that relied on an invalid root.
            bracketInvalidScratch.Clear();
            foreach(var pair in bracketAids){
                var support=pair.Value;
                if(!pair.Key || !support.anchor || (support.anchor.transform.position-support.position).sqrMagnitude>.006f*.006f ||
                   Quaternion.Angle(support.anchor.transform.rotation,support.rotation)>2f)bracketInvalidScratch.Add(pair.Key);
            }
            foreach(var item in bracketInvalidScratch)ReleaseBracketAidsInvolving(item);
        }

        void CommitBracketAid(SiteObject bracket,SiteObject backing)
        {
            // Detach only the temporary support now replaced by this screw,
            // not a different unscrewed flange awaiting the next operation.
            if(bracketAids.TryGetValue(bracket,out var b) && b.anchor==backing)StopBracketAid(bracket);
            if(bracketAids.TryGetValue(backing,out var w) && w.anchor==bracket)StopBracketAid(backing);
        }
    }
}