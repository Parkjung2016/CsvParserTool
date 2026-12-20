using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using ClosedXML.Excel;

namespace CSVParserTool
{
    internal sealed class XlsxTableSource
    {
        public XlsxTableSource(string path, string sheetName, string[] lines, int[] rows, int[] columns = null, int firstColumn = 1)
        {
            WorkbookPath = Path.GetFullPath(path);
            SheetName = sheetName;
            Lines = lines;
            Rows = rows;
            Columns = columns;
            FirstColumn = firstColumn;
        }

        private string WorkbookPath { get; }
        private string SheetName { get; }
        public string[] Lines { get; }
        private int[] Rows { get; }
        private int[] Columns { get; }
        private int FirstColumn { get; }

        public XlsxCellLocation GetCell(int lineIndex, int columnIndex)
        {
            int column = Columns == null ? FirstColumn + columnIndex : Columns[columnIndex];
            string address = XLHelper.GetColumnLetterFromNumber(column) + Rows[lineIndex];
            return new XlsxCellLocation(WorkbookPath, SheetName, address);
        }
    }

    public sealed class XlsxCellLocation
    {
        internal XlsxCellLocation(string workbookPath, string sheetName, string address)
        {
            WorkbookPath = workbookPath;
            SheetName = sheetName;
            Address = address;
        }

        public string WorkbookPath { get; }
        public string SheetName { get; }
        public string Address { get; }

        public override string ToString() =>
            $"{Path.GetFileName(WorkbookPath)} · {(string.IsNullOrEmpty(SheetName) ? Address : $"{SheetName}!{Address}")}";
    }

    public sealed class XlsxCellValidationException : InvalidOperationException
    {
        internal XlsxCellValidationException(string message, params XlsxCellLocation[] cells) : base(message)
        {
            Cells = Array.AsReadOnly(cells.Where(cell => cell != null).ToArray());
        }

        public IReadOnlyList<XlsxCellLocation> Cells { get; }

        internal static InvalidOperationException Create(string message, params XlsxCellLocation[] cells) =>
            cells.Any(cell => cell != null)
                ? new XlsxCellValidationException(message, cells)
                : new InvalidOperationException(message);
    }
}
