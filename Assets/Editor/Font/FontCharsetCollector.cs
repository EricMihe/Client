using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using ExcelDataReader;
using UnityEditor;
using UnityEngine;

/// <summary>
/// TMP字体汉字字符集收集工具
///
/// 背景:
///   思源宋体 SDF 是动态字体资源且图集只有1024×1024（90pt下一个汉字约占100×100px），
///   图集塞满后新出现的汉字无法生成，TMP会报"character was not found"警告并用空格替换。
///   中文项目的推荐做法是预生成静态字符集：先用本工具扫描全项目文本收集去重汉字，
///   再用 Window → TextMeshPro → Font Asset Creator 的 Characters from File 模式生成字体。
///
/// 菜单项:
///   Tools/字体工具/收集汉字字符集 — 扫描项目文本与Excel配置表，输出去重后的字符集txt
///
/// 扫描范围:
///   Assets/Scripts、Assets/Resources、Assets/Scenes、Assets/Test 下的文本文件（cs/json/txt/csv/asset/prefab/unity）
///   项目根目录 Excel/ 下的所有xlsx配置表（复用导表工具的ExcelDataReader）
///
/// 输出:
///   Assets/Editor/Font/汉字字符集.txt（单行 供Font Asset Creator的Characters from File使用）
/// </summary>
public static class FontCharsetCollector
{
    // ==================== 路径常量 ====================

    /// <summary>要扫描的Assets子目录（相对Assets）</summary>
    private static readonly string[] ScanDirs = { "Scripts", "Resources", "Scenes", "Test" };

    /// <summary>按文本方式扫描的扩展名</summary>
    private static readonly string[] TextExtensions = { ".cs", ".json", ".txt", ".csv", ".asset", ".prefab", ".unity" };

    /// <summary>Excel输入目录（与ExcelExporterMenu一致：项目根目录/Excel/）</summary>
    private static string ExcelInputPath => Application.dataPath + "/../Excel/";

    /// <summary>字符集输出文件</summary>
    private static string OutputPath => Application.dataPath + "/Editor/Font/汉字字符集.txt";

    /// <summary>GB2312常用汉字表（L1一级3760字 + L2二级3008字 由gen_common_charset*.ps1生成 存在则自动合并 保障未用到的常用字不缺）</summary>
    private static readonly string[] CommonHanziPaths =
    {
        Application.dataPath + "/Editor/Font/CommonHanzi_GB2312L1.txt",
        Application.dataPath + "/Editor/Font/CommonHanzi_GB2312L2.txt",
    };

    // YAML序列化会把非ASCII字符写成\uXXXX转义 需要解码回来
    private static readonly Regex EscapeRegex = new Regex(@"\\u([0-9a-fA-F]{4})", RegexOptions.Compiled);

    // ==================== 菜单项 ====================

    [MenuItem("Tools/字体工具/收集汉字字符集")]
    public static void Collect()
    {
        if (Application.isPlaying)
        {
            Debug.LogError("[FontCharset] 请先停止运行游戏，再执行收集。");
            return;
        }

        var charset = new HashSet<char>();

        // 1. 扫描文本文件
        foreach (var dir in ScanDirs)
        {
            string fullDir = Path.Combine(Application.dataPath, dir);
            if (!Directory.Exists(fullDir)) continue;

            foreach (var file in Directory.EnumerateFiles(fullDir, "*.*", SearchOption.AllDirectories))
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (System.Array.IndexOf(TextExtensions, ext) < 0) continue;
                CollectFromText(File.ReadAllText(file), charset);
            }
        }

        // 2. 扫描Excel配置表
        if (Directory.Exists(ExcelInputPath))
        {
            foreach (var file in Directory.EnumerateFiles(ExcelInputPath, "*.xlsx", SearchOption.AllDirectories))
            {
                CollectFromExcel(file, charset);
            }
        }

        // 3. 合并GB2312常用汉字表（L1一级+L2二级 项目文本没写到但日常会用到的字 避免以后新增文案缺字）
        int projectOnly = charset.Count;
        int commonAdded = 0;
        foreach (var hanziPath in CommonHanziPaths)
        {
            if (!File.Exists(hanziPath))
            {
                Debug.LogWarning($"[FontCharset] 未找到常用汉字表 {hanziPath}，已跳过。");
                continue;
            }
            foreach (char c in File.ReadAllText(hanziPath))
            {
                if (ShouldInclude(c) && charset.Add(c)) ++commonAdded;
            }
        }

        // 4. 排序输出（单行 TMP Font Asset Creator按文件内容取字符）
        var sorted = new List<char>(charset);
        sorted.Sort();

        string outDir = Path.GetDirectoryName(OutputPath);
        if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);
        File.WriteAllText(OutputPath, new string(sorted.ToArray()), Encoding.UTF8);

        AssetDatabase.Refresh();
        Debug.Log($"[FontCharset] 收集完成：共 {sorted.Count} 个字符（项目文本 {projectOnly} + 常用字补充 {commonAdded}），已输出到 Assets/Editor/Font/汉字字符集.txt\n" +
                  "下一步：Window → TextMeshPro → Font Asset Creator，Character Set 选 Characters from File，\n" +
                  "Character Sequence 选该txt，建议 Atlas 4096×4096 + Multi Atlas Textures，生成后覆盖保存字体SDF。");
    }

    // ==================== 收集实现 ====================

    /// <summary>
    /// 从一段文本中收集字符：直接出现的CJK/标点 + YAML的\uXXXX转义
    /// </summary>
    private static void CollectFromText(string text, HashSet<char> charset)
    {
        // 直接出现的字符
        foreach (char c in text)
        {
            if (ShouldInclude(c)) charset.Add(c);
        }

        // \uXXXX转义（prefab/asset等YAML里中文常被转义存储）
        foreach (Match m in EscapeRegex.Matches(text))
        {
            char c = (char)System.Convert.ToUInt16(m.Groups[1].Value, 16);
            if (ShouldInclude(c)) charset.Add(c);
        }
    }

    /// <summary>
    /// 字符收录规则：基础ASCII + 常用标点 + CJK汉字（含扩展A）+ 全角符号
    /// </summary>
    private static bool ShouldInclude(char c)
    {
        if (c >= 0x20 && c <= 0x7E) return true;          // 基础ASCII可打印字符
        if (c >= 0x2000 && c <= 0x206F) return true;      // 常用标点（— … “” ‘’）
        if (c >= 0x3000 && c <= 0x303F) return true;      // CJK标点（、。《》〈〉）
        if (c >= 0x3400 && c <= 0x4DBF) return true;      // CJK扩展A
        if (c >= 0x4E00 && c <= 0x9FFF) return true;      // CJK统一汉字
        if (c >= 0xFF00 && c <= 0xFFEF) return true;      // 全角符号（！？：）
        return false;
    }

    /// <summary>
    /// 从单个xlsx收集所有单元格文本
    /// </summary>
    private static void CollectFromExcel(string filePath, HashSet<char> charset)
    {
        try
        {
            using (var stream = File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = ExcelReaderFactory.CreateReader(stream))
            {
                do
                {
                    while (reader.Read())
                    {
                        for (int i = 0; i < reader.FieldCount; ++i)
                        {
                            string cell = reader.GetValue(i) as string;
                            if (!string.IsNullOrEmpty(cell)) CollectFromText(cell, charset);
                        }
                    }
                } while (reader.NextResult());
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[FontCharset] 读取Excel失败（已跳过）: {filePath}\n{e.Message}");
        }
    }
}
