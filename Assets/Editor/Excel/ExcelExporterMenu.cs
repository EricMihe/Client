using System;
using System.IO;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using Process = System.Diagnostics.Process;

/// <summary>
/// Excel导表工具 - Unity编辑器菜单入口
///
/// 菜单项:
///   Tools/Excel导表/刷新配置脚本  — 扫描Excel/下的xlsx，生成C#配置类；移除的xlsx对应的CS也会被清理
///   Tools/Excel导表/打开Excel目录  — 在文件管理器中打开Excel目录
///   Tools/Excel导表/显示输出目录   — 在Project窗口中高亮定位到输出目录
///
/// 路径配置:
///   输入: 项目根目录/Excel/        (Application.dataPath + "/../Excel/")  — Assets目录外，不会被Unity打包
///   输出: Assets/Scripts/Hotfix/ExcelConfig/  (Application.dataPath + "/Scripts/Hotfix/ExcelConfig/")
/// </summary>
public static class ExcelExporterMenu
{
    // ==================== 路径常量 ====================

    /// <summary>Excel输入目录（项目根目录/Excel/，Assets同级，不会被Unity导入和打包）</summary>
    public static string ExcelInputPath => Application.dataPath + "/../Excel/";

    /// <summary>CS输出目录（Assets/Scripts/Hotfix/ExcelConfig/）</summary>
    public static string OutputPath => Application.dataPath + "/Scripts/Hotfix/ExcelConfig/";


    // ==================== 菜单项 ====================

    [MenuItem("Tools/Excel导表/刷新配置脚本")]
    public static void Build()
    {
        // 运行时禁止执行
        if (Application.isPlaying)
        {
            Debug.LogError("[ExcelExporter] 请先停止运行游戏，再执行导表。");
            return;
        }

        // 正在编译时禁止执行
        if (EditorApplication.isCompiling)
        {
            Debug.LogError("[ExcelExporter] 请等待当前编译完成后再执行导表。");
            return;
        }

        // 提示用户关闭Excel（不强制杀进程）
        TryCloseExcelProcesses();

        // 检查输入目录
        if (!Directory.Exists(ExcelInputPath))
        {
            Debug.LogError($"[ExcelExporter] Excel目录不存在: {ExcelInputPath}" +
                            "请创建 Assets/Excel/ 目录并放入xlsx配置表。");
            // 自动创建目录
            Directory.CreateDirectory(ExcelInputPath);
            Debug.Log("[ExcelExporter] 已自动创建 Assets/Excel/ 目录，请将xlsx文件放入其中。");
            return;
        }

        // 检查输出目录
        var outputDir = OutputPath;
        if (!Directory.Exists(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        Debug.Log("[ExcelExporter] 开始导表...");

        // 执行导表
        bool success = ExcelExporter.Start(ExcelInputPath, outputDir);

        if (success)
        {
            Debug.Log("[ExcelExporter] 导表完成，开始重新编译脚本...");

            // 注册编译完成回调（修复原版回调泄漏bug：使用命名方法，编译后自动注销）
            CompilationPipeline.compilationFinished -= OnCompilationFinished;
            CompilationPipeline.compilationFinished += OnCompilationFinished;

            // 触发重新编译
            CompilationPipeline.RequestScriptCompilation();
        }
    }

    [MenuItem("Tools/Excel导表/打开Excel目录")]
    public static void OpenExcelFolder()
    {
        // 规范化路径，将..解析为绝对路径
        var path = Path.GetFullPath(ExcelInputPath);
        if (!Directory.Exists(path))
        {
            Directory.CreateDirectory(path);
            Debug.Log($"[ExcelExporter] Excel目录不存在，已自动创建: {path}");
        }
        EditorUtility.RevealInFinder(path);
    }

    [MenuItem("Tools/Excel导表/显示输出目录")]
    public static void PingOutputFolder()
    {
        var path = OutputPath;
        if (!Directory.Exists(path))
        {
            Directory.CreateDirectory(path);
        }
        // 在Unity Project窗口中高亮定位到输出目录
        var assetPath = "Assets" + path.Substring(Application.dataPath.Length).Replace('\\', '/').TrimEnd('/');
        var folderObj = AssetDatabase.LoadMainAssetAtPath(assetPath);
        if (folderObj != null)
        {
            Selection.activeObject = folderObj;
            EditorGUIUtility.PingObject(folderObj.GetInstanceID());
        }
        else
        {
            Debug.LogWarning($"[ExcelExporter] 无法在Project窗口中定位: {assetPath}");
        }
    }


    // ==================== 编译回调 ====================

    /// <summary>
    /// 编译完成回调：刷新资源数据库 + 注销自身（修复原版回调泄漏bug）
    /// </summary>
    private static void OnCompilationFinished(object obj)
    {
        Debug.Log("[ExcelExporter] 脚本编译完成，已刷新资源数据库。");
        AssetDatabase.Refresh();

        // 注销回调，防止累积（原版每次Build2都会叠加一个新回调）
        CompilationPipeline.compilationFinished -= OnCompilationFinished;
    }


    // ==================== 进程管理 ====================

    /// <summary>
    /// 尝试关闭占用xlsx文件的Excel/WPS进程。
    /// 改进：先提示用户保存，而非直接杀进程。
    /// </summary>
    private static void TryCloseExcelProcesses()
    {
        var wpsProcs = Process.GetProcessesByName("wps");
        var excelProcs = Process.GetProcessesByName("excel");
        var etProcs = Process.GetProcessesByName("et"); // WPS表格进程名

        int total = wpsProcs.Length + excelProcs.Length + etProcs.Length;

        if (total > 0)
        {
            Debug.LogWarning($"[ExcelExporter] 检测到 {total} 个Excel/WPS进程正在运行。" +
                              "如果导表时出现文件读取失败，请先关闭Excel/WPS再重试。");
        }
    }
}
