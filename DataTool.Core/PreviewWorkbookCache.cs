using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;

namespace CSVParserTool
{
    /// <summary>Caches immutable worksheet lines; parsed table objects remain request-local because reference resolution mutates them.</summary>
    internal static class PreviewWorkbookCache
    {
        private const int MaxEntries = 96;
        private static readonly ConcurrentDictionary<string, Lazy<XlsxTableSource>> SourcesByFileVersion =
            new ConcurrentDictionary<string, Lazy<XlsxTableSource>>(StringComparer.OrdinalIgnoreCase);

        public static XlsxTableSource GetSource(string xlsxPath, int maxRows)
        {
            string key = BuildKey(xlsxPath, maxRows);
            TrimIfNeeded();
            Lazy<XlsxTableSource> lazy = SourcesByFileVersion.GetOrAdd(key, _ =>
                new Lazy<XlsxTableSource>(
                    () => XlsxPreviewReader.ReadTableSource(xlsxPath, maxRows),
                    LazyThreadSafetyMode.ExecutionAndPublication));
            try
            {
                return lazy.Value;
            }
            catch
            {
                SourcesByFileVersion.TryRemove(key, out _);
                throw;
            }
        }

        private static string BuildKey(string xlsxPath, int maxRows)
        {
            var info = new FileInfo(xlsxPath);
            return string.Concat(
                info.FullName, "|", info.LastWriteTimeUtc.Ticks.ToString(), "|",
                info.Length.ToString(), "|", maxRows.ToString());
        }

        private static void TrimIfNeeded()
        {
            if (SourcesByFileVersion.Count >= MaxEntries)
                SourcesByFileVersion.Clear();
        }
    }
}
