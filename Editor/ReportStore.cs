using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Gamistan.BuildReports
{
    [InitializeOnLoad]
    internal static class ReportStore
    {
        internal static readonly string Folder = Path.GetFullPath("Library/PortableBuildReports");
        internal static event Action Changed;
        internal static event Action<ReportData> LatestCaptured;
        private static bool building;
        private static double nextCheck;
        private static string lastStamp;

        static ReportStore()
        {
            EditorApplication.update += Update;
        }

        private static void Update()
        {
            if (EditorApplication.timeSinceStartup < nextCheck) return;
            nextCheck = EditorApplication.timeSinceStartup + 2;
            if (BuildPipeline.isBuildingPlayer) { building = true; return; }
            // The last-build file also catches failed builds, whose postprocess callback may never run.
            string path = "Library/LastBuild.buildreport";
            string stamp = File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks.ToString() : "";
            if (!building && stamp == lastStamp) return;
            bool finishedBuild = building;
            building = false;
            lastStamp = stamp;
            if (finishedBuild || stamp.Length > 0) CaptureLatest(false);
        }

        internal static ReportData CaptureLatest(bool notify)
        {
            try
            {
                var report = BuildReport.GetLatestReport();
                if (report == null)
                {
                    if (notify) EditorUtility.DisplayDialog("Build Report", "No build report is available. Build your project first.", "OK");
                    return null;
                }
                var data = ReportData.Capture(report);
                Save(data);
                // Notify even when already saved, so Refresh can switch away from older history.
                LatestCaptured?.Invoke(data);
                return data;
            }
            catch (Exception e)
            {
                if (notify) EditorUtility.DisplayDialog("Cannot read build report", e.Message, "OK");
                else Debug.LogWarning("Portable Build Report: " + e.Message);
                return null;
            }
        }

        internal static void Save(ReportData data)
        {
            Directory.CreateDirectory(Folder);
            // Imported IDs are never used as paths.
            string name;
            using (var sha = System.Security.Cryptography.SHA256.Create())
                name = BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(data.id))).Replace("-", "");
            string path = Path.Combine(Folder, name + ".json");
            string json = JsonUtility.ToJson(data, true);
            if (File.Exists(path) && File.ReadAllText(path) == json) return;
            string temp = path + ".tmp";
            File.WriteAllText(temp, json);
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
            foreach (var old in new DirectoryInfo(Folder).GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc).Skip(30))
                old.Delete();
            Changed?.Invoke();
        }

        internal static string[] History()
        {
            return Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.json")
                .OrderByDescending(File.GetLastWriteTimeUtc).ToArray() : new string[0];
        }
    }

    internal sealed class ReportBuildCallback : IPostprocessBuildWithReport
    {
        public int callbackOrder => int.MaxValue;
        public void OnPostprocessBuild(BuildReport report)
        {
            // Read after all callbacks finish, so summary time and result are final.
            EditorApplication.delayCall += () => ReportStore.CaptureLatest(false);
        }
    }
}
