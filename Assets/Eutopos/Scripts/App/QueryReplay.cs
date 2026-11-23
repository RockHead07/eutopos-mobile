using System.Globalization;
using System.IO;
using Eutopos.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.App
{
    public sealed class QueryReplay
    {
        public string Folder { get; }
        public int Count { get; private set; }
        public int Limit { get; }

        public QueryReplay(string folder, int limit = 20)
        {
            Folder = folder;
            Limit = limit;
            Directory.CreateDirectory(Folder);
        }

        public string Record(CapturedFrame frame, string trigger, string point)
        {
            if (Count >= Limit) return null;
            string file = (++Count).ToString("D6", CultureInfo.InvariantCulture) + ".jpg";
            File.WriteAllBytes(Path.Combine(Folder, file), frame.Jpeg);
            var k = frame.K;
            Append(new JObject
            {
                ["event"] = "request",
                ["file"] = file,
                ["trigger"] = trigger,
                ["point"] = point,
                ["image_part_filename"] = VpsClient.FrameFilename,
                ["multipart"] = new JObject
                {
                    ["fx"] = VpsResponses.Number(k.Fx), ["fy"] = VpsResponses.Number(k.Fy),
                    ["cx"] = VpsResponses.Number(k.Cx), ["cy"] = VpsResponses.Number(k.Cy),
                },
                ["width"] = k.Width,
                ["height"] = k.Height,
                ["t_ns"] = frame.TimestampNs,
                ["cpu_image_timestamp_s"] = frame.CpuTimestampS,
                ["pose_sample_realtime_s"] = frame.PoseSampleRealtimeS,
                ["screen_orientation"] = frame.Orientation.ToString(),
                ["camera_position_unity"] = new JArray(frame.CamPosU.x, frame.CamPosU.y, frame.CamPosU.z),
                ["camera_rotation_xyzw_unity"] = new JArray(frame.CamRotU.x, frame.CamRotU.y, frame.CamRotU.z, frame.CamRotU.w),
            });
            return file;
        }

        public void Complete(string file, LocalizeResult result, float latency, string decision, string reason)
        {
            var entry = new JObject
            {
                ["event"] = "response",
                ["file"] = file,
                ["status"] = result.Status.ToString(),
                ["decision"] = decision,
                ["reason"] = reason,
                ["inliers"] = result.Inliers,
                ["map_version"] = result.MapVersion,
                ["area_id"] = result.AreaId,
                ["latency_s"] = latency,
            };
            if (result.Status == VpsStatus.Ok)
            {
                entry["position_g"] = new JArray(result.PositionG.X, result.PositionG.Y, result.PositionG.Z);
                entry["rotation_xyzw_g"] = new JArray(result.RotationG.X, result.RotationG.Y, result.RotationG.Z, result.RotationG.W);
            }
            Append(entry);
        }

        void Append(JObject entry) =>
            File.AppendAllText(Path.Combine(Folder, "queries.jsonl"), entry.ToString(Formatting.None) + "\n");
    }
}
