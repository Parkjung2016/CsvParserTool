using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace CSVParserTool
{
    public sealed class CsvColumnReference
    {
        public string TableName { get; }
        public string ColumnName { get; }
        public bool IsArray { get; }
        public bool IsValidationOnly { get; }

        public CsvColumnReference(string tableName, string columnName, bool isArray = false, bool isValidationOnly = false)
        {
            TableName = tableName;
            ColumnName = columnName;
            IsArray = isArray;
            IsValidationOnly = isValidationOnly;
        }
    }

    /// <summary>CSV 한 테이블 파싱 결과 — 코드 생성·CSV·MessagePack 공통.</summary>
    public sealed class CsvTableParseResult
    {
        public string ClassName { get; }
        public string[] Headers { get; }
        public string[] ColumnTypes { get; }
        public CsvColumnReference[] ColumnReferences { get; }
        private readonly List<string> enumDeclarationOrder;
        public IReadOnlyList<string> EnumDeclarationOrder => enumDeclarationOrder;
        private readonly Dictionary<string, IReadOnlyList<string>> enumMembers;
        public IReadOnlyDictionary<string, IReadOnlyList<string>> EnumMembers => enumMembers;
        public IReadOnlyList<string[]> DataRows { get; }
        internal XlsxTableSource WorkbookSource { get; set; }
        internal int[] SourceColumns { get; set; }
        internal int[] DataLineIndexes { get; set; }
        internal int TypeLineIndex { get; set; }
        internal int HeaderLineIndex { get; set; }

        internal XlsxCellLocation GetDataCell(int row, int column) =>
            WorkbookSource?.GetCell(DataLineIndexes[row], SourceColumns[column]);

        internal XlsxCellLocation GetTypeCell(int column) =>
            WorkbookSource?.GetCell(TypeLineIndex, SourceColumns[column]);

        internal XlsxCellLocation GetHeaderCell(int column) =>
            WorkbookSource?.GetCell(HeaderLineIndex, SourceColumns[column]);

        public CsvTableParseResult(
            string className,
            string[] headers,
            string[] columnTypes,
            IReadOnlyList<string> enumDeclarationOrder,
            IReadOnlyDictionary<string, IReadOnlyList<string>> enumMembers,
            IReadOnlyList<string[]> dataRows)
            : this(className, headers, columnTypes, null, enumDeclarationOrder, enumMembers, dataRows)
        {
        }

        public CsvTableParseResult(
            string className,
            string[] headers,
            string[] columnTypes,
            CsvColumnReference[] columnReferences,
            IReadOnlyList<string> enumDeclarationOrder,
            IReadOnlyDictionary<string, IReadOnlyList<string>> enumMembers,
            IReadOnlyList<string[]> dataRows)
        {
            ClassName = className;
            Headers = headers;
            ColumnTypes = columnTypes;
            ColumnReferences = columnReferences ?? new CsvColumnReference[headers?.Length ?? 0];
            this.enumDeclarationOrder = enumDeclarationOrder == null
                ? new List<string>()
                : new List<string>(enumDeclarationOrder);
            this.enumMembers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            if (enumMembers != null)
            {
                foreach (var pair in enumMembers)
                    this.enumMembers[pair.Key] = pair.Value;
            }
            DataRows = dataRows;
        }

        internal void RegisterReferencedEnum(string enumName, IReadOnlyList<string> members)
        {
            if (!string.IsNullOrEmpty(enumName) && members != null && !enumMembers.ContainsKey(enumName))
                enumMembers[enumName] = members;
        }

        internal void UseCatalogEnum(string enumName, IReadOnlyList<string> members)
        {
            if (string.IsNullOrWhiteSpace(enumName) || members == null)
                return;

            enumMembers[enumName] = members;
            for (int i = enumDeclarationOrder.Count - 1; i >= 0; i--)
            {
                if (string.Equals(enumDeclarationOrder[i], enumName, StringComparison.Ordinal))
                    enumDeclarationOrder.RemoveAt(i);
            }
        }
    }

    public static class CsvTableParser
    {
        /// <summary>
        /// 헤더가 <c>#</c> 로 시작하면 그 열 전체를 메모 열로 본다 (<c>#</c>, <c>#설명</c> 등 모두 동일).
        /// 아래 셀에 <c>#</c> 없이 <c>플레이어</c>만 있어도 CSV·bytes 내보내기에서 제외한다. 엑셀 원본은 유지.
        /// </summary>
        public static bool IsNoteColumnHeader(string header)
        {
            if (string.IsNullOrEmpty(header))
                return false;

            string s = header.TrimStart();
            return s.Length > 0 && s[0] == '#';
        }

        public static int FindIdColumnIndex(IReadOnlyList<string> headers)
        {
            if (headers == null)
                return -1;

            for (int i = 0; i < headers.Count; i++)
            {
                if (string.Equals(headers[i]?.Trim(), "Id", StringComparison.OrdinalIgnoreCase))
                    return i;
            }

            return -1;
        }

        /// <summary>보내기용: <c>#</c> 헤더 열은 false.</summary>
        public static bool[] BuildExportColumnKeepMask(IReadOnlyList<string> headerCells)
        {
            if (headerCells == null || headerCells.Count == 0)
                return Array.Empty<bool>();

            var mask = new bool[headerCells.Count];
            for (int i = 0; i < headerCells.Count; i++)
                mask[i] = !IsNoteColumnHeader(headerCells[i]);

            return mask;
        }

        /// <summary>보내기용: <c>#</c> 헤더 열만 제거(셀 값은 그대로).</summary>
        public static string[] FilterExportColumns(IReadOnlyList<string> cells, bool[] exportColumnKeepMask)
        {
            if (exportColumnKeepMask == null || exportColumnKeepMask.Length == 0)
                return Array.Empty<string>();

            var result = new List<string>();
            int cellCount = cells?.Count ?? 0;

            for (int i = 0; i < exportColumnKeepMask.Length; i++)
            {
                if (!exportColumnKeepMask[i])
                    continue;

                result.Add(i < cellCount ? cells[i] ?? string.Empty : string.Empty);
            }

            return result.ToArray();
        }

        public static CsvTableParseResult Parse(string csvPath, string classNameOverride = null, CsvParseOptions options = null)
        {
            if (string.IsNullOrWhiteSpace(csvPath) || !File.Exists(csvPath))
                throw new FileNotFoundException("CSV not found.", csvPath);

            string rawName = string.IsNullOrWhiteSpace(classNameOverride)
                ? Path.GetFileNameWithoutExtension(csvPath)
                : classNameOverride;

            string className = CsvClassGenerator.DataRecordClassNameFromFileBaseName(rawName);
            return ParseLines(ReadAllLinesSafe(csvPath), className, options);
        }

        public static CsvTableParseResult ParseLines(string[] lines, string className, CsvParseOptions options = null) =>
            ParseLines(lines, className, options, null);

        internal static CsvTableParseResult ParseLines(
            string[] lines, string className, CsvParseOptions options, XlsxTableSource source)
        {
            if (lines == null || lines.Length == 0)
                throw new InvalidOperationException("CSV is empty.");

            var tableLineIndexes = CollectTableLineIndexes(lines);
            if (tableLineIndexes.Count < 1)
                throw new InvalidOperationException("CSV must have a header row.");

            string[] rawHeader = SplitCsvLine(lines[tableLineIndexes[0]]);
            bool[] noteKeepMask = BuildExportColumnKeepMask(rawHeader);
            int[] sourceColumns = source == null ? null : Enumerable.Range(0, noteKeepMask.Length)
                .Where(i => noteKeepMask[i]).ToArray();
            string[] headers = FilterExportColumns(rawHeader, noteKeepMask);
            for (int i = 0; i < headers.Length; i++)
                headers[i] = headers[i]?.Trim() ?? string.Empty;

            if (tableLineIndexes.Count < 2)
            {
                throw new InvalidOperationException(
                    "헤더 아래 2행에 버전 행이 필요합니다. (예: 1.0.0)");
            }

            if (tableLineIndexes.Count < 3)
            {
                throw new InvalidOperationException(
                    "버전 행(2행) 다음 3행에 타입 행이 필요합니다.");
            }

            string[] rowAfterHeader = FilterExportColumns(SplitCsvLine(lines[tableLineIndexes[1]]), noteKeepMask);
            if (!CsvColumnTypes.LooksLikeVersionRow(rowAfterHeader, headers))
            {
                if (CsvColumnTypes.LooksLikeTypeRow(rowAfterHeader, headers))
                {
                    throw new InvalidOperationException(
                        "2행에 버전 행이 필요합니다. 타입은 3행에 지정하세요. (2행 예: 1.0.0 · 3행 예: int, float)");
                }

                throw new InvalidOperationException(
                    "2행이 버전 행이 아닙니다. 각 Export 컬럼에 1.0.0 형식 버전을 지정하세요.");
            }

            string[] versionCells = rowAfterHeader;
            string[] typeProbe = FilterExportColumns(SplitCsvLine(lines[tableLineIndexes[2]]), noteKeepMask);
            EnsureCompleteTypeRow(typeProbe, headers, source, tableLineIndexes[2], sourceColumns);
            if (source == null && !CsvColumnTypes.LooksLikeTypeRow(typeProbe, headers))
            {
                throw new InvalidOperationException(
                    "3행이 타입 행이 아닙니다. 각 열에 int, string, enum:타입명, int[], ref 테이블.컬럼, keyref 테이블.컬럼 등을 지정하세요.");
            }

            const int typeLineTableIndex = 2;
            const int firstDataTableIndex = 3;

            string[] explicitTypeCells = FilterExportColumns(
                SplitCsvLine(lines[tableLineIndexes[typeLineTableIndex]]),
                noteKeepMask);

            var columnTypes = new string[headers.Length];
            var columnReferences = new CsvColumnReference[headers.Length];
            for (int i = 0; i < headers.Length; i++)
            {
                string header = headers[i];
                string typeCell = i < explicitTypeCells.Length ? explicitTypeCells[i] : string.Empty;
                try
                {
                    if (TryParseReferenceType(typeCell, out CsvColumnReference reference))
                    {
                        columnReferences[i] = reference;
                        columnTypes[i] = "string";
                    }
                    else
                    {
                        columnTypes[i] = ResolveExplicitColumnType(typeCell, header);
                    }
                }
                catch (InvalidOperationException ex) when (source != null)
                {
                    var cell = source.GetCell(tableLineIndexes[typeLineTableIndex], sourceColumns[i]);
                    throw new XlsxCellValidationException($"{cell}: {ex.Message}", cell);
                }
            }

            bool[] versionKeepMask = BuildVersionColumnKeepMask(headers, versionCells, options?.ExportVersion);
            if (sourceColumns != null)
                sourceColumns = sourceColumns.Where((_, i) => versionKeepMask[i]).ToArray();
            headers = FilterColumnsByMask(headers, versionKeepMask);
            columnTypes = FilterColumnsByMask(columnTypes, versionKeepMask);
            columnReferences = FilterColumnsByMask(columnReferences, versionKeepMask);

            if (headers.Length == 0)
                throw new InvalidOperationException("Export 버전에 포함되는 컬럼이 없습니다. Id 열과 버전을 확인하세요.");

            if (FindIdColumnIndex(headers) < 0)
                throw new InvalidOperationException("Export 결과에 Id 컬럼이 필요합니다.");

            for (int column = 0; column < headers.Length; column++)
            {
                if (!ContainsHangul(headers[column]))
                    continue;

                var cell = source?.GetCell(tableLineIndexes[0], sourceColumns[column]);
                string location = cell?.ToString() ?? className;
                throw XlsxCellValidationException.Create(
                    $"{location}: 변수명 '{headers[column]}'에 한글을 사용할 수 없습니다. 영문 변수명으로 바꿔주세요.", cell);
            }

            var dataRows = new List<string[]>();
            var dataLineIndexes = source == null ? null : new List<int>();
            for (int t = firstDataTableIndex; t < tableLineIndexes.Count; t++)
            {
                string[] row = FilterExportColumns(SplitCsvLine(lines[tableLineIndexes[t]]), noteKeepMask);
                string[] filteredRow = FilterColumnsByMask(row, versionKeepMask);
                if (filteredRow.All(string.IsNullOrWhiteSpace))
                    continue;

                dataRows.Add(filteredRow);
                dataLineIndexes?.Add(tableLineIndexes[t]);
            }

            var table = new CsvTableParseResult(
                className,
                headers,
                columnTypes,
                columnReferences,
                Array.Empty<string>(),
                new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal),
                dataRows)
            {
                WorkbookSource = source,
                SourceColumns = sourceColumns,
                HeaderLineIndex = tableLineIndexes[0],
                TypeLineIndex = tableLineIndexes[typeLineTableIndex],
                DataLineIndexes = dataLineIndexes?.ToArray()
            };
            ValidateUniqueIds(table);
            ValidatePrimitiveCells(table);
            return table;
        }

        private static bool ContainsHangul(string value) =>
            value.Any(c => (c >= '\u1100' && c <= '\u11FF')
                || (c >= '\u3130' && c <= '\u318F')
                || (c >= '\uA960' && c <= '\uA97F')
                || (c >= '\uAC00' && c <= '\uD7FF')
                || (c >= '\uFFA0' && c <= '\uFFDC'));

        private static void ValidatePrimitiveCells(CsvTableParseResult table)
        {
            for (int column = 0; column < table.Headers.Length; column++)
            {
                if (table.ColumnReferences[column] != null)
                    continue;

                string type = table.ColumnTypes[column];
                bool array = CsvColumnTypes.TryGetArrayElementType(type, out string elementType);
                string scalarType = array ? elementType : type;
                if (scalarType == "string" || !CsvColumnTypes.IsPrimitiveType(scalarType))
                    continue;

                for (int row = 0; row < table.DataRows.Count; row++)
                {
                    string[] cells = table.DataRows[row];
                    string value = column < cells.Length ? cells[column]?.Trim() : null;
                    if (string.IsNullOrEmpty(value))
                        continue;

                    if (array)
                    {
                        foreach (string item in CsvColumnTypes.SplitArrayCell(value))
                            ValidatePrimitiveValue(table, row, column, scalarType, item);
                    }
                    else
                    {
                        ValidatePrimitiveValue(table, row, column, scalarType, value);
                    }
                }
            }
        }

        private static void ValidatePrimitiveValue(CsvTableParseResult table, int row, int column, string type, string value)
        {
            bool valid = type switch
            {
                "int" => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
                "uint" => uint.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
                "float" => float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number)
                    && !float.IsNaN(number) && !float.IsInfinity(number),
                "double" => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                    && !double.IsNaN(number) && !double.IsInfinity(number),
                "bool" => bool.TryParse(value, out _),
                _ => true
            };
            if (valid)
                return;

            var cell = table.GetDataCell(row, column);
            string location = cell?.ToString() ?? $"{table.ClassName} · 데이터 {row + 1}번째 행";
            throw XlsxCellValidationException.Create(
                $"{location}: '{table.Headers[column]}' 열의 값 '{value}'이(가) {table.ColumnTypes[column]} 타입에 맞지 않습니다.", cell);
        }

        /// <summary>배포용 CSV 문자열 — 헤더·데이터 행만 (버전·타입 행·# 열 제외, Export 버전 필터 반영).</summary>
        public static string BuildDeployedCsv(
            CsvTableParseResult table,
            Func<int, string, string> transformCell = null)
        {
            if (table == null)
                throw new ArgumentNullException(nameof(table));

            var sb = new StringBuilder();
            AppendCsvRow(sb, table.Headers);
            foreach (string[] row in table.DataRows)
            {
                if (transformCell == null)
                {
                    AppendCsvRow(sb, row);
                    continue;
                }

                var transformed = new string[row.Length];
                for (int column = 0; column < row.Length; column++)
                    transformed[column] = transformCell(column, row[column]);
                AppendCsvRow(sb, transformed);
            }
            return sb.ToString();
        }

        /// <summary>배포용 CSV 파일을 기록합니다. Unity 산출물에서 사용합니다.</summary>
        public static void WriteDeployedCsv(
            string csvPath,
            CsvTableParseResult table,
            Func<int, string, string> transformCell = null)
        {
            if (string.IsNullOrWhiteSpace(csvPath))
                throw new ArgumentException("CSV path is empty.", nameof(csvPath));

            string dir = Path.GetDirectoryName(csvPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            GeneratedFileWriter.WriteAllTextIfChanged(
                csvPath,
                BuildDeployedCsv(table, transformCell),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        private static void ValidateUniqueIds(CsvTableParseResult table)
        {
            int idColumn = FindIdColumnIndex(table.Headers);
            if (idColumn < 0)
                return;

            string idType = table.ColumnTypes[idColumn];
            var firstRowById = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int row = 0; row < table.DataRows.Count; row++)
            {
                string[] cells = table.DataRows[row];
                string rawId = cells != null && idColumn < cells.Length
                    ? cells[idColumn]
                    : string.Empty;
                if (string.IsNullOrWhiteSpace(rawId))
                {
                    var location = table.GetDataCell(row, idColumn);
                    if (location != null)
                        throw new XlsxCellValidationException($"{location}: Id가 비어 있습니다. Id는 반드시 입력해야 합니다.", location);
                    throw new InvalidOperationException(
                        $"{table.ClassName}: 데이터 {row + 1}번째 행의 Id가 비어 있습니다. Id는 반드시 입력해야 합니다.");
                }

                string normalizedId = NormalizeIdForUniqueness(rawId, idType);
                if (firstRowById.TryGetValue(normalizedId, out int firstRow))
                {
                    string displayId = rawId.Trim();
                    var location = table.GetDataCell(row, idColumn);
                    if (location != null)
                    {
                        var first = table.GetDataCell(firstRow, idColumn);
                        throw new XlsxCellValidationException(
                            $"{location}: Id '{displayId}'가 중복되었습니다. 처음 입력된 셀: {first}.", location, first);
                    }
                    throw new InvalidOperationException(
                        $"{table.ClassName}: Id '{displayId}'가 중복되었습니다. " +
                        $"데이터 {firstRow + 1}번째 행과 {row + 1}번째 행의 Id는 서로 달라야 합니다.");
                }

                firstRowById.Add(normalizedId, row);
            }
        }

        private static string NormalizeIdForUniqueness(string value, string columnType)
        {
            value = value?.Trim() ?? string.Empty;
            switch (columnType?.Trim().ToLowerInvariant())
            {
                case "int":
                    return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int intValue)
                        ? "int:" + intValue.ToString(CultureInfo.InvariantCulture)
                        : "int-raw:" + value;
                case "uint":
                    return uint.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint uintValue)
                        ? "uint:" + uintValue.ToString(CultureInfo.InvariantCulture)
                        : "uint-raw:" + value;
                case "float":
                    return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float floatValue)
                        ? "float:" + floatValue.ToString("R", CultureInfo.InvariantCulture)
                        : "float-raw:" + value;
                case "double":
                    return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double doubleValue)
                        ? "double:" + doubleValue.ToString("R", CultureInfo.InvariantCulture)
                        : "double-raw:" + value;
                case "bool":
                    return bool.TryParse(value, out bool boolValue)
                        ? "bool:" + boolValue.ToString()
                        : "bool-raw:" + value;
                default:
                    return "value:" + value;
            }
        }
        private static void AppendCsvRow(StringBuilder sb, string[] cells)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                if (i > 0)
                    sb.Append(',');
                sb.Append(EscapeCsvField(cells[i] ?? string.Empty));
            }

            sb.AppendLine();
        }

        private static string EscapeCsvField(string s)
        {
            if (string.IsNullOrEmpty(s))
                return s;

            if (s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0)
                return s;

            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        private static bool[] BuildVersionColumnKeepMask(
            string[] headers,
            string[] versionCells,
            string exportVersion)
        {
            var mask = new bool[headers.Length];
            if (versionCells == null || versionCells.Length == 0)
            {
                throw new InvalidOperationException(
                    "버전 행이 없습니다. 2행에 각 Export 컬럼 버전(예: 1.0.0)을 지정하세요.");
            }

            if (string.IsNullOrWhiteSpace(exportVersion))
            {
                throw new InvalidOperationException(
                    "버전 행이 있는 테이블은 Export 버전이 필요합니다. (예: 1.0.0)");
            }

            if (!DataVersion.TryParse(exportVersion.Trim(), out DataVersion target))
            {
                throw new InvalidOperationException(
                    $"Export 버전 '{exportVersion.Trim()}' 형식이 올바르지 않습니다. (예: 1.0.0)");
            }

            for (int i = 0; i < headers.Length; i++)
            {
                if (string.Equals(headers[i]?.Trim(), "Id", StringComparison.OrdinalIgnoreCase))
                {
                    mask[i] = true;
                    continue;
                }

                string versionCell = i < versionCells.Length ? versionCells[i]?.Trim() ?? string.Empty : string.Empty;
                if (string.IsNullOrEmpty(versionCell))
                {
                    mask[i] = true;
                    continue;
                }

                if (!DataVersion.TryParse(versionCell, out DataVersion columnVersion))
                {
                    throw new InvalidOperationException(
                        $"열 '{headers[i]}': 버전 '{versionCell}' 형식이 올바르지 않습니다. (예: 1.0.0)");
                }

                mask[i] = columnVersion <= target;
            }

            return mask;
        }

        private static string[] FilterColumnsByMask(string[] cells, bool[] keepMask)
        {
            if (cells == null || keepMask == null || keepMask.Length == 0)
                return Array.Empty<string>();

            var result = new List<string>();
            int count = Math.Min(cells.Length, keepMask.Length);
            for (int i = 0; i < count; i++)
            {
                if (keepMask[i])
                    result.Add(cells[i] ?? string.Empty);
            }

            return result.ToArray();
        }

        private static CsvColumnReference[] FilterColumnsByMask(CsvColumnReference[] cells, bool[] keepMask)
        {
            if (cells == null || keepMask == null || keepMask.Length == 0)
                return Array.Empty<CsvColumnReference>();

            var result = new List<CsvColumnReference>();
            int count = Math.Min(cells.Length, keepMask.Length);
            for (int i = 0; i < count; i++)
            {
                if (keepMask[i])
                    result.Add(cells[i]);
            }

            return result.ToArray();
        }

        private static void EnsureCompleteTypeRow(
            string[] typeCells, string[] headers, XlsxTableSource source, int lineIndex, int[] sourceColumns)
        {
            for (int i = 0; i < headers.Length; i++)
            {
                string cell = i < typeCells.Length ? typeCells[i]?.Trim() ?? string.Empty : string.Empty;
                if (string.IsNullOrEmpty(cell))
                {
                    if (source != null)
                    {
                        var location = source.GetCell(lineIndex, sourceColumns[i]);
                        string header = string.IsNullOrEmpty(headers[i])
                            ? "열 이름과 타입이 비어 있습니다. 헤더와 타입을 지정하세요."
                            : $"'{headers[i]}' 열의 타입이 비어 있습니다. int, string, enum:타입명, int[] 등 타입을 지정하세요.";
                        throw new XlsxCellValidationException($"{location}: {header}", location);
                    }

                    throw new InvalidOperationException(
                        $"3행 타입이 비어 있습니다. 열 '{headers[i]}'에 int, string, enum:타입명, int[] 등 타입을 지정하세요.");
                }
            }
        }

        private static string ResolveExplicitColumnType(string explicitTypeCell, string header)
        {
            if (string.IsNullOrWhiteSpace(explicitTypeCell))
            {
                throw new InvalidOperationException(
                    $"열 '{header}': 타입이 비어 있습니다. 3행에 타입을 지정하세요.");
            }

            if (!CsvColumnTypes.TryNormalizeExplicit(explicitTypeCell.Trim(), header, out string explicitType))
            {
                throw new InvalidOperationException(
                    $"열 '{header}': 인식할 수 없는 타입 '{explicitTypeCell.Trim()}'. " +
                    "int, string, enum:타입명, int[], enum:타입명[], ref 테이블.컬럼, keyref 테이블.컬럼을 사용할 수 있습니다.");
            }

            return explicitType;
        }

        private static bool TryParseReferenceType(string raw, out CsvColumnReference reference)
        {
            reference = null;
            raw = raw?.Trim() ?? string.Empty;
            bool isArray = false;
            if (CsvColumnTypes.TryGetArrayElementType(raw, out string arrayElement))
            {
                raw = arrayElement;
                isArray = true;
            }

            if (!CsvColumnTypes.IsReferenceTypeToken(raw))
                return false;

            bool isValidationOnly = CsvColumnTypes.IsValidationReferenceTypeToken(raw);
            int prefixLength = isValidationOnly ? "keyref".Length : "ref".Length;
            string target = raw.Substring(prefixLength).Trim();
            int dot = target.LastIndexOf('.');
            if (dot <= 0 || dot >= target.Length - 1)
            {
                string example = isValidationOnly ? "keyref Stat.Id" : "ref CharacterStat.Speed";
                throw new InvalidOperationException(
                    $"참조 타입 '{raw}' 형식이 올바르지 않습니다. (예: {example})");
            }

            string tableName = target.Substring(0, dot).Trim();
            string columnName = target.Substring(dot + 1).Trim();
            if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(columnName))
            {
                string example = isValidationOnly ? "keyref Stat.Id" : "ref CharacterStat.Speed";
                throw new InvalidOperationException(
                    $"참조 타입 '{raw}' 형식이 올바르지 않습니다. (예: {example})");
            }

            reference = new CsvColumnReference(tableName, columnName, isArray, isValidationOnly);
            return true;
        }
        public static string SanitizeIdentifier(string s)
        {
            s = s?.Trim();
            if (string.IsNullOrEmpty(s))
                return "_";

            var sb = new StringBuilder();
            if (!char.IsLetter(s[0]) && s[0] != '_')
                sb.Append('_');

            foreach (var c in s)
                sb.Append(char.IsLetterOrDigit(c) ? c : '_');

            return sb.ToString();
        }

        internal static string InferPrimitiveType(string value) =>
            CsvColumnTypes.InferPrimitiveFromValue(value);

        private static List<int> CollectTableLineIndexes(string[] lines)
        {
            int headerLine = -1;

            for (int i = 0; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                    continue;

                if (FindIdColumnIndex(SplitCsvLine(lines[i])) >= 0)
                {
                    headerLine = i;
                    break;
                }
            }

            if (headerLine < 0)
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    if (string.IsNullOrWhiteSpace(lines[i]))
                        continue;

                    headerLine = i;
                    break;
                }
            }

            if (headerLine < 0)
                return new List<int>();

            var indexes = new List<int> { headerLine };

            for (int i = headerLine + 1; i < lines.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(lines[i]))
                    indexes.Add(i);
            }

            return indexes;
        }

        private static string[] SplitCsvLine(string line) => line.Split(',');

        private static string[] ReadAllLinesSafe(string path)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            var list = new List<string>();
            while (!sr.EndOfStream)
                list.Add(sr.ReadLine());
            return list.ToArray();
        }

    }
}
