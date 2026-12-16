using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TBGame;
using UnityEditor;
using UnityEngine;

/// <summary>
/// TB配置管理 编辑器窗口（ScriptableObject配置的通用管理界面）
/// 全部游戏配置统一在此增删改：左侧按类别分组（自动扫描TBConfigSO的全部派生类），中间条目列表，右侧内联编辑；
/// 每条配置是一个独立的.asset资产文件 按类别存放在 Assets/Resources/Configs/&lt;类别&gt;/ 子目录下
/// （也可在Project窗口右键 Create/TB配置/xxx 手动创建；建在配置目录外运行时不会加载 窗口会给警告）；
/// 运行时由 TBConfigAssetInstaller.Install 扫描安装（同ID覆盖TBDemoData的演示注册）；
/// 之后新增配置类型：在 ConfigSO 目录下照抄任一派生类文件新建一个.cs即可自动出现在本窗口
/// </summary>
public class TBConfigEditorWindow : EditorWindow
{
    //独立配置资产的根目录（各类别子目录在其下 运行时经 Resources/Configs 递归扫描加载）
    private const string ConfigFolder = "Assets/Resources/Configs";

    //当前列表中的全部配置条目（扫描配置目录下的全部独立资产 Project窗口手动增删时自动重扫）
    private readonly List<TBConfigSO> entries = new List<TBConfigSO>();

    //类别页签与各类别条目分组（扫描时构建 OnGUI直接绘制 避免每帧LINQ分配拖慢交互）
    private readonly List<string> cachedCategories = new List<string>();
    private readonly Dictionary<string, List<TBConfigSO>> categoryGroups = new Dictionary<string, List<TBConfigSO>>();

    //不在配置目录下的散落配置资产数量（Project窗口手动创建到别处时提示 运行时不会加载）
    private int orphanCount;

    //全部可新建的SO配置类型（TypeCache扫描TBConfigSO的派生类）
    private readonly List<Type> entryTypes = new List<Type>();

    //entryTypes对应的中文类别名（新建下拉与类别页签显示用 一一对应）
    private readonly List<string> entryCategories = new List<string>();
    //entryCategories的数组缓存（Popup参数用 避免OnGUI每帧ToArray分配）
    private string[] entryCategoriesArray = Array.Empty<string>();
    private int newTypeIndex;

    //当前类别页签（"全部"或某个CategoryName）与选中条目
    private string currentCategory = "全部";
    private TBConfigSO selectedEntry;
    private Editor entryEditor;

    private Vector2 categoryScroll;
    private Vector2 listScroll;
    private Vector2 inspectorScroll;

    //待落盘标记与最近改动时刻：拖动数字滑杆等连续编辑时改动逐帧触发，
    //不逐帧写盘 攒到停止改动后统一保存一次
    private bool saveQueued;
    private double lastChangeTime;

    //资产库变动待重扫标记（projectChanged节流用 见OnProjectChanged）
    private bool scanPending;

    [MenuItem("TB/配置管理")]
    public static void OpenWindow()
    {
        GetWindow<TBConfigEditorWindow>("TB配置管理");
    }

    private void OnEnable()
    {
        entryTypes.Clear();
        entryCategories.Clear();
        //TypeCache在脚本编译后即完成索引 派生类型可靠（每类一个文件 见TBConfigSO注释）
        entryTypes.AddRange(TypeCache.GetTypesDerivedFrom<TBConfigSO>()
            .Where(t => !t.IsAbstract)
            .OrderBy(t => t.Name));
        //提前缓存各类型的中文类别名（下拉/页签显示用 避免每帧重复创建临时实例）
        for (int i = 0; i < entryTypes.Count; ++i)
        {
            TBConfigSO temp = (TBConfigSO)ScriptableObject.CreateInstance(entryTypes[i]);
            entryCategories.Add(temp.CategoryName);
            DestroyImmediate(temp);
        }
        entryCategoriesArray = entryCategories.ToArray();
        //Project窗口里手动增删/移动配置资产或后台导入完成时自动重扫并重绘列表
        EditorApplication.projectChanged -= OnProjectChanged;
        EditorApplication.projectChanged += OnProjectChanged;
        ScanConfigAssets();
    }

    //资产库变动（后台导入完成/手动增删/移动）：合并延迟重扫
    //（导入风暴期间projectChanged高频触发 立即全量扫描会反复阻塞主线程造成窗口卡顿 推迟到资产库安定后扫一次）
    private void OnProjectChanged()
    {
        if (scanPending)
            return;
        scanPending = true;
        EditorApplication.update += DelayedRescan;
    }

    //等编译/资产更新结束再执行一次扫描（期间持续推迟 每帧开销极小）
    private void DelayedRescan()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            return;
        EditorApplication.update -= DelayedRescan;
        scanPending = false;
        ScanConfigAssets();
        Repaint();
    }

    private void OnDisable()
    {
        if (entryEditor != null)
            DestroyImmediate(entryEditor);
        entryEditor = null;
        EditorApplication.projectChanged -= OnProjectChanged;
        //注销可能还挂着的延迟重扫回调（避免指向已销毁窗口）
        EditorApplication.update -= DelayedRescan;
        scanPending = false;
        //关窗/域重载前兜底：立即落盘尚在防抖等待中的改动（正常路径停止编辑后已自动保存）
        FlushSaveNow();
    }

    private void OnGUI()
    {
        //运行游戏中提醒：注册进运行时的是SO内嵌的同一个POCO实例 此处修改立即影响运行中的游戏数据；
        //（修改仍会自动保存到磁盘 退出游戏后不会丢 但为避免误改影响测试 建议停止游戏后再编辑）
        if (Application.isPlaying)
            EditorGUILayout.HelpBox("正在运行游戏：此处修改会立即保存并直接影响运行中的游戏数据，建议停止游戏后再编辑。", MessageType.Warning);

        //散落在配置目录外的配置资产警告（运行时扫描不到它们）
        if (orphanCount > 0)
            EditorGUILayout.HelpBox($"检测到 {orphanCount} 个配置资产不在 {ConfigFolder} 目录下，运行时不会加载它们，请在Project窗口中将它们移动到该目录的对应类别子目录。", MessageType.Warning);

        DrawToolbar();
        // VN 使用整行工作区：类别 / 条目留在上方，不把多轨编辑器挤进右侧 Inspector。
        bool wideDialogue = selectedEntry is DialogueScriptConfigSO;
        EditorGUILayout.BeginHorizontal(wideDialogue ? new[] { GUILayout.Height(130f) } : Array.Empty<GUILayoutOption>());
        {
            DrawCategoryList();
            DrawEntryList();
            if (!wideDialogue)
                DrawInspector();
        }
        EditorGUILayout.EndHorizontal();
        if (wideDialogue)
            DrawInspector();
    }

    //扫描配置目录（含类别子目录）下全部独立配置资产；顺带统计目录外的散落配置（纯读操作不建目录）
    private void ScanConfigAssets()
    {
        entries.Clear();
        orphanCount = 0;
        string[] guids = AssetDatabase.FindAssets("t:TBConfigSO");
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path))
                continue;
            if (path.StartsWith(ConfigFolder + "/"))
            {
                TBConfigSO entry = AssetDatabase.LoadAssetAtPath<TBConfigSO>(path);
                if (entry != null)
                    entries.Add(entry);
            }
            else
                ++orphanCount;
        }
        //列表按类别再按ID排序（与窗口页签的浏览顺序一致）
        entries.Sort((a, b) =>
        {
            if (a.CategoryName != b.CategoryName)
                return string.CompareOrdinal(a.CategoryName, b.CategoryName);
            return a.RuntimeId.CompareTo(b.RuntimeId);
        });
        //构建类别页签与分组缓存（OnGUI直接绘制 不再每帧LINQ构建 条目多时拖慢交互）
        cachedCategories.Clear();
        categoryGroups.Clear();
        for (int i = 0; i < entries.Count; ++i)
        {
            TBConfigSO entry = entries[i];
            if (entry == null)
                continue;
            if (!categoryGroups.TryGetValue(entry.CategoryName, out List<TBConfigSO> group))
            {
                group = new List<TBConfigSO>();
                categoryGroups.Add(entry.CategoryName, group);
                cachedCategories.Add(entry.CategoryName);
            }
            group.Add(entry);
        }
        //尚无条目的类型类别也列出（方便切过去查看）
        for (int i = 0; i < entryCategories.Count; ++i)
        {
            if (!categoryGroups.ContainsKey(entryCategories[i]))
                cachedCategories.Add(entryCategories[i]);
        }
        //页签统一按类别名排序：无条目的类别曾固定追加在末尾 该类别创建第一条资产后会跳到排序位置
        //导致页签跳动 统一排序后顺序始终稳定不随条目增删变化
        cachedCategories.Sort(string.CompareOrdinal);
        //选中条目已被删除（Project窗口操作）时取消选中
        if (selectedEntry != null && !entries.Contains(selectedEntry))
            SelectEntry(null);
    }

    //确保配置根目录与类别子目录存在（写资产前调用 返回可直接CreateAsset的类别目录）
    private static string EnsureCategoryFolder(string categoryName)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(ConfigFolder))
            AssetDatabase.CreateFolder("Assets/Resources", "Configs");
        string folder = $"{ConfigFolder}/{categoryName}";
        if (!AssetDatabase.IsValidFolder(folder))
            AssetDatabase.CreateFolder(ConfigFolder, categoryName);
        return folder;
    }

    #region 工具栏

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        {
            //新建：类型下拉（中文类别名） + 新建按钮（选中哪一类就新建哪一类）
            if (entryTypes.Count > 0)
            {
                newTypeIndex = Mathf.Clamp(newTypeIndex, 0, entryTypes.Count - 1);
                newTypeIndex = EditorGUILayout.Popup(newTypeIndex, entryCategoriesArray, EditorStyles.toolbarPopup, GUILayout.Width(140f));
                if (GUILayout.Button("新建条目", EditorStyles.toolbarButton, GUILayout.Width(70f)))
                    CreateEntry(entryTypes[newTypeIndex]);
            }

            //删除选中条目
            using (new EditorGUI.DisabledScope(selectedEntry == null))
            {
                if (GUILayout.Button("删除选中", EditorStyles.toolbarButton, GUILayout.Width(70f)))
                    DeleteSelectedEntry();
            }

            GUILayout.FlexibleSpace();

            //手动保存兜底（正常编辑已自动落盘）
            if (GUILayout.Button("保存", EditorStyles.toolbarButton, GUILayout.Width(60f)))
            {
                if (selectedEntry != null)
                    EditorUtility.SetDirty(selectedEntry);
                AssetDatabase.SaveAssets();
            }
        }
        EditorGUILayout.EndHorizontal();
    }

    //新建一条独立配置资产（每条配置一个.asset 存放在类别子目录下）
    private void CreateEntry(Type type)
    {
        TBConfigSO entry = (TBConfigSO)ScriptableObject.CreateInstance(type);
        //自动分配该类别未占用的ID 避免新建后手填ID前资产重名
        AssignNextRuntimeId(entry);
        string folder = EnsureCategoryFolder(entry.CategoryName);
        string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{entry.CategoryName}_{entry.RuntimeId}.asset");
        AssetDatabase.CreateAsset(entry, path);
        AssetDatabase.SaveAssets();
        //同步等待导入完成再扫描（CreateAsset的导入是后台异步的 立即FindAssets会找不到刚建的资产）
        AssetDatabase.Refresh();
        ScanConfigAssets();
        SelectEntry(entry);
    }

    //给新条目分配该类别未占用的配置ID（按ID分段范围递增 见 Docs/配置与内容开发规范.md §2.1）
    private void AssignNextRuntimeId(TBConfigSO entry)
    {
        int rangeStart = GetIdRangeStart(entry.CategoryName);
        int rangeEnd = rangeStart + 999;
        int maxId = GetMaxIdInRange(entry.CategoryName, rangeStart, rangeEnd);
        int nextId = maxId > 0 ? maxId + 1 : rangeStart;
        if (nextId > rangeEnd)
        {
            Debug.LogWarning($"[TB配置] 类别「{entry.CategoryName}」的ID范围（{rangeStart}~{rangeEnd}）已用尽，请手动分配或扩展范围");
            nextId = rangeEnd;
        }
        //反射写入内嵌POCO的id字段（全部配置POCO均有id字段 反射不到时保持默认0由使用者手填）
        FieldInfo configField = entry.GetType().GetField("config");
        FieldInfo idField = configField?.FieldType.GetField("id");
        object poco = configField?.GetValue(entry);
        if (poco != null && idField != null)
            idField.SetValue(poco, nextId);
    }

    //根据配置类别名返回ID分段的起始值（与 Docs/配置与内容开发规范.md §2.1 保持一致）
    private static int GetIdRangeStart(string categoryName)
    {
        switch (categoryName)
        {
            case "单位":       return 10;
            case "行动":       return 1000;
            case "状态":       return 2000;
            case "装备":       return 3000;
            case "道具":       return 4000;
            case "房间":       return 5000;
            case "副本":       return 6000;
            case "商家":       return 7000;
            case "功能区":     return 10000;
            case "游戏事件":   return 20000;
            case "任务":       return 30000;
            case "剧本":       return 40000;
            case "场景交互物": return 50000;
            default:           return 1;
        }
    }

    //扫描同类别条目 返回指定ID范围内的最大ID（无条目时返回0）
    private int GetMaxIdInRange(string categoryName, int rangeStart, int rangeEnd)
    {
        int maxId = 0;
        for (int i = 0; i < entries.Count; ++i)
        {
            if (entries[i] != null && entries[i].CategoryName == categoryName)
            {
                int id = entries[i].RuntimeId;
                if (id >= rangeStart && id <= rangeEnd && id > maxId)
                    maxId = id;
            }
        }
        return maxId;
    }

    private void DeleteSelectedEntry()
    {
        if (selectedEntry == null)
            return;
        if (!EditorUtility.DisplayDialog("删除配置条目",
            $"确定删除条目 [{selectedEntry.CategoryName}] {selectedEntry.name} 吗？（将删除对应的资产文件）", "删除", "取消"))
            return;
        string path = AssetDatabase.GetAssetPath(selectedEntry);
        SelectEntry(null);
        if (!string.IsNullOrEmpty(path))
            AssetDatabase.DeleteAsset(path);
        AssetDatabase.SaveAssets();
        ScanConfigAssets();
    }

    #endregion

    #region 类别与条目列表

    //左侧类别页签（"全部" + 现有资产的类别与新建类型下拉的类别）
    private void DrawCategoryList()
    {
        EditorGUILayout.BeginVertical(GUILayout.Width(110f));
        {
            EditorGUILayout.LabelField("配置类别", EditorStyles.boldLabel);
            categoryScroll = EditorGUILayout.BeginScrollView(categoryScroll);
            {
                //类别页签已在扫描时缓存好（含尚无条目的类型类别）此处直接绘制零分配
                DrawCategoryButton("全部");
                for (int i = 0; i < cachedCategories.Count; ++i)
                    DrawCategoryButton(cachedCategories[i]);
            }
            EditorGUILayout.EndScrollView();
        }
        EditorGUILayout.EndVertical();
    }

    private void DrawCategoryButton(string category)
    {
        //样式直接传"Button"字符串（OnGUI内隐式转换安全）：不缓存GUIStyle实例——
        //域重载后窗口恢复时静态构造先于GUI系统就绪会拿到坏样式 导致页签/条目按钮选中态丢失且点击失效
        bool active = currentCategory == category;
        if (GUILayout.Toggle(active, category, "Button") != active)
        {
            currentCategory = category;
            SelectEntry(null);
        }
    }

    //中间条目列表（当前类别下的全部条目）
    private void DrawEntryList()
    {
        EditorGUILayout.BeginVertical(GUILayout.Width(220f));
        {
            EditorGUILayout.LabelField("配置条目", EditorStyles.boldLabel);
            listScroll = EditorGUILayout.BeginScrollView(listScroll);
            {
                //按类别分组缓存绘制（"全部"遍历完整列表 其它页签只遍历该类别条目）
                List<TBConfigSO> shown = entries;
                if (currentCategory != "全部" && !categoryGroups.TryGetValue(currentCategory, out shown))
                    shown = null;
                if (shown != null)
                {
                    for (int i = 0; i < shown.Count; ++i)
                    {
                        TBConfigSO entry = shown[i];
                        if (entry == null)
                            continue;
                        bool active = selectedEntry == entry;
                        string label = $"{entry.RuntimeId}  {entry.DisplayName}";
                        if (GUILayout.Toggle(active, label, "Button") != active)
                            SelectEntry(entry);
                    }
                }
            }
            EditorGUILayout.EndScrollView();
        }
        EditorGUILayout.EndVertical();
    }

    private void SelectEntry(TBConfigSO entry)
    {
        selectedEntry = entry;
        DestroyImmediate(entryEditor);
        entryEditor = null;
    }

    #endregion

    #region 内联编辑

    //右侧选中条目的内联Inspector（字段改动自动落盘）
    private void DrawInspector()
    {
        EditorGUILayout.BeginVertical();
        {
            if (selectedEntry == null)
            {
                EditorGUILayout.HelpBox("在左侧类别中选择一条配置进行编辑；\n新配置类型只需在ConfigSO目录下照抄任一派生类文件新建一个.cs即可自动纳入本窗口管理。", MessageType.Info);
                EditorGUILayout.EndVertical();
                return;
            }
            EditorGUILayout.LabelField($"{selectedEntry.CategoryName} / {selectedEntry.name}", EditorStyles.boldLabel);
            Editor.CreateCachedEditor(selectedEntry, null, ref entryEditor);
            if (entryEditor is DialogueScriptConfigSOEditor dialogueEditor)
            {
                // 专用视图自己处理真实数据的 Undo / 防抖保存；播放与拖时间不能触发通用保存或重命名。
                dialogueEditor.DrawEmbedded(Repaint, position.width - 16f, position.height - 235f);
                EditorGUILayout.EndVertical();
                return;
            }
            inspectorScroll = EditorGUILayout.BeginScrollView(inspectorScroll);
            {
                if (entryEditor != null)
                {
                    EditorGUI.BeginChangeCheck();
                    entryEditor.OnInspectorGUI();
                    if (EditorGUI.EndChangeCheck())
                    {
                        //资产文件名随类别/ID同步重命名（保持文件名与内容一致 便于在Project窗口辨识）
                        string newName = $"{selectedEntry.CategoryName}_{selectedEntry.RuntimeId}";
                        if (selectedEntry.name != newName)
                        {
                            string renameError = AssetDatabase.RenameAsset(AssetDatabase.GetAssetPath(selectedEntry), newName);
                            if (!string.IsNullOrEmpty(renameError))
                                Debug.LogWarning($"[配置SO] 资产重命名失败：{renameError}");
                        }
                        EditorUtility.SetDirty(selectedEntry);
                        //改动自动落盘：停止编辑后自动保存（防抖见QueueSave）
                        //修复退出Play/域重载/异常关闭Unity时未保存的修改丢失
                        QueueSave();
                    }
                }
            }
            EditorGUILayout.EndScrollView();
        }
        EditorGUILayout.EndVertical();
    }

    #endregion

    #region 自动保存（防抖落盘）

    //登记一次待保存：连续改动只刷新时间 停止改动后由update回调延迟落盘
    private void QueueSave()
    {
        lastChangeTime = EditorApplication.timeSinceStartup;
        if (saveQueued)
            return;
        saveQueued = true;
        EditorApplication.update += FlushQueuedSave;
    }

    //update回调：距最近改动不足0.5秒（仍在连续编辑）继续等待 否则落盘并注销
    private void FlushQueuedSave()
    {
        if (EditorApplication.timeSinceStartup - lastChangeTime < 0.5)
            return;
        EditorApplication.update -= FlushQueuedSave;
        saveQueued = false;
        AssetDatabase.SaveAssets();
    }

    //立即落盘（关窗/进入Play等需要马上持久化的时机调用）
    private void FlushSaveNow()
    {
        if (!saveQueued)
            return;
        EditorApplication.update -= FlushQueuedSave;
        saveQueued = false;
        AssetDatabase.SaveAssets();
    }

    #endregion
}
