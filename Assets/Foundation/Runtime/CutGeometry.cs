namespace Freezer.Foundation
{
    public static class CutGeometry
    {
        public static bool Split(float length,float localX,out float leftLength,out float rightLength,out float leftCenter,out float rightCenter)
        {
            var half=length*.5f;
            leftLength=localX+half;rightLength=half-localX;
            leftCenter=(localX-half)*.5f;rightCenter=(localX+half)*.5f;
            return !(float.IsNaN(length)||float.IsInfinity(length)||float.IsNaN(localX)||float.IsInfinity(localX))&&leftLength>.075f&&rightLength>.075f;
        }
    }
}
