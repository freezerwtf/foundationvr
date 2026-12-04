using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Hands;

namespace Freezer.Foundation
{
    // The report is local logcat only; no analytics, hand geometry, or pose data.
    public sealed class FoundationDiagnostics : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            if (!FindFirstObjectByType<FoundationDiagnostics>())
                new GameObject("Foundation startup diagnostics").AddComponent<FoundationDiagnostics>();
        }

        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(2);
            var world=FindFirstObjectByType<FoundationWorld>();
            var tools=0;
            foreach(var item in FindObjectsByType<SiteObject>(FindObjectsInactive.Exclude,FindObjectsSortMode.None))
                if(item.IsTool)tools++;
            var display=new List<XRDisplaySubsystem>();
            var hands=new List<XRHandSubsystem>();
            SubsystemManager.GetSubsystems(display);
            SubsystemManager.GetSubsystems(hands);
            var xr=false;var tracking=false;
            foreach(var d in display)xr|=d.running;
            foreach(var h in hands)tracking|=h.running;
            Debug.Log($"[Foundation] Startup: workshop={world!=null}, tools={tools}, canvases={FindObjectsByType<Canvas>(FindObjectsSortMode.None).Length}, XR display={xr}, hand subsystem={tracking}");
            if(!world || !world.StartupComplete || tools!=System.Enum.GetValues(typeof(ToolKind)).Length)
                Debug.LogError("[Foundation] STARTUP FAILED: world construction did not complete. Inspect earlier errors.");
            else
                Debug.Log("[Foundation] STARTUP READY: world construction completed and all tools are present.");
            if(!xr){Destroy(gameObject);yield break;}
            // Read the provider's actual per-eye views on a render callback, once both eyes exist.
            Camera.onPreRender+=ReadStereo;
            yield return new WaitForSecondsRealtime(12);
            Destroy(gameObject);
        }

        readonly List<XRDisplaySubsystem> displays=new();
        void OnDestroy()=>Camera.onPreRender-=ReadStereo;

        void ReadStereo(Camera camera)
        {
            if(!camera.stereoEnabled || !camera.CompareTag("MainCamera"))return;
            SubsystemManager.GetSubsystems(displays);
            foreach(var display in displays)
            {
                if(!display.running)continue;
                int count=0;
                XRDisplaySubsystem.XRRenderParameter first=default,second=default;
                for(int pass=0;pass<display.GetRenderPassCount() && count<2;pass++)
                {
                    display.GetRenderPass(pass,out var renderPass);
                    for(int eye=0;eye<renderPass.GetRenderParameterCount() && count<2;eye++)
                    {
                        renderPass.GetRenderParameter(camera,eye,out var parameter);
                        if(count++==0)first=parameter;else second=parameter;
                    }
                }
                if(count<2)continue;
                var a=first.view.inverse;
                var b=second.view.inverse;
                Vector3 baseline=b.MultiplyPoint3x4(Vector3.zero)-a.MultiplyPoint3x4(Vector3.zero);
                float heading=Vector3.Dot(camera.transform.forward,a.MultiplyVector(Vector3.back).normalized);
                Debug.Log($"[Foundation] Stereo render: ordered baseline along camera right={Vector3.Dot(baseline,camera.transform.right):F3} m; left view vs camera forward={heading:F3}; horizontal lens centers={first.projection.m02:F3}/{second.projection.m02:F3}, horizontal scales={first.projection.m00:F3}/{second.projection.m00:F3}.");
                Camera.onPreRender-=ReadStereo;
                return;
            }
        }
    }
}
