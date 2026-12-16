using System.IO;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

/// <summary>
/// tb_docs.xml 运行时文档守卫（保障配置Inspector的中文标签/悬停提示持续可用）：
/// Assets/csc.rsp 的 -doc 参数会作用于全部预定义程序集，而Unity重编译时Editor程序集总在运行时程序集之后编译，
/// 导致 tb_docs.xml 最终总是被覆盖成Editor程序集的文档（不含TBGame运行时配置字段的注释）。
/// 本守卫在 Assembly-CSharp 编译完成时立即备份刚生成的运行时文档（Assets/Editor/tb_docs_runtime.xml），
/// 在Editor程序集编译完成或域重载后用备份还原 tb_docs.xml，保证其中始终是运行时程序集的文档；
/// 备份缺失（首次接入）时需手动生成一次运行时文档：
/// dotnet build Assembly-CSharp.csproj -p:DocumentationFile=Assets\tb_docs.xml --no-incremental
/// </summary>
[InitializeOnLoad]
public static class TBDocsGuard
{
    private const string DocPath = "Assets/tb_docs.xml";
    private const string BackupPath = "Assets/Editor/tb_docs_runtime.xml";

    //运行时程序集名（只有它的文档才包含配置字段与枚举成员的中文注释）
    private const string RuntimeAssembly = "Assembly-CSharp";

    static TBDocsGuard()
    {
        CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompilationFinished;
        //域重载后立即校正一次（Editor程序集编译发生在域重载前 文件此刻可能刚被覆盖）
        Fix();
    }

    //单个程序集编译完成：运行时程序集刚写完文档→立即备份；Editor程序集编译完→文档已被覆盖 用备份还原
    private static void OnAssemblyCompilationFinished(string assemblyPath, CompilerMessage[] messages)
    {
        string assemblyName = Path.GetFileNameWithoutExtension(assemblyPath);
        if (assemblyName == RuntimeAssembly)
            Fix();
        else if (assemblyName == RuntimeAssembly + "-Editor")
            Fix();
    }

    //校正文档文件：内容是运行时文档→留存备份；否则用备份还原（备份缺失时不处理 等待下次运行时程序集编译）
    private static void Fix()
    {
        if (!File.Exists(DocPath))
            return;
        if (ReadAssemblyName(DocPath) == RuntimeAssembly)
        {
            File.Copy(DocPath, BackupPath, true);
            return;
        }
        if (File.Exists(BackupPath))
            File.Copy(BackupPath, DocPath, true);
    }

    //读取文档头部的程序集名（固定结构 <doc><assembly><name>xxx</name> 轻量逐行读取 不整文件解析XML）
    private static string ReadAssemblyName(string path)
    {
        try
        {
            using (StreamReader reader = new StreamReader(path))
            {
                for (int i = 0; i < 8 && !reader.EndOfStream; ++i)
                {
                    string line = reader.ReadLine().Trim();
                    if (line.StartsWith("<name>") && line.EndsWith("</name>"))
                        return line.Substring(6, line.Length - 13);
                }
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[配置提示] 读取文档程序集名失败 {e.Message}");
        }
        return "";
    }
}
