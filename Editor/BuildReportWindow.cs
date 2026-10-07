using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Gamistan.BuildReports
{
    public sealed class BuildReportWindow : EditorWindow
    {
        private ReportData report;
        private readonly List<ReportData> history = new List<ReportData>();
        private string[] labels = new string[0];
        private int selected, tab, page, sort;
        private string search = "", status = "";
        private Vector2 scroll;
        private const int PageSize = 100;
        private static readonly string[] Tabs = { "Overview", "Assets", "Output files", "Build steps", "Messages" };

        [MenuItem("Window/Analysis/Portable Build Report")]
        public static void Open()
        {
            var window = GetWindow<BuildReportWindow>("Build Report");
            window.minSize = new Vector2(660, 400);
            window.Show();
        }

        private void OnEnable()
        {
            ReportStore.Changed += Reload;
            Reload();
        }

        private void OnDisable() { ReportStore.Changed -= Reload; }

        private void Reload()
        {
            string id = report?.id;
            history.Clear();
            foreach (var path in ReportStore.History())
            {
                try { history.Add(ReportData.Parse(File.ReadAllText(path))); }
                catch (Exception e) { status = "Skipped an unreadable saved report: " + e.Message; }
            }
            history.Sort((a, b) => string.CompareOrdinal(b.startedUtc, a.startedUtc));
            labels = history.Select(r => r.startedUtc.Replace("T", " ").Split('.')[0] + " UTC | " + r.target + " | " + r.result).ToArray();
            selected = Math.Max(0, history.FindIndex(r => r.id == id));
            report = history.Count > 0 ? history[selected] : null;
            Repaint();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Load latest build", EditorStyles.toolbarButton, GUILayout.Width(115)))
                {
                    var latest = ReportStore.CaptureLatest(true);
                    if (latest != null) { report = latest; Reload(); ResetView(); }
                }
                if (GUILayout.Button("Import JSON", EditorStyles.toolbarButton, GUILayout.Width(90))) Import();
                using (new EditorGUI.DisabledScope(report == null))
                    if (GUILayout.Button("Export JSON", EditorStyles.toolbarButton, GUILayout.Width(90))) Export();
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("History folder", EditorStyles.toolbarButton, GUILayout.Width(90)))
                {
                    Directory.CreateDirectory(ReportStore.Folder);
                    EditorUtility.RevealInFinder(ReportStore.Folder);
                }
            }
            if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.Info);
            if (report == null)
            {
                GUILayout.Space(24);
                GUILayout.Label("Your build, explained.", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox("Build normally, then click Load latest build. Reports are also captured automatically when Unity makes a report available. You can import a JSON report from another project.", MessageType.Info);
                return;
            }
            int choice = EditorGUILayout.Popup("Saved reports", selected, labels);
            if (choice != selected) { selected = choice; report = history[choice]; ResetView(); }
            GUILayout.Space(6);
            GUILayout.Label(report.project + "  /  " + report.target, EditorStyles.boldLabel);
            GUILayout.Label(report.result + "    •    " + Bytes(report.totalBytes) + "    •    " + Duration(report.seconds) +
                "    •    " + report.warnings + " warnings / " + report.errors + " errors");
            GUILayout.Space(8);
            int newTab = GUILayout.Toolbar(tab, Tabs);
            if (newTab != tab) { tab = newTab; ResetView(); }
            if (tab != 0)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    search = EditorGUILayout.TextField("Search", search);
                    if (tab == 1 || tab == 2)
                        sort = EditorGUILayout.Popup(sort, new[] { "Largest first", "Smallest first", "Path A–Z" }, GUILayout.Width(125));
                    if (EditorGUI.EndChangeCheck()) { page = 0; scroll = Vector2.zero; }
                }
            }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            switch (tab)
            {
                case 0: Overview(); break;
                case 1: Sizes(report.assets, true); break;
                case 2: Sizes(report.files, false); break;
                case 3: Steps(); break;
                case 4: Messages(); break;
            }
            EditorGUILayout.EndScrollView();
        }

        private void ResetView() { page = 0; search = ""; scroll = Vector2.zero; }

        private void Overview()
        {
            GUILayout.Space(10);
            Field("Build started (UTC)", report.startedUtc);
            Field("Unity", report.unityVersion);
            Field("Build options", report.options);
            Field("Output", report.outputPath);
            using (new EditorGUI.DisabledScope(!File.Exists(report.outputPath) && !Directory.Exists(report.outputPath)))
                if (GUILayout.Button("Reveal build output", GUILayout.Width(160))) EditorUtility.RevealInFinder(report.outputPath);
            GUILayout.Space(12);
            EditorGUILayout.HelpBox("Asset sizes are serialized packed bytes, summed across packed files. They are not download sizes and may include repeated assets. Output size is Unity's reported total; store compression and exported projects can differ. Nested step durations overlap.", MessageType.Info);
            if (report.assets.Count == 0)
                EditorGUILayout.HelpBox("This build contains no packed-asset details. Availability depends on the build pipeline. Custom build scripts can enable BuildOptions.DetailedBuildReport for additional reporting.", MessageType.Info);
            GUILayout.Space(8);
            GUILayout.Label("Largest packed assets", EditorStyles.boldLabel);
            foreach (var entry in report.assets.OrderByDescending(a => a.bytes).Take(8)) SizeRow(entry, true);
            GUILayout.Space(10);
            GUILayout.Label("History keeps the 30 most recently saved reports in this project's Library folder. Export JSON to preserve a report outside Library.", EditorStyles.wordWrappedMiniLabel);
        }

        private static void Field(string name, string value)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(name, GUILayout.Width(135));
                EditorGUILayout.SelectableLabel(value ?? "", GUILayout.Height(EditorGUIUtility.singleLineHeight));
            }
        }

        private bool Match(string value) => !string.IsNullOrEmpty(value) && value.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;

        private void Sizes(List<SizeEntry> source, bool assets)
        {
            var filtered = source.Where(r => string.IsNullOrEmpty(search) || Match(r.path) || Match(r.kind));
            var rows = (sort == 2 ? filtered.OrderBy(r => r.path, StringComparer.OrdinalIgnoreCase) :
                sort == 1 ? filtered.OrderBy(r => r.bytes) : filtered.OrderByDescending(r => r.bytes)).ToList();
            Pager(rows.Count);
            foreach (var row in rows.Skip(page * PageSize).Take(PageSize)) SizeRow(row, assets);
        }

        private static void SizeRow(SizeEntry entry, bool asset)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(Bytes(entry.bytes), GUILayout.Width(85));
                GUILayout.Label(new GUIContent(entry.kind ?? "", entry.kind), GUILayout.Width(90));
                EditorGUILayout.SelectableLabel(entry.path ?? "", GUILayout.Height(EditorGUIUtility.singleLineHeight));
                if (asset && GUILayout.Button("Ping", GUILayout.Width(42)))
                {
                    var obj = AssetDatabase.LoadMainAssetAtPath(entry.path);
                    if (obj != null) EditorGUIUtility.PingObject(obj);
                }
            }
        }

        private void Steps()
        {
            var rows = report.steps.Where(s => string.IsNullOrEmpty(search) || Match(s.name)).ToList();
            Pager(rows.Count);
            foreach (var step in rows.Skip(page * PageSize).Take(PageSize))
                Field(Duration(step.seconds), new string(' ', Math.Min(32, Math.Max(0, step.depth)) * 2) + step.name);
        }

        private void Messages()
        {
            var rows = report.messages.Where(m => string.IsNullOrEmpty(search) || Match(m.type) || Match(m.text) || Match(m.step)).ToList();
            Pager(rows.Count);
            foreach (var message in rows.Skip(page * PageSize).Take(PageSize))
            {
                GUILayout.Label(message.type + "  /  " + message.step, EditorStyles.boldLabel);
                EditorGUILayout.SelectableLabel(message.text ?? "", EditorStyles.wordWrappedLabel,
                    GUILayout.Height(Math.Max(36, EditorStyles.wordWrappedLabel.CalcHeight(new GUIContent(message.text ?? ""), Math.Max(100, position.width - 45)))));
                GUILayout.Space(5);
            }
        }

        private void Pager(int count)
        {
            int pages = Math.Max(1, (count + PageSize - 1) / PageSize);
            page = Mathf.Clamp(page, 0, pages - 1);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(count + " entries", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(page == 0))
                    if (GUILayout.Button("Previous", GUILayout.Width(70))) { page--; scroll = Vector2.zero; }
                GUILayout.Label((page + 1) + " / " + pages, GUILayout.Width(60));
                using (new EditorGUI.DisabledScope(page >= pages - 1))
                    if (GUILayout.Button("Next", GUILayout.Width(50))) { page++; scroll = Vector2.zero; }
            }
            if (count == 0) EditorGUILayout.HelpBox("No entries to show.", MessageType.Info);
        }

        private void Import()
        {
            string path = EditorUtility.OpenFilePanel("Import build report", "", "json");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                var imported = ReportData.Parse(File.ReadAllText(path));
                ReportStore.Save(imported);
                report = imported;
                Reload(); ResetView(); status = "Report imported.";
            }
            catch (Exception e) { status = "Import failed: " + e.Message; }
        }

        private void Export()
        {
            string path = EditorUtility.SaveFilePanel("Export build report", "", "build-report.json", "json");
            if (string.IsNullOrEmpty(path)) return;
            try { File.WriteAllText(path, JsonUtility.ToJson(report, true)); status = "Exported to " + path; }
            catch (Exception e) { status = "Export failed: " + e.Message; }
        }

        internal static string Bytes(ulong bytes)
        {
            string[] units = { "B", "KiB", "MiB", "GiB", "TiB" };
            double value = bytes; int unit = 0;
            while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
            return value.ToString(unit == 0 ? "0" : "0.##") + " " + units[unit];
        }
        private static string Duration(double seconds) => seconds < 60 ? seconds.ToString("0.##") + " s" :
            Math.Floor(seconds / 60) + " m " + (seconds % 60).ToString("0.##") + " s";
    }
}
