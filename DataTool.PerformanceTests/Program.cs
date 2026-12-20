using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using System.Threading;
using CSVParserTool;
using CSVParserTool.Exporting;

internal static class Program
{
    private static int failures;

    private static int Main()
    {
        Console.WriteLine("DataTool automated performance checks");
        Run("CSV parse 25k x 8", 5000, CsvParse);
        Run("Key reference validation 50k", 5000, ReferenceValidation);
        Run("XLSX preview 10k x 8 -> 64 rows", 5000, XlsxPreview);
        Check("Duplicate Id is rejected", DuplicateIdRejected);
        Check("Missing keyref is rejected", MissingReferenceRejected);
        Check("Unchanged generated file keeps timestamp", UnchangedFileKeepsTimestamp);
        Check("Repeated XLSX preview uses cache", RepeatedPreviewUsesCache);
        Check("Missing XLSX type reports the original worksheet cell", MissingXlsxTypeReportsCell);
        Check("XLSX Id and reference errors report original cells in preview and export", XlsxValidationReportsCells);
        Check("New XLSX includes the data-value highlighting rule", XlsxDataValueHighlighting);
        Check("Unity and Unreal targets resolve stable layouts", EngineTargetLayouts);
        Check("Unity and Unreal cleanup removes only generated artifacts", CleanupGeneratedArtifacts);
        Check("Unreal row header maps common types", UnrealRowHeaderGeneration);
        Check("Unreal export writes current C++ artifacts", UnrealExportArtifacts);
        Check("Unreal XLSX preview uses the export header generator", UnrealXlsxPreview);
        Check("Enum catalog is case-sensitive and Unreal collisions fail", EnumCatalogIsCaseSensitive);
        Console.WriteLine(failures == 0 ? "PASS" : $"FAIL ({failures})");
        return failures == 0 ? 0 : 1;
    }

    private static void Check(string name, Action test)
    {
        try { test(); Console.WriteLine($"[OK] {name}"); }
        catch (Exception ex) { failures++; Console.WriteLine($"[ERROR] {name}: {ex.GetBaseException().Message}"); }
    }

    private static void MissingXlsxTypeReportsCell()
    {
        string path = Path.Combine(Path.GetTempPath(), $"DT_TypeLocation_{Guid.NewGuid():N}.xlsx");
        try
        {
            using (var workbook = new XLWorkbook())
            {
                var sheet = workbook.Worksheets.Add("Data Sheet");
                sheet.Cell("C5").Value = "#설명";
                sheet.Cell("D5").Value = "Id";
                sheet.Cell("F5").Value = "Name";
                sheet.Cell("D6").Value = "1.0.0";
                sheet.Cell("F6").Value = "1.0.0";
                sheet.Cell("D7").Value = "int";
                sheet.Cell("F7").Value = "string";
                sheet.Cell("D8").Value = 1;
                sheet.Cell("E8").Value = "unexpected";
                workbook.SaveAs(path);
            }
            string expected = Path.GetFileName(path) + " · Data Sheet!E7";
            void Verify(Action parse)
            {
                try { parse(); }
                catch (InvalidOperationException ex) when (ex.Message.Contains(expected)) { return; }
                throw new InvalidOperationException("Expected the workbook name and original type-cell address: " + expected);
            }
            Verify(() => CsvClassGenerator.ParseTableFromXlsx(path));
            Verify(() => CsvClassGenerator.GeneratePreviewFromXlsxFast(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void XlsxValidationReportsCells()
    {
        string root = Path.Combine(Path.GetTempPath(), "DataToolValidation_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Assets"));
            Directory.CreateDirectory(Path.Combine(root, "ProjectSettings"));
            string folder = Path.Combine(root, "Xlsx");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "DT_Source.xlsx");
            using (var target = new XLWorkbook())
            {
                var sheet = target.Worksheets.Add("Target");
                sheet.Cell("A1").Value = "Id";
                sheet.Cell("B1").Value = "Name";
                sheet.Cell("A2").Value = "1.0.0";
                sheet.Cell("B2").Value = "1.0.0";
                sheet.Cell("A3").Value = "int";
                sheet.Cell("B3").Value = "string";
                sheet.Cell("A4").Value = 1;
                sheet.Cell("B4").Value = "Health";
                target.SaveAs(Path.Combine(folder, "DT_Target.xlsx"));
            }

            void VerifyWithHeader(string header, string type, int lastId, string value, params string[] locations)
            {
                using (var workbook = new XLWorkbook())
                {
                    var sheet = workbook.Worksheets.Add("Source Sheet");
                    sheet.Cell("C5").Value = "#Note";
                    sheet.Cell("D5").Value = "Future";
                    sheet.Cell("E5").Value = "Id";
                    sheet.Cell("F5").Value = header;
                    sheet.Cell("D6").Value = "2.0.0";
                    sheet.Cell("E6").Value = "1.0.0";
                    sheet.Cell("F6").Value = "1.0.0";
                    sheet.Cell("D7").Value = "string";
                    sheet.Cell("E7").Value = "int";
                    sheet.Cell("F7").Value = type;
                    for (int row = 8; row <= 80; row++)
                    {
                        sheet.Cell(row, 5).Value = row == 80 ? lastId : row - 7;
                        string validValue = type.StartsWith("keyref") ? "Health" : type == "bool" ? "true" : "1";
                        sheet.Cell(row, 6).Value = row == 80 ? value : validValue;
                    }
                    workbook.SaveAs(path);
                }

                void AssertLocations(string message)
                {
                    foreach (string location in locations)
                    {
                        if (message == null || !message.Contains("DT_Source.xlsx · Source Sheet!" + location))
                            throw new InvalidOperationException($"Expected {location} in: {message}");
                    }
                }

                string previewError = null;
                IReadOnlyList<XlsxCellLocation> previewCells = null;
                try { CsvClassGenerator.GenerateValidatedPreviewFromXlsx(path, folder, "1.0.0", CancellationToken.None); }
                catch (XlsxCellValidationException ex)
                {
                    previewError = ex.Message;
                    previewCells = ex.Cells;
                }
                AssertLocations(previewError);

                DataExportResult result = DataExportService.RunExport(root, folder, true, null, exportVersion: "1.0.0");
                if (result.Ok)
                    throw new InvalidOperationException("Invalid workbook was exported.");
                AssertLocations(result.ErrorMessage);

                void AssertTargets(IReadOnlyList<XlsxCellLocation> cells)
                {
                    if (cells == null || cells.Count != locations.Length
                        || !cells.All(cell => cell.WorkbookPath == path && cell.SheetName == "Source Sheet")
                        || !new HashSet<string>(locations).SetEquals(cells.Select(cell => cell.Address)))
                        throw new InvalidOperationException("Incorrect XLSX navigation targets.");
                }

                AssertTargets(previewCells);
                AssertTargets(result.ErrorCells);
            }

            void Verify(string type, int lastId, string value, params string[] locations) =>
                VerifyWithHeader("Value", type, lastId, value, locations);

            VerifyWithHeader("이동Speed", "string", 100, "Value", "F5");
            Verify("string", 1, "Value", "E8", "E80");
            Verify("ref Target.Name", 100, "999", "F80");
            Verify("keyref Target.Name", 100, "Missing", "F80");
            Verify("ref Target.Missing", 100, "1", "F7");
            Verify("keyref Missing.Name", 100, "Health", "F7");
            Verify("ref Target", 100, "1", "F7");
            Verify("int", 100, "Health", "F80");
            Verify("uint", 100, "-1", "F80");
            Verify("float", 100, "NaN", "F80");
            Verify("bool", 100, "yes", "F80");
            Verify("int[]", 100, "1|Health", "F80");
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    private static void XlsxDataValueHighlighting()
    {
        string path = Path.Combine(Path.GetTempPath(), $"DT_ValueColors_{Guid.NewGuid():N}.xlsx");
        try
        {
            XlsxTemplateCreator.CreateNew(path, "DT_ValueColors");
            using (var workbook = new XLWorkbook(path))
            {
                if (workbook.Worksheet(1).ConditionalFormats.Count() < 3)
                    throw new InvalidOperationException("Missing data-value conditional format.");
            }
            if (XlsxTemplateCreator.RefreshTypeValidationFormula(path))
                throw new InvalidOperationException("A current workbook should not be rewritten.");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void CreateUnrealProject(string root, string projectName, string moduleName)
    {
        string moduleRoot = Path.Combine(root, "Source", moduleName);
        Directory.CreateDirectory(moduleRoot);
        File.WriteAllText(Path.Combine(moduleRoot, moduleName + ".Build.cs"), "// test module");
        File.WriteAllText(
            Path.Combine(root, projectName + ".uproject"),
            "{\"FileVersion\":3,\"Modules\":[{\"Name\":\"" + moduleName
            + "\",\"Type\":\"Runtime\",\"LoadingPhase\":\"Default\"}]}"
        );
    }

    private static void CleanupGeneratedArtifacts()
    {
        string root = Path.Combine(Path.GetTempPath(), "DataToolCleanup_" + Guid.NewGuid().ToString("N"));
        string unityRoot = Path.Combine(root, "UnityGame");
        string unrealRoot = Path.Combine(root, "UnrealGame");
        try
        {
            Directory.CreateDirectory(Path.Combine(unityRoot, "Assets"));
            Directory.CreateDirectory(Path.Combine(unityRoot, "ProjectSettings"));
            string unityGenerated = DataProjectPaths.GameDatasDir(unityRoot);
            Directory.CreateDirectory(Path.Combine(unityGenerated, "Scripts"));
            File.WriteAllText(Path.Combine(unityGenerated, "Scripts", "Generated.cs"), "// generated");
            File.WriteAllText(unityGenerated + ".meta", "meta");
            string unityKeep = Path.Combine(unityRoot, "Assets", "Keep.txt");
            File.WriteAllText(unityKeep, "keep");

            DataExportCleanupPlan unityPlan = DataExportCleanupService.CreatePlan(unityRoot, ExportPlatform.Unity);
            DataExportCleanupResult unityResult = DataExportCleanupService.Execute(unityPlan);
            if (Directory.Exists(unityGenerated) || File.Exists(unityGenerated + ".meta") || !File.Exists(unityKeep)
                || unityResult.RemovedDirectoryCount != 1 || unityResult.RemovedFileCount != 1)
            {
                throw new InvalidOperationException("Unity cleanup scope mismatch.");
            }

            CreateUnrealProject(unrealRoot, "CleanupProject", "CleanupGame");
            ExportTargetLayout unrealLayout = EngineExportTargetRegistry.Get(ExportPlatform.Unreal).CreateLayout(unrealRoot);
            Directory.CreateDirectory(unrealLayout.GeneratedCodeDirectory);
            Directory.CreateDirectory(unrealLayout.GeneratedEditorCodeDirectory);
            File.WriteAllText(Path.Combine(unrealLayout.GeneratedCodeDirectory, "TestRow.h"), "// generated");
            File.WriteAllText(Path.Combine(unrealLayout.GeneratedEditorCodeDirectory, "GlobalDataStorage.cpp"), "// generated");
            string contentRoot = Path.Combine(unrealRoot, "Content", "PJDevData", "DataTables");
            Directory.CreateDirectory(contentRoot);
            File.WriteAllText(Path.Combine(contentRoot, "DT_Test.uasset"), "generated");
            string savedRoot = Path.Combine(unrealRoot, "Saved", "PJDevDataTool");
            Directory.CreateDirectory(savedRoot);
            File.WriteAllText(Path.Combine(savedRoot, "temp.json"), "{}");
            string unrealKeep = Path.Combine(unrealRoot, "Source", "CleanupGame", "Public", "Keep.h");
            Directory.CreateDirectory(Path.GetDirectoryName(unrealKeep));
            File.WriteAllText(unrealKeep, "// keep");

            DataExportCleanupPlan unrealPlan = DataExportCleanupService.CreatePlan(unrealRoot, ExportPlatform.Unreal);
            DataExportCleanupResult unrealResult = DataExportCleanupService.Execute(unrealPlan);
            if (Directory.Exists(unrealLayout.GeneratedCodeDirectory)
                || Directory.Exists(unrealLayout.GeneratedEditorCodeDirectory)
                || Directory.Exists(Path.Combine(unrealRoot, "Content", "PJDevData"))
                || Directory.Exists(savedRoot)
                || !File.Exists(unrealKeep)
                || unrealResult.RemovedDirectoryCount != 3)
            {
                throw new InvalidOperationException("Unreal cleanup scope mismatch.");
            }
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }
    private static void EngineTargetLayouts()
    {
        string root = Path.Combine(Path.GetTempPath(), "DataToolTargets_" + Guid.NewGuid().ToString("N"));
        string unityRoot = Path.Combine(root, "UnityGame");
        string unrealRoot = Path.Combine(root, "UnrealGame");
        try
        {
            Directory.CreateDirectory(Path.Combine(unityRoot, "Assets"));
            Directory.CreateDirectory(Path.Combine(unityRoot, "ProjectSettings"));
            CreateUnrealProject(unrealRoot, "ProjectR", "GameplayCore");

            IEngineExportTarget unity = EngineExportTargetRegistry.Detect(unityRoot);
            IEngineExportTarget unreal = EngineExportTargetRegistry.Detect(unrealRoot);
            if (unity.Platform != ExportPlatform.Unity || unreal.Platform != ExportPlatform.Unreal)
                throw new InvalidOperationException("Engine target detection mismatch.");

            ExportTargetLayout unrealLayout = unreal.CreateLayout(unrealRoot);
            if (unrealLayout.ProjectName != "ProjectR"
                || unrealLayout.ModuleName != "GameplayCore"
                || !unrealLayout.GeneratedCodeDirectory.EndsWith(
                    Path.Combine("Source", "GameplayCore", "DataTables", "Generated"),
                    StringComparison.OrdinalIgnoreCase)
                || !unrealLayout.StagingCsvDirectory.EndsWith(
                    Path.Combine("Saved", "PJDevDataTool", "Source", "CSV"),
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Unreal layout mismatch: " + unrealLayout.GeneratedCodeDirectory);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }

    private static void UnrealExportArtifacts()
    {
        string root = Path.Combine(Path.GetTempPath(), "DataToolUnrealExport_" + Guid.NewGuid().ToString("N"));
        try
        {
            CreateUnrealProject(root, "ProjectR", "GameplayCore");
            ExportTargetLayout layout = EngineExportTargetRegistry.Get(ExportPlatform.Unreal).CreateLayout(root);
            string excelRoot = Path.Combine(root, "Excel");
            Directory.CreateDirectory(excelRoot);
            using (var enumWorkbook = new XLWorkbook())
            {
                IXLWorksheet enumSheet = enumWorkbook.AddWorksheet("Enums");
                enumSheet.Cell(1, 1).Value = "EnumName";
                enumSheet.Cell(1, 2).Value = "Value";
                enumSheet.Cell(2, 1).Value = "Test";
                enumSheet.Cell(2, 2).Value = "Value";
                enumSheet.Cell(3, 1).Value = "Other";
                enumSheet.Cell(3, 2).Value = "Value";
                enumWorkbook.SaveAs(Path.Combine(excelRoot, EnumCatalogService.WorkbookFileName));
            }
            using (var tableWorkbook = new XLWorkbook())
            {
                IXLWorksheet tableSheet = tableWorkbook.AddWorksheet("Data");
                tableSheet.Cell(1, 1).Value = "Id";
                tableSheet.Cell(1, 2).Value = "Mode";
                tableSheet.Cell(2, 1).Value = "1.0.0";
                tableSheet.Cell(2, 2).Value = "1.0.0";
                tableSheet.Cell(3, 1).Value = "int";
                tableSheet.Cell(3, 2).Value = "enum:Test";
                tableSheet.Cell(4, 1).Value = 1;
                tableSheet.Cell(4, 2).Value = "Value";
                tableWorkbook.SaveAs(Path.Combine(excelRoot, "DT_Character.xlsx"));
            }

            DataExportResult result = DataExportService.RunExport(
                root,
                excelRoot,
                false,
                null,
                exportVersion: "1.0.0",
                exportPlatform: ExportPlatform.Unreal,
                autoImportUnrealDataTables: false);
            if (!result.Ok)
                throw new InvalidOperationException(result.ErrorMessage);
            if (result.FailedCount > 0)
            {
                throw new InvalidOperationException(string.Join(
                    " | ", result.TableResults.Select(item => item.SourceFileName + ": " + item.ErrorMessage)));
            }

            string header = Path.Combine(layout.GeneratedCodeDirectory, "CharacterRow.h");
            string enums = Path.Combine(layout.GeneratedCodeDirectory, "DataEnums.h");
            string storageHeader = Path.Combine(layout.GeneratedCodeDirectory, "GlobalDataStorage.h");
            string storageSource = Path.Combine(layout.GeneratedEditorCodeDirectory, "GlobalDataStorage.cpp");
            string infoStorage = Path.Combine(layout.GeneratedCodeDirectory, "InfoStorage.h");
            if (!File.Exists(header) || !File.Exists(enums)
                || !File.Exists(storageHeader) || !File.Exists(storageSource)
                || !File.Exists(infoStorage))
                throw new InvalidOperationException(
                    $"Unreal export artifact is missing. header={File.Exists(header)}, " +
                    $"enums={File.Exists(enums)}, files={string.Join(",", Directory.GetFiles(root, "*", SearchOption.AllDirectories))}");
            if (Directory.GetFiles(layout.GeneratedCodeDirectory, "*Container.cs").Length != 0)
                throw new InvalidOperationException("Unity Container was generated for Unreal.");

            string headerText = File.ReadAllText(header);
            string enumText = File.ReadAllText(enums);
            var knownEnums = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["Test"] = new[] { "Value" }
            };
            string inMemoryCsv = CsvTableParser.BuildDeployedCsv(
                new CsvTableParseResult(
                    "CharacterData",
                    new[] { "Id", "Mode" },
                    new[] { "int", "Test" },
                    new[] { "Test" },
                    knownEnums,
                    new[] { new[] { "1", "Value" } }),
                (column, value) => UnrealCodeGenerator.ToUnrealCsvValue(
                    column == 0 ? "int" : "Test", value, knownEnums));
            if (!enumText.Contains("enum class ETest")
                || !enumText.Contains("enum class EOther")
                || !inMemoryCsv.Contains("1,Value"))
                throw new InvalidOperationException("Unreal enum or in-memory CSV output mismatch.");
            if (!headerText.Contains("GAMEPLAYCORE_API"))
                throw new InvalidOperationException("Unreal header did not use the resolved module API macro.");
            string storageSourceText = File.ReadAllText(storageSource);
            string infoStorageText = File.ReadAllText(infoStorage);
            if (!File.ReadAllText(storageHeader).Contains("UGlobalDataStorage")
                || !storageSourceText.Contains("ConstructorHelpers::FObjectFinder<UDataTable>")
                || !storageSourceText.Contains("FInfoStorageRegistry::BuildAll(*this)")
                || !infoStorageText.Contains("class IInfoStorage")
                || !infoStorageText.Contains("REGISTER_INFO_STORAGE(Type)")
                || !storageSourceText.Contains("Storage->Build(Data)"))
                throw new InvalidOperationException("Unreal runtime storage output mismatch.");
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }
    private static void UnrealRowHeaderGeneration()
    {
        var enums = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["CharacterType"] = new[] { "Warrior", "Mage" }
        };
        var table = new CsvTableParseResult(
            "CharacterData",
            new[] { "Id", "Name", "Speeds", "Type" },
            new[] { "int", "string", "float[]", "CharacterType" },
            new[] { "CharacterType" },
            enums,
            Array.Empty<string[]>());

        string header = UnrealCodeGenerator.GenerateRowHeader(table, "ProjectR");
        string[] expected =
        {
            "struct PROJECTR_API FCharacterRow : public FTableRowBase",
            "int32 Id{};",
            "FString Name{};",
            "TArray<float> Speeds{};",
            "ECharacterType Type{};",
            "enum class ECharacterType : uint8"
        };
        foreach (string text in expected)
        {
            if (!header.Contains(text))
                throw new InvalidOperationException("Missing Unreal output: " + text);
        }
    }
    private static void UnchangedFileKeepsTimestamp()
    {
        string path = Path.Combine(Path.GetTempPath(), "DataToolWrite_" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            if (!GeneratedFileWriter.WriteAllTextIfChanged(path, "same", new System.Text.UTF8Encoding(false)))
                throw new InvalidOperationException("Initial write was skipped.");
            DateTime stamp = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(path, stamp);
            if (GeneratedFileWriter.WriteAllTextIfChanged(path, "same", new System.Text.UTF8Encoding(false)))
                throw new InvalidOperationException("Unchanged text was rewritten.");
            if (File.GetLastWriteTimeUtc(path) != stamp)
                throw new InvalidOperationException("Unchanged file timestamp changed.");
            if (!GeneratedFileWriter.WriteAllTextIfChanged(path, "changed", new System.Text.UTF8Encoding(false)))
                throw new InvalidOperationException("Changed text was not written.");
        }
        finally { try { if (File.Exists(path)) File.Delete(path); } catch { } }
    }

    private static void RepeatedPreviewUsesCache()
    {
        string path = Path.Combine(Path.GetTempPath(), "DT_CachePerf_" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            using (var workbook = new XLWorkbook())
            {
                var sheet = workbook.AddWorksheet("Data");
                for (int c = 1; c <= 8; c++) { sheet.Cell(1, c).Value = c == 1 ? "Id" : "C" + c; sheet.Cell(2, c).Value = "1.0.0"; sheet.Cell(3, c).Value = "int"; }
                for (int r = 0; r < 10000; r++) for (int c = 1; c <= 8; c++) sheet.Cell(r + 4, c).Value = r * 8 + c;
                workbook.SaveAs(path);
            }
            var first = Stopwatch.StartNew();
            string a = CsvClassGenerator.GeneratePreviewFromXlsxFast(path, 64, "1.0.0");
            first.Stop();
            var second = Stopwatch.StartNew();
            string b = CsvClassGenerator.GeneratePreviewFromXlsxFast(path, 64, "1.0.0");
            second.Stop();
            if (!string.Equals(a, b, StringComparison.Ordinal)) throw new InvalidOperationException("Cached preview output changed.");
            if (second.ElapsedMilliseconds >= first.ElapsedMilliseconds || second.ElapsedMilliseconds > 250)
                throw new InvalidOperationException($"Preview cache was not effective: first={first.ElapsedMilliseconds}ms second={second.ElapsedMilliseconds}ms");
            Console.WriteLine($"     preview cache: first={first.ElapsedMilliseconds} ms, second={second.ElapsedMilliseconds} ms");
        }
        finally { try { if (File.Exists(path)) File.Delete(path); } catch { } }
    }
    private static void DuplicateIdRejected()
    {
        string[] lines = { "Id,Name", "1.0.0,1.0.0", "int,string", "1,A", "1,B" };
        try
        {
            CsvTableParser.ParseLines(lines, "DuplicateData", new CsvParseOptions { ExportVersion = "1.0.0" });
            throw new InvalidOperationException("Duplicate Id was accepted.");
        }
        catch (InvalidOperationException ex) when (ex.Message != "Duplicate Id was accepted.") { }
    }

    private static void MissingReferenceRejected()
    {
        var target = new CsvTableParseResult("StatDefinitionData", new[] { "Id", "StatId" }, new[] { "int", "string" }, null, Array.Empty<string>(), new Dictionary<string, IReadOnlyList<string>>(), new[] { new[] { "1", "Health" } });
        var source = new CsvTableParseResult("CharacterStatData", new[] { "Id", "StatId" }, new[] { "int", "string" }, new[] { null, new CsvColumnReference("StatDefinition", "StatId", false, true) }, Array.Empty<string>(), new Dictionary<string, IReadOnlyList<string>>(), new[] { new[] { "1", "Missing" } });
        try
        {
            CrossTableReferenceResolver.Resolve(new[] { target, source });
            throw new InvalidOperationException("Missing keyref was accepted.");
        }
        catch (InvalidOperationException ex) when (ex.Message != "Missing keyref was accepted.") { }
    }
    private static void Run(string name, long limitMs, Func<int> test)
    {
        try
        {
            test();
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            long before = GC.GetTotalMemory(true);
            var watch = Stopwatch.StartNew();
            int count = test();
            watch.Stop();
            long allocated = Math.Max(0, GC.GetTotalMemory(false) - before);
            bool ok = watch.ElapsedMilliseconds <= limitMs;
            if (!ok) failures++;
            Console.WriteLine($"[{(ok ? "OK" : "SLOW")}] {name}: {watch.ElapsedMilliseconds} ms, result={count:N0}, retainedΔ={allocated / 1024d / 1024d:F1} MB, limit={limitMs} ms");
        }
        catch (Exception ex)
        {
            failures++;
            Console.WriteLine($"[ERROR] {name}: {ex.GetBaseException().Message}");
        }
    }

    private static int CsvParse()
    {
        const int rows = 25000, columns = 8;
        var lines = new string[rows + 3];
        lines[0] = "Id,C1,C2,C3,C4,C5,C6,C7";
        lines[1] = "1.0.0,1.0.0,1.0.0,1.0.0,1.0.0,1.0.0,1.0.0,1.0.0";
        lines[2] = "int,int,int,int,int,int,int,string";
        for (int row = 0; row < rows; row++)
            lines[row + 3] = string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5},{6},Value_{0}", row + 1, row, row + 1, row + 2, row + 3, row + 4, row + 5);
        CsvTableParseResult table = CsvTableParser.ParseLines(lines, "PerformanceData", new CsvParseOptions { ExportVersion = "1.0.0" });
        if (table.DataRows.Count != rows || table.Headers.Length != columns) throw new InvalidOperationException("CSV parse result mismatch.");
        return table.DataRows.Count;
    }

    private static int ReferenceValidation()
    {
        const int targetRows = 5000, sourceRows = 50000;
        var targets = new List<string[]>(targetRows);
        for (int i = 0; i < targetRows; i++) targets.Add(new[] { (i + 1).ToString(CultureInfo.InvariantCulture), "Key_" + i });
        var sources = new List<string[]>(sourceRows);
        for (int i = 0; i < sourceRows; i++) sources.Add(new[] { (i + 1).ToString(CultureInfo.InvariantCulture), "Key_" + (i % targetRows) });
        var target = new CsvTableParseResult("StatDefinitionData", new[] { "Id", "StatId" }, new[] { "int", "string" }, null, Array.Empty<string>(), new Dictionary<string, IReadOnlyList<string>>(), targets);
        var source = new CsvTableParseResult("CharacterStatData", new[] { "Id", "StatId" }, new[] { "int", "string" }, new[] { null, new CsvColumnReference("StatDefinition", "StatId", false, true) }, Array.Empty<string>(), new Dictionary<string, IReadOnlyList<string>>(), sources);
        CrossTableReferenceResolver.Resolve(new[] { target, source });
        if (source.DataRows.Count != sourceRows) throw new InvalidOperationException("Reference result mismatch.");
        return source.DataRows.Count;
    }

    private static int XlsxPreview()
    {
        string path = Path.Combine(Path.GetTempPath(), "DataToolPerf_" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            using (var workbook = new XLWorkbook())
            {
                var sheet = workbook.AddWorksheet("Data");
                string[] headers = { "Id", "C1", "C2", "C3", "C4", "C5", "C6", "Name" };
                for (int c = 0; c < headers.Length; c++) { sheet.Cell(1, c + 1).Value = headers[c]; sheet.Cell(2, c + 1).Value = "1.0.0"; sheet.Cell(3, c + 1).Value = c == 7 ? "string" : "int"; }
                for (int r = 0; r < 10000; r++) for (int c = 0; c < 8; c++) sheet.Cell(r + 4, c + 1).Value = c == 7 ? "Name_" + r : (r * 8 + c);
                workbook.SaveAs(path);
            }
            string preview = CsvClassGenerator.GeneratePreviewFromXlsxFast(path, 64, "1.0.0");
            if (string.IsNullOrWhiteSpace(preview) || !preview.Contains("class DataToolPerf_")) throw new InvalidOperationException("Preview output mismatch.");
            return preview.Length;
        }
        finally { try { if (File.Exists(path)) File.Delete(path); } catch { } }
    }
    private static void UnrealXlsxPreview()
    {
        string path = Path.Combine(Path.GetTempPath(), "DT_PreviewCharacter_" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            using (var workbook = new XLWorkbook())
            {
                var sheet = workbook.AddWorksheet("Data");
                sheet.Cell(1, 1).Value = "Id";
                sheet.Cell(1, 2).Value = "Name";
                sheet.Cell(1, 3).Value = "Speeds";
                sheet.Cell(2, 1).Value = "1.0.0";
                sheet.Cell(2, 2).Value = "1.0.0";
                sheet.Cell(2, 3).Value = "1.0.0";
                sheet.Cell(3, 1).Value = "int";
                sheet.Cell(3, 2).Value = "string";
                sheet.Cell(3, 3).Value = "float[]";
                sheet.Cell(4, 1).Value = 1;
                sheet.Cell(4, 2).Value = "Warrior";
                sheet.Cell(4, 3).Value = "1.0|2.0";
                workbook.SaveAs(path);
            }

            string preview = CsvClassGenerator.GenerateValidatedPreviewFromXlsx(
                path,
                Path.GetDirectoryName(path),
                "1.0.0",
                CancellationToken.None,
                ExportPlatform.Unreal,
                "ProjectR");
            string exportedHeader = UnrealCodeGenerator.GenerateRowHeader(
                CsvClassGenerator.ParseTableFromXlsx(
                    path,
                    null,
                    new CsvParseOptions { ExportVersion = "1.0.0" }),
                "ProjectR");
            if (preview != exportedHeader
                || !preview.Contains("USTRUCT(BlueprintType)")
                || !preview.Contains("struct PROJECTR_API FPreviewCharacter_")
                || preview.Contains("using MessagePack"))
                throw new InvalidOperationException("Unreal Preview does not match the exported C++ header.");
        }
        finally { try { if (File.Exists(path)) File.Delete(path); } catch { } }
    }

    private static void EnumCatalogIsCaseSensitive()
    {
        string path = Path.Combine(Path.GetTempPath(), "DT_Enums_" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            using (var workbook = new XLWorkbook())
            {
                var sheet = workbook.AddWorksheet("Enums");
                sheet.Cell(1, 1).Value = "EnumName";
                sheet.Cell(1, 2).Value = "Value";
                sheet.Cell(2, 1).Value = "Test";
                sheet.Cell(2, 2).Value = "A";
                sheet.Cell(3, 1).Value = "tEST";
                sheet.Cell(3, 2).Value = "A";
                sheet.Cell(4, 1).Value = "test";
                sheet.Cell(4, 2).Value = "A";
                sheet.Cell(5, 1).Value = "Test";
                sheet.Cell(5, 2).Value = "Value";
                sheet.Cell(6, 1).Value = "Test";
                sheet.Cell(6, 2).Value = "value";
                sheet.Cell(7, 1).Value = "Test";
                sheet.Cell(7, 2).Value = "vALUE";
                workbook.SaveAs(path);
            }

            EnumCatalog catalog = EnumCatalogService.ParseXlsx(path);
            if (catalog.DeclarationOrder.Count != 3
                || !catalog.Members.ContainsKey("Test")
                || !catalog.Members.ContainsKey("tEST")
                || !catalog.Members.ContainsKey("test")
                || catalog.Members.ContainsKey("TEST")
                || !catalog.Members["Test"].SequenceEqual(new[] { "A", "Value", "value", "vALUE" }))
            {
                throw new InvalidOperationException("EnumName or Value casing was merged.");
            }

            bool typeCollisionRejected = false;
            try
            {
                UnrealCodeGenerator.GenerateEnumHeader(catalog);
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("Unreal Enum 이름 충돌"))
            {
                typeCollisionRejected = true;
            }
            if (!typeCollisionRejected)
                throw new InvalidOperationException("Case-only Unreal Enum type collision was accepted.");

            var memberCollisionCatalog = new EnumCatalog(
                new[] { "Single" },
                new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
                {
                    ["Single"] = new[] { "Value", "value" }
                });
            bool memberCollisionRejected = false;
            try
            {
                UnrealCodeGenerator.GenerateEnumHeader(memberCollisionCatalog);
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("Unreal Enum 값 충돌"))
            {
                memberCollisionRejected = true;
            }
            if (!memberCollisionRejected)
                throw new InvalidOperationException("Case-only Unreal Enum member collision was accepted.");

            var validTable = new CsvTableParseResult(
                "CaseData",
                new[] { "Id", "Mode" },
                new[] { "int", "Test" },
                Array.Empty<string>(),
                new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal),
                new[] { new[] { "1", "Value" }, new[] { "2", "vALUE" } });
            EnumCatalogService.ApplyToTables(catalog, new[] { validTable });

            var invalidTable = new CsvTableParseResult(
                "InvalidCaseData",
                new[] { "Id", "Mode" },
                new[] { "int", "Test" },
                Array.Empty<string>(),
                new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal),
                new[] { new[] { "1", "VALUE" } });
            bool rejected = false;
            try
            {
                EnumCatalogService.ApplyToTables(catalog, new[] { invalidTable });
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
            if (!rejected)
                throw new InvalidOperationException("Wrong-case Enum value was accepted.");
        }
        finally
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
