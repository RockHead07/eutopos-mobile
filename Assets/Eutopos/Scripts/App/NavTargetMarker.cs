using UnityEngine;

namespace Eutopos.App
{
    /// <summary>Penanda POI di scene sunting (AreaRoot/Targets). Posisinya titik tiba, dalam kerangka B.</summary>
    public sealed class NavTargetMarker : MonoBehaviour
    {
        [Tooltip("ID stabil; jangan diubah setelah dipakai di log")]
        public string Id;
        public string DisplayName;
        [Tooltip("Isi dengan ID titik ukur (misalnya P05) untuk target uji T2; posisinya mengikuti titik itu")]
        public string AtPoint;

        void OnDrawGizmos()
        {
            Gizmos.color = string.IsNullOrEmpty(AtPoint) ? Color.white : Color.yellow;
            Gizmos.DrawWireSphere(transform.position, 0.3f);
            Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 1.5f);
        }
    }
}
