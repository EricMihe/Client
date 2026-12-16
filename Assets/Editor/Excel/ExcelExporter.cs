using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using ExcelDataReader;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

/// <summary>
/// Excel配置表导表工具
/// 将Assets/Excel/目录下的xlsx文件转换为C#静态配置类，数据直接编译进程序集，无需运行时加载。
///
/// Excel格式规范（参考配置表说明.txt）:
///   文件命名:  中文_英文名.xlsx  (例: 单位表_Unit.xlsx → 生成 UnitData.cs)
///   数据页签:  仅读取名为 ## 的工作表
///   第1-2行:  预留备注行（可自由填写）
///   第3行:    适用范围 (0=通用 1=前端 2=后端)
///   第4行:    字段描述（中文注释，会写入生成代码的注释）
///   第5行:    字段英文名（C#标识符，如 id, name, hp）
///   第6行:    数据类型 (int/long/float/string/bool/json/int[]/string[] 等)
///             若填"注释"则该列被跳过，不生成代码
///   第7行起:  数据行（第一列为唯一索引，不可重复）
///
/// 支持的类型:
///   int, long, float, string, bool, json(等同于string)
///   int[], long[], float[], string[], bool[]  (元素用英文逗号分隔)
///
/// 多语言支持:
///   若存在 name, name_tw, name_en 三列，会自动生成多语言属性
///   通过 GlobalConfig.LanguageType 切换 (0=简中 1=繁中 2=英文)
/// </summary>
public static class ExcelExporter
{
    // ==================== 公开入口 ====================

    /// <summary>
    /// 执行导表：扫描 excelPath 下的 xlsx，生成 CS 文件到 outputPath
    /// </summary>
    /// <param name="excelPath">Excel输入目录（Assets/Excel/）</param>
    /// <param name="outputPath">CS输出目录（Assets/Scripts/Hotfix/ExcelConfig/）</param>
    /// <returns>成功返回true，失败返回false</returns>
    public static bool Start(string excelPath, string outputPath)
    {
        // ---- 每次调用前清理所有静态状态（修复原版 excelList 未清理的bug）----
        _excelFiles.Clear();
        _dataSets.Clear();
        _results.Clear();
        _typeMap.Clear();
        InitTypeMaps();

        if (!Directory.Exists(excelPath))
        {
            Debug.LogError($"[ExcelExporter] Excel目录不存在: {excelPath}");
            return false;
        }

        // ---- 第一步：扫描xlsx文件 ----
        ScanExcelFiles(excelPath);

        if (_excelFiles.Count == 0)
        {
            Debug.LogWarning($"[ExcelExporter] 未在 {excelPath} 下找到任何符合规则的xlsx文件。" +
                              "文件名需包含下划线_（如: 单位表_Unit.xlsx），且不包含临时文件标记~$。");
            return false;
        }

        Debug.Log($"[ExcelExporter] 发现 {_excelFiles.Count} 个Excel文件: {string.Join(", ", _excelFiles.ConvertAll(f => Path.GetFileName(f)))}");

        // ---- 第二步：并行读取Excel（使用ConcurrentDictionary修复线程安全问题）----
        var sw1 = Stopwatch.StartNew();

        var tasks = new List<Task>();
        foreach (var file in _excelFiles)
        {
            var filePath = file; // 闭包捕获需要局部副本
            tasks.Add(Task.Run(() => ReadExcelFile(filePath)));
        }

        try
        {
            Task.WaitAll(tasks.ToArray());
        }
        catch (AggregateException ae)
        {
            foreach (var e in ae.InnerExceptions)
            {
                Debug.LogError($"[ExcelExporter] 读取Excel失败: {e.Message}");
            }
            return false;
        }

        sw1.Stop();
        Debug.Log($"[ExcelExporter] 读取Excel耗时: {sw1.Elapsed.TotalMilliseconds:F0}ms");

        // ---- 第三步：顺序解析每个表并生成代码 ----
        var sw2 = Stopwatch.StartNew();

        foreach (var file in _excelFiles)
        {
            ProcessFile(file, outputPath);
        }

        sw2.Stop();
        Debug.Log($"[ExcelExporter] 生成代码耗时: {sw2.Elapsed.TotalMilliseconds:F0}ms");

        // ---- 第四步：检查错误 ----
        var errors = new List<string>();
        foreach (var result in _results)
        {
            if (!result.IsValid)
            {
                errors.Add(result.Error);
            }
        }

        if (errors.Count > 0)
        {
            Debug.LogError($"[ExcelExporter] 导表失败，共{errors.Count}个错误:\n{string.Join("\n", errors)}");
            return false;
        }

        // ---- 第五步：添加GlobalConfig ----
        _results.Add(new ReadResult
        {
            OutputPath = Path.Combine(outputPath, "GlobalConfig.cs"),
            Content = GenerateGlobalConfig()
        });

        // ---- 第六步：写入文件 ----
        // 清理输出目录中的旧CS文件及其meta文件
        // 这样当xlsx从Assets/Excel/移除后，对应的生成文件也会被自动清理
        if (Directory.Exists(outputPath))
        {
            var oldCsFiles = Directory.GetFiles(outputPath, "*.cs");
            foreach (var oldFile in oldCsFiles)
            {
                File.Delete(oldFile);
                // 同时删除对应的.meta文件，避免Unity报孤立meta警告
                var metaFile = oldFile + ".meta";
                if (File.Exists(metaFile))
                {
                    File.Delete(metaFile);
                }
            }
        }
        else
        {
            Directory.CreateDirectory(outputPath);
        }

        var writeTasks = new List<Task>();
        foreach (var result in _results)
        {
            if (!result.IsValid) continue;
            var path = result.OutputPath;
            var content = result.Content;
            writeTasks.Add(Task.Run(() => File.WriteAllText(path, content, Encoding.UTF8)));
        }
        Task.WaitAll(writeTasks.ToArray());

        Debug.Log($"[ExcelExporter] 导表成功！共生成 {_results.Count} 个文件到 {outputPath}");
        return true;
    }


    // ==================== 文件扫描 ====================

    private static void ScanExcelFiles(string dir)
    {
        var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
        foreach (var file in files)
        {
            var fileName = Path.GetFileName(file);
            // 跳过临时文件(~$开头)和非xlsx文件
            if (fileName.StartsWith("~$")) continue;
            if (!fileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) continue;

            _excelFiles.Add(file);
        }
    }


    // ==================== Excel读取（线程安全）====================

    private static void ReadExcelFile(string filePath)
    {
        using (var stream = File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            using (var reader = ExcelReaderFactory.CreateReader(stream))
            {
                // 先遍历所有行，再转为DataSet
                do
                {
                    while (reader.Read()) { }
                } while (reader.NextResult());

                var configuration = new ExcelDataSetConfiguration
                {
                    ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = true }
                };
                var dataSet = reader.AsDataSet(configuration);
                _dataSets[filePath] = dataSet; // ConcurrentDictionary，线程安全
            }
        }
    }


    // ==================== 表解析 ====================

    private static void ProcessFile(string filePath, string outputPath)
    {
        if (!_dataSets.TryGetValue(filePath, out var dataSet))
        {
            _results.Add(new ReadResult { Error = $"无法读取文件: {filePath}" });
            return;
        }

        var fileName = Path.GetFileName(filePath);
        // 从文件名提取表名：
        //   含下划线: 中文_英文名.xlsx → 英文名 (如: 单位表_Unit.xlsx → Unit)
        //   无下划线: 直接用文件名作为类名 (如: BagItem.xlsx → BagItem)
        string tableName;
        if (fileName.Contains("_"))
            tableName = fileName.Split('_')[1].Replace(".xlsx", "").Replace(".Xlsx", "");
        else
            tableName = fileName.Replace(".xlsx", "").Replace(".Xlsx", "");

        // 遍历所有工作表，只处理名为 ## 的表
        foreach (DataTable table in dataSet.Tables)
        {
            if (table.TableName.Trim() != "##") continue;

            var tableData = ParseTable(table, tableName, filePath);
            if (tableData == null) continue;

            // 生成CS代码
            var content = GenerateClassCode(tableData);
            var result = new ReadResult
            {
                OutputPath = Path.Combine(outputPath, tableData.DataClassName + ".cs"),
                Content = content
            };
            _results.Add(result);
        }
    }

    /// <summary>
    /// 解析单个数据表，提取字段定义和数据行
    ///
    /// 使用ExcelDataReader且UseHeaderRow=true时:
    ///   Excel第1行 → DataTable列名（不在Rows中）
    ///   Excel第2行 → Rows[0]（预留行）
    ///   Excel第3行 → Rows[1]（适用范围）
    ///   Excel第4行 → Rows[2]（字段描述）
    ///   Excel第5行 → Rows[3]（字段英文名）
    ///   Excel第6行 → Rows[4]（数据类型）
    ///   Excel第7行 → Rows[5]（第一条数据）
    /// </summary>
    private static TableData ParseTable(DataTable table, string tableName, string filePath)
    {
        var td = new TableData
        {
            ExcelName = tableName,
            DataClassName = tableName + "Data",
            EntityClassName = tableName + "Entity"
        };

        // ---- 解析表头：字段描述(Row[2])、字段名(Row[3])、字段类型(Row[4]) ----
        const int DESC_ROW = 2;
        const int NAME_ROW = 3;
        const int TYPE_ROW = 4;
        const int FIRST_DATA_ROW = 5;

        // 检查表是否有足够行数
        if (table.Rows.Count <= TYPE_ROW)
        {
            _results.Add(new ReadResult { Error = $"表 {tableName} 行数不足，至少需要{TYPE_ROW + 1}行（含表头）。文件: {filePath}" });
            return null;
        }

        for (int col = 0; col < table.Columns.Count; col++)
        {
            var fieldName = table.Rows[NAME_ROW][col].ToString().Trim();
            var fieldType = table.Rows[TYPE_ROW][col].ToString().Trim();

            // 字段名为空或类型为"注释"则跳过该列
            if (string.IsNullOrEmpty(fieldName) && fieldType != "注释")
                continue;

            if (fieldType == "注释")
            {
                td.Fields.Add(new FieldInfo
                {
                    Name = "注释",
                    Type = "注释",
                    Comment = "注释",
                    IsComment = true
                });
                continue;
            }

            // 验证类型
            if (!IsValidType(fieldType))
            {
                _results.Add(new ReadResult { Error = $"不支持的类型 '{fieldType}' — 表:{tableName} 列:{col + 1} 文件:{Path.GetFileName(filePath)}" });
                return null;
            }

            td.Fields.Add(new FieldInfo
            {
                Name = fieldName,
                Type = NormalizeType(fieldType),
                Comment = table.Rows[DESC_ROW][col].ToString().Trim(),
                IsComment = false
            });
        }

        // ---- 解析数据行 ----
        for (int row = FIRST_DATA_ROW; row < table.Rows.Count; row++)
        {
            var dataRow = new List<string>();
            bool hasPrimaryKey = false;

            for (int col = 0; col < td.Fields.Count; col++)
            {
                if (td.Fields[col].IsComment)
                {
                    dataRow.Add(""); // 占位
                    continue;
                }

                var cellValue = table.Rows[row][col].ToString();
                // 清理换行和首尾空格
                cellValue = cellValue.Replace("\n", "").Replace("\r", "").Trim();

                // 第一列是主键，不能为空
                if (col == 0 && !string.IsNullOrEmpty(cellValue))
                {
                    hasPrimaryKey = true;
                }

                dataRow.Add(cellValue);
            }

            // 如果第一列为空，说明是空行，跳过
            if (!hasPrimaryKey)
            {
                // 检查是否整行都是空的
                bool allEmpty = true;
                foreach (var val in dataRow)
                {
                    if (!string.IsNullOrEmpty(val)) { allEmpty = false; break; }
                }
                if (allEmpty) continue;

                // 第一列为空但其他列有值 → 报错
                _results.Add(new ReadResult
                {
                    Error = $"表 {tableName} 第{row + 2}行缺少主键（第一列不能为空）。文件: {Path.GetFileName(filePath)}"
                });
                return null;
            }

            td.Rows.Add(dataRow);
        }

        if (td.Rows.Count == 0)
        {
            Debug.LogWarning($"[ExcelExporter] 表 {tableName} 没有数据行。文件: {Path.GetFileName(filePath)}");
            return null;
        }

        return td;
    }


    // ==================== 代码生成 ====================

    /// <summary>
    /// 生成完整的CS文件内容：包含 XxxData 静态类和 XxxEntity 数据类
    /// </summary>
    private static string GenerateClassCode(TableData td)
    {
        var sb = new StringBuilder();

        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using UnityEngine;");
        sb.AppendLine();
        sb.AppendLine("namespace Game.Config");
        sb.AppendLine("{");

        // ---- Data类 ----
        sb.AppendLine($"    public class {td.DataClassName}");
        sb.AppendLine("    {");
        sb.AppendLine();
        sb.AppendLine($"        static {td.DataClassName}()");
        sb.AppendLine("        {");

        // 静态构造函数体：初始化字典 + 实例化所有实体
        sb.AppendLine($"            entityDic = new Dictionary<{td.KeyFieldType}, {td.EntityClassName}>({td.Rows.Count});");

        for (int i = 0; i < td.Rows.Count; i++)
        {
            var row = td.Rows[i];
            var entityName = "e" + i;

            // 构造函数参数
            var paramSb = new StringBuilder();
            // 预计算最后一个非注释字段的索引（修复：避免注释列在末尾时产生多余逗号）
            int lastNonCommentIdx = -1;
            for (int k = td.Fields.Count - 1; k >= 0; k--)
            {
                if (!td.Fields[k].IsComment) { lastNonCommentIdx = k; break; }
            }

            for (int j = 0; j < td.Fields.Count; j++)
            {
                if (td.Fields[j].IsComment) continue;

                var value = ApplyDefaultValue(row[j], td.Fields[j].Type);
                var codeValue = GetFieldCode(value, td.Fields[j].Type, td.Fields[j].Name);

                // 多语言字段：_en后缀的逗号用中文逗号替换
                if (td.Fields[j].Name.Contains("_en"))
                {
                    codeValue = codeValue.Replace("，", ",");
                }

                paramSb.Append(codeValue);
                if (j < lastNonCommentIdx)
                    paramSb.Append(",");
            }

            sb.AppendLine($"            {td.EntityClassName} {entityName} = new {td.EntityClassName}({paramSb});");
            sb.AppendLine($"            entityDic.Add({entityName}.{td.KeyFieldName}, {entityName});");
        }

        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine($"        public static Dictionary<{td.KeyFieldType}, {td.EntityClassName}> all");
        sb.AppendLine("        {");
        sb.AppendLine("            get { return entityDic; }");
        sb.AppendLine("        }");
        sb.AppendLine($"        static Dictionary<{td.KeyFieldType}, {td.EntityClassName}> entityDic;");
        sb.AppendLine();

        // Get方法
        sb.AppendLine($"        public static {td.EntityClassName} Get({td.KeyFieldType} keyID)");
        sb.AppendLine("        {");
        sb.AppendLine("            if (entityDic != null && entityDic.TryGetValue(keyID, out var entity))");
        sb.AppendLine("            {");
        sb.AppendLine("                return entity;");
        sb.AppendLine("            }");
        sb.AppendLine("            return null;");
        sb.AppendLine("        }");

        sb.AppendLine("    }");
        sb.AppendLine();

        // ---- Entity类 ----
        sb.AppendLine($"    public class {td.EntityClassName}");
        sb.AppendLine("    {");

        // 字段声明
        for (int i = 0; i < td.Fields.Count; i++)
        {
            if (td.Fields[i].IsComment) continue;

            var field = td.Fields[i];

            // 多语言支持：检查是否存在同名+_en或+_tw列
            bool hasEn = td.HasField(field.Name + "_en");
            bool hasTw = td.HasField(field.Name + "_tw");

            if (!hasEn && !hasTw)
            {
                // 普通字段
                sb.AppendLine($"\t\tpublic {field.Type} {field.Name};//{field.Comment}");
            }
            else
            {
                // 多语言字段：生成 _cn 后缀字段 + 属性
                sb.AppendLine($"\t\tpublic {field.Type} {field.Name}_cn;//{field.Comment}");
                // 属性根据 LanguageType 返回不同语言的值
                sb.AppendLine($"\t\tpublic {field.Type} {field.Name}");
                sb.AppendLine("\t\t{");
                sb.AppendLine("\t\t\tget");
                sb.AppendLine("\t\t\t{");
                sb.AppendLine($"\t\t\t\tif (GlobalConfig.LanguageType == 0) return {field.Name}_cn;");
                sb.AppendLine($"\t\t\t\telse if (GlobalConfig.LanguageType == 1) return {field.Name}_tw;");
                sb.AppendLine($"\t\t\t\telse if (GlobalConfig.LanguageType == 2) return {field.Name}_en;");
                sb.AppendLine("\t\t\t\telse return null;");
                sb.AppendLine("\t\t\t}");
                sb.AppendLine("\t\t}");
            }
        }

        sb.AppendLine();
        sb.AppendLine($"        public {td.EntityClassName}(){{}}");

        // 带参构造函数
        sb.Append($"        public {td.EntityClassName}(");
        for (int i = 0; i < td.Fields.Count; i++)
        {
            if (td.Fields[i].IsComment) continue;

            var field = td.Fields[i];
            bool hasEn = td.HasField(field.Name + "_en");
            bool hasTw = td.HasField(field.Name + "_tw");

            if (hasEn || hasTw)
            {
                sb.Append($"{field.Type} {field.Name}_cn");
            }
            else
            {
                sb.Append($"{field.Type} {field.Name}");
            }

            // 检查是否是最后一个非注释字段
            bool isLast = true;
            for (int k = i + 1; k < td.Fields.Count; k++)
            {
                if (!td.Fields[k].IsComment) { isLast = false; break; }
            }
            if (!isLast) sb.Append(",");
        }
        sb.AppendLine("){");

        // 赋值语句
        for (int i = 0; i < td.Fields.Count; i++)
        {
            if (td.Fields[i].IsComment) continue;

            var field = td.Fields[i];
            bool hasEn = td.HasField(field.Name + "_en");
            bool hasTw = td.HasField(field.Name + "_tw");

            if (hasEn || hasTw)
            {
                sb.AppendLine($"            this.{field.Name}_cn = {field.Name}_cn;");
            }
            else
            {
                sb.AppendLine($"            this.{field.Name} = {field.Name};");
            }
        }

        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("}");

        return sb.ToString();
    }

    /// <summary>
    /// 生成 GlobalConfig.cs（全局配置，含多语言类型）
    /// </summary>
    private static string GenerateGlobalConfig()
    {
        return "namespace Game.Config\r\n" +
               "{\r\n" +
               "    public class GlobalConfig\r\n" +
               "    {\r\n" +
               "        public static int LanguageType=0; // 0=简中 1=繁中 2=英文\r\n" +
               "    }\r\n" +
               "}";
    }


    // ==================== 字段值代码生成 ====================

    /// <summary>
    /// 为空值填充默认值
    /// </summary>
    private static string ApplyDefaultValue(string input, string fieldType)
    {
        if (string.IsNullOrEmpty(input))
        {
            switch (fieldType)
            {
                case "int":
                case "long":
                case "float":
                    return "0";
                case "bool":
                    return "false";
                case "string":
                case "json":
                    return "null";
                default:
                    // 数组类型
                    if (fieldType.Contains("[]"))
                        return "null";
                    return "null";
            }
        }
        return input;
    }

    /// <summary>
    /// 将Excel单元格值转换为C#代码字面量
    /// </summary>
    private static string GetFieldCode(string input, string fieldType, string fieldName)
    {
        var sb = new StringBuilder();

        if (fieldType == "string" || fieldType == "json")
        {
            if (input == "null")
            {
                sb.Append("null");
            }
            else
            {
                // 使用verbatim字符串（@"..."），引号转义为双引号
                // 修复原版bug：原版对含\n的值用了非verbatim字符串但用了verbatim转义规则
                sb.Append("@\"" + input.Replace("\"", "\"\"") + "\"");
            }
        }
        else if (fieldType == "float")
        {
            // float需要f后缀
            if (input == "0")
                sb.Append("0f");
            else
                sb.Append(input + "f");
        }
        else if (fieldType.Contains("[]"))
        {
            if (input == "null")
            {
                sb.Append("null");
            }
            else if (fieldType == "string[]")
            {
                // string[] → new string[]{"a","b","c"}
                var elements = input.Split(',');
                sb.Append("new string[]{");
                for (int i = 0; i < elements.Length; i++)
                {
                    sb.Append("@\"" + elements[i].Replace("\"", "\"\"") + "\"");
                    if (i < elements.Length - 1) sb.Append(",");
                }
                sb.Append("}");
            }
            else if (fieldType == "float[]")
            {
                // float[] → new float[]{1f,2f,3f}
                var elements = input.Split(',');
                sb.Append("new float[]{");
                for (int i = 0; i < elements.Length; i++)
                {
                    sb.Append(elements[i].Trim() + "f");
                    if (i < elements.Length - 1) sb.Append(",");
                }
                sb.Append("}");
            }
            else if (fieldType == "int[]" || fieldType == "long[]")
            {
                // int[]/long[] → new int[]{1,2,3}
                sb.Append($"new {fieldType}{{{input}}}");
            }
            else if (fieldType == "bool[]")
            {
                var elements = input.Split(',');
                sb.Append("new bool[]{");
                for (int i = 0; i < elements.Length; i++)
                {
                    var v = elements[i].Trim();
                    if (v == "真" || v.ToLower() == "true")
                        sb.Append("true");
                    else
                        sb.Append("false");
                    if (i < elements.Length - 1) sb.Append(",");
                }
                sb.Append("}");
            }
            else
            {
                // 未知数组类型，尝试通用处理
                sb.Append($"new {fieldType}{{{input}}}");
            }
        }
        else if (fieldType == "bool")
        {
            if (input == "真" || input.ToLower() == "true")
                sb.Append("true");
            else
                sb.Append("false");
        }
        else
        {
            // int, long 等直接输出
            sb.Append(input);
        }

        return sb.ToString();
    }


    // ==================== 类型系统 ====================

    private static void InitTypeMaps()
    {
        // 基础类型
        _typeMap["int"] = true;
        _typeMap["long"] = true;
        _typeMap["float"] = true;
        _typeMap["string"] = true;
        _typeMap["bool"] = true;
        _typeMap[""] = true;
        // 别名类型（NormalizeType 会将它们转为基础类型）
        _typeMap["json"] = true;     // json → string
        _typeMap["string"] = true;   // String → string
    }

    private static bool IsValidType(string type)
    {
        if (string.IsNullOrEmpty(type)) return true;

        // 检查是否是注释
        if (type == "注释") return true;

        // 转小写检查基础类型
        var lower = type.ToLower();

        // 直接匹配（含别名）
        if (_typeMap.ContainsKey(lower)) return true;

        // 数组类型：去掉[]后检查
        if (lower.Contains("[]"))
        {
            var baseType = lower.Replace("[]", "");
            if (_typeMap.ContainsKey(baseType)) return true;
        }

        return false;
    }

    /// <summary>
    /// 标准化类型名称：json→string, String→string
    /// </summary>
    private static string NormalizeType(string type)
    {
        if (string.IsNullOrEmpty(type)) return type;

        var lower = type.ToLower();
        if (lower == "json") return "string";
        if (type == "String") return "string";

        // 数组类型标准化
        if (lower.Contains("[]"))
        {
            var baseType = lower.Replace("[]", "");
            if (baseType == "json") return "string[]";
            // 保持原始大小写但确保基础类型正确
            return type.ToLower();
        }

        return lower;
    }


    // ==================== 内部数据结构 ====================

    private static readonly List<string> _excelFiles = new List<string>();
    private static readonly ConcurrentDictionary<string, DataSet> _dataSets = new ConcurrentDictionary<string, DataSet>();
    private static readonly List<ReadResult> _results = new List<ReadResult>();
    private static readonly Dictionary<string, bool> _typeMap = new Dictionary<string, bool>();

    /// <summary>
    /// 表数据：包含字段定义和数据行
    /// </summary>
    private class TableData
    {
        public string ExcelName;
        public string DataClassName;
        public string EntityClassName;
        public List<FieldInfo> Fields = new List<FieldInfo>();
        public List<List<string>> Rows = new List<List<string>>();

        /// <summary> 主键字段类型（第一个非注释字段的类型）</summary>
        public string KeyFieldType
        {
            get
            {
                foreach (var f in Fields)
                    if (!f.IsComment) return f.Type;
                return "int";
            }
        }

        /// <summary> 主键字段名（第一个非注释字段的名字）</summary>
        public string KeyFieldName
        {
            get
            {
                foreach (var f in Fields)
                    if (!f.IsComment) return f.Name;
                return "id";
            }
        }

        public bool HasField(string name)
        {
            foreach (var f in Fields)
                if (f.Name == name) return true;
            return false;
        }
    }

    /// <summary>
    /// 字段信息
    /// </summary>
    private class FieldInfo
    {
        public string Name;     // 字段英文名
        public string Type;     // C#类型
        public string Comment;  // 字段描述
        public bool IsComment;  // 是否是注释列（跳过）
    }

    /// <summary>
    /// 读取结果：一个文件对应一个结果
    /// </summary>
    private class ReadResult
    {
        public string OutputPath;
        public string Content;
        public string Error;

        public bool IsValid => string.IsNullOrEmpty(Error);
    }
}
