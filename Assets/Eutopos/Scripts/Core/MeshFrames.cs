using System;
using System.Collections.Generic;
using System.Numerics;

namespace Eutopos.Core
{
    /// <summary>
    /// Mesh lantai G (tangan kanan, z atas) ke B (Unity, tangan kiri, Y atas) dan sebaliknya.
    /// Menukar sumbu membalik kiralitas, jadi urutan setiap segitiga ikut dibalik supaya muka depan
    /// tetap menghadap ke atas (spesifikasi 2026-10-21 bagian 5).
    /// </summary>
    public static class MeshFrames
    {
        public static (Vector3[] vertices, int[] triangles) ToB(IReadOnlyList<Vector3> verticesG, IReadOnlyList<int> triangles) =>
            Convert(verticesG, triangles, FrameConvert.GToB);

        public static (Vector3[] vertices, int[] triangles) ToG(IReadOnlyList<Vector3> verticesB, IReadOnlyList<int> triangles) =>
            Convert(verticesB, triangles, FrameConvert.BToG);

        static (Vector3[], int[]) Convert(IReadOnlyList<Vector3> vertices, IReadOnlyList<int> triangles, Func<Vector3, Vector3> map)
        {
            if (triangles.Count % 3 != 0) throw new ArgumentException("jumlah indeks segitiga harus kelipatan 3");
            var v = new Vector3[vertices.Count];
            for (int i = 0; i < v.Length; i++) v[i] = map(vertices[i]);
            var t = new int[triangles.Count];
            for (int i = 0; i < t.Length; i += 3)
            {
                t[i] = triangles[i];
                t[i + 1] = triangles[i + 2];
                t[i + 2] = triangles[i + 1];
            }
            return (v, t);
        }
    }
}
