using System;
using System.IO;
using UnityEditor;

namespace Freezer.Foundation.Editor
{
    // Opt-in source fixture; execute only in an approved normal Unity editor.
    internal static class QuestCandidateSafetySmoke
    {
        [MenuItem("Foundation/Tests/Validate candidate build guards")]
        public static void Run()
        {
            string root=Path.Combine(Path.GetTempPath(),"FoundationCandidateSafetyFixture");
            string[] Good()=>new[]{"-foundationVersion","0.9.0","-foundationVersionCode","12",
                "-foundationOutput","Builds/Candidates/Foundation-0.9.0-code12.apk"};
            void Reject(string label,string[] args,int current=11,Func<string,bool> exists=null)
            {
                try{QuestCandidateRequest.Parse(args,root,current,exists??(_=>false));}
                catch(ArgumentException){return;}catch(IOException){return;}
                throw new InvalidOperationException("Unsafe candidate accepted: "+label);
            }
            var valid=QuestCandidateRequest.Parse(Good(),root,11,_=>false);
            if(valid.Version!="0.9.0" || valid.VersionCode!=12 || Path.GetFileName(valid.OutputPath)!="Foundation-0.9.0-code12.apk")
                throw new InvalidOperationException("Valid candidate was misparsed.");
            Reject("missing args",Array.Empty<string>());
            Reject("same installed code",new[]{"-foundationVersion","0.9.0","-foundationVersionCode","11","-foundationOutput","Builds/Candidates/Foundation-0.9.0-code11.apk"});
            Reject("same project code",Good(),12);
            Reject("bad version",new[]{"-foundationVersion","../../old","-foundationVersionCode","12","-foundationOutput","Builds/Candidates/anything.apk"});
            Reject("duplicate version",new[]{"-foundationVersion","0.9.0","-foundationVersion","0.9.1","-foundationVersionCode","12","-foundationOutput","Builds/Candidates/Foundation-0.9.0-code12.apk"});
            Reject("old output",new[]{"-foundationVersion","0.9.0","-foundationVersionCode","12","-foundationOutput","Builds/Foundation-0.8.1-startup.apk"});
            Reject("wrong filename",new[]{"-foundationVersion","0.9.0","-foundationVersionCode","12","-foundationOutput","Builds/Candidates/old.apk"});
            Reject("existing output",Good(),11,path=>!path.EndsWith(".build-lock",StringComparison.Ordinal));
            Reject("existing lock",Good(),11,path=>path.EndsWith(".build-lock",StringComparison.Ordinal));
            UnityEngine.Debug.Log("[Foundation] Candidate build safety fixture passed.");
        }
    }
}