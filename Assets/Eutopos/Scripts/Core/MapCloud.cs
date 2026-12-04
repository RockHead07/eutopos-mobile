using System;
using System.Numerics;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core
{
    /// <summary>Jawaban GET /mapcloud: titik peta [x, y, z, r, g, b] dan pusat kamera [x, y, z] di G.</summary>
    public sealed class MapCloud
    {
        public Vector3[] PositionsG;
        public byte[] ColorsRgb;
        public Vector3[] CamerasG;

        public static MapCloud Parse(string json)
        {
            try
            {
                var root = JObject.Parse(json);
                if ((string)root["frame"] != "building") throw new FormatException("frame harus \"building\"");
                var pts = (JArray)root["points"];
                var cams = (JArray)root["cameras"];
                var m = new MapCloud
                {
                    PositionsG = new Vector3[pts.Count],
                    ColorsRgb = new byte[pts.Count * 3],
                    CamerasG = new Vector3[cams.Count],
                };
                for (int i = 0; i < pts.Count; i++)
                {
                    var p = (JArray)pts[i];
                    m.PositionsG[i] = new Vector3((float)p[0], (float)p[1], (float)p[2]);
                    for (int c = 0; c < 3; c++) m.ColorsRgb[i * 3 + c] = (byte)(int)p[3 + c];
                }
                for (int i = 0; i < cams.Count; i++)
                {
                    var c = (JArray)cams[i];
                    m.CamerasG[i] = new Vector3((float)c[0], (float)c[1], (float)c[2]);
                }
                return m;
            }
            catch (FormatException) { throw; }
            catch (Exception e) { throw new FormatException("mapcloud rusak: " + e.Message, e); }
        }
    }
}
