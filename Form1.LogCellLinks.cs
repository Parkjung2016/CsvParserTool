using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace CSVParserTool
{
    public partial class Form1
    {
        private sealed class LogCellLink
        {
            public int Start;
            public int End;
            public XlsxCellLocation Cell;
        }

        private readonly List<LogCellLink> logCellLinks = new List<LogCellLink>();
        private bool openingLogCell;

        private void WriteLogEntry(LogEntry entry)
        {
            Color color = LogLevelLineColor(entry.Level);
            TextBox_Log.SelectionStart = TextBox_Log.TextLength;
            TextBox_Log.SelectionLength = 0;
            TextBox_Log.SelectionColor = color;
            string message = $"[{entry.Time:HH:mm:ss}] [{entry.Level}] {entry.Message}\n";
            if (entry.Cells == null || entry.Cells.Count == 0)
            {
                TextBox_Log.AppendText(message);
                return;
            }

            int offset = 0;
            int firstLink = logCellLinks.Count;
            foreach (var cell in entry.Cells)
            {
                string label = cell.ToString();
                int index = message.IndexOf(label, offset, StringComparison.Ordinal);
                if (index < 0)
                    continue;

                TextBox_Log.AppendText(message.Substring(offset, index - offset));
                int start = TextBox_Log.TextLength;
                TextBox_Log.AppendText(label);
                int end = TextBox_Log.TextLength;
                logCellLinks.Add(new LogCellLink { Start = start, End = end, Cell = cell });
                offset = index + label.Length;
            }
            TextBox_Log.AppendText(message.Substring(offset));

            // Underline only the clickable spans, preserving the severity color.
            Font font = TextBox_Log.Font;
            using (var underlined = new Font(font, font.Style | FontStyle.Underline))
            {
                for (int i = firstLink; i < logCellLinks.Count; i++)
                {
                    var link = logCellLinks[i];
                    TextBox_Log.Select(link.Start, link.End - link.Start);
                    TextBox_Log.SelectionFont = underlined;
                }
                TextBox_Log.Select(TextBox_Log.TextLength, 0);
                TextBox_Log.SelectionFont = font;
            }
        }

        private XlsxCellLocation FindLogCell(Point point)
        {
            if (logCellLinks.Count == 0)
                return null;

            int index = TextBox_Log.GetCharIndexFromPosition(point);
            int line = TextBox_Log.GetLineFromCharIndex(index);
            int lineStart = TextBox_Log.GetFirstCharIndexFromLine(line);
            if (lineStart < 0)
                return null;
            int lineEnd = TextBox_Log.GetFirstCharIndexFromLine(line + 1);
            if (lineEnd < 0)
                lineEnd = TextBox_Log.TextLength;

            // Search by the visible line, then test the whole link span rather than a glyph.
            int low = 0;
            int high = logCellLinks.Count;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (logCellLinks[middle].End <= lineStart)
                    low = middle + 1;
                else
                    high = middle;
            }

            XlsxCellLocation nearest = null;
            int bestDistance = int.MaxValue;
            int hitPadding = Math.Max(2, TextBox_Log.Font.Height / 6);
            for (int i = low; i < logCellLinks.Count && logCellLinks[i].Start < lineEnd; i++)
            {
                var link = logCellLinks[i];
                int startIndex = Math.Max(link.Start, lineStart);
                int endIndex = Math.Min(link.End, lineEnd);
                Point start = TextBox_Log.GetPositionFromCharIndex(startIndex);
                Point end = TextBox_Log.GetPositionFromCharIndex(endIndex);
                if (point.Y < start.Y - 1 || point.Y >= start.Y + TextBox_Log.Font.Height + 1)
                    continue;

                int right = end.X;
                if (end.Y != start.Y || right <= start.X)
                {
                    int lastIndex = endIndex - 1;
                    right = TextBox_Log.GetPositionFromCharIndex(lastIndex).X
                        + TextRenderer.MeasureText(TextBox_Log.Text[lastIndex].ToString(), TextBox_Log.Font,
                            Size.Empty, TextFormatFlags.NoPadding).Width;
                }

                int distance = Math.Max(start.X - point.X, point.X - right);
                if (distance <= hitPadding && distance < bestDistance)
                {
                    nearest = link.Cell;
                    bestDistance = distance;
                }
            }
            return nearest;
        }

        private async void OpenLogCellOnDoubleClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || openingLogCell)
                return;

            var cell = FindLogCell(e.Location);
            if (cell == null)
                return;

            openingLogCell = true;
            try
            {
                await ExcelCellNavigator.OpenAsync(cell);
            }
            catch (Exception ex)
            {
                if (!IsDisposed && !Disposing)
                    MessageBox.Show(this, $"{cell}\n\n{ex.Message}", "XLSX 셀 이동", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                openingLogCell = false;
            }
        }
    }

    internal sealed class LogRichTextBox : RichTextBox
    {
        private const int WmSetCursor = 0x0020;
        private const int HtClient = 1;

        public Func<Point, bool> IsCellLinkAt { get; set; }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == WmSetCursor && ((long)message.LParam & 0xFFFF) == HtClient
                && IsCellLinkAt?.Invoke(PointToClient(MousePosition)) == true)
            {
                System.Windows.Forms.Cursor.Current = Cursors.Hand;
                message.Result = new IntPtr(1);
                return;
            }

            base.WndProc(ref message);
        }
    }
}
