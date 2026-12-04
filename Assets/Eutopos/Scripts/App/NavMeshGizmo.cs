using UnityEngine;
using UnityEngine.AI;

namespace Eutopos.App
{
    /// <summary>Menggambar NavMesh yang sedang dimuat (biru), di editor dan Play mode.</summary>
    public sealed class NavMeshGizmo : MonoBehaviour
    {
        void OnDrawGizmos()
        {
            var t = NavMesh.CalculateTriangulation();
            Gizmos.color = new Color(0.2f, 0.5f, 1f, 0.9f);
            for (int i = 0; i < t.indices.Length; i += 3)
            {
                Vector3 a = t.vertices[t.indices[i]], b = t.vertices[t.indices[i + 1]], c = t.vertices[t.indices[i + 2]];
                Gizmos.DrawLine(a, b);
                Gizmos.DrawLine(b, c);
                Gizmos.DrawLine(c, a);
            }
        }
    }
}
