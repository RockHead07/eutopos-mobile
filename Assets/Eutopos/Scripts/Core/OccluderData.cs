using System;
using System.IO;
using System.Numerics;

namespace Eutopos.Core
{
    /// <summary>Ringkasan metadata mesh penghalang yang diumumkan oleh /navgraph.</summary>
    public sealed class OccluderInfo
    {
        public string Sha256;
        public int Triangles;
        public long Bytes;
    }

    /// <summary>Tinggi panah rute di kerangka B (sumbu Y = sumbu Z di kerangka G).</summary>
    public static class ArrowHeight
    {
        public const float ClearanceM = 0.03f;

        public static float FloorY(float? floorZ) => (floorZ ?? 0f) + ClearanceM;
    }

    /// <summary>
    /// Pengurai format biner EOCC v1 little-endian dari server. Posisi dipetakan dari kerangka G ke B lewat
    /// FrameConvert.GToB dan urutan tiap segitiga dibalik karena pencerminan sumbu.
    /// </summary>
    public sealed class OccluderData
    {
        const int HeaderBytes = 20;
        const uint ExpectedVersion = 1u;

        public float[] PositionsB;
        public int[] Indices;
        public float FloorZ;

        public static OccluderData Parse(byte[] data)
        {
            if (data == null || data.Length < HeaderBytes)
                throw new FormatException("berkas EOCC terlalu pendek");

            if (data[0] != (byte)'E' || data[1] != (byte)'O' || data[2] != (byte)'C' || data[3] != (byte)'C')
                throw new FormatException("magic EOCC tidak cocok");

            using (var ms = new MemoryStream(data, writable: false))
            using (var br = new BinaryReader(ms))
            {
                br.ReadBytes(4); // lewati magic yang sudah diperiksa
                uint version = br.ReadUInt32();
                if (version != ExpectedVersion)
                    throw new FormatException("versi EOCC tidak didukung: " + version);

                uint vertexCount = br.ReadUInt32();
                uint indexCount = br.ReadUInt32();
                float floorZ = br.ReadSingle();

                if (float.IsNaN(floorZ) || float.IsInfinity(floorZ))
                    throw new FormatException("floorZ EOCC tidak valid");
                if (indexCount % 3u != 0u)
                    throw new FormatException("jumlah indeks EOCC bukan kelipatan 3");
                if (vertexCount > int.MaxValue / 3 || indexCount > int.MaxValue)
                    throw new FormatException("ukuran mesh EOCC melebihi batas");

                long expectedLength = HeaderBytes + (long)vertexCount * 12L + (long)indexCount * 4L;
                if (data.Length != expectedLength)
                    throw new FormatException($"panjang EOCC tidak cocok: dapat {data.Length}, harap {expectedLength}");

                int vCount = (int)vertexCount;
                int iCount = (int)indexCount;
                var positionsB = new float[vCount * 3];
                for (int i = 0; i < vCount; i++)
                {
                    float gx = br.ReadSingle();
                    float gy = br.ReadSingle();
                    float gz = br.ReadSingle();
                    if (float.IsNaN(gx) || float.IsInfinity(gx)
                        || float.IsNaN(gy) || float.IsInfinity(gy)
                        || float.IsNaN(gz) || float.IsInfinity(gz))
                        throw new FormatException("posisi simpul EOCC tidak valid");

                    var b = FrameConvert.GToB(new Vector3(gx, gy, gz));
                    int o = i * 3;
                    positionsB[o] = b.X;
                    positionsB[o + 1] = b.Y;
                    positionsB[o + 2] = b.Z;
                }

                var indices = new int[iCount];
                for (int i = 0; i < iCount; i += 3)
                {
                    uint i0 = br.ReadUInt32();
                    uint i1 = br.ReadUInt32();
                    uint i2 = br.ReadUInt32();
                    if (i0 >= vertexCount || i1 >= vertexCount || i2 >= vertexCount)
                        throw new FormatException("indeks segitiga EOCC di luar jangkauan");

                    // Balik urutan simpul segitiga karena GToB mencerminkan kerangka.
                    indices[i] = (int)i0;
                    indices[i + 1] = (int)i2;
                    indices[i + 2] = (int)i1;
                }

                return new OccluderData
                {
                    PositionsB = positionsB,
                    Indices = indices,
                    FloorZ = floorZ,
                };
            }
        }
    }
}
