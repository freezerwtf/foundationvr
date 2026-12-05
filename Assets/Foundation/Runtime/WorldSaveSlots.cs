using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int FreeWorldSlotCount=10, WorldSlotCount=30;
        const int WorldNameLimit=24;
        const float WorldAutosaveInterval=120f;
        const int LoadSlotsPage=20, SaveSlotsPage=22, NameSavePage=23, OverwritePage=24,
            AutosavePage=25, AutosaveSlotsPage=26, LeaveWorldPage=27;
        string worldSaveName="", worldSaveIdentity="", multiplayerWorldId="";
        string EnsureMultiplayerWorldId()=>multiplayerWorldId.Length==0 ? (multiplayerWorldId=Guid.NewGuid().ToString("N")) : multiplayerWorldId;
        string pendingWorldName="";
        int pendingWorldSlot, autosaveSlot=-1;
        string autosaveIdentity="",autosaveName="";
        float nextWorldAutosave;
        bool enableAutosaveOnSave, lowercaseSaveKeys;
        Text saveNameField;

        static string CleanWorldName(string value)
        {
            if(string.IsNullOrWhiteSpace(value))return "";
            var clean=new System.Text.StringBuilder(WorldNameLimit);
            foreach(char c in value.Trim()){
                if(clean.Length==WorldNameLimit)break;
                if(char.IsLetterOrDigit(c) || c==' ' || c=='-' || c=='_' || c=='\'' || c=='.')
                    clean.Append(c);
            }
            return clean.ToString().Trim();
        }

        static string AutosaveKey(int slot)=>"Foundation.worldAutosave."+slot;
        WorldData PeekWorldSlot(int slot)
        {
            try{
                string path=SlotPath(slot);
                if(!File.Exists(path) || new FileInfo(path).Length>8_000_000)return null;
                return JsonUtility.FromJson<WorldData>(File.ReadAllText(path));
            }catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is ArgumentException){return null;}
        }

        void ClearWorldAutosave()
        {
            autosaveSlot=-1;autosaveIdentity=autosaveName="";nextWorldAutosave=0;
        }

        void ArmWorldAutosave(int slot,string name,string identity)
        {
            if(!CanWriteWorldSlot(slot))return;
            autosaveSlot=slot;autosaveName=name;autosaveIdentity=identity;
            nextWorldAutosave=Time.unscaledTime+WorldAutosaveInterval;
        }

        void ApplyLoadedWorldSave(int slot,WorldData data,bool backup)
        {
            ClearWorldAutosave();
            worldSaveName=CleanWorldName(data.DisplayName);
            if(worldSaveName.Length==0)worldSaveName="World "+(slot+1);
            worldSaveIdentity=data.SaveIdentity;
            multiplayerWorldId=Guid.TryParseExact(data.MultiplayerWorldId,"N",out var onlineId) || Guid.TryParseExact(data.SaveIdentity,"N",out onlineId)
                ? onlineId.ToString("N") : Guid.NewGuid().ToString("N");
            if(!backup && saveDirectory==null && !string.IsNullOrEmpty(worldSaveIdentity) &&
                PlayerPrefs.GetString(AutosaveKey(slot),"")==worldSaveIdentity)
                ArmWorldAutosave(slot,worldSaveName,worldSaveIdentity);
        }

        void TickWorldAutosave()
        {
            if(atTitle || CrewGuest || (IsMainMenuOpen() && !SpawnPaletteOpen) || autosaveSlot<0 || Time.unscaledTime<nextWorldAutosave)return;
            if(!CanWriteWorldSlot(autosaveSlot)){
                ClearWorldAutosave();Tell("This Plus slot is read-only. Your save is kept.");return;
            }
            // Never recreate or replace a slot that changed outside this world session.
            if(PeekWorldSlot(autosaveSlot)?.SaveIdentity!=autosaveIdentity){
                ClearWorldAutosave();Tell("Autosave stopped: the selected slot changed.");return;
            }
            nextWorldAutosave=Time.unscaledTime+WorldAutosaveInterval;
            if(!WriteWorkshopSlot(autosaveSlot,autosaveName,autosaveIdentity,false))
                AlertMenu("Autosave failed. The existing save was kept.");
        }

        void OpenSlotPage(bool saving,bool autosave=false)
        {
            if(saving && (atTitle || CrewGuest))return;
            if(saving && !IsMainMenuOpen())ToggleMenuUI();
            if(saving && SpawnPaletteOpen){CloseSpawnPalette();ToggleMenuUI();}
            ResetPlusSlotView();
            enableAutosaveOnSave=autosave;
            menuTab=saving?(autosave?AutosaveSlotsPage:SaveSlotsPage):LoadSlotsPage;
            DrawMenuPage();
        }

        void StartNewWorld()
        {
            if(!RequireCrewProfileForTitleWorld())return;
            if(CrewGuest)CloseCrew(true);
            if(Hosting)CloseCrew(false);
            ClearWorldAutosave();
            worldSaveName=worldSaveIdentity="";
            multiplayerWorldId=Guid.NewGuid().ToString("N");
            restoredBackup=false;
            ResetWorkshop();
            EnterSavedOrNewWorld();
            OnNewWorldPlusQuick();
        }

        void OpenTitleSlot(int slot,bool backup=false)
        {
            if(!RequireCrewProfileForTitleWorld())return;
            if(!ReadWorkshop(slot,backup)){AlertMenu(notice);return;}
            if(atTitle)EnterSavedOrNewWorld();
            else GoToPausePage();
        }

        void EnterSavedOrNewWorld()
        {
            ResetMovementActions(true);
            orderAccepted=false;showOrderInField=false;tutorialPaused=true;
            TeleportTo(new Vector3(0,.10f,-3.8f));
            atTitle=false;ShowTitleScene(false);CloseMenuUI();noticeUntil=0;
            QueueAutomaticRelay();
        }

        void GoToPausePage(){menuTab=0;DrawMenuPage();}
        void DrawAutosavePage(){menuTab=AutosavePage;DrawMenuPage();}
        void ShowLeaveWorld(){if(CrewGuest){ReturnToTitle();return;}menuTab=LeaveWorldPage;DrawMenuPage();}

        bool DrawWorldSavePage()
        {
            switch(menuTab) {
                case LoadSlotsPage:DrawSlotList(false);return true;
                case SaveSlotsPage:
                case AutosaveSlotsPage:DrawSlotList(true);return true;
                case NameSavePage:DrawNamePage();return true;
                case OverwritePage:DrawOverwritePage();return true;
                case AutosavePage:DrawAutosaveSettings();return true;
                case LeaveWorldPage:
                    DrawSaveHeader("Return to Main Menu?",GoToPausePage);
                    Label(menuPage,"Leave warning","Any changes since the last save will be lost.",32,120,720,64,24,UiCream);
                    UiButton(menuPage,"KEEP PLAYING",32,280,215,54,GoToPausePage,true,display:"Keep playing");
                    UiButton(menuPage,"SAVE FIRST",261,280,225,54,()=>OpenSlotPage(true),display:"Save first");
                    UiButton(menuPage,"LEAVE WORLD",500,280,268,54,ReturnToTitle,display:"Leave without saving");
                    return true;
                default:return DrawPlusSavePage();
            }
        }

        void DrawSaveHeader(string title,Action back)
        {
            Fill(menuPage,"Save panel",0,0,800,438,UiInk);
            Label(menuPage,"Save heading",title,26,15,620,55,34,UiCream,FontStyle.Bold);
            UiButton(menuPage,"BACK",657,22,117,40,back,display:"Back");
            Fill(menuPage,"Rule",26,75,748,2,UiLine);
        }

        void DrawSlotList(bool saving)=>DrawPagedWorldSlots(saving);

        void NameWorldInSlot(int slot)
        {
            if(!CanWriteWorldSlot(slot)){AlertMenu("This Plus slot is read-only.");return;}
            pendingWorldSlot=slot;
            pendingWorldName=worldSaveName.Length>0?worldSaveName:CleanWorldName(PeekWorldSlot(slot)?.DisplayName);
            lowercaseSaveKeys=false;
            menuTab=NameSavePage;DrawMenuPage();
        }

        void EditWorldName(string key)
        {
            if(key=="BACKSPACE"){
                if(pendingWorldName.Length>0)pendingWorldName=pendingWorldName.Substring(0,pendingWorldName.Length-1);
            }else if(pendingWorldName.Length<WorldNameLimit){
                pendingWorldName+=key;
            }
            if(saveNameField)saveNameField.text=pendingWorldName.Length==0?"Enter a name":pendingWorldName;
        }

        void DrawNamePage()
        {
            DrawSaveHeader("Name your world",()=>OpenSlotPage(true,enableAutosaveOnSave));
            Fill(menuPage,"Name field",26,88,748,49,new Color32(35,41,45,255));
            saveNameField=Label(menuPage,"World name",pendingWorldName.Length==0?"Enter a name":pendingWorldName,40,90,710,45,23,UiCream);
            string[] rows={"1234567890","QWERTYUIOP","ASDFGHJKL","ZXCVBNM-_"};
            for(int row=0;row<rows.Length;row++)
                for(int col=0;col<rows[row].Length;col++){
                    string key=rows[row][col].ToString();
                    if(lowercaseSaveKeys)key=key.ToLowerInvariant();
                    UiButton(menuPage,"TYPE "+key,26+75*col,148+47*row,69,41,()=>EditWorldName(key),compact:true,display:key);
                }
            UiButton(menuPage,"CASE",26,341,138,38,()=>{lowercaseSaveKeys=!lowercaseSaveKeys;DrawMenuPage();},compact:true,display:lowercaseSaveKeys?"ABC":"abc");
            UiButton(menuPage,"SPACE",172,341,320,38,()=>EditWorldName(" "),compact:true,display:"Space");
            UiButton(menuPage,"BACKSPACE",500,341,274,38,()=>EditWorldName("BACKSPACE"),compact:true,display:"Backspace");
            Label(menuPage,"Save slot","Slot "+(pendingWorldSlot+1),26,387,199,41,18,UiMute);
            UiButton(menuPage,"CONFIRM SAVE",438,385,336,44,ReviewWorldSave,true,display:enableAutosaveOnSave?"Save and enable autosave":"Save world");
        }

        void ReviewWorldSave()
        {
            if(!CanWriteWorldSlot(pendingWorldSlot)){AlertMenu("This Plus slot is read-only.");return;}
            pendingWorldName=CleanWorldName(pendingWorldName);
            if(pendingWorldName.Length==0){AlertMenu("Enter a world name first.");return;}
            var path=SlotPath(pendingWorldSlot);
            if(File.Exists(path)||File.Exists(path+".bak")){menuTab=OverwritePage;DrawMenuPage();return;}
            CommitWorldSave();
        }

        void DrawOverwritePage()
        {
            DrawSaveHeader("Replace save in slot "+(pendingWorldSlot+1)+"?",()=>{menuTab=NameSavePage;DrawMenuPage();});
            string current=CleanWorldName(PeekWorldSlot(pendingWorldSlot)?.DisplayName);
            Label(menuPage,"Replace warning","This replaces "+(current.Length>0?current:"the existing save")+" with "+pendingWorldName+".",27,119,742,72,23,UiCream);
            UiButton(menuPage,"KEEP SLOT",26,292,246,55,()=>OpenSlotPage(true,enableAutosaveOnSave),true,display:"Choose another slot");
            UiButton(menuPage,"OVERWRITE SAVE",401,292,370,55,CommitWorldSave,display:enableAutosaveOnSave?"Replace and enable autosave":"Replace save");
        }

        void CommitWorldSave()
        {
            if(atTitle || CrewGuest)return;
            var name=CleanWorldName(pendingWorldName);
            if(name.Length==0)return;
            int slot=pendingWorldSlot;
            if(!CanWriteWorldSlot(slot)){AlertMenu("This Plus slot is read-only.");return;}
            bool isAutoTarget=slot==autosaveSlot;
            string identity=isAutoTarget?autosaveIdentity:IdentityForManualSave(slot,workshopSlot,worldSaveIdentity,PeekWorldSlot(slot)?.SaveIdentity);
            if(!WriteWorkshopSlot(slot,name,identity,true)){AlertMenu(notice);return;}
            worldSaveName=name;worldSaveIdentity=identity;SelectSlot(slot);restoredBackup=false;
            if(enableAutosaveOnSave && autosaveSlot>=0 && !isAutoTarget && saveDirectory==null)
                PlayerPrefs.DeleteKey(AutosaveKey(autosaveSlot));
            if(enableAutosaveOnSave || isAutoTarget){
                if(saveDirectory==null){PlayerPrefs.SetString(AutosaveKey(slot),identity);PlayerPrefs.Save();}
                ArmWorldAutosave(slot,name,identity);
            }else if(saveDirectory==null){
                PlayerPrefs.DeleteKey(AutosaveKey(slot));PlayerPrefs.Save();
            }
            GoToPausePage();AlertMenu("Saved "+name+" to slot "+(slot+1)+".");
        }

        void DrawAutosaveSettings()
        {
            DrawSaveHeader("Autosave",GoToPausePage);
            Label(menuPage,"Autosave status",autosaveSlot<0?"Off for this world":"On: Slot "+(autosaveSlot+1)+" / "+autosaveName,26,102,745,65,27,UiCream,FontStyle.Bold);
            Label(menuPage,"Autosave info","Choose a slot and save once to turn on autosave. The game then saves to that slot every 2 minutes while you play.",26,166,745,85,21,UiMute);
            UiButton(menuPage,"CHOOSE AUTOSAVE SLOT",26,285,367,55,()=>OpenSlotPage(true,true),true,display:autosaveSlot<0?"Choose a save slot":"Change save slot");
            if(autosaveSlot>=0)
                UiButton(menuPage,"AUTOSAVE OFF",408,285,362,55,()=>{
                    if(saveDirectory==null){PlayerPrefs.DeleteKey(AutosaveKey(autosaveSlot));PlayerPrefs.Save();}
                    ClearWorldAutosave();DrawMenuPage();AlertMenu("Autosave off. Your existing save was kept.");
                },display:"Turn off autosave");
        }
    }
}
