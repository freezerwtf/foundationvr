using System;
using System.Linq;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.Hands.OpenXR;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;

namespace Freezer.Foundation.Editor
{
    public static class BuildFoundation
    {
        const string ScenePath="Assets/Foundation/Scenes/Workshop.unity";
        [MenuItem("Foundation/1. Generate workshop scene")]
        public static void Prepare()
        {
            if(!System.IO.File.Exists(ScenePath))
            {
                var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                if(!EditorSceneManager.SaveScene(scene,ScenePath))throw new Exception("Could not save workshop scene.");
            }
            EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(ScenePath,true)};
            PlayerSettings.productName="Foundation";
            PlayerSettings.companyName="Freezer.wtf";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android,"wtf.freezer.foundation");
            var settings=AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if(settings.Length>0)
            {
                var so=new SerializedObject(settings[0]);
                var input=so.FindProperty("activeInputHandler");
                var mode=EditorUserBuildSettings.activeBuildTarget==BuildTarget.Android?1:2;
                if(input!=null&&input.intValue!=mode){input.intValue=mode;so.ApplyModifiedPropertiesWithoutUndo();}
            }
            var assets=AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if(assets.Length>0)
            {
                var so=new SerializedObject(assets[0]);
                var shaders=so.FindProperty("m_AlwaysIncludedShaders");
                if(shaders!=null)
                {
                    foreach(var name in new[]{"Standard","Sprites/Default","Skybox/Procedural","Nature/Terrain/Standard"})
                    {
                        var shader=Shader.Find(name);
                        if(shader==null||Enumerable.Range(0,shaders.arraySize).Any(i=>shaders.GetArrayElementAtIndex(i).objectReferenceValue==shader)) continue;
                        shaders.InsertArrayElementAtIndex(shaders.arraySize);
                        shaders.GetArrayElementAtIndex(shaders.arraySize-1).objectReferenceValue=shader;
                    }
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            const string keep = "Assets/Foundation/Resources";
            if (!AssetDatabase.IsValidFolder(keep)) AssetDatabase.CreateFolder("Assets/Foundation", "Resources");
            foreach (var shaderName in new [] {"Standard","Sprites/Default","Skybox/Procedural","Nature/Terrain/Standard"})
            {
                var shader = Shader.Find(shaderName);
                var path = keep + "/Keep-" + shaderName.Replace('/','-') + ".mat";
                if (shader != null && !System.IO.File.Exists(path))
                    AssetDatabase.CreateAsset(new Material(shader),path);
            }
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(ScenePath);
            Debug.Log("Foundation scene generated.");
        }

        static void ConfigureQuest()
        {
            var target=BuildTargetGroup.Android;
            var get=typeof(XRGeneralSettingsPerBuildTarget).GetMethod("GetOrCreate",BindingFlags.Static|BindingFlags.NonPublic);
            var all=get?.Invoke(null,null) as XRGeneralSettingsPerBuildTarget;
            if(all==null) throw new Exception("XR Management could not create its project settings.");
            if(!all.HasManagerSettingsForBuildTarget(target)) all.CreateDefaultManagerSettingsForBuildTarget(target);
            var settings=all.SettingsForBuildTarget(target);
            settings.InitManagerOnStart=true;
            var manager=settings.Manager;
            if(!manager.activeLoaders.Any(l=>l is OpenXRLoader) && !XRPackageMetadataStore.AssignLoader(manager,typeof(OpenXRLoader).FullName,target))
                throw new Exception("OpenXR loader could not be enabled for Android.");
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[]{GraphicsDeviceType.Vulkan});
            FeatureHelpers.RefreshFeatures(target);
            var meta=FeatureHelpers.GetFeatureWithIdForBuildTarget(target,MetaQuestFeature.featureId);
            var touch=FeatureHelpers.GetFeatureWithIdForBuildTarget(target,OculusTouchControllerProfile.featureId);
            if(meta==null||touch==null)throw new Exception("Quest support or Touch controller profile not found.");
            meta.enabled=true;
            touch.enabled=true;
            // Microsoft's legacy hand interaction profile shares a feature ID with
            // XR Hands. Resolve the actual subsystem and aim feature by type.
            var openXR=OpenXRSettings.GetSettingsForBuildTargetGroup(target);
            if(openXR==null)throw new Exception("Android OpenXR settings could not be loaded.");
            var hands=openXR.GetFeatures<HandTracking>().FirstOrDefault();
            var handAim=openXR.GetFeatures<MetaHandTrackingAim>().FirstOrDefault();
            if(hands==null||handAim==null)throw new Exception("XR Hands joint tracking or Meta Aim is unavailable.");
            hands.enabled=true;
            handAim.enabled=true;
            EditorUtility.SetDirty(openXR);
            EditorUtility.SetDirty(hands);
            EditorUtility.SetDirty(handAim);
            Debug.Log("[Foundation] Android OpenXR: Meta Quest, Oculus Touch, XR Hands and Meta Aim enabled.");
            EditorUtility.SetDirty(all);
            EditorUtility.SetDirty(settings);
            EditorUtility.SetDirty(manager);
            EditorUtility.SetDirty(meta);
            EditorUtility.SetDirty(touch);
            AssetDatabase.SaveAssets();
        }

        [Serializable] sealed class ArtManifest { public ArtSource[] items; }
        [Serializable] sealed class ArtSource { public string asset, type; }

        static void VerifyQuestContent()
        {
            const string imported="Assets/Foundation/Resources/WorkshopModels/";
            var files=AssetDatabase.GetAllAssetPaths().Where(p=>p.StartsWith(imported,StringComparison.Ordinal)).ToArray();
            var models=files.Count(p=>p.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase)||p.EndsWith(".obj",StringComparison.OrdinalIgnoreCase));
            var textures=files.Count(p=>p.EndsWith(".jpg",StringComparison.OrdinalIgnoreCase)||p.EndsWith(".jpeg",StringComparison.OrdinalIgnoreCase)||p.EndsWith(".png",StringComparison.OrdinalIgnoreCase));
            var credits=File.ReadAllText("Docs/Workshop-Asset-Credits.md");
            var manifest=JsonUtility.FromJson<ArtManifest>("{\"items\":"+File.ReadAllText("Scripts/Workshop-Assets.json")+"}");
            foreach(var group in manifest.items.GroupBy(item=>item.asset))
            {
                if(!credits.Contains("/a/"+group.Key+")"))throw new InvalidDataException("Missing source credit for "+group.Key);
                foreach(var filename in new[]{"Albedo.jpg","Normal.jpg","Occlusion.jpg","MetalSmooth.png"})
                    if(!AssetDatabase.LoadAssetAtPath<Texture2D>(imported+group.Key+"/"+filename))
                        throw new InvalidDataException("Missing imported map "+group.Key+"/"+filename);
                if(group.Any(item=>item.type=="Models") && !AssetDatabase.LoadAssetAtPath<GameObject>(imported+group.Key+"/Mesh.fbx"))
                    throw new InvalidDataException("Missing imported model "+group.Key);
            }
            if(models<19 || textures<110)throw new InvalidDataException("Incomplete garage and mixer art set.");
            if(!AssetDatabase.LoadAssetAtPath<GameObject>(imported+"portable_mixer/Mesh.fbx") ||
                !AssetDatabase.LoadAssetAtPath<Texture2D>(imported+"concrete_block_wall_03/Albedo.jpg"))
                throw new InvalidDataException("Missing mixer or concrete block surface.");
            foreach(var side in new[]{"Left","Right"}){
                var skin=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Foundation/Resources/Hands/"+side+".xrhand");
                if(!skin || skin.bindposes.Length!=26 || skin.GetIndexCount(0)!=9156)
                    throw new InvalidDataException("Missing or incomplete "+side+" hand rig.");
            }
            if(!Resources.Load<TextAsset>("ThirdPartyNotices") || !File.Exists("Assets/StreamingAssets/Licenses/GodotHands/License.txt"))
                throw new InvalidDataException("Missing shipped equipment and hand notices.");
            foreach(var font in new[]{"Barlow-Regular","CrimsonText-Regular"})
                if(!AssetDatabase.LoadAssetAtPath<Font>("Assets/Foundation/Resources/Lettering/"+font+".ttf"))
                    throw new InvalidDataException("Missing form typeface "+font);
            for(var i=5;i<=24;i++)
            {
                var length=i*.1f;
                for(var j=-3;j<=3;j++)
                {
                    var offset=length*j/9;
                    if(!CutGeometry.Split(length,offset,out var a,out var b,out var ac,out var bc)
                       || Mathf.Abs(a+b-length)>.00001f || Mathf.Abs(ac+a/2-offset)>.00001f
                       || Mathf.Abs(bc-b/2-offset)>.00001f)
                        throw new InvalidDataException("Cut geometry preflight failed.");
                }
            }
            Debug.Log($"[Foundation] Validated {models} real model files, {textures} texture maps, and 140 cut cases.");
        }
 
        public static void BuildCrewTestPlayer()
        {
            var build=new BuildPlayerOptions{
                scenes=new[]{ScenePath},target=BuildTarget.StandaloneWindows64,
                locationPathName="Builds/CrewTest-080/Foundation.exe",
                extraScriptingDefines=new[]{"FOUNDATION_CREW_TEST"}
            };
            if(BuildPipeline.BuildPlayer(build).summary.result!=BuildResult.Succeeded)
                throw new Exception("LAN test player build failed.");
        }

        public static void BuildGuestRackTestPlayer()
        {
            const string output="Builds/Guest-Rack-Unity/Foundation.exe";
            if(File.Exists(output))throw new Exception("Guest rack test output already exists; preserve it.");
            var build=new BuildPlayerOptions{
                scenes=new[]{ScenePath},target=BuildTarget.StandaloneWindows64,
                locationPathName=output,extraScriptingDefines=new[]{"FOUNDATION_CREW_TEST"}
            };
            if(BuildPipeline.BuildPlayer(build).summary.result!=BuildResult.Succeeded)
                throw new Exception("Guest rack test player build failed.");
        }

        [MenuItem("Foundation/2. Build Quest APK")]
        public static void BuildQuest()
        {
            string project=Directory.GetParent(Application.dataPath).FullName;
            var candidate=QuestCandidateRequest.Parse(Environment.GetCommandLineArgs(),project,
                PlayerSettings.Android.bundleVersionCode,path=>File.Exists(path)||Directory.Exists(path));
            QuestCandidateRequest.RejectLinkedDirectories(project,candidate.OutputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(candidate.OutputPath));
            QuestCandidateRequest.RejectLinkedDirectories(project,candidate.OutputPath);
            string lockPath=candidate.OutputPath+".build-lock";
            FileStream buildLock=null;
            try
            {
                buildLock=new FileStream(lockPath,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                if(File.Exists(candidate.OutputPath)||Directory.Exists(candidate.OutputPath))throw new IOException("Candidate already exists.");
                Prepare();
            if(!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android,BuildTarget.Android))
                throw new Exception("Install Android Build Support, SDK/NDK and OpenJDK via Unity Hub.");
            if(!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android,BuildTarget.Android))
                throw new Exception("Could not activate the Android build target; reopen Unity with Android selected.");
            ConfigureQuest();
            VerifyQuestContent();
            int poses=0;
            foreach(int yaw in new[]{0,45,90,135,180,225,270,315})
            foreach(int pitch in new[]{-90,-89,-65,0,65,89,90})
            {
                var yawRotation=Quaternion.Euler(0,yaw,0);
                var heading=FoundationWorld.Facing(yawRotation*Quaternion.Euler(pitch,0,0));
                if(Vector3.Dot(heading,yawRotation*Vector3.forward)<.999f)
                    throw new InvalidDataException("Menu heading failed at "+yaw+", "+pitch);
                poses++;
            }
            Debug.Log("[Foundation] Passed "+poses+" menu heading cases.");
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.forceInternetPermission=true;
            PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
            PlayerSettings.bundleVersion=candidate.Version;
            PlayerSettings.Android.bundleVersionCode=candidate.VersionCode;
            // Runtime-created primitive colliders have no scene references for engine stripping.
            PlayerSettings.stripEngineCode=false;
            PlayerSettings.Android.minSdkVersion=AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.Android.targetSdkVersion=AndroidSdkVersions.AndroidApiLevel34;
            PlayerSettings.Android.preferredInstallLocation=AndroidPreferredInstallLocation.Auto;
            EditorUserBuildSettings.buildAppBundle=false;
                QuestCandidateRequest.RejectLinkedDirectories(project,candidate.OutputPath);
                if(File.Exists(candidate.OutputPath)||Directory.Exists(candidate.OutputPath))throw new IOException("Candidate appeared during preparation; refusing to overwrite.");
                var result=BuildPipeline.BuildPlayer(new[]{ScenePath},candidate.OutputPath,BuildTarget.Android,BuildOptions.None);
                if(result.summary.result!=BuildResult.Succeeded)
                    throw new Exception("Quest build did not succeed: "+result.summary.result);
            }
            finally
            {
                if(buildLock!=null){buildLock.Dispose();File.Delete(lockPath);}
            }
        }
    }
}
