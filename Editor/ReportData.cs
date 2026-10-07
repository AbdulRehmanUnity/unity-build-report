using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Gamistan.BuildReports
{
    [Serializable]
    internal sealed class ReportData
    {
        public string format = "gamistan-build-report";
        public int version = 1;
        public string id, project, unityVersion, target, result, outputPath, startedUtc, options;
        public ulong totalBytes;
        public double seconds;
        public int warnings, errors;
        public List<SizeEntry> assets = new List<SizeEntry>();
        public List<SizeEntry> files = new List<SizeEntry>();
        public List<StepEntry> steps = new List<StepEntry>();
        public List<MessageEntry> messages = new List<MessageEntry>();

        public static ReportData Capture(BuildReport report)
        {
            var s = report.summary;
            var data = new ReportData {
                id = s.guid.ToString() + "-" + s.buildStartedAt.ToUniversalTime().Ticks,
                project = Application.productName, unityVersion = Application.unityVersion,
                target = s.platform.ToString(), result = s.result.ToString(), outputPath = s.outputPath,
                startedUtc = s.buildStartedAt.ToUniversalTime().ToString("O"), options = s.options.ToString(),
                totalBytes = s.totalSize, seconds = s.totalTime.TotalSeconds,
                warnings = s.totalWarnings, errors = s.totalErrors
            };
            var assets = new Dictionary<string, SizeEntry>(StringComparer.Ordinal);
            foreach (var packed in report.packedAssets)
            foreach (var item in packed.contents)
            {
                string path = string.IsNullOrEmpty(item.sourceAssetPath) ? "(Built-in / generated)" : item.sourceAssetPath;
                if (!assets.TryGetValue(path, out var entry))
                    assets.Add(path, entry = new SizeEntry { path = path, kind = Path.GetExtension(path) });
                entry.bytes += item.packedSize;
            }
            data.assets = assets.Values.OrderByDescending(a => a.bytes).ToList();
            foreach (var file in report.GetFiles())
                data.files.Add(new SizeEntry { path = file.path, kind = file.role, bytes = file.size });
            data.files = data.files.OrderByDescending(f => f.bytes).ToList();
            foreach (var step in report.steps)
            {
                data.steps.Add(new StepEntry { name = step.name, depth = step.depth, seconds = step.duration.TotalSeconds });
                foreach (var message in step.messages)
                    data.messages.Add(new MessageEntry { step = step.name, type = message.type.ToString(), text = message.content });
            }
            return data;
        }

        public static ReportData Parse(string json)
        {
            // Check a separate header: field initializers must not make arbitrary JSON look valid.
            var header = JsonUtility.FromJson<ReportHeader>(json);
            if (header == null || header.format != "gamistan-build-report" || header.version != 1)
                throw new InvalidDataException("This is not a supported Portable Build Report JSON file.");
            var data = JsonUtility.FromJson<ReportData>(json);
            if (string.IsNullOrEmpty(data.id) || string.IsNullOrEmpty(data.startedUtc) ||
                data.assets == null || data.files == null || data.steps == null || data.messages == null ||
                data.assets.Any(x => x == null) || data.files.Any(x => x == null) ||
                data.steps.Any(x => x == null) || data.messages.Any(x => x == null))
                throw new InvalidDataException("The report is incomplete.");
            return data;
        }
    }

    [Serializable] internal sealed class ReportHeader { public string format; public int version; }
    [Serializable] internal sealed class SizeEntry { public string path, kind; public ulong bytes; }
    [Serializable] internal sealed class StepEntry { public string name; public int depth; public double seconds; }
    [Serializable] internal sealed class MessageEntry { public string step, type, text; }
}
