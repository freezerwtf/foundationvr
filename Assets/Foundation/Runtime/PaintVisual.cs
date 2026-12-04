using UnityEngine;

namespace Freezer.Foundation
{
    [RequireComponent(typeof(MeshFilter),typeof(MeshRenderer))]
    public sealed class PaintVisual : MonoBehaviour
    {
        Mesh owned;
        public Mesh Mesh
        {
            get
            {
                if(owned)return owned;
                owned=new Mesh{name="Brush paint faces"};
                owned.MarkDynamic();
                GetComponent<MeshFilter>().sharedMesh=owned;
                return owned;
            }
        }
        void OnDestroy(){if(owned)Destroy(owned);}
    }
}
