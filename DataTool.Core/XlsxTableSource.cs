using System;
using System.IO;
using ClosedXML.Excel;

namespace CSVParserTool
{
    internal sealed class XlsxTableSource
    {
        public XlsxTableSource(string path, string sheetName, string[] lines, int[] rows, int[] columns = null, int firstColumn = 1)
        {
            FileName = Path.GetFileName(path);
            SheetName = sheetName;
            Lines = lines;
            Rows = rows;
            Columns = columns;
            FirstColumn = firstColumn;
        }

        private string FileName { get; }
        private string SheetName { get; }
        public string[] Lines { get; }
        private int[] Rows { get; }
        private int[] Columns { get; }
        private int FirstColumn { get; }

        public string FormatCell(int lineIndex, int columnIndex)
        {
            int column = Columns == null ? FirstColumn + columnIndex : Columns[columnIndex];
            string address = XLHelper.GetColumnLetterFromNumber(column) + Rows[lineIndex];
            string location = string.IsNullOrEmpty(SheetName) ? address : $"{SheetName}!{address}";
            return $"{FileName} · {location}";
        }
    }

    internal sealed class XlsxCellValidationException : InvalidOperationException
    {
        public XlsxCellValidationException(string message) : base(message) { }
    }
}
