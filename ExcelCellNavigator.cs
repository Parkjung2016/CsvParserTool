using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;
using System.Threading.Tasks;

namespace CSVParserTool
{
    internal static class ExcelCellNavigator
    {
        public static Task OpenAsync(XlsxCellLocation cell)
        {
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                try
                {
                    Open(cell);
                    completion.SetResult(true);
                }
                catch (Exception ex)
                {
                    completion.SetException(ex);
                }
            }) { IsBackground = true, Name = "Excel cell navigation" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return completion.Task;
        }

        private static void Open(XlsxCellLocation cell)
        {
            string path = cell.WorkbookPath;
            if (!File.Exists(path))
                throw new FileNotFoundException($"원본 XLSX 파일을 찾을 수 없습니다.\n{path}", path);

            Type excelType = Type.GetTypeFromProgID("Excel.Application");
            if (excelType == null)
                throw new InvalidOperationException("셀로 바로 이동하려면 Windows용 Microsoft Excel이 필요합니다.");

            dynamic workbook = null;
            dynamic excel = null;
            dynamic books = null;
            dynamic sheets = null;
            dynamic sheet = null;
            dynamic range = null;
            bool startedExcel = false;
            try
            {
                workbook = FindRunningWorkbook(path);
                if (workbook != null)
                {
                    excel = workbook.Application;
                }
                else
                {
                    try { excel = Marshal.GetActiveObject("Excel.Application"); }
                    catch (COMException ex) when (ex.ErrorCode == unchecked((int)0x800401E3))
                    {
                        excel = Activator.CreateInstance(excelType);
                        startedExcel = true;
                    }
                    books = excel.Workbooks;
                    workbook = FindOpenWorkbook(books, path);
                    if (workbook == null)
                        workbook = books.Open(path, UpdateLinks: 0);
                }

                excel.Visible = true;
                sheets = workbook.Worksheets;
                sheet = string.IsNullOrEmpty(cell.SheetName) ? sheets[1] : sheets[cell.SheetName];
                range = sheet.Range[cell.Address];
                excel.Goto(range, true);
                SetForegroundWindow(new IntPtr((int)excel.Hwnd));
            }
            catch
            {
                if (startedExcel && workbook == null && excel != null)
                {
                    try { excel.Quit(); }
                    catch (COMException) { }
                }
                throw;
            }
            finally
            {
                Release(range);
                Release(sheet);
                Release(sheets);
                Release(workbook);
                Release(books);
                Release(excel);
            }
        }

        private static object FindOpenWorkbook(dynamic books, string path)
        {
            for (int i = 1; i <= (int)books.Count; i++)
            {
                dynamic candidate = books[i];
                bool match = false;
                try
                {
                    match = string.Equals((string)candidate.FullName, path, StringComparison.OrdinalIgnoreCase);
                    if (match)
                        return candidate;
                }
                finally
                {
                    if (!match)
                        Release(candidate);
                }
            }
            return null;
        }

        private static object FindRunningWorkbook(string path)
        {
            if (GetRunningObjectTable(0, out IRunningObjectTable table) < 0)
                return null;

            IMoniker moniker = null;
            try
            {
                if (CreateFileMoniker(path, out moniker) < 0)
                    return null;
                return table.GetObject(moniker, out object workbook) == 0 ? workbook : null;
            }
            finally
            {
                Release(moniker);
                Release(table);
            }
        }

        private static void Release(object value)
        {
            if (value != null && Marshal.IsComObject(value))
                Marshal.ReleaseComObject(value);
        }

        [DllImport("ole32.dll")]
        private static extern int GetRunningObjectTable(int reserved, out IRunningObjectTable table);

        [DllImport("ole32.dll", CharSet = CharSet.Unicode)]
        private static extern int CreateFileMoniker(string path, out IMoniker moniker);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr handle);
    }
}
