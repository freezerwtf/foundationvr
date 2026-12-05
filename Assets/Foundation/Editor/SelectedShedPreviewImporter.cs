using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Freezer.Foundation.Editor
{
    // Source geometry is deliberately outside Resources. Only this explicit
    // staging action makes an opt-in preview eligible for a build.
    public sealed class SelectedShedImportSettings : AssetPostprocessor
    {
        const string Source="Assets/Foundation/SelectedShedSource/";
        void OnPreprocessModel()
        {
            if(!assetPath.StartsWith(Source,StringComparison.Ordinal) || assetImporter is not ModelImporter model)return;
            model.addCollider=false;model.importAnimation=false;model.importCameras=false;model.importLights=false;
            model.preserveHierarchy=true;model.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;
        }
        void OnPreprocessTexture()
        {
            if(!assetPath.StartsWith(Source+"TextureMaps/",StringComparison.Ordinal) || assetImporter is not TextureImporter tex)return;
            bool normal=assetPath.Contains("NormalGL",StringComparison.OrdinalIgnoreCase) ||
                        assetPath.Contains("_nor_gl",StringComparison.OrdinalIgnoreCase);
            tex.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            tex.maxTextureSize=1024;tex.isReadable=false;tex.mipmapEnabled=true;
            tex.SetPlatformTextureSettings(new TextureImporterPlatformSettings {
                name="Android",overridden=true,maxTextureSize=1024,format=TextureImporterFormat.ASTC_6x6});
        }
    }

    public static class StageSelectedShedPreview
    {
        const string Source="Assets/Foundation/SelectedShedSource/";
        const string Target="Assets/Foundation/Resources/SelectedShedPreview";
        const string ModelName="Foundation-Workshop-Shed.fbx";
        static readonly string[] RequiredParts={"ShedShell","EntryApproach","EntryDoorHinge","EntryDoorHandle",
            "Bench_Nailing_Position","Bench_Welding_Position","Decor_ToolChest_Position","Decor_Offcuts_Position",
            "Nailing bench worktop","Welding bench worktop","Tool cabinet case"};

        const string StaffFlag="ProjectSettings/FoundationStaffShedPreview.txt";
        const string StaffFlagToken="ENABLE_SELECTED_SHED_FOR_STAFF_ONLY";

        // Assign this as the isolated Staff Cloud pre-export method only. A
        // missing or malformed marker fails the build rather than shipping the
        // fallback under the impression that the exact shed was included.
        public static void RequireStaffShedForPreExport()
        {
            if(!File.Exists(StaffFlag) || File.ReadAllText(StaffFlag).Trim()!=StaffFlagToken)
                throw new InvalidDataException("Staff shed preview requested, but the explicit private Staff activation marker is missing or invalid.");
            Stage();
            if(!AssetDatabase.LoadAssetAtPath<GameObject>(Target+"/Workshop.prefab") ||
               !AssetDatabase.LoadAssetAtPath<TextAsset>(Target+"/Enable.txt"))
                throw new InvalidDataException("Staff shed preview was not staged into Resources.");
        }

        // Ordinary branch builds may call this after import to ensure even a
        // discarded local QA staging cannot accidentally ship with Beta.
        public static void EnsureNormalBuildUsesCurrentGarage()
        {
            if(File.Exists(StaffFlag))throw new InvalidDataException("Remove the private Staff shed activation marker before building for Beta.");
            if(AssetDatabase.IsValidFolder(Target))Remove();
        }


        [MenuItem("Foundation/Workshop/Stage selected shed for QA only")]
        public static void Stage()
        {
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(Source+ModelName);
            if(!model)throw new InvalidDataException("The approved shed model is not imported.");
            var parts=model.GetComponentsInChildren<Transform>(true);
            foreach(var part in RequiredParts)if(!parts.Any(t=>t.name==part))throw new InvalidDataException("Imported shed is missing "+part);
            var importer=(ModelImporter)AssetImporter.GetAtPath(Source+ModelName);
            if(importer.addCollider || importer.importAnimation || !importer.preserveHierarchy)
                throw new InvalidDataException("Reimport the shed with the provided preview settings first.");
            long triangles=0;
            foreach(var renderer in model.GetComponentsInChildren<MeshFilter>(true)){
                var mesh=renderer.sharedMesh;if(!mesh)continue;
                for(int i=0;i<mesh.subMeshCount;i++)triangles+=mesh.GetIndexCount(i)/3;
            }
            if(triangles<1000 || triangles>70000)
                throw new InvalidDataException("The shed is not the verified mobile candidate. Imported triangles: "+triangles);
            if(!AssetDatabase.IsValidFolder(Target))AssetDatabase.CreateFolder("Assets/Foundation/Resources","SelectedShedPreview");
            var preview=UnityEngine.Object.Instantiate(model);
            try{
                var existing=new Dictionary<Material,Material>();
                foreach(var renderer in preview.GetComponentsInChildren<MeshRenderer>(true)){
                    var mats=renderer.sharedMaterials;
                    for(int i=0;i<mats.Length;i++){
                        var source=mats[i];if(!source)continue;
                        if(!existing.TryGetValue(source,out var finish)){
                            finish=StageSurface(source);existing.Add(source,finish);
                        }
                        mats[i]=finish;
                    }
                    renderer.sharedMaterials=mats;
                }
                PrefabUtility.SaveAsPrefabAsset(preview,Target+"/Workshop.prefab",out bool success);
                if(!success)throw new IOException("Unable to save the shed preview prefab.");
                File.WriteAllText(Target+"/Enable.txt","Opt-in QA shed. Keep out of released builds until headset and host/guest verification.\n");
                AssetDatabase.ImportAsset(Target+"/Enable.txt",ImportAssetOptions.ForceSynchronousImport);
                AssetDatabase.SaveAssets();
                Debug.Log("[Foundation] Selected shed staged explicitly for QA: "+triangles+" triangles and "+existing.Count+" materials.");
            }finally{UnityEngine.Object.DestroyImmediate(preview);}
        }

        [MenuItem("Foundation/Workshop/Remove staged shed preview")]
        public static void Remove()
        {
            if(AssetDatabase.IsValidFolder(Target))AssetDatabase.DeleteAsset(Target);
            Debug.Log("[Foundation] Selected shed excluded; the usual garage remains in use.");
        }

        static Material StageSurface(Material source)
        {
            var safe=new string(source.name.Select(c=>char.IsLetterOrDigit(c)?c:'_').ToArray());
            var assetPath=Target+"/"+safe+".mat";
            var shader=Shader.Find("Standard");
            if(!shader)throw new InvalidDataException("The target Standard shader is unavailable.");
            var finish=AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if(!finish){finish=new Material(shader){name=source.name};AssetDatabase.CreateAsset(finish,assetPath);}
            finish.shader=shader;
            finish.color=source.HasProperty("_Color")?source.GetColor("_Color"):Color.white;
            finish.mainTexture=null;
            finish.SetOverrideTag("RenderType","Opaque");finish.SetFloat("_Mode",0);finish.SetFloat("_SrcBlend",(float)BlendMode.One);
            finish.SetFloat("_DstBlend",(float)BlendMode.Zero);finish.SetFloat("_ZWrite",1);finish.renderQueue=-1;
            finish.DisableKeyword("_ALPHATEST_ON");finish.DisableKeyword("_ALPHABLEND_ON");finish.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            finish.SetTexture("_BumpMap",null);finish.DisableKeyword("_NORMALMAP");
            string n=source.name.ToLowerInvariant();string albedo=null,normal=null;
            switch(n){
                case "brown wood walls":case "brown wood details":case "roof wood brown":
                    albedo="Wood005_2K_Color";normal="Wood005_2K_NormalGL";break;
                case "constructive wood":albedo="Wood050_2K_Color";normal="Wood050_2K_NormalGL";break;
                case "cobblestone":albedo="broken_wall_diff_2k";normal="broken_wall_nor_gl_2k";break;
                case "stone":albedo="white_plaster_02_diff_2k";normal="white_plaster_02_nor_gl_2k";break;
                case "painted drywall":case "white drywall":normal="beige_wall_001_nor_gl_2k";break;
                case "concrete":albedo="Concrete034_2K_Color";normal="Concrete034_2K_NormalGL";break;
                case "bright metal":case "dark metal":normal="Metal012_2K_NormalGL";break;
                case "solar panel":albedo="SolarPanel002_2K_Color";normal="SolarPanel002_2K_NormalGL";break;
                case "bench - worn timber":albedo="Albedo";break;
            }
            Texture2D Load(string name)=>name==null?null:AssetDatabase.LoadAssetAtPath<Texture2D>(Source+"TextureMaps/"+name+".jpg");
            var colourMap=Load(albedo);
            if(colourMap){
                finish.mainTexture=colourMap;
                finish.color=n=="brown wood walls"?new Color(.74f,.63f,.52f):
                    n=="brown wood details"?new Color(.64f,.53f,.43f):n=="roof wood brown"?new Color(.57f,.48f,.42f):Color.white;
            }else if(n=="painted drywall" || n=="white drywall")finish.color=new Color(.88f,.85f,.79f);
            var normalMap=Load(normal);
            if(normalMap){finish.SetTexture("_BumpMap",normalMap);finish.SetFloat("_BumpScale",.65f);finish.EnableKeyword("_NORMALMAP");}
            bool metal=n.Contains("metal")||n.Contains("steel")||n.Contains("solar");
            finish.SetFloat("_Metallic",metal?.35f:0);
            finish.SetFloat("_Glossiness",metal?.28f:.10f);
            if(n=="glass"){
                finish.color=new Color(.68f,.80f,.88f,.25f);finish.SetFloat("_Glossiness",.71f);
                finish.SetOverrideTag("RenderType","Transparent");finish.SetFloat("_Mode",3);finish.SetFloat("_SrcBlend",(float)BlendMode.One);
                finish.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);finish.SetFloat("_ZWrite",0);
                finish.EnableKeyword("_ALPHAPREMULTIPLY_ON");finish.renderQueue=(int)RenderQueue.Transparent;
            }
            if(n=="bar light"){
                finish.EnableKeyword("_EMISSION");finish.SetColor("_EmissionColor",new Color(1.4f,1.36f,1.24f));
            }
            EditorUtility.SetDirty(finish);
            return finish;
        }
    }
}
