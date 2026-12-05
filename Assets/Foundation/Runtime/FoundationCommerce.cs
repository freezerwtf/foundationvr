using System;
using UnityEngine;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int FoundationWardrobePage=33;
        const string WardrobeShirtKey="Foundation.ShirtStyle", WardrobePantsKey="Foundation.TrousersStyle",
            WardrobeGloveKey="Foundation.GloveStyle";
        int equippedShirt=-1,equippedPants=-1,equippedGloves=-1,wardrobeBackPage;
        float wardrobeNextCheck;

        void TickFoundationWardrobe()
        {
            float now=Time.realtimeSinceStartup;
            if(now<wardrobeNextCheck)return;
            wardrobeNextCheck=now+.25f;ApplyEquippedFoundationWardrobe();
        }
        void OpenFoundationWardrobe()
        {
            wardrobeBackPage=menuTab;menuTab=FoundationWardrobePage;
            wardrobeConfirmPreset=-1;wardrobeStatus="";
            DrawMenuPage();
        }

        static readonly string[][] FoundationWardrobeNames = {
            new[]{ "Original shirt", "Red flannel", "Green polo", "Workshop tee", "Orange hi-vis", "Charcoal overalls", "Yellow hi-vis", "Navy overalls", "Tan overalls" },
            new[]{ "Original trousers", "Olive cargo", "Blue denim", "Orange hi-vis", "Charcoal overalls", "Reinforced", "Yellow hi-vis", "Navy overalls", "Tan overalls" },
            new[]{ "Bare hands", "Rubber grip", "Tan leather", "Work fabric" }
        };
        int wardrobeCategory, wardrobeConfirmPreset=-1;
        const int WardrobePresetCount=5;
        string wardrobeStatus="";

        void DrawFoundationWardrobe()
        {
            Fill(menuPage,"Wardrobe background",0,0,800,438,UiInk);
            Label(menuPage,"Wardrobe title","Workshop wardrobe",24,14,580,45,31,UiCream,FontStyle.Bold);
            UiButton(menuPage,"WARDROBE BACK",651,19,125,39,()=>{menuTab=wardrobeBackPage;DrawMenuPage();},display:"Back");
            string[] sections={"Shirts","Trousers","Gloves","Outfit presets"};
            for(int group=0;group<sections.Length;group++)
            {
                int select=group;
                UiButton(menuPage,"WARDROBE GROUP "+group,25+188*group,70,177,37,()=>{
                    wardrobeCategory=select;wardrobeConfirmPreset=-1;wardrobeStatus="";DrawMenuPage();
                },wardrobeCategory==group,true,display:sections[group]);
            }
            if(wardrobeCategory==3){DrawWardrobePresets();return;}
            int category=wardrobeCategory;
            var names=FoundationWardrobeNames[category];
            int effective=category==2?equippedGloves:category==1?equippedPants:equippedShirt;
            for(int item=0;item<names.Length;item++)
            {
                int selected=item, x=25+(item%3)*250, y=135+(item/3)*74;
                Fill(menuPage,"Wardrobe swatch",x+5,y+6,28,32,FoundationFabric.Sample(category,selected));
                UiButton(menuPage,"WARDROBE "+category+" "+selected,x+41,y,196,46,()=> {
                    SetWardrobeSelection(category,selected);
                },effective==item,true,display:names[item]);
            }
            Label(menuPage,"Wardrobe feedback",string.IsNullOrEmpty(wardrobeStatus)?
                "Finishes are visible on your local avatar. Hi-vis and overalls equip matching tops and trousers.":
                wardrobeStatus,25,371,743,47,16,UiMute);
        }

        bool CanEquipFoundationFinish(int group,int variant)
        {
            return group>=0 && group<FoundationWardrobeNames.Length && variant>=0 && variant<FoundationWardrobeNames[group].Length;
        }

        void SetWardrobeSelection(int category,int variant)
        {
            if(!CanEquipFoundationFinish(category,variant))return;
            int shirt=category==0?variant:category==1?variant switch{3=>4,4=>5,6=>6,7=>7,8=>8,_=>-1}:-1;
            int pants=category==1?variant:category==0?variant switch{4=>3,5=>4,6=>6,7=>7,8=>8,_=>-1}:-1;
            if(shirt>=0 && CanEquipFoundationFinish(0,shirt))PlayerPrefs.SetInt(WardrobeShirtKey,shirt);
            if(pants>=0 && CanEquipFoundationFinish(1,pants))PlayerPrefs.SetInt(WardrobePantsKey,pants);
            if(category==2)PlayerPrefs.SetInt(WardrobeGloveKey,variant);
            PlayerPrefs.Save();ApplyEquippedFoundationWardrobe();
            wardrobeStatus=FoundationWardrobeNames[category][variant]+" equipped.";DrawMenuPage();
        }

        static string WardrobePresetKey(int slot)=>"Foundation.WardrobePreset.v1."+slot;
        static bool TryReadWardrobePreset(int slot,out int shirt,out int pants,out int gloves)
        {
            shirt=pants=gloves=0;
            if(slot<0||slot>=WardrobePresetCount)return false;
            string value=PlayerPrefs.GetString(WardrobePresetKey(slot),"");
            if(value.Length!=5 || value[1]!=':' || value[3]!=':')return false;
            shirt=value[0]-'0';pants=value[2]-'0';gloves=value[4]-'0';
            return shirt>=0 && shirt<FoundationWardrobeNames[0].Length && pants>=0 && pants<FoundationWardrobeNames[1].Length &&
                gloves>=0 && gloves<FoundationWardrobeNames[2].Length;
        }

        bool WardrobeCanUse(int shirt,int pants,int gloves)=>
            CanEquipFoundationFinish(0,shirt) && CanEquipFoundationFinish(1,pants) && CanEquipFoundationFinish(2,gloves);

        void DrawWardrobePresets()
        {
            for(int i=0;i<WardrobePresetCount;i++)
            {
                int slot=i,y=124+i*50;
                bool exists=TryReadWardrobePreset(slot,out var shirt,out var pants,out var gloves);
                string name="Outfit "+(slot+1);
                string details=exists?FoundationWardrobeNames[0][shirt]+" / "+FoundationWardrobeNames[1][pants]+" / "+FoundationWardrobeNames[2][gloves]:"Empty slot";
                Fill(menuPage,"Preset row",25,y,746,44,new Color32(27,31,35,255));
                Label(menuPage,"Preset name",name,35,y+2,372,19,17,UiCream,FontStyle.Bold);
                Label(menuPage,"Preset contents",details,35,y+20,406,19,13,UiMute);
                if(wardrobeConfirmPreset==slot)
                {
                    UiButton(menuPage,"WARDROBE PRESET KEEP "+i,452,y+4,143,36,()=>{
                        wardrobeConfirmPreset=-1;DrawMenuPage();
                    },display:"Keep saved");
                    UiButton(menuPage,"WARDROBE PRESET REPLACE "+i,606,y+4,155,36,()=>SaveWardrobePreset(slot,true),true,compact:true,display:"Replace outfit");
                }
                else
                {
                    if(exists && WardrobeCanUse(shirt,pants,gloves))
                        UiButton(menuPage,"WARDROBE PRESET LOAD "+i,452,y+4,143,36,()=>LoadWardrobePreset(slot),display:"Equip");
                    UiButton(menuPage,"WARDROBE PRESET SAVE "+i,606,y+4,155,36,()=>SaveWardrobePreset(slot,false),compact:true,display:"Save current");
                }
            }
            Label(menuPage,"Preset feedback",string.IsNullOrEmpty(wardrobeStatus)?
                "Save your current shirt, trousers and gloves together.":
                wardrobeStatus,25,380,745,40,16,UiMute);
        }

        void SaveWardrobePreset(int slot,bool confirmedOverwrite)
        {
            if(slot<0 || slot>=WardrobePresetCount ||
                (confirmedOverwrite && wardrobeConfirmPreset!=slot))return;
            if(!confirmedOverwrite && TryReadWardrobePreset(slot,out _,out _,out _)){
                wardrobeConfirmPreset=slot;wardrobeStatus="Replace this outfit with your current wardrobe?";DrawMenuPage();return;
            }
            ApplyEquippedFoundationWardrobe();
            if(!WardrobeCanUse(equippedShirt,equippedPants,equippedGloves))return;
            PlayerPrefs.SetString(WardrobePresetKey(slot),equippedShirt+":"+equippedPants+":"+equippedGloves);
            PlayerPrefs.Save();wardrobeConfirmPreset=-1;wardrobeStatus="Outfit "+(slot+1)+" saved on this headset.";DrawMenuPage();
        }

        void LoadWardrobePreset(int slot)
        {
            if(!TryReadWardrobePreset(slot,out var shirt,out var pants,out var gloves) ||
               !WardrobeCanUse(shirt,pants,gloves))return;
            PlayerPrefs.SetInt(WardrobeShirtKey,shirt);PlayerPrefs.SetInt(WardrobePantsKey,pants);PlayerPrefs.SetInt(WardrobeGloveKey,gloves);
            PlayerPrefs.Save();wardrobeConfirmPreset=-1;ApplyEquippedFoundationWardrobe();
            wardrobeStatus="Outfit "+(slot+1)+" equipped.";DrawMenuPage();
        }

        void ApplyEquippedFoundationWardrobe()
        {
            int shirt=Mathf.Clamp(PlayerPrefs.GetInt(WardrobeShirtKey,0),0,FoundationWardrobeNames[0].Length-1);
            int pants=Mathf.Clamp(PlayerPrefs.GetInt(WardrobePantsKey,0),0,FoundationWardrobeNames[1].Length-1);
            int gloves=Mathf.Clamp(PlayerPrefs.GetInt(WardrobeGloveKey,0),0,FoundationWardrobeNames[2].Length-1);
            if(!CanEquipFoundationFinish(0,shirt))shirt=0;
            if(!CanEquipFoundationFinish(1,pants))pants=0;
            if(!CanEquipFoundationFinish(2,gloves))gloves=0;
            if(equippedShirt!=shirt || equippedPants!=pants){
                equippedShirt=shirt;equippedPants=pants;
                riggedBody?.SetFoundationClothingFinishes(shirt,pants);
            }
            if(equippedGloves!=gloves){
                equippedGloves=gloves;
                leftGlove?.SetFoundationGloveFinish(gloves);rightGlove?.SetFoundationGloveFinish(gloves);
            }
        }

    }
}
