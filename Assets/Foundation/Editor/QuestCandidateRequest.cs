using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Freezer.Foundation.Editor
{
    // Pure candidate validation: no signing, build or filesystem mutation.
    internal sealed class QuestCandidateRequest
    {
        internal const int LastVerifiedInstalledCode=11;
        internal readonly string Version,OutputPath;
        internal readonly int VersionCode;
        QuestCandidateRequest(string version,int code,string path){Version=version;VersionCode=code;OutputPath=path;}

        internal static QuestCandidateRequest Parse(string[] args,string projectRoot,int currentCode,Func<string,bool> exists)
        {
            if(args==null || string.IsNullOrWhiteSpace(projectRoot) || exists==null)throw new ArgumentException("Missing candidate context.");
            string Value(string key)
            {
                int found=-1;
                for(int i=0;i<args.Length;i++)if(args[i]==key){if(found>=0)throw new ArgumentException("Duplicate "+key);found=i;}
                if(found<0 || found+1>=args.Length || string.IsNullOrWhiteSpace(args[found+1]) || args[found+1].StartsWith("-",StringComparison.Ordinal))
                    throw new ArgumentException("Specify "+key+" explicitly.");
                return args[found+1];
            }
            string version=Value("-foundationVersion"),codeText=Value("-foundationVersionCode"),output=Value("-foundationOutput");
            if(version.Length>48 || !Regex.IsMatch(version,@"\A[0-9]+\.[0-9]+\.[0-9]+(?:-[A-Za-z0-9]+(?:[.-][A-Za-z0-9]+)*)?\z",RegexOptions.CultureInvariant))
                throw new ArgumentException("Candidate version must be major.minor.patch with an optional prerelease suffix.");
            if(!int.TryParse(codeText,NumberStyles.None,CultureInfo.InvariantCulture,out int code) ||
               code<=Math.Max(LastVerifiedInstalledCode,currentCode) || code>2100000000)
                throw new ArgumentException("Candidate code must exceed both the last verified installed code and the project code, and fit Android limits.");
            string project=Path.GetFullPath(projectRoot),candidateDir=Path.GetFullPath(Path.Combine(project,"Builds","Candidates"));
            string path=Path.GetFullPath(Path.IsPathRooted(output)?output:Path.Combine(project,output));
            string expected="Foundation-"+version+"-code"+code.ToString(CultureInfo.InvariantCulture)+".apk";
            var pathComparison=Path.DirectorySeparatorChar=='\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if(!string.Equals(Path.GetDirectoryName(path),candidateDir,pathComparison) ||
               !string.Equals(Path.GetFileName(path),expected,pathComparison))
                throw new ArgumentException("Output must be Builds/Candidates/"+expected);
            if(exists(path) || exists(path+".build-lock"))throw new IOException("Candidate output or build lock already exists; choose a new path.");
            return new QuestCandidateRequest(version,code,path);
        }

        internal static void RejectLinkedDirectories(string projectRoot,string outputPath)
        {
            string project=Path.GetFullPath(projectRoot),builds=Path.Combine(project,"Builds"),candidates=Path.GetDirectoryName(outputPath);
            foreach(string path in new[]{project,builds,candidates})
                if(Directory.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("Candidate path contains a linked directory: "+path);
        }
    }
}