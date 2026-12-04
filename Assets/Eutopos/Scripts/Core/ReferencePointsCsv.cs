using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Eutopos.Core
{
    /// <summary>reference_points.csv lapangan (point,x_m,y_m), aturan sama dengan server/navgraph._rows.</summary>
    public static class ReferencePointsCsv
    {
        public static Dictionary<string, Vector2> Parse(string text)
        {
            var lines = text.TrimStart('﻿').Replace("\r\n", "\n").Split('\n');
            var header = lines[0].Trim().Split(',');
            int ip = Array.IndexOf(header, "point"), ix = Array.IndexOf(header, "x_m"), iy = Array.IndexOf(header, "y_m");
            if (ip < 0 || ix < 0 || iy < 0) throw new FormatException("CSV titik ukur butuh kolom point, x_m, y_m");

            var points = new Dictionary<string, Vector2>();
            for (int i = 1; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (line.Length == 0) continue;
                var f = line.Split(',');
                int row = i + 1;
                if (f.Length != header.Length) throw new FormatException($"baris {row}: butuh {header.Length} kolom, ada {f.Length}");
                if (!float.TryParse(f[ix], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                    || !float.TryParse(f[iy], NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
                    throw new FormatException($"baris {row} ({f[ip]}): x_m atau y_m bukan angka");
                if (string.IsNullOrEmpty(f[ip]) || points.ContainsKey(f[ip]))
                    throw new FormatException($"baris {row}: id titik kosong atau ganda: {f[ip]}");
                points[f[ip]] = new Vector2(x, y);
            }
            return points;
        }
    }
}
