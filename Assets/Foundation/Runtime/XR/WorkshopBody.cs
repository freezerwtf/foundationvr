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
            Fill(menuPage,"Height frame",135,12,530,414,UiLine);
            Fill(menuPage,"Height panel",137,14,526,410,UiInk);
            Label(menuPage,"Height context",required?"FIRST-PLAY SETUP":"PLAYER SETTINGS",157,30,363,23,14,UiGold,FontStyle.Bold);
            Label(menuPage,"Height heading","Height calibration",156,55,405,55,35,UiCream,FontStyle.Bold);
            if(!required)
                UiButton(menuPage,"BACK",545,35,97,34,()=>{menuTab=atTitle?0:3;DrawMenuPage();},display:"Back");
            Fill(menuPage,"Height divider",156,114,486,1,UiLine);
            Label(menuPage,"Calibration instructions","Face forward in your normal playing position.\nHold your headset level, then choose a posture.",157,125,486,61,17,UiMute);

            Fill(menuPage,"Standing plate",156,190,237,100,UiSurface);
            Fill(menuPage,"Seated plate",405,190,237,100,UiSurface);
            UiButton(menuPage,"SET STANDING",166,201,217,42,()=>Fit(false),required || !seated,display:"Standing");
            UiButton(menuPage,"SET SEATED",415,201,217,42,()=>Fit(true),!required && seated,display:"Seated");
            Label(menuPage,"Standing hint","Stand naturally upright.",166,249,217,30,14,UiMute,FontStyle.Normal,TextAnchor.MiddleCenter);
            Label(menuPage,"Seated hint","Sit back as you normally would.",414,249,219,30,14,UiMute,FontStyle.Normal,TextAnchor.MiddleCenter);

            Fill(menuPage,"Height status card",156,305,486,88,UiSurface);
            Label(menuPage,"Height status label",required?"BEFORE YOU PLAY":"SAVED CALIBRATION",170,314,280,25,12,UiGold,FontStyle.Bold);
            string summary=required?"Choose Standing or Seated to continue.":PlayerPrefs.HasKey(HeightPref)?
                (seated?"Seated":"Standing")+"   ·   "+calibratedHeight.ToString("0.00")+" m eye level":
                "No height calibration saved.";
            Label(menuPage,"Current height and mode",summary,170,341,required?457:325,38,16,UiCream);
            if(!required)
                UiButton(menuPage,"RESET FIT",504,340,127,37,()=>{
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
            var active=!atTitle && (!hardwareXR||poseReady);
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
