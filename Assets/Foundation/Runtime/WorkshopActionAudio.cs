using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        enum WorkshopCue
        {
            SoilScoop, GravelScoop, SoilDump, GravelDump, DrillForward, DrillReverse, BladeOut, BladeIn,
            MortarLoad, MortarSpread, BrickSeat, StakePack, LadderRung, Count
        }
        const int WorkshopAudioRate=22050;
        readonly AudioClip[] workshopCues=new AudioClip[(int)WorkshopCue.Count];
        readonly float[] nextWorkshopCue=new float[(int)WorkshopCue.Count];
        readonly AudioSource[] workshopCueVoices=new AudioSource[4];
        int workshopCueCursor,workshopCueSequence;

        void PlayWorkshopCue(WorkshopCue cue,Vector3 at)
        {
            int id=(int)cue;
            if(!FinitePoint(at) || Time.unscaledTime<nextWorkshopCue[id])return;
            nextWorkshopCue[id]=Time.unscaledTime+(cue==WorkshopCue.LadderRung?.18f:.11f);
            if(!workshopCues[id])workshopCues[id]=MakeWorkshopCue(cue);
            var voice=workshopCueVoices[workshopCueCursor];
            workshopCueCursor=(workshopCueCursor+1)%workshopCueVoices.Length;
            if(!voice)workshopCueVoices[(workshopCueCursor+workshopCueVoices.Length-1)%workshopCueVoices.Length]=voice=ToolSpeaker("Workshop action audio");
            if(voice.isPlaying)voice.Stop();
            voice.transform.position=at;voice.clip=workshopCues[id];
            voice.pitch=1f+.031f*Mathf.Sin(++workshopCueSequence*2.399963f);
            voice.volume=cue==WorkshopCue.BrickSeat?.37f:cue==WorkshopCue.SoilDump||cue==WorkshopCue.GravelDump?.30f:.23f;
            voice.Play();
        }

        static AudioClip MakeWorkshopCue(WorkshopCue cue)
        {
            float duration=cue switch{
                WorkshopCue.SoilDump=>.32f,WorkshopCue.GravelDump=>.34f,WorkshopCue.SoilScoop=>.23f,
                WorkshopCue.GravelScoop=>.25f,WorkshopCue.BrickSeat=>.18f,WorkshopCue.StakePack=>.16f,
                WorkshopCue.LadderRung=>.13f,WorkshopCue.MortarSpread=>.19f,WorkshopCue.MortarLoad=>.13f,_=>.095f};
            var samples=new float[Mathf.RoundToInt(duration*WorkshopAudioRate)];
            var random=new System.Random(16417+(int)cue*293);
            float smooth=0,previous=0,grain=0;
            float Decay(float t,float speed)=>Mathf.Exp(-Mathf.Max(0,t)*speed);
            float Ring(float t,float hz,float speed)=>Mathf.Sin(t*(2f*Mathf.PI*hz))*Decay(t,speed);
            static float Pulse(float t,float entry,float speed)=>t<entry?0:Mathf.Exp(-(t-entry)*speed);
            for(int i=0;i<samples.Length;i++){
                float t=i/(float)WorkshopAudioRate,u=t/duration;
                float white=(float)random.NextDouble()*2f-1f;
                smooth+=(white-smooth)*.089f;
                float fine=white-smooth, scrape=white-previous;previous=white;
                grain=grain*.89f+(random.NextDouble()<.015?white:0f);
                float sample=cue switch{
                    WorkshopCue.SoilScoop=>(.53f*smooth+.19f*fine+.25f*Ring(t,99,37))*Decay(t,9)*(1f+.24f*Mathf.Sin(t*117)),
                    WorkshopCue.GravelScoop=>(.41f*grain+.19f*scrape+.18f*Ring(t,370,48))*Decay(t,8),
                    WorkshopCue.SoilDump=>(.81f*smooth+.14f*fine)*Mathf.Sin(Mathf.PI*u)*Decay(t,3)+.14f*Ring(t,77,25),
                    WorkshopCue.GravelDump=>(.62f*grain+.18f*fine)*Mathf.Sin(Mathf.PI*u)*Decay(t,3)+.15f*Ring(t,197,29),
                    WorkshopCue.DrillForward=>.38f*fine*Pulse(t,.011f,170)+.33f*Ring(t,622,93)+.24f*Ring(t,1330,95),
                    WorkshopCue.DrillReverse=>.32f*fine*Pulse(t,.026f,150)+.34f*Ring(t,375,84)+.23f*Ring(t,738,88),
                    WorkshopCue.BladeOut=>.29f*scrape*Decay(t,37)+.30f*fine*Pulse(t,.057f,198)+.17f*Ring(t,2200,126),
                    WorkshopCue.BladeIn=>.25f*scrape*Decay(t,49)+.25f*fine*Pulse(t,.046f,178)+.19f*Ring(t,1550,119),
                    WorkshopCue.MortarLoad=>.49f*smooth*Decay(t,19)+.08f*Ring(t,207,52),
                    WorkshopCue.MortarSpread=>.49f*smooth*Mathf.Sin(Mathf.PI*u)+.10f*fine*Decay(t,18),
                    WorkshopCue.BrickSeat=>.32f*Ring(t,159,40)+.23f*Ring(t,301,67)+.27f*fine*Decay(t,82),
                    WorkshopCue.StakePack=>.29f*Ring(t,239,48)+.21f*fine*Decay(t,38)+.18f*smooth,
                    _=>.31f*Ring(t,530,46)+.17f*Ring(t,1277,71)+.12f*fine*Decay(t,87)
                };
                // A short rise/fall prevents DC or clicks at sample boundaries.
                float gate=Mathf.Min(1f,i/13f)*Mathf.Clamp01((samples.Length-1-i)/(WorkshopAudioRate*.010f));
                samples[i]=Mathf.Clamp(sample*gate,-.76f,.76f);
            }
            var clip=AudioClip.Create("Workshop: "+cue,samples.Length,1,WorkshopAudioRate,false);
            clip.SetData(samples,0);
            return clip;
        }
    }
}
