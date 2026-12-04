using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const string HeightPref="Foundation.eyeHeight", SeatPref="Foundation.seated";
        bool poseReady, floorOrigin, originKnown, menuNeedsPose;
        float calibratedHeight, deviceReference, rawHeadHeight;
        Transform suit;
        RiggedWorkshopBody riggedBody;
        bool seated;

        public static Vector3 Facing(Quaternion rotation)
        {
            Vector3 f=rotation*Vector3.forward;
            f.y=0;
            if(f.sqrMagnitude<.015f)f=Vector3.Cross(rotation*Vector3.right,Vector3.up);
            f.y=0;
            return f.normalized;
        }

        void DrawHeight()
        {
            Fill(menuPage,"Tailor's sheet",0,0,800,438,Paper);
            BookText(menuPage,"Setup heading","Fit your work suit",28,22,525,61,42,PaperInk,true);
            SheetButton(menuPage,"CLOSE","Put away",654,29,116,43,CloseMenuUI);
            Fill(menuPage,"Rule",28,97,744,1,PaperRule);
            BookText(menuPage,"Setup guide","Face forward in your usual working position.",28,114,736,65,29,PaperInk);
            string summary=PlayerPrefs.HasKey(HeightPref)?(seated?"Seated":"Standing")+" � "+calibratedHeight.ToString("0.00")+" m eye level":"Choose a posture to set your eye level.";
            BookText(menuPage,"Current fit",summary,29,182,738,42,22,Pencil);
            SheetButton(menuPage,"SET STANDING","I work standing",28,248,350,63,()=>Fit(false),true);
            SheetButton(menuPage,"SET SEATED","I work seated",402,248,368,63,()=>Fit(true),true);
            Fill(menuPage,"Rule below",28,339,744,1,PaperRule);
            SheetButton(menuPage,"PLAY","Shift book",28,358,245,58,()=>{menuTab=0;DrawMenuPage();});
            SheetButton(menuPage,"RESET FIT","Reset fit",530,358,237,58,()=>{
                PlayerPrefs.DeleteKey(HeightPref);PlayerPrefs.DeleteKey(SeatPref);PlayerPrefs.Save();
                calibratedHeight=DefaultStandingHeight;seated=false;deviceReference=rawHeadHeight;
                DrawMenuPage();AlertMenu("Fit cleared. Choose your current posture.");
            });
        }

        void Fit(bool sitting)
        {
            if(hardwareXR&&!poseReady){AlertMenu("Waiting for headset tracking.");return;}
            seated=sitting;
            calibratedHeight=floorOrigin && hardwareXR ? Mathf.Clamp(rawHeadHeight,.45f,2.5f) : seated?1.18f:DefaultStandingHeight;
            deviceReference=rawHeadHeight;
            PlayerPrefs.SetFloat(HeightPref,calibratedHeight);PlayerPrefs.SetInt(SeatPref,seated?1:0);PlayerPrefs.Save();
            if(!hardwareXR)eyes.localPosition=Vector3.up*calibratedHeight;
            menuTab=0;DrawMenuPage();menuNeedsPose=true;AlertMenu("Fit saved. Look down to see your suit.");
        }

        void BuildWorkSuit()
        {
            calibratedHeight=PlayerPrefs.GetFloat(HeightPref,DefaultStandingHeight);
            seated=PlayerPrefs.GetInt(SeatPref,0)!=0;
            eyes.localPosition=Vector3.up*calibratedHeight;
            suit=new GameObject("Workshop coveralls").transform;
            suit.SetParent(walker.transform,false);
            riggedBody=RiggedWorkshopBody.TryCreate(suit);
        }

        static void Span(Transform t,Vector3 start,Vector3 end,float width)
        {
            Vector3 delta=end-start;
            t.localPosition=(start+end)*.5f;
            t.localRotation=Quaternion.FromToRotation(Vector3.up,delta.normalized);
            t.localScale=new Vector3(width,Mathf.Max(width*.5f,delta.magnitude*.5f),width);
        }

        void PoseDesktopHands(bool action)
        {
            var facing=Quaternion.LookRotation(Facing(eyes.rotation));
            leftGlove.SetVisible(true);
            rightGlove.SetVisible(true);
            leftGlove.ApplyController(eyes.position+facing*new Vector3(-.22f,-.34f,.30f),
                facing*Quaternion.Euler(14,10,16),.06f,0);
            Vector3 grip=held?eyes.TransformPoint(new Vector3(.15f,-.115f,.55f)):
                eyes.position+facing*new Vector3(.23f,-.32f,.32f);
            var rotation=held?eyes.rotation*Quaternion.Euler(-7,-12,-67):facing*Quaternion.Euler(12,-12,-15);
            rightGlove.ApplyController(grip,rotation,held?.76f:.08f,action?.9f:0f);
        }

        void UpdateWorkSuit()
        {
            var active=!hardwareXR||poseReady;
            if(active!=suit.gameObject.activeSelf)suit.gameObject.SetActive(active);
            if(!active || riggedBody==null)return;
            var f=Facing(eyes.rotation);
            Vector3 basePoint=eyes.position;basePoint.y=walker.transform.position.y;
            suit.SetPositionAndRotation(basePoint,Quaternion.LookRotation(f));
            riggedBody.Pose(Mathf.Max(.45f,HeadInRig.y),calibratedHeight,seated,
                leftGlove.Wrist,rightGlove.Wrist,!hardwareXR||leftTracked,!hardwareXR||rightTracked);
        }

    }
}
