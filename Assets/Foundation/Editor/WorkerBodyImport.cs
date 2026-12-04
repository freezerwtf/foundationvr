using UnityEditor;

namespace Freezer.Foundation.Editor
{
    // The runtime strips the authored head and hand triangles once, then poses the remaining skin.
    // Keeping bone transforms and CPU-readable weights is required by that first-person mask.
    internal sealed class WorkerBodyImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if(!assetPath.EndsWith("/Foundation/Resources/Body/RocketboxWorker.fbx",System.StringComparison.OrdinalIgnoreCase))return;
            var model=(ModelImporter)assetImporter;
            model.isReadable=true;
            model.optimizeGameObjects=false;
            model.animationType=ModelImporterAnimationType.Generic;
            model.importAnimation=false;
        }
    }
}