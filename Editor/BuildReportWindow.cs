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
        private string search = "", status = "", typeFilter = "";
        private Vector2 scroll;
        private const int PageSize = 100;
        private static readonly string[] Tabs = { "Overview", "Assets", "Output files", "Build steps", "Messages" };

        [MenuItem("Build Report/Open", false, 0)]
        public static void Open()
        {
            var window = GetWindow<BuildReportWindow>("Build Report");
            window.minSize = new Vector2(660, 400);
            window.Show();
        }

        private void OnEnable()
        {
            ReportStore.Changed += Reload;
            ReportStore.LatestCaptured += ShowLatest;
            Reload();
            ReportStore.CaptureLatest(false);
        }

        private void OnDisable()
        {
            ReportStore.Changed -= Reload;
            ReportStore.LatestCaptured -= ShowLatest;
        }

        private void ShowLatest(ReportData latest)
        {
            bool changed = report == null || report.id != latest.id;
            report = latest;
            Reload();
            if (changed) ResetView();
            status = "";
            Repaint();
        }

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
                if (GUILayout.Button(new GUIContent("Refresh", "Load the latest Unity build report"), EditorStyles.toolbarButton, GUILayout.Width(70)))
                {
                    var latest = ReportStore.CaptureLatest(true);
                    if (latest != null) ResetView();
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
                EditorGUILayout.HelpBox("Build normally, then click Refresh. Reports are also captured automatically when Unity makes a report available. You can import a JSON report from another project.", MessageType.Info);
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
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                search = EditorGUILayout.TextField("Search", search);
                if (tab <= 2)
                {
                    var source = tab == 2 ? report.files : report.assets;
                    var types = new[] { "All types" }.Concat(source.Select(r => r.kind ?? "")
                        .Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)).ToArray();
                    int typeIndex = string.IsNullOrEmpty(typeFilter) ? 0 : Array.FindIndex(types, t => t == typeFilter);
                    typeIndex = EditorGUILayout.Popup(Math.Max(0, typeIndex), types, GUILayout.Width(110));
                    typeFilter = typeIndex == 0 ? "" : types[typeIndex];
                    sort = EditorGUILayout.Popup(sort, new[] {
                        "Size descending", "Size ascending", "Name A–Z", "Name Z–A",
                        "Type A–Z", "Type Z–A", "Path A–Z", "Path Z–A"
                    }, GUILayout.Width(140));
                }
                if (EditorGUI.EndChangeCheck()) { page = 0; scroll = Vector2.zero; }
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

        private void ResetView() { page = 0; search = ""; typeFilter = ""; scroll = Vector2.zero; }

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
            GUILayout.Label("Packed assets", EditorStyles.boldLabel);
            Sizes(report.assets, true);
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

        internal static List<SizeEntry> FilterAndSort(List<SizeEntry> source, string query, string kind, int order)
        {
            var filtered = source.Where(r =>
                (string.IsNullOrEmpty(kind) || string.Equals(r.kind, kind, StringComparison.OrdinalIgnoreCase)) &&
                (string.IsNullOrEmpty(query) || (r.path ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (r.kind ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));
            var comparer = StringComparer.OrdinalIgnoreCase;
            IOrderedEnumerable<SizeEntry> sorted;
            switch (order)
            {
                case 1: sorted = filtered.OrderBy(r => r.bytes); break;
                case 2: sorted = filtered.OrderBy(r => Path.GetFileName(r.path ?? ""), comparer); break;
                case 3: sorted = filtered.OrderByDescending(r => Path.GetFileName(r.path ?? ""), comparer); break;
                case 4: sorted = filtered.OrderBy(r => r.kind, comparer); break;
                case 5: sorted = filtered.OrderByDescending(r => r.kind, comparer); break;
                case 6: sorted = filtered.OrderBy(r => r.path, comparer); break;
                case 7: sorted = filtered.OrderByDescending(r => r.path, comparer); break;
                default: sorted = filtered.OrderByDescending(r => r.bytes); break;
            }
            return sorted.ThenBy(r => r.path, comparer).ToList();
        }

        private void Sizes(List<SizeEntry> source, bool assets)
        {
            var rows = FilterAndSort(source, search, typeFilter, sort);
            GUILayout.Label(rows.Count + " / " + source.Count + " entries", EditorStyles.miniLabel);
            if (rows.Count == 0)
            {
                EditorGUILayout.HelpBox("No entries to show.", MessageType.Info);
                return;
            }
            // Reserve the entire list, drawing only visible rows to keep large reports responsive.
            const float rowHeight = 22;
            Rect list = GUILayoutUtility.GetRect(0, rows.Count * rowHeight, GUILayout.ExpandWidth(true));
            int first = Mathf.Clamp(Mathf.FloorToInt((scroll.y - list.y) / rowHeight) - 1, 0, rows.Count);
            int last = Mathf.Min(rows.Count, first + Mathf.CeilToInt(position.height / rowHeight) + 3);
            for (int i = first; i < last; i++)
            {
                var entry = rows[i];
                float y = list.y + i * rowHeight;
                GUI.Label(new Rect(list.x, y, 85, rowHeight), Bytes(entry.bytes));
                float x = list.x + 85;
                if (!assets)
                {
                    GUI.Label(new Rect(x, y, 90, rowHeight), new GUIContent(entry.kind ?? "", entry.kind));
                    x += 90;
                }
                EditorGUI.SelectableLabel(new Rect(x, y, Math.Max(1, list.xMax - x - (assets ? 48 : 0)), rowHeight), entry.path ?? "");
                if (assets && GUI.Button(new Rect(list.xMax - 44, y, 42, 20), "Ping"))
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
