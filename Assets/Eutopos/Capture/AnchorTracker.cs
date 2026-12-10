using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Eutopos.Core.Capture;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using NQuaternion = System.Numerics.Quaternion;
using NVector = System.Numerics.Vector3;

namespace Eutopos.Capture
{
    // Pelacak anchor ARCore untuk mengoreksi pose foto peta secara non-blokir.
    public sealed class AnchorTracker : MonoBehaviour
    {
        public const float ReuseRadiusM = 2.0f;
        public const int MaxAnchors = 60;
        public const float UpdateMoveThresholdM = 0.05f;
        const double OverlayRebuildMinIntervalS = 0.5;

        sealed class TrackedAnchor
        {
            public string Id;
            public ARAnchor Anchor;
            public (NVector Position, NQuaternion Rotation) CreatedPose;
            public (NVector Position, NQuaternion Rotation) CurrentPose;
            public (NVector Position, NQuaternion Rotation) PreviousPose;
            public TrackingState TrackingState;
        }

        sealed class PhotoBinding
        {
            public string AnchorId;
            public (NVector Position, NQuaternion Rotation) LocalPose;
        }

        readonly Dictionary<string, TrackedAnchor> anchors = new Dictionary<string, TrackedAnchor>(StringComparer.Ordinal);
        readonly Dictionary<string, PhotoBinding> bindings = new Dictionary<string, PhotoBinding>(StringComparer.Ordinal);
        readonly HashSet<string> activeMapFiles = new HashSet<string>(StringComparer.Ordinal);
        readonly List<(string Id, NVector Position)> candidateBuffer = new List<(string, NVector)>(MaxAnchors);
        readonly List<float> dispBuffer = new List<float>(MaxAnchors);

        ARAnchorManager anchorManager;
        Action<string> emitDiagnostic;
        Action onAnchorsMoved;
        Action<double, int, float> onAnchorMovedStep;
        Func<double> elapsedSeconds;

        int sessionRevision;
        int pendingCreations;
        bool capLogged;
        bool overlayDirty;
        bool hasSessionAttachments;
        bool destroyed;
        double nextOverlayRebuild;

        public void Initialize(
            GameObject xrOriginObject,
            Action<string> emitDiagnostic,
            Func<double> elapsedSeconds,
            Action onAnchorsMoved,
            Action<double, int, float> onAnchorMovedStep = null)
        {
            this.emitDiagnostic = emitDiagnostic;
            this.elapsedSeconds = elapsedSeconds;
            this.onAnchorsMoved = onAnchorsMoved;
            this.onAnchorMovedStep = onAnchorMovedStep;

            if (xrOriginObject == null) return;
            anchorManager = xrOriginObject.GetComponent<ARAnchorManager>();
            if (anchorManager == null) anchorManager = xrOriginObject.AddComponent<ARAnchorManager>();
            anchorManager.trackablesChanged.AddListener(OnAnchorsChanged);
        }

        // Hubungkan foto peta ke anchor terdekat atau buat anchor baru tanpa menunggu hasil async.
        public void AttachMapPhoto(FrameRecord record)
        {
            if (record == null || string.IsNullOrEmpty(record.File)) return;
            hasSessionAttachments = true;
            activeMapFiles.Add(record.File);

            CollectCandidates();
            string chosen = AnchorFrames.ChooseAnchor(record.Position, candidateBuffer, ReuseRadiusM);
            if (chosen != null && anchors.TryGetValue(chosen, out var existing))
            {
                var local = AnchorFrames.ToLocal(existing.CurrentPose, (record.Position, record.Rotation));
                bindings[record.File] = new PhotoBinding { AnchorId = chosen, LocalPose = local };
                return;
            }

            if (anchors.Count + pendingCreations >= MaxAnchors)
            {
                if (!capLogged)
                {
                    capLogged = true;
                    EmitSimpleEvent("anchor_cap", new JObject
                    {
                        ["count"] = anchors.Count,
                        ["pending"] = pendingCreations,
                    });
                }
                string fallback = AnchorFrames.ChooseAnchor(record.Position, candidateBuffer, float.PositiveInfinity);
                if (fallback != null && anchors.TryGetValue(fallback, out var nearest))
                {
                    var local = AnchorFrames.ToLocal(nearest.CurrentPose, (record.Position, record.Rotation));
                    bindings[record.File] = new PhotoBinding { AnchorId = fallback, LocalPose = local };
                }
                return;
            }

            // Mulai pembuatan anchor tanpa memblokir jalur pemotretan utama.
            pendingCreations++;
            _ = CreateAnchorAsync(sessionRevision, record.File, record.Position, record.Rotation);
        }

        public void RemoveMapPhoto(string file)
        {
            if (string.IsNullOrEmpty(file)) return;
            activeMapFiles.Remove(file);
            bindings.Remove(file);
        }

        public (NVector Position, NQuaternion Rotation) ResolvePose(FrameRecord record)
        {
            var resolved = ResolveWithAnchor(record);
            return (resolved.Position, resolved.Rotation);
        }

        public (NVector Position, NQuaternion Rotation, string AnchorId) ResolveWithAnchor(FrameRecord record)
        {
            if (record == null) return (default, NQuaternion.Identity, null);
            if (!string.IsNullOrEmpty(record.File) &&
                bindings.TryGetValue(record.File, out var binding) &&
                binding.AnchorId != null &&
                anchors.TryGetValue(binding.AnchorId, out var anchor))
            {
                var resolved = AnchorFrames.Resolve(anchor.CurrentPose, binding.LocalPose);
                return (resolved.Position, resolved.Rotation, binding.AnchorId);
            }
            return (record.Position, record.Rotation, null);
        }

        // Bangun ulang overlay maksimal 2 kali per detik saat ada anchor yang bergerak.
        public void Tick(double now)
        {
            if (!overlayDirty || now < nextOverlayRebuild) return;
            overlayDirty = false;
            nextOverlayRebuild = now + OverlayRebuildMinIntervalS;
            onAnchorsMoved?.Invoke();
        }

        public (int Count, int Tracking, float DispMedianM, float DispMaxM, float DispMaxDeg) SnapshotMetrics()
        {
            int count = anchors.Count;
            if (count == 0) return (0, 0, 0f, 0f, 0f);

            int tracking = 0;
            float maxM = 0f;
            float maxDeg = 0f;
            dispBuffer.Clear();

            foreach (var item in anchors.Values)
            {
                if (item.TrackingState == TrackingState.Tracking) tracking++;
                var disp = AnchorFrames.Displacement(item.CreatedPose, item.CurrentPose);
                dispBuffer.Add(disp.Meters);
                if (disp.Meters > maxM) maxM = disp.Meters;
                if (disp.Degrees > maxDeg) maxDeg = disp.Degrees;
            }

            dispBuffer.Sort();
            float medianM = ComputeMedian(dispBuffer);
            return (count, tracking, medianM, maxM, maxDeg);
        }

        // Tulis berkas frames-anchored.jsonl sejajar session.json secara atomik dan non-fatal.
        public void WriteAnchoredFile(string sessionDir, IReadOnlyList<FrameRecord> mapRecords)
        {
            if (destroyed || string.IsNullOrEmpty(sessionDir) || mapRecords == null) return;
            string path = Path.Combine(sessionDir, "frames-anchored.jsonl");
            // Jangan timpa berkas yang sudah ada bila tracker belum menempelkan foto di sesi aktif (mis. Resume lalu Exit).
            if (!hasSessionAttachments && File.Exists(path)) return;
            if (mapRecords.Count == 0)
            {
                if (hasSessionAttachments && File.Exists(path))
                {
                    try { File.Delete(path); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                return;
            }
            string tempPath = path + ".tmp";
            try
            {
                Directory.CreateDirectory(sessionDir);
                using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    writer.NewLine = "\n";
                    for (int i = 0; i < mapRecords.Count; i++)
                    {
                        var record = mapRecords[i];
                        var resolved = ResolveWithAnchor(record);
                        writer.WriteLine(AnchorFrames.AnchoredLine(record, resolved.Position, resolved.Rotation, resolved.AnchorId));
                    }
                    writer.Flush();
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(tempPath, path, null);
                else File.Move(tempPath, path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                Debug.LogWarning("Could not write frames-anchored.jsonl: " + e.Message);
            }
            finally
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        // Buang seluruh anchor milik sesi aktif agar tidak bocor lintas sesi.
        public void ClearSession()
        {
            sessionRevision++;
            pendingCreations = 0;
            capLogged = false;
            overlayDirty = false;
            hasSessionAttachments = false;
            nextOverlayRebuild = 0;

            foreach (var item in anchors.Values)
            {
                RemoveAnchorSafe(item.Anchor);
            }
            anchors.Clear();
            bindings.Clear();
            activeMapFiles.Clear();
        }

        async Awaitable CreateAnchorAsync(int revision, string photoFile, NVector photoPos, NQuaternion photoRot)
        {
            try
            {
                if (anchorManager == null || !anchorManager.enabled ||
                    anchorManager.subsystem == null || !anchorManager.subsystem.running)
                {
                    if (revision == sessionRevision) EmitFail(photoFile, "manager_not_ready");
                    return;
                }

                var pose = new Pose(ToUnity(photoPos), ToUnity(photoRot));
                var result = await anchorManager.TryAddAnchorAsync(pose);

                if (this == null || revision != sessionRevision)
                {
                    if (result.status.IsSuccess() && result.value != null)
                        RemoveAnchorSafe(result.value);
                    return;
                }

                if (!result.status.IsSuccess() || result.value == null)
                {
                    EmitFail(photoFile, result.status.statusCode.ToString());
                    return;
                }

                var arAnchor = result.value;
                string id = arAnchor.trackableId.ToString();
                var anchorPose = (ToNum(arAnchor.transform.position), ToNum(arAnchor.transform.rotation));
                if (!anchors.ContainsKey(id))
                {
                    anchors[id] = new TrackedAnchor
                    {
                        Id = id,
                        Anchor = arAnchor,
                        CreatedPose = anchorPose,
                        CurrentPose = anchorPose,
                        PreviousPose = anchorPose,
                        TrackingState = arAnchor.trackingState,
                    };
                }

                if (activeMapFiles.Contains(photoFile))
                {
                    var local = AnchorFrames.ToLocal(anchorPose, (photoPos, photoRot));
                    bindings[photoFile] = new PhotoBinding { AnchorId = id, LocalPose = local };
                    overlayDirty = true;
                }
            }
            catch (Exception e)
            {
                if (this != null && revision == sessionRevision)
                    EmitFail(photoFile, e.GetType().Name);
            }
            finally
            {
                if (revision == sessionRevision && pendingCreations > 0)
                    pendingCreations--;
            }
        }

        void OnAnchorsChanged(ARTrackablesChangedEventArgs<ARAnchor> args)
        {
            bool anyUpdated = false;
            int moved = 0;
            float maxMoveM = 0f;

            foreach (var added in args.added)
            {
                if (added == null) continue;
                string id = added.trackableId.ToString();
                if (!anchors.TryGetValue(id, out var tracked)) continue;
                tracked.TrackingState = added.trackingState;
                var nowPose = (Position: ToNum(added.transform.position), Rotation: ToNum(added.transform.rotation));
                tracked.PreviousPose = nowPose;
                tracked.CurrentPose = nowPose;
                anyUpdated = true;
            }

            foreach (var updated in args.updated)
            {
                if (updated == null) continue;
                string id = updated.trackableId.ToString();
                if (!anchors.TryGetValue(id, out var tracked)) continue;

                tracked.TrackingState = updated.trackingState;
                var nowPose = (Position: ToNum(updated.transform.position), Rotation: ToNum(updated.transform.rotation));
                float stepM = NVector.Distance(tracked.PreviousPose.Position, nowPose.Position);
                tracked.PreviousPose = nowPose;
                tracked.CurrentPose = nowPose;
                anyUpdated = true;

                if (stepM > UpdateMoveThresholdM)
                {
                    moved++;
                    if (stepM > maxMoveM) maxMoveM = stepM;
                }
            }

            foreach (var removedPair in args.removed)
            {
                string id = removedPair.Key.ToString();
                if (anchors.Remove(id)) anyUpdated = true;
            }

            if (moved > 0)
            {
                double t = elapsedSeconds != null ? elapsedSeconds() : 0.0;
                onAnchorMovedStep?.Invoke(t, moved, maxMoveM);
            }

            if (anyUpdated) overlayDirty = true;
        }

        void CollectCandidates()
        {
            candidateBuffer.Clear();
            foreach (var item in anchors.Values)
            {
                candidateBuffer.Add((item.Id, item.CurrentPose.Position));
            }
        }

        void EmitFail(string photoFile, string reason)
        {
            EmitSimpleEvent("anchor_fail", new JObject
            {
                ["file"] = photoFile ?? "",
                ["reason"] = reason ?? "",
            });
        }

        void EmitSimpleEvent(string eventName, JObject extra)
        {
            if (emitDiagnostic == null) return;
            var obj = new JObject
            {
                ["event"] = eventName,
                ["t_s"] = elapsedSeconds != null ? elapsedSeconds() : 0.0,
            };
            if (extra != null)
            {
                foreach (var prop in extra.Properties())
                    obj[prop.Name] = prop.Value;
            }
            emitDiagnostic(obj.ToString(Formatting.None));
        }

        void RemoveAnchorSafe(ARAnchor anchor)
        {
            if (anchor == null) return;
            bool removed = false;
            try
            {
                if (anchorManager != null && anchorManager.enabled && anchorManager.subsystem != null)
                    removed = anchorManager.TryRemoveAnchor(anchor);
            }
            catch (Exception)
            {
                removed = false;
            }
            if (!removed && anchor != null)
                Destroy(anchor.gameObject);
        }

        void OnDestroy()
        {
            destroyed = true;
            if (anchorManager != null)
                anchorManager.trackablesChanged.RemoveListener(OnAnchorsChanged);
            ClearSession();
        }

        static float ComputeMedian(List<float> sorted)
        {
            int n = sorted.Count;
            if (n == 0) return 0f;
            int mid = n / 2;
            return (n % 2 == 1) ? sorted[mid] : 0.5f * (sorted[mid - 1] + sorted[mid]);
        }

        static NVector ToNum(Vector3 v) => new NVector(v.x, v.y, v.z);
        static NQuaternion ToNum(Quaternion q) => new NQuaternion(q.x, q.y, q.z, q.w);
        static Vector3 ToUnity(NVector v) => new Vector3(v.X, v.Y, v.Z);
        static Quaternion ToUnity(NQuaternion q) => new Quaternion(q.X, q.Y, q.Z, q.W);
    }
}
