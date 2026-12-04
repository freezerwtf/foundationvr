using System.IO;
using System.Linq;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld : MonoBehaviour
    {
        // Caller resets the workshop before and after this isolated fixture.
        void VerifyAngleBracketWorkshop()
        {
            void Check(bool ok,string issue){if(!ok)throw new InvalidDataException(issue);}
            Check(ResolveSpawnSelection(18,0,out var stock,out var size) && stock==StockKind.AngleBracket &&
                size==AngleBracketSize,"Metal spawn palette is missing the angle bracket.");
            var origin=new Vector3(-12,1,-8);
            var floor=Spawn(StockKind.Timber,new(.60f,.055f,.16f),origin+new Vector3(0,-.0775f,0),Quaternion.identity);
            var wall=Spawn(StockKind.Timber,new(.60f,.30f,.055f),origin+new Vector3(0,.10f,-.0775f),Quaternion.identity);
            var bracket=Spawn(stock,size,origin+new Vector3(0,.015f,.018f),Quaternion.identity);
            var preview=bracket.transform.position;var rotation=Quaternion.identity;
            AssistAngleBracketGrip(bracket,ref preview,ref rotation);
            Check((preview-origin).sqrMagnitude<.003f*.003f && joints.Count==0,
                "Aligning an angle bracket did not register on the corner, or fastened it before any screw was driven.");
            bracket.transform.SetPositionAndRotation(preview,rotation);
            Take(bracket,ref held);Release(ref held);
            Check(IsProvisionallyBracketParked(bracket) && bracket.Body.isKinematic && joints.Count==0,
                "Bracket placed flush on one timber did not stay temporarily, or was joined prematurely.");
            Take(wall,ref held);
            var wallPose=wall.transform.position-Vector3.forward*.018f;
            var wallRotation=wall.transform.rotation;
            AssistWoodToBracketGrip(wall,ref wallPose,ref wallRotation);
            wall.transform.SetPositionAndRotation(wallPose,wallRotation);
            Release(ref held);
            Check(IsProvisionallyBracketParked(wall) && wall.Body.isKinematic && joints.Count==0,
                "Second timber did not stay against the free bracket flange before fastening.");
            Take(floor,ref held);
            Check(!IsProvisionallyBracketParked(bracket) && !IsProvisionallyBracketParked(wall) &&
                !bracket.Body.isKinematic && !wall.Body.isKinematic && joints.Count==0,
                "Lifting the supporting timber dragged unscrewed parts along.");
            Release(ref held);
            var fastenerSize=new Vector3(.014f,.065f,.014f);
            string Drive(int hole,SiteObject backing)
            {
                Vector3 axis=bracket.transform.TransformDirection(BracketHoleNormal(hole));
                Vector3 point=bracket.transform.TransformPoint(BracketHoleCenters[hole]);
                var screw=Spawn(StockKind.Screw,fastenerSize,point+axis*(fastenerSize.y*.5f+.006f),
                    Quaternion.FromToRotation(Vector3.up,axis));
                Take(screw,ref held);
                Check(TrySeatHeldNail(ref held) && placedNails.TryGetValue(screw.Id,out _),"Screw did not click into bracket hole.");
                var seated=placedNails[screw.Id];
                Check(seated.Board==bracket && NailBacking(seated)==backing,"The screw is not passing through the selected flange into its timber.");
                ApplyScrewProgress(seated,backing,.5f);
                Check(!joints.Any(j=>(j.A==bracket.Id && j.B==backing.Id)||(j.B==bracket.Id && j.A==backing.Id)),
                    "Partially driving the screw created a bracket joint too soon.");
                ApplyScrewProgress(seated,backing,.5f);
                return screw.Id;
            }
            string initialScrew=Drive(0,floor);
            Check(joints.Count==1 && TryCollectAssembly(bracket,out var oneLeg) && oneLeg.Contains(floor) && !oneLeg.Contains(wall),
                "Fastening just one flange grabbed both pieces of timber.");
            Drive(3,wall);
            Check(joints.Count==2 && TryCollectAssembly(bracket,out var twoLegs) &&
                twoLegs.Contains(floor) && twoLegs.Contains(wall),"Driving both legs failed to form one carryable assembly.");
            var saved=CaptureWorkshop();
            ValidateWorkshop(saved);
            saved.Nails.RemoveAll(n=>n.NailId==initialScrew);
            bool rejected=false;try{ValidateWorkshop(saved);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"Saved bracket joint with no driven screw passed validation.");
            Debug.Log("[Foundation] 90-degree bracket: palette, corner alignment, one flange then two, shared save validation passed.");
        }
    }
}