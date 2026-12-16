using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using UnityEngine;

/// <summary>
/// 配置中文注释缓存：读取编译输出的XML文档（Assets/tb_docs.xml 由 Assets/csc.rsp 的 -doc 参数生成），
/// 建立"字段名 → 中文说明"与"类型名.成员名 → 中文说明"（枚举成员）两套映射，
/// 供配置SO的Inspector自动给字段挂中文悬停提示、并把字段标签与枚举下拉项显示为中文短标签；
/// 注释来源就是代码里的 /// summary（与代码天然同步），新增字段补上注释即自动生效；
/// 文档文件不存在（未重新编译）时退化为英文标签与无提示 不影响编辑
/// </summary>
public static class TBConfigDocCache
{
    private const string DocPath = "Assets/tb_docs.xml";

    //字段名 → 中文说明（全局兑底：重名字段取首个 各配置类中 id/name/tips 等通用字段语义一致时可接受；
    //精确查询走下方 typeMemberDocs 的"类型名.字段名"映射 避免不同配置类的重名字段标签互相串掉）
    private static Dictionary<string, string> fieldDocs;

    //"类型名.成员名" → 中文说明（枚举成员与普通字段共用的类型限定映射 供重名字段各查各的注释）
    private static Dictionary<string, string> typeMemberDocs;

    //上次成功加载时文档文件的写入时间（文件更新后自动重载 反映最新注释）
    private static System.DateTime loadedTime;

    //最近一次判定为非运行时文档时的写入时间（同一内容不重复解析 见EnsureLoaded）
    private static System.DateTime rejectedTime;

    /// <summary>取字段的中文说明（全局按字段名查找 查不到返回空）</summary>
    public static string GetFieldSummary(string fieldName)
    {
        EnsureLoaded();
        if (fieldDocs != null && fieldDocs.TryGetValue(fieldName, out string summary))
            return summary;
        return "";
    }

    /// <summary>
    /// 取字段的中文说明（类型限定版）：优先按"类型名.字段名"精确匹配，
    /// 让不同配置类的重名字段各显示各的注释（修复切换页签后标签还是上一个配置类的）；
    /// 类型未知或未命中时回退全局字段名匹配（id/name/tips等通用字段语义一致时兑底）
    /// </summary>
    /// <param name="typeName">字段所属配置类型名（不带命名空间 如StatusConfig 传null/空则等价于全局查找）</param>
    /// <param name="fieldName">字段英文名</param>
    public static string GetFieldSummary(string typeName, string fieldName)
    {
        EnsureLoaded();
        if (typeMemberDocs != null && !string.IsNullOrEmpty(typeName)
            && typeMemberDocs.TryGetValue($"{typeName}.{fieldName}", out string own))
            return own;
        return GetFieldSummary(fieldName);
    }

    /// <summary>取枚举成员的中文说明（按"类型名.成员名"查找 查不到返回空）</summary>
    public static string GetEnumMemberSummary(string enumTypeName, string memberName)
    {
        EnsureLoaded();
        if (typeMemberDocs != null && typeMemberDocs.TryGetValue($"{enumTypeName}.{memberName}", out string summary))
            return summary;
        return "";
    }

    /// <summary>取字段的中文短标签（从注释首段截取 供Inspector字段标签显示 查不到返回空）</summary>
    public static string GetFieldLabel(string fieldName) => MakeLabel(GetFieldSummary(fieldName));

    /// <summary>取字段的中文短标签（类型限定版 同GetFieldSummary(typeName, fieldName)的重名隔离）</summary>
    public static string GetFieldLabel(string typeName, string fieldName) => MakeLabel(GetFieldSummary(typeName, fieldName));

    /// <summary>取枚举成员的中文短标签（供枚举下拉项显示 查不到返回空）</summary>
    public static string GetEnumMemberLabel(string enumTypeName, string memberName) => MakeLabel(GetEnumMemberSummary(enumTypeName, memberName));

    //从完整说明截取短标签：取首个分隔符之前的部分 超长再截断（完整说明保留在悬停提示中）
    //分隔符：（( ，, 。 ：: ；;（用Unicode转义书写 避免源文件编码差异导致匹配失效）
    private static string MakeLabel(string summary)
    {
        if (string.IsNullOrEmpty(summary))
            return "";
        const string delimiters = "\uFF08(\uFF0C,\u3002\uFF1A:\uFF1B;";
        int cut = summary.Length;
        for (int i = 0; i < summary.Length; ++i)
        {
            if (delimiters.IndexOf(summary[i]) >= 0)
            {
                cut = i;
                break;
            }
        }
        string label = summary.Substring(0, cut).Trim();
        const int maxLabelLength = 14;
        if (label.Length > maxLabelLength)
            label = label.Substring(0, maxLabelLength);
        return label;
    }

    private static void EnsureLoaded()
    {
        string fullPath = Path.GetFullPath(DocPath);
        if (!File.Exists(fullPath))
        {
            fieldDocs = null;
            typeMemberDocs = null;
            return;
        }
        System.DateTime writeTime = File.GetLastWriteTime(fullPath);
        if (fieldDocs != null && writeTime == loadedTime)
            return;
        if (writeTime == rejectedTime)
            return;

        try
        {
            XDocument doc = XDocument.Load(fullPath);
            //校验文档归属：只认运行时程序集的文档；被Editor编译覆盖时（见TBDocsGuard）保持现有缓存等待守卫还原后重载
            XElement assemblyName = doc.Element("doc")?.Element("assembly")?.Element("name");
            if (assemblyName == null || assemblyName.Value != "Assembly-CSharp")
            {
                rejectedTime = writeTime;
                return;
            }

            fieldDocs = new Dictionary<string, string>();
            typeMemberDocs = new Dictionary<string, string>();
            loadedTime = writeTime;
            foreach (XElement member in doc.Descendants("member"))
            {
                XAttribute nameAttr = member.Attribute("name");
                if (nameAttr == null || !nameAttr.Value.StartsWith("F:"))
                    continue;
                int dot = nameAttr.Value.LastIndexOf('.');
                if (dot < 0 || dot == nameAttr.Value.Length - 1)
                    continue;
                string fieldName = nameAttr.Value.Substring(dot + 1);
                //类型名（去命名空间 如 F:TBGame.E_ActionCategory.Skill → E_ActionCategory）
                string typePart = nameAttr.Value.Substring(2, dot - 2);
                int typeDot = typePart.LastIndexOf('.');
                string typeName = typeDot >= 0 ? typePart.Substring(typeDot + 1) : typePart;
                XElement summary = member.Element("summary");
                if (summary == null)
                    continue;
                string text = CleanSummary(summary.Value);
                if (text.Length == 0)
                    continue;
                if (!fieldDocs.ContainsKey(fieldName))
                    fieldDocs[fieldName] = text;
                string typeMemberKey = $"{typeName}.{fieldName}";
                if (!typeMemberDocs.ContainsKey(typeMemberKey))
                    typeMemberDocs[typeMemberKey] = text;
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[配置提示] 解析文档缓存失败 {e.Message}");
            fieldDocs = new Dictionary<string, string>();
            typeMemberDocs = new Dictionary<string, string>();
        }
    }

    //XML注释原文带缩进与换行 压平成单行纯文本（保留换行语义为空格分隔）
    private static string CleanSummary(string raw)
    {
        string[] lines = raw.Split('\n');
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        for (int i = 0; i < lines.Length; ++i)
        {
            string line = lines[i].Trim();
            if (line.Length == 0)
                continue;
            if (sb.Length > 0)
                sb.Append(' ');
            sb.Append(line);
        }
        return sb.ToString();
    }
}
