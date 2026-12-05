
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace Freezer.Foundation
{
    public sealed partial class FoundationWorld
    {
        const int PlusWorldManagePage=151, PlusWorldTextPage=152, PlusCheckpointPage=153, PlusCopyTargetPage=154;
        const int SaveRowsPerPage=8, CheckpointRowsPerPage=6, CheckpointsPerWorld=12, MaxCheckpointBytes=128*1024*1024;
        const int MaxWorldFileBytes=8_000_000;
        static readonly Regex SaveHeaderField=new("\"(DisplayName|SaveIdentity)\"\\s*:\\s*\"([^\"\\\\]*)\"",RegexOptions.CultureInvariant);
        static readonly string[] PlusFilterLabels={"Name","Folder","Tag"};
        readonly Dictionary<int,(long length,DateTime stamp,string name,string id)> worldTitleMemo=new();
        int plusSlotPage, plusFilterField, plusManageSlot, plusCheckpointPage, plusTargetPage;
        string plusQuery="",plusInput="",plusCopySource="";
        PlusTextPurpose plusTextPurpose;
        bool plusKeysLower=true,plusRestoreCopy;
        Text plusTextLabel;
        [Serializable] sealed class PlusWorldInfo{public string Folder="",Tags="",Notes="";public bool Pinned;}
        enum PlusTextPurpose{Search,Folder,Tags,Notes,Checkpoint}

        static bool SlotWritable(int slot,bool premium)=>slot>=0 && slot<WorldSlotCount && (slot<FreeWorldSlotCount || premium);
        bool CanWriteWorldSlot(int slot)=>SlotWritable(slot,HasFoundationPremium);
        static bool IsGuidIdentity(string identity)=>Guid.TryParseExact(identity,"N",out _);
        static string IdentityForManualSave(int slot,int current,string loaded,string stored)
          => slot==current && IsGuidIdentity(loaded) && loaded==stored?loaded:Guid.NewGuid().ToString("N");
        static string PrivateWorldMetadataKey(int slot,string identity)=>IsGuidIdentity(identity)?identity.ToLowerInvariant():"legacy_slot_"+(slot+1);
        string WorldToolsDirectory()=>Path.Combine(Path.GetDirectoryName(SlotPath(0)),"world-tools");
        string FolderForSlotTools(int slot)=>Path.Combine(WorldToolsDirectory(),PrivateWorldMetadataKey(slot,ReadWorldHeading(slot).id));
        string SlotMetadataPath(int slot)=>Path.Combine(FolderForSlotTools(slot),"organizer.json");
        void ResetPlusSlotView(){plusSlotPage=plusFilterField=0;plusQuery="";}
        void ReturnFromSlotDetails(){menuTab=LoadSlotsPage;DrawMenuPage();}
        bool HasSlotData(int slot)=>SlotHasContents(SlotPath(slot));
        static bool SlotHasContents(string path)=>File.Exists(path)||File.Exists(path+".bak");

        (string name,string id) ReadWorldHeading(int slot)
        {
            try{
                string path=SlotPath(slot);
                if(!File.Exists(path))path+=".bak";
                var file=new FileInfo(path);
                if(!file.Exists || file.Length>MaxWorldFileBytes){worldTitleMemo.Remove(slot);return default;}
                if(worldTitleMemo.TryGetValue(slot,out var old) && old.length==file.Length && old.stamp==file.LastWriteTimeUtc)
                    return (old.name,old.id);
                var prefix=new char[2048];
                int n;
                using(var reader=new StreamReader(path))n=reader.ReadBlock(prefix,0,prefix.Length);
                string name="",id="";
                foreach(Match match in SaveHeaderField.Matches(new string(prefix,0,n))){
                    if(match.Groups[1].Value=="DisplayName" && name.Length==0)name=CleanWorldName(match.Groups[2].Value);
                    if(match.Groups[1].Value=="SaveIdentity" && id.Length==0 && IsGuidIdentity(match.Groups[2].Value))id=match.Groups[2].Value;
                    if(name.Length>0 && id.Length>0)break;
                }
                worldTitleMemo[slot]=(file.Length,file.LastWriteTimeUtc,name,id);
                return (name,id);
            }catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is ArgumentException){return default;}
        }

        PlusWorldInfo ReadPlusWorldInfo(int slot)
        {
            try{
                var path=SlotMetadataPath(slot);
                if(!File.Exists(path) || new FileInfo(path).Length>4096)return new();
                return JsonUtility.FromJson<PlusWorldInfo>(File.ReadAllText(path))??new();
            }catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is ArgumentException){return new();}
        }

        bool WritePlusWorldInfo(int slot,PlusWorldInfo info)
        {
            if(!HasFoundationPremium || !HasSlotData(slot))return false;
            string path=SlotMetadataPath(slot), temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temp,JsonUtility.ToJson(info));
                if(File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
                return true;
            }catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is ArgumentException){return false;}
            finally{DropPlusTemporary(temp);}
        }

        static void DropPlusTemporary(string path)
        {
            try{if(File.Exists(path))File.Delete(path);}catch(Exception e) when(e is IOException || e is UnauthorizedAccessException){}
        }

        static string CleanPlusText(string raw,int limit,bool separators)
        {
            var result=new StringBuilder(limit);
            foreach(char c in (raw??"").Trim()){
                if(result.Length==limit)break;
                if(char.IsLetterOrDigit(c) || c==' ' || c=='-' || c=='_' || c=='.' || (separators && c==','))result.Append(c);
            }
            return result.ToString().Trim();
        }

        static bool IncludesSearch(string value,string query)=>string.IsNullOrEmpty(query) ||
            (!string.IsNullOrEmpty(value) && value.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0);

        void DrawPagedWorldSlots(bool saving)
        {
            bool auto=saving && menuTab==AutosaveSlotsPage;
            DrawSaveHeader(auto?"Choose autosave slot":saving?"Save world":"Load world",auto?DrawAutosavePage:GoToPausePage);
            bool plus=HasFoundationPremium;
            string MatchField((int slot,string name,PlusWorldInfo info) row)=>plusFilterField==1?row.info.Folder:plusFilterField==2?row.info.Tags:row.name;
            var rows=new List<(int slot,string name,PlusWorldInfo info)>();
            for(int slot=0;slot<WorldSlotCount;slot++){
                bool occupied=HasSlotData(slot);
                if(saving && !CanWriteWorldSlot(slot))continue;
                if(!saving && !plus && slot>=FreeWorldSlotCount && !occupied)continue;
                var head=occupied?ReadWorldHeading(slot):default;
                string title=string.IsNullOrEmpty(head.name)?occupied?"World "+(slot+1):"Empty":head.name;
                var row=(slot,title,!saving&&plus&&occupied?ReadPlusWorldInfo(slot):new PlusWorldInfo());
                if(!saving && plus && !IncludesSearch(MatchField(row),plusQuery))continue;
                rows.Add(row);
            }
            if(!saving && plus)
                rows=rows.OrderByDescending(x=>x.info.Pinned).ThenBy(x=>x.slot).ToList();
            if(!saving && plus){
                UiButton(menuPage,"FILTER FIELD",26,83,163,34,()=>{plusFilterField=(plusFilterField+1)%3;plusSlotPage=0;DrawMenuPage();},compact:true,display:"Filter: "+PlusFilterLabels[plusFilterField]);
                UiButton(menuPage,"SEARCH WORLDS",195,83,404,34,()=>BeginPlusText(PlusTextPurpose.Search,plusQuery),compact:true,display:plusQuery.Length>0?plusQuery:"Search...");
                UiButton(menuPage,"CLEAR FILTER",605,83,169,34,()=>{plusQuery="";plusSlotPage=0;DrawMenuPage();},compact:true,display:"Clear search");
            }else Label(menuPage,"Slot note",saving?(auto?"Autosave writes every two minutes.":"Choose the slot you want to save to."):"The first ten slots are always available.",26,83,748,34,18,UiMute);

            int count=Mathf.Max(1,(rows.Count+SaveRowsPerPage-1)/SaveRowsPerPage);
            plusSlotPage=Mathf.Clamp(plusSlotPage,0,count-1);
            for(int i=0;i<SaveRowsPerPage && plusSlotPage*SaveRowsPerPage+i<rows.Count;i++){
                var row=rows[plusSlotPage*SaveRowsPerPage+i];int slot=row.slot;
                int x=26+(i/4)*380,y=128+(i%4)*57;
                bool occupied=HasSlotData(slot),primary=File.Exists(SlotPath(slot));
                var caption=(slot+1)+". "+(row.info.Pinned?"★ ":"")+row.name;
                if(autosaveSlot==slot && !atTitle)caption+=" (Auto)";
                if(!plus && slot>=FreeWorldSlotCount)caption+=" (Read-only)";
                if(saving || occupied)
                    UiButton(menuPage,"SLOT "+(slot+1),x,y,!saving&&occupied?264:365,47,
                        ()=>{if(saving)NameWorldInSlot(slot);else OpenTitleSlot(slot,!primary);},compact:true,display:caption);
                else Label(menuPage,"Empty slot",caption,x+10,y,340,46,19,UiMute);
                if(!saving && occupied)
                    UiButton(menuPage,"MANAGE "+(slot+1),x+270,y,95,47,()=>OpenPlusWorldManage(slot),compact:true,display:"Manage");
            }
            if(rows.Count==0)Label(menuPage,"Search empty","No saves match that search.",26,147,743,45,22,UiMute);
            if(plusSlotPage>0)UiButton(menuPage,"PREVIOUS SLOT PAGE",26,370,152,41,()=>{plusSlotPage--;DrawMenuPage();},compact:true,display:"Previous");
            Label(menuPage,"Page number",(plusSlotPage+1)+" / "+count,315,369,170,42,20,UiMute);
            if(plusSlotPage+1<count)UiButton(menuPage,"NEXT SLOT PAGE",622,370,152,41,()=>{plusSlotPage++;DrawMenuPage();},compact:true,display:"Next");
        }

        void OpenPlusWorldManage(int slot){plusManageSlot=slot;menuTab=PlusWorldManagePage;DrawMenuPage();}
        void BackToPlusManage(){menuTab=PlusWorldManagePage;DrawMenuPage();}
        void BackToPlusCheckpoints(){menuTab=PlusCheckpointPage;DrawMenuPage();}
        void OpenPlusCheckpoints(){plusCheckpointPage=0;BackToPlusCheckpoints();}

        bool DrawPlusSavePage()
        {
            switch(menuTab){
                case PlusWorldManagePage:DrawPlusWorldManage();return true;
                case PlusWorldTextPage:DrawPlusText();return true;
                case PlusCheckpointPage:DrawPlusCheckpoints();return true;
                case PlusCopyTargetPage:DrawPlusCopyTarget();return true;
                default:return false;
            }
        }

        void DrawPlusWorldManage()
        {
            string file=SlotPath(plusManageSlot);
            string displayName=ReadWorldHeading(plusManageSlot).name;
            DrawSaveHeader(string.IsNullOrEmpty(displayName)?"World "+(plusManageSlot+1):displayName,ReturnFromSlotDetails);
            var info=ReadPlusWorldInfo(plusManageSlot);
            Label(menuPage,"Folder and tags","Folder: "+(string.IsNullOrEmpty(info.Folder)?"None":info.Folder)+"    Tags: "+(string.IsNullOrEmpty(info.Tags)?"None":info.Tags),26,85,745,32,17,UiMute);
            Label(menuPage,"World notes",string.IsNullOrEmpty(info.Notes)?"No world notes.":info.Notes,26,121,745,51,22,UiCream);
            if(File.Exists(file))UiButton(menuPage,"LOAD PRIMARY",26,175,180,43,()=>OpenTitleSlot(plusManageSlot),true,compact:true,display:"Load world");
            if(File.Exists(file+".bak"))UiButton(menuPage,"LOAD BACKUP",215,175,180,43,()=>OpenTitleSlot(plusManageSlot,true),compact:true,display:"Load backup");
            bool readOnly=!HasFoundationPremium && plusManageSlot>=FreeWorldSlotCount;
            if(HasFoundationPremium || readOnly){
                UiButton(menuPage,"DUPLICATE WORLD",404,175,180,43,()=>OpenPlusCopyTargets(PrimaryOrBackup(plusManageSlot),false),compact:true,display:"Duplicate");
                UiButton(menuPage,"EXPORT WORLD",594,175,180,43,ExportPlusWorld,compact:true,display:"Export copy");
            }
            UiButton(menuPage,"RESTORE POINTS",26,235,369,49,OpenPlusCheckpoints,compact:true,display:"Restore points");
            if(!HasFoundationPremium){
                Label(menuPage,"Read-only note",readOnly?"This Plus slot is read-only. Load, duplicate, or export it any time.":"Plus adds world organisation and named restore points.",26,309,748,56,19,UiMute);
                return;
            }
            UiButton(menuPage,"PIN WORLD",405,235,369,49,()=>{
                info.Pinned=!info.Pinned;
                if(!WritePlusWorldInfo(plusManageSlot,info))AlertMenu("The pin could not be saved.");else DrawMenuPage();
            },compact:true,display:info.Pinned?"Unpin from top":"Pin to top");
            UiButton(menuPage,"WORLD FOLDER",26,300,240,49,()=>BeginPlusText(PlusTextPurpose.Folder,info.Folder),compact:true,display:"Edit folder");
            UiButton(menuPage,"WORLD TAGS",280,300,240,49,()=>BeginPlusText(PlusTextPurpose.Tags,info.Tags),compact:true,display:"Edit tags");
            UiButton(menuPage,"EDIT NOTES",534,300,240,49,()=>BeginPlusText(PlusTextPurpose.Notes,info.Notes),compact:true,display:"Edit notes");
            Label(menuPage,"Saved privacy","World notes and restore points stay on this device.",26,376,748,31,17,UiMute);
        }

        static string PrimaryOrBackupPath(string path)=>File.Exists(path)?path:path+".bak";
        string PrimaryOrBackup(int slot)=>PrimaryOrBackupPath(SlotPath(slot));

        void BeginPlusText(PlusTextPurpose purpose,string value)
        {
            if(!HasFoundationPremium)return;
            plusTextPurpose=purpose;plusInput=value??"";plusKeysLower=true;menuTab=PlusWorldTextPage;DrawMenuPage();
        }

        void ClosePlusText()
        {
            if(plusTextPurpose==PlusTextPurpose.Search)ReturnFromSlotDetails();
            else if(plusTextPurpose==PlusTextPurpose.Checkpoint)BackToPlusCheckpoints();
            else BackToPlusManage();
        }

        void DrawPlusText()
        {
            string prompt=plusTextPurpose==PlusTextPurpose.Search?"Search "+PlusFilterLabels[plusFilterField].ToLowerInvariant():
                plusTextPurpose==PlusTextPurpose.Checkpoint?"Name a restore point":"Edit "+plusTextPurpose.ToString().ToLowerInvariant();
            DrawSaveHeader(prompt,ClosePlusText);
            Fill(menuPage,"Text background",26,87,748,49,new Color32(35,41,45,255));
            plusTextLabel=Label(menuPage,"Input",plusInput.Length==0?"Type here":plusInput,40,90,712,43,23,UiCream);
            string[] rows={"1234567890","QWERTYUIOP","ASDFGHJKL","ZXCVBNM-_,"};
            for(int row=0;row<rows.Length;row++)for(int col=0;col<rows[row].Length;col++){
                string key=plusKeysLower?rows[row][col].ToString().ToLowerInvariant():rows[row][col].ToString();
                UiButton(menuPage,"PLUS TYPE "+key,26+col*75,145+row*47,69,41,()=>ChangePlusInput(key),compact:true,display:key);
            }
            UiButton(menuPage,"LETTER CASE",26,337,124,39,()=>{plusKeysLower=!plusKeysLower;DrawMenuPage();},compact:true,display:plusKeysLower?"ABC":"abc");
            UiButton(menuPage,"PLUS SPACE",158,337,229,39,()=>ChangePlusInput(" "),compact:true,display:"Space");
            UiButton(menuPage,"PLUS BACKSPACE",395,337,379,39,()=>ChangePlusInput("BACKSPACE"),compact:true,display:"Backspace");
            UiButton(menuPage,"ACCEPT PLUS INPUT",474,384,300,43,SubmitPlusText,true,compact:true,display:plusTextPurpose==PlusTextPurpose.Search?"Apply search":"Save");
        }

        void ChangePlusInput(string key)
        {
            if(key=="BACKSPACE"){if(plusInput.Length>0)plusInput=plusInput.Substring(0,plusInput.Length-1);}
            else if(plusInput.Length<(plusTextPurpose==PlusTextPurpose.Notes?80:24))plusInput+=key;
            if(plusTextLabel)plusTextLabel.text=plusInput.Length==0?"Type here":plusInput;
        }

        void SubmitPlusText()
        {
            if(!HasFoundationPremium){ClosePlusText();return;}
            var text=CleanPlusText(plusInput,plusTextPurpose==PlusTextPurpose.Notes?80:24,plusTextPurpose==PlusTextPurpose.Tags);
            if(plusTextPurpose==PlusTextPurpose.Search){plusQuery=text;plusSlotPage=0;ClosePlusText();return;}
            if(plusTextPurpose==PlusTextPurpose.Checkpoint){if(CreatePlusCheckpoint(text))ClosePlusText();return;}
            var info=ReadPlusWorldInfo(plusManageSlot);
            switch(plusTextPurpose){
                case PlusTextPurpose.Folder:info.Folder=text;break;
                case PlusTextPurpose.Tags:info.Tags=text;break;
                default:info.Notes=text;break;
            }
            if(!WritePlusWorldInfo(plusManageSlot,info)){AlertMenu("The changes could not be saved.");return;}
            ClosePlusText();
        }

        FileInfo[] ListPlusCheckpoints(int slot)
        {
            try{
                string dir=FolderForSlotTools(slot);
                if(!Directory.Exists(dir))return Array.Empty<FileInfo>();
                return new DirectoryInfo(dir).EnumerateFiles("restore-*.json",SearchOption.TopDirectoryOnly)
                    .Where(f=>f.Name.Length>47 && f.Name.Substring(40,2)=="--")
                    .OrderByDescending(f=>f.LastWriteTimeUtc).Take(CheckpointsPerWorld).ToArray();
            }catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is ArgumentException){return Array.Empty<FileInfo>();}
        }

        void DrawPlusCheckpoints()
        {
            DrawSaveHeader("Restore points",BackToPlusManage);
            var snapshots=ListPlusCheckpoints(plusManageSlot);
            int pageCount=Mathf.Max(1,(snapshots.Length+CheckpointRowsPerPage-1)/CheckpointRowsPerPage);
            plusCheckpointPage=Mathf.Clamp(plusCheckpointPage,0,pageCount-1);
            if(HasFoundationPremium && snapshots.Length<CheckpointsPerWorld)
                UiButton(menuPage,"CREATE RESTORE POINT",26,83,355,39,()=>BeginPlusText(PlusTextPurpose.Checkpoint,""),true,compact:true,display:"Create from last save");
            else Label(menuPage,"Restore note",HasFoundationPremium?"This world has 12 restore points.":"Existing restore points can still be copied.",26,86,741,34,18,UiMute);
            for(int i=0;i<CheckpointRowsPerPage && plusCheckpointPage*CheckpointRowsPerPage+i<snapshots.Length;i++){
                var snapshot=snapshots[plusCheckpointPage*CheckpointRowsPerPage+i];
                int col=i/3,row=i%3;
                var name=Path.GetFileNameWithoutExtension(snapshot.Name).Substring(42);
                UiButton(menuPage,"RESTORE POINT "+i,26+col*380,134+row*62,365,52,()=>OpenPlusCopyTargets(snapshot.FullName,true),
                    compact:true,display:name+" · "+snapshot.LastWriteTimeUtc.ToString("dd MMM"));
            }
            if(snapshots.Length==0)Label(menuPage,"No restore points","No restore points for this world yet.",26,146,748,36,21,UiMute);
            if(plusCheckpointPage>0)UiButton(menuPage,"PREVIOUS RESTORE PAGE",26,354,152,43,()=>{plusCheckpointPage--;DrawMenuPage();},compact:true,display:"Previous");
            if(plusCheckpointPage+1<pageCount)UiButton(menuPage,"NEXT RESTORE PAGE",622,354,152,43,()=>{plusCheckpointPage++;DrawMenuPage();},compact:true,display:"Next");
        }

        static string CopyDisplayName(string source,bool restore)
        {
            string suffix=restore?" - restored":" - copy";
            var name=CleanWorldName(source);
            if(name.Length==0)name="World";
            if(name.Length>WorldNameLimit-suffix.Length)name=name.Substring(0,WorldNameLimit-suffix.Length).TrimEnd();
            return name+suffix;
        }

        WorldData ReadWorldForCopy(string path)
        {
            var f=new FileInfo(path);
            if(!f.Exists || f.Length>MaxWorldFileBytes)throw new InvalidDataException("Missing or oversized world.");
            var world=JsonUtility.FromJson<WorldData>(File.ReadAllText(path));
            RemoveRetiredWorkshopItems(world);ValidateWorkshop(world);
            return world;
        }

        static void WriteNewWorldCopy(string path,string content)
        {
            // Unique temp file and File.Move keep existing save and backup bytes untouched.
            if(Encoding.UTF8.GetByteCount(content)>MaxWorldFileBytes || SlotHasContents(path))throw new IOException("Destination is occupied.");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(file,new UTF8Encoding(false)))writer.Write(content);
                if(SlotHasContents(path))throw new IOException("Destination became occupied.");
                File.Move(temp,path);
            }finally{DropPlusTemporary(temp);}
        }

        bool CreatePlusCheckpoint(string label)
        {
            if(!HasFoundationPremium)return false;
            if(string.IsNullOrEmpty(label)){AlertMenu("Enter a name for the restore point.");return false;}
            if(ListPlusCheckpoints(plusManageSlot).Length>=CheckpointsPerWorld){AlertMenu("This world has 12 restore points.");return false;}
            try{
                var payload=JsonUtility.ToJson(ReadWorldForCopy(PrimaryOrBackup(plusManageSlot)),true);
                string root=WorldToolsDirectory();
                long used=Directory.Exists(root)?new DirectoryInfo(root).EnumerateFiles("restore-*.json",SearchOption.AllDirectories).Sum(f=>f.Length):0L;
                if(used+Encoding.UTF8.GetByteCount(payload)>MaxCheckpointBytes){AlertMenu("Restore point storage is full. Your existing saves were kept.");return false;}
                var path=Path.Combine(FolderForSlotTools(plusManageSlot),"restore-"+Guid.NewGuid().ToString("N")+"--"+label+".json");
                WriteNewWorldCopy(path,payload);
                return true;
            }catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidDataException){
                AlertMenu("Restore point could not be created. The original save was kept.");return false;
            }
        }

        void ExportPlusWorld()
        {
            if(!HasFoundationPremium && plusManageSlot<FreeWorldSlotCount)return;
            try{
                var payload=JsonUtility.ToJson(ReadWorldForCopy(PrimaryOrBackup(plusManageSlot)),true);
                var name="slot-"+(plusManageSlot+1)+"-"+DateTime.UtcNow.ToString("yyyyMMddHHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".json";
                var path=Path.Combine(WorldToolsDirectory(),"exports",name);
                WriteNewWorldCopy(path,payload);
                AlertMenu("Saved copy in world-tools/exports: "+name);
            }catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidDataException){AlertMenu("Export failed. The original save was kept.");}
        }

        void OpenPlusCopyTargets(string source,bool restore)
        {
            if(!restore && !HasFoundationPremium && plusManageSlot<FreeWorldSlotCount)return;
            plusCopySource=source;plusRestoreCopy=restore;plusTargetPage=0;menuTab=PlusCopyTargetPage;DrawMenuPage();
        }

        void ReturnFromPlusCopy(){if(plusRestoreCopy)BackToPlusCheckpoints();else BackToPlusManage();}
        void DrawPlusCopyTarget()
        {
            DrawSaveHeader(plusRestoreCopy?"Copy restore point":"Duplicate world",ReturnFromPlusCopy);
            Label(menuPage,"Copy safety","Only empty slots are shown. Nothing gets overwritten.",26,87,748,35,19,UiMute);
            var targets=Enumerable.Range(0,WorldSlotCount).Where(i=>CanWriteWorldSlot(i) && !HasSlotData(i)).ToArray();
            int pageCount=Mathf.Max(1,(targets.Length+SaveRowsPerPage-1)/SaveRowsPerPage);
            plusTargetPage=Mathf.Clamp(plusTargetPage,0,pageCount-1);
            for(int i=0;i<SaveRowsPerPage && plusTargetPage*SaveRowsPerPage+i<targets.Length;i++){
                int slot=targets[plusTargetPage*SaveRowsPerPage+i];
                UiButton(menuPage,"COPY TO "+slot,26+(i/4)*380,130+(i%4)*55,365,47,()=>CommitPlusCopy(slot),
                    compact:true,display:"Copy to empty slot "+(slot+1));
            }
            if(targets.Length==0)Label(menuPage,"No destination","There are no empty writable slots.",26,146,748,44,21,UiMute);
            if(plusTargetPage>0)UiButton(menuPage,"PREVIOUS TARGET PAGE",26,363,152,41,()=>{plusTargetPage--;DrawMenuPage();},compact:true,display:"Previous");
            if(plusTargetPage+1<pageCount)UiButton(menuPage,"NEXT TARGET PAGE",622,363,152,41,()=>{plusTargetPage++;DrawMenuPage();},compact:true,display:"Next");
        }

        void CommitPlusCopy(int slot)
        {
            if(!CanWriteWorldSlot(slot) || HasSlotData(slot)){AlertMenu("Choose an empty writable slot.");return;}
            if(!plusRestoreCopy && !HasFoundationPremium && plusManageSlot<FreeWorldSlotCount)return;
            try{
                var world=ReadWorldForCopy(plusCopySource);
                world.DisplayName=CopyDisplayName(world.DisplayName,plusRestoreCopy);
                world.SaveIdentity=Guid.NewGuid().ToString("N");
                world.MultiplayerWorldId=world.SaveIdentity;
                WriteNewWorldCopy(SlotPath(slot),JsonUtility.ToJson(world,true));
                if(saveDirectory==null){PlayerPrefs.DeleteKey(AutosaveKey(slot));PlayerPrefs.Save();}
                plusQuery="";ReturnFromSlotDetails();AlertMenu("Copy saved to slot "+(slot+1)+". Original kept.");
            }catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidDataException){
                AlertMenu("Copy failed. The original save was kept.");
            }
        }
    }
}
