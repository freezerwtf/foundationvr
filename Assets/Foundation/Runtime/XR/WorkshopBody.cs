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
        bool seated,titleFitConfirmed;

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
            bool required=atTitle && hardwareXR && !titleFitConfirmed;
            Fill(menuPage,"Calibration frame",0,0,800,438,new Color32(67,77,76,255));
            Fill(menuPage,"Calibration surface",2,2,796,434,UiInk);
            Label(menuPage,"Setup step",required?"FOUNDATION  /  FIRST-PLAY SETUP":"FOUNDATION  /  PLAYER SETTINGS",30,17,620,26,14,UiGold,FontStyle.Bold);
            Label(menuPage,"Setup heading","Height calibration",29,42,616,58,43,UiCream,FontStyle.Bold);
            if(!required)
                UiButton(menuPage,"BACK",653,31,116,42,()=>{menuTab=atTitle?0:3;DrawMenuPage();},display:"Back");
            Fill(menuPage,"Section rule",30,108,740,1,UiRaised);
            Label(menuPage,"Setup guide","Face forward in your normal playing position.",30,124,740,43,24,UiCream,FontStyle.Bold);
            Label(menuPage,"Posture guide","Keep the headset level, then select how you will play.",30,165,740,32,19,UiMute);
            UiButton(menuPage,"SET STANDING",30,224,354,65,()=>Fit(false),!titleFitConfirmed || !seated,display:"Standing");
            UiButton(menuPage,"SET SEATED",416,224,354,65,()=>Fit(true),titleFitConfirmed && seated,display:"Seated");
            Label(menuPage,"Standing hint","Set while standing upright.",32,293,354,30,16,UiMute);
            Label(menuPage,"Seated hint","Set while sitting in your chair.",418,293,352,30,16,UiMute);
            Fill(menuPage,"Footer rule",30,346,740,1,UiRaised);
            string summary=required?"Choose a posture to continue.":PlayerPrefs.HasKey(HeightPref)?
                "Current: "+(seated?"seated":"standing")+"  /  "+calibratedHeight.ToString("0.00")+" m eye level":
                "No saved calibration.";
            Label(menuPage,"Current fit",summary,30,364,555,42,18,UiMute);
            if(!required)
                UiButton(menuPage,"RESET FIT",613,360,157,45,()=>{
                    PlayerPrefs.DeleteKey(HeightPref);PlayerPrefs.DeleteKey(SeatPref);PlayerPrefs.Save();
                    titleFitConfirmed=false;calibratedHeight=DefaultStandingHeight;seated=false;deviceReference=rawHeadHeight;
                    DrawMenuPage();AlertMenu("Calibration cleared. Select a posture to set it again.");
                },display:"Reset height");
        }

        void Fit(bool sitting)
        {
            if(hardwareXR&&!poseReady){AlertMenu("Waiting for headset tracking.");return;}
            seated=sitting;titleFitConfirmed=true;
            calibratedHeight=floorOrigin && hardwareXR ? Mathf.Clamp(rawHeadHeight,.45f,2.5f) : seated?1.18f:DefaultStandingHeight;
            deviceReference=rawHeadHeight;
            PlayerPrefs.SetFloat(HeightPref,calibratedHeight);PlayerPrefs.SetInt(SeatPref,seated?1:0);PlayerPrefs.Save();
            if(!hardwareXR)eyes.localPosition=Vector3.up*calibratedHeight;
            menuTab=atTitle?0:3;DrawMenuPage();menuNeedsPose=true;AlertMenu("Height calibrated.");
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
