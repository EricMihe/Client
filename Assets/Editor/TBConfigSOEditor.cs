using System;
using System.Collections.Generic;
using System.Reflection;
using TBGame;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 配置条目（TBConfigSO及其全部派生类）的自定义编辑器：
/// 逐字段递归绘制 全部以中文显示（来自代码///注释的编译输出 见TBConfigDocCache）：
/// 字段标签显示中文短标签、枚举下拉项显示枚举成员的中文短标签、完整注释作悬停提示；
/// 顶层config字段标签显示为"配置内容"，数组的容量/元素显示为"数量/元素N"；无注释时回退英文原名；
/// 装备配置的种类选饰品时自动隐藏装备专属字段（耐久/专属角色/部位 运行时同样忽略 见EquipInstance）；
/// 游戏事件的条件树节点按节点类型隐藏无关字段（叶子只显示上报三元组与门槛 分支只显示子节点下标），
/// 变化配置的追加分支内容只在类型为"为某一剧本添加某一分支"时显示；
/// 交互物配置按类型三级隐藏无关字段（交互物类型 → 单位子类型 → 中立单位种类 见 IsHiddenInteractiveField）；
/// 摊平树（副本节点树/事件条件树）的列表元素额外标出路径编码与列表下标（根节点固定为下标0 每层追加一位子节点序号 见 GetTreePathSuffix）；
/// 配置管理窗口的内联编辑（CreateCachedEditor）自动使用本编辑器 无需窗口侧改动
/// </summary>
[CustomEditor(typeof(TBConfigSO), true)]
public class TBConfigSOEditor : Editor
{
    //装备配置中仅对装备类生效的字段（饰品种类下隐藏：饰品不参与耐久机制 也无专属角色/部位概念）
    private static readonly HashSet<string> equipOnlyFields = new HashSet<string>
    {
        "ownerUnitId", "part",
        "maxDurability", "wornThreshold", "brokenThreshold", "wornBonusPercent", "brokenBonusPercent",
    };

    //按声明类型隔离敌我单位字段，避免同名字段影响行动、掉落条目等嵌套配置。
    private static readonly HashSet<string> playerUnitOnlyFields = new HashSet<string>
    {
        nameof(UnitConfig.stamina), nameof(UnitConfig.mana),
        nameof(UnitConfig.learnActions), nameof(UnitConfig.skillDrawCount),
        nameof(UnitConfig.initEquipIds), nameof(UnitConfig.bagCapacity),
        nameof(UnitConfig.maxLevel), nameof(UnitConfig.levelUpExpTable),
        nameof(UnitConfig.levelUpBaseExp), nameof(UnitConfig.levelUpExpGrowth),
    };

    private static readonly HashSet<string> enemyUnitOnlyFields = new HashSet<string>
    {
        nameof(UnitConfig.enemyPool), nameof(UnitConfig.aiDecisions),
        nameof(UnitConfig.loots), nameof(UnitConfig.lootDropMin), nameof(UnitConfig.lootDropMax),
    };

    private const string ShowAllFieldsKey = "TBConfigSOEditor.ShowAllFields";
    private static readonly GUIContent showAllFieldsLabel = new GUIContent(
        "显示全部字段（含当前类型不使用的字段）",
        "默认按阵营、类型和启用条件隐藏无关字段。隐藏不会清空数据，切回适用类型后恢复显示；勾选后可检查旧配置。此开关仅在当前编辑器会话内保存。");

    //事件条件树节点中仅叶子节点生效的字段（分支节点 AnyOf/AllOf 下隐藏：分支只关心子节点下标）
    private static readonly HashSet<string> conditionLeafOnlyFields = new HashSet<string>
    {
        "reportType", "targetId", "subTargetId", "count",
    };

    //枚举下拉选项缓存：枚举类型名 → 中文选项（成员的中文标签/注释是静态的 避免每帧重建GUIContent[]）
    private static readonly Dictionary<string, GUIContent[]> enumOptionsCache = new Dictionary<string, GUIContent[]>();

    //字段中文标签缓存：SO类型名|序列化路径 → 标签（含悬停提示 首次构建后复用 避免每帧new GUIContent与查文档）
    //（静态缓存随域重载清空 字段增删后旧条目作废重建 无陈旧风险）
    private static readonly Dictionary<string, GUIContent> labelCache = new Dictionary<string, GUIContent>();

    public override void OnInspectorGUI()
    {
        //每进入一次绘制递增：供摊平树的路径编码把整棵树的遍历收敛成每帧一次（见 GetTreeSuffixes）
        ++drawStamp;
        serializedObject.Update();

        //显示选项不属于配置修改，不让外层配置窗口因此触发资产保存。
        bool previousChanged = GUI.changed;
        bool showAllFields = SessionState.GetBool(ShowAllFieldsKey, false);
        bool nextShowAllFields = EditorGUILayout.ToggleLeft(showAllFieldsLabel, showAllFields);
        if (nextShowAllFields != showAllFields)
            SessionState.SetBool(ShowAllFieldsKey, nextShowAllFields);
        showAllFields = nextShowAllFields;
        GUI.changed = previousChanged;

        SerializedProperty prop = serializedObject.GetIterator();
        bool enterChildren = true;
        while (prop.NextVisible(enterChildren))
        {
            enterChildren = false;
            if (prop.name == "m_Script")
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.PropertyField(prop);
                continue;
            }
            if (!showAllFields && IsHiddenByKind(prop))
                continue;
            GUIContent label = MakeLabel(prop);
            if (IsContainer(prop))
                DrawContainer(prop, label, showAllFields);
            else
                DrawLeaf(prop, label);
        }

        serializedObject.ApplyModifiedProperties();
    }

    //生成中文标签：文本取注释短标签（优先按字段所属类型精确查注释 重名字段各显示各的；
    //查不到时回退默认显示名 数组的Size/Element也中文化），悬停提示挂完整注释
    private static GUIContent MakeLabel(SerializedProperty prop)
    {
        //摊平树元素的标签里含路径编码（改 childIndices 就会变）故编码要并进缓存key 否则改了树形还显示旧编码
        string treeSuffix = GetTreePathSuffix(prop);
        string key = prop.serializedObject.targetObject.GetType().Name + "|" + prop.propertyPath + (treeSuffix ?? "");
        if (labelCache.TryGetValue(key, out GUIContent cached))
            return cached;
        string typeName = GetFieldTypeName(prop);
        GUIContent label = new GUIContent(GetLabelText(prop, typeName, treeSuffix));
        label.tooltip = treeSuffix != null ? TreePathTooltip : TBConfigDocCache.GetFieldSummary(typeName, prop.name);
        labelCache[key] = label;
        return label;
    }

    private static string GetLabelText(SerializedProperty prop, string typeName, string treeSuffix)
    {
        if (prop.name == "config")
            return "配置内容";
        string label = TBConfigDocCache.GetFieldLabel(typeName, prop.name);
        if (label.Length > 0)
            return label;
        //数组自带的英文文案中文化（容量与元素 这两类属性没有代码注释可查）
        if (prop.displayName == "Size")
            return "数量";
        //数组元素：Unity 可能已把元素类型里名为 name 的字符串字段值当作显示名（节点因此显示成“森林入口”）
        //没有 name 字段时才回退成英文“Element N” 这里统一中文化（见 IsArrayElement）
        if (IsArrayElement(prop, out int index))
        {
            string text = prop.displayName;
            bool shownIsName = text.Length > 0 && !text.StartsWith("Element ");
            if (!shownIsName)
                text = "元素 " + index;   //显示名为空或仍是“Element N”时 用从序列化路径解析出的下标中文化
            if (treeSuffix == null)
                return text;
            //摊平树的元素补上路径编码（一眼看出层级与是否根节点 见 BuildTreePathSuffixes）
            //显示名已经是“元素 N”时下标就在里面 不再重复追加；显示名是节点名时必须补下标 供 childIndices 直接抄用
            return shownIsName ? text + " " + treeSuffix + "（下标" + index + "）" : text + " " + treeSuffix;
        }
        return prop.displayName;
    }

    //容器型属性（列表/[Serializable]嵌套结构）：折叠头挂提示 展开后递归绘制子字段（饰品状态下跳过装备专属字段）
    private void DrawContainer(SerializedProperty prop, GUIContent label, bool showAllFields)
    {
        prop.isExpanded = EditorGUILayout.Foldout(prop.isExpanded, label, true);
        if (!prop.isExpanded)
            return;
        EditorGUI.indentLevel++;
        SerializedProperty child = prop.Copy();
        SerializedProperty end = child.GetEndProperty();
        child.NextVisible(true);
        while (!SerializedProperty.EqualContents(child, end))
        {
            if (!showAllFields && IsHiddenByKind(child))
            {
                child.NextVisible(false);
                continue;
            }
            GUIContent childLabel = MakeLabel(child);
            if (IsContainer(child))
                DrawContainer(child, childLabel, showAllFields);
            else
                DrawLeaf(child, childLabel);
            child.NextVisible(false);
        }
        EditorGUI.indentLevel--;
    }

    //叶子属性：枚举改用中文下拉 其余按默认绘制
    private static void DrawLeaf(SerializedProperty prop, GUIContent label)
    {
        if (prop.propertyType == SerializedPropertyType.Enum)
        {
            DrawEnumField(prop, label);
            return;
        }
        EditorGUILayout.PropertyField(prop, label, false);
    }

    //枚举下拉：选项显示枚举成员的中文短标签 悬停提示挂成员完整注释 缺注释的成员回退英文原名
    //（选项数组按枚举类型名缓存：类型名经反射解析——prop.type对枚举字段并不可靠
    // 不同枚举可能返回相同值 若直接作缓存key全部枚举会串成第一个枚举的选项）
    private static void DrawEnumField(SerializedProperty prop, GUIContent label)
    {
        string enumTypeName = GetFieldOwnTypeName(prop);
        string typeKey = enumTypeName ?? (prop.type + "|" + string.Join(",", prop.enumNames));
        if (!enumOptionsCache.TryGetValue(typeKey, out GUIContent[] options))
        {
            string[] memberNames = prop.enumNames;
            options = new GUIContent[memberNames.Length];
            for (int i = 0; i < memberNames.Length; ++i)
            {
                string summary = TBConfigDocCache.GetEnumMemberSummary(typeKey, memberNames[i]);
                string text = TBConfigDocCache.GetEnumMemberLabel(typeKey, memberNames[i]);
                options[i] = new GUIContent(text.Length > 0 ? text : memberNames[i], summary);
            }
            enumOptionsCache[typeKey] = options;
        }
        prop.enumValueIndex = EditorGUILayout.Popup(label, prop.enumValueIndex, options);
    }

    //是否容器：泛型序列化类（[Serializable]嵌套）或数组/列表；基础值类型（int/enum/Vector等）按叶子整体绘制
    private static bool IsContainer(SerializedProperty prop)
    {
        if (!prop.hasVisibleChildren)
            return false;
        return prop.propertyType == SerializedPropertyType.Generic || prop.isArray;
    }

    #region 按分类字段的取值隐藏无关字段（事件条件树节点、变化配置与交互物类型分区）

    //按同级"分类字段"的当前取值决定本字段是否隐藏（同名字段出现在别的配置里时不受影响 见 SiblingEnumMember 的守卫）
    private static bool IsHiddenByKind(SerializedProperty prop)
    {
        //只根据字段所属配置及同级序列化值判定；切换枚举立即生效，不改写任何隐藏值。
        string ownerType = GetFieldTypeName(prop);
        switch (ownerType)
        {
            case nameof(UnitConfig):
                return IsHiddenUnitField(prop);
            case nameof(ActionConfig):
                return IsHiddenActionField(prop);
            case nameof(TBItemConfig):
                return IsHiddenItemField(prop);
            case nameof(EffectConfig):
                return IsHiddenEffectField(prop);
            case nameof(StatusConfig):
                return prop.name == nameof(StatusConfig.attributeType)
                    && IsDifferentEnumMember(prop, nameof(StatusConfig.effectType), nameof(E_StatusEffectType.AttributeModify));
            case nameof(AIDecisionEntry):
                return IsHiddenAIDecisionField(prop);
            case nameof(EquipConfig):
                return equipOnlyFields.Contains(prop.name)
                    && SiblingEnumMember(prop, nameof(EquipConfig.kind), nameof(E_EquipKind.Trinket)) == nameof(E_EquipKind.Trinket);
            case nameof(InteractiveObjConfig):
                return IsHiddenInteractiveField(prop);
        }

        if (ownerType == nameof(EventConditionNode)
            && (conditionLeafOnlyFields.Contains(prop.name) || prop.name == "childIndices"))
        {
            //条件树节点：叶子只显示上报三元组与次数门槛 分支只显示子节点下标
            string nodeType = SiblingEnumMember(prop, "nodeType", "Leaf");
            if (nodeType != null)
                return prop.name == "childIndices" ? nodeType == "Leaf" : nodeType != "Leaf";
        }
        if (ownerType == nameof(EventChangeConfig) && (prop.name == "sceneName" || prop.name == "pointName"))
        {
            string changeType = SiblingEnumMember(prop, "type", "AddSceneInteractiveObj");
            return changeType != null && changeType != "AddSceneInteractiveObj" && changeType != "CloseSceneInteractiveObj";
        }
        if (ownerType == nameof(EventChangeConfig) && (prop.name == "branch" || prop.name == "scriptNodeId"))
        {
            //追加分支内容及专用稳定节点ID只对AddScriptBranch有意义。
            string changeType = SiblingEnumMember(prop, "type", "AddScriptBranch");
            if (changeType != null)
                return changeType != "AddScriptBranch";
        }
        return false;
    }

    //敌我专属分区；生命、速度、多条生命等双方都读取的字段始终保留。
    private static bool IsHiddenUnitField(SerializedProperty prop)
    {
        string camp = SiblingEnumMember(prop, nameof(UnitConfig.camp), nameof(E_Camp.Player));
        if (camp == nameof(E_Camp.Enemy))
            return playerUnitOnlyFields.Contains(prop.name);
        if (camp == nameof(E_Camp.Player))
            return enemyUnitOnlyFields.Contains(prop.name);
        return false;
    }

    //敌方只抽取并执行行动；只有我方临场技能与特殊招式维护次数/CD和升级账本。
    private static bool IsHiddenActionField(SerializedProperty prop)
    {
        string category = SiblingEnumMember(prop, nameof(ActionConfig.category), nameof(E_ActionCategory.EnemySkill));
        if (category == null)
            return false;
        bool isPlayerSkill = category == nameof(E_ActionCategory.Skill) || category == nameof(E_ActionCategory.Special);
        switch (prop.name)
        {
            case nameof(ActionConfig.energyCost):
            case nameof(ActionConfig.manaCost):
                //道具也经 PlayerUnit 支付消耗，不能因为通常为0而隐藏。
                return category == nameof(E_ActionCategory.EnemySkill);
            case nameof(ActionConfig.cdTimes):
                return !isPlayerSkill;
            case nameof(ActionConfig.cdRounds):
                return !isPlayerSkill || IsSiblingIntBelow(prop, nameof(ActionConfig.cdTimes), 0);
            case nameof(ActionConfig.drawWeight):
                return category == nameof(E_ActionCategory.Item) || category == nameof(E_ActionCategory.Special);
            case nameof(ActionConfig.maxLevel):
                return !isPlayerSkill;
            case nameof(ActionConfig.levelBonuses):
            case nameof(ActionConfig.levelRequires):
                return !isPlayerSkill || IsSiblingIntBelow(prop, nameof(ActionConfig.maxLevel), 2);
        }
        return false;
    }

    private static bool IsHiddenItemField(SerializedProperty prop)
    {
        string type = SiblingEnumMember(prop, nameof(TBItemConfig.type), nameof(E_TBItemType.Consumable));
        if (type == null)
            return false;
        switch (prop.name)
        {
            case nameof(TBItemConfig.actionId): return type != nameof(E_TBItemType.Consumable);
            case nameof(TBItemConfig.maxStack): return type == nameof(E_TBItemType.Consumable);
            case nameof(TBItemConfig.sellPrice): return type == nameof(E_TBItemType.Valuable);
        }
        return false;
    }

    //同一行动的不同段、不同效果分别读取自己的 type，不能取行动根部的类型。
    private static bool IsHiddenEffectField(SerializedProperty prop)
    {
        string type = SiblingEnumMember(prop, nameof(EffectConfig.type), nameof(E_EffectType.AddStatus));
        if (type == null)
            return false;
        switch (prop.name)
        {
            case nameof(EffectConfig.value):
                return type == nameof(E_EffectType.AddStatus) || type == nameof(E_EffectType.EmpowerNextSkill);
            case nameof(EffectConfig.statusId):
                return type != nameof(E_EffectType.AddStatus);
            case nameof(EffectConfig.damageMultiplier):
            case nameof(EffectConfig.energyCostMultiplier):
                return type != nameof(E_EffectType.EmpowerNextSkill);
        }
        return false;
    }

    private static bool IsHiddenAIDecisionField(SerializedProperty prop)
    {
        string type = SiblingEnumMember(prop, nameof(AIDecisionEntry.type), nameof(E_AIDecisionType.LowHpCount));
        if (type == null)
            return false;
        switch (prop.name)
        {
            case nameof(AIDecisionEntry.lowHpRatio):
                return type != nameof(E_AIDecisionType.LowHpCount) && type != nameof(E_AIDecisionType.SelfLowHp);
            case nameof(AIDecisionEntry.requireCount):
                return type != nameof(E_AIDecisionType.LowHpCount) && type != nameof(E_AIDecisionType.AllyAliveCount);
        }
        return false;
    }

    private static bool IsDifferentEnumMember(SerializedProperty prop, string siblingName, string memberName)
    {
        string member = SiblingEnumMember(prop, siblingName, memberName);
        return member != null && member != memberName;
    }

    private static bool IsSiblingIntBelow(SerializedProperty prop, string siblingName, int limit)
    {
        SerializedProperty sibling = FindSibling(prop, siblingName);
        return sibling != null && !sibling.hasMultipleDifferentValues
            && sibling.propertyType == SerializedPropertyType.Integer && sibling.intValue < limit;
    }

    private static SerializedProperty FindSibling(SerializedProperty prop, string siblingName)
    {
        int cut = prop.propertyPath.LastIndexOf('.');
        return cut < 0 ? null : prop.serializedObject.FindProperty(prop.propertyPath.Substring(0, cut + 1) + siblingName);
    }

    //交互物配置的类型分区隐藏（一级 type / 二级 unitKind / 三级 neutralKind 三级级联）
    //级联是安全的：type 不是 Unit 时单位分区的字段已被一级隐藏 二三级的判定结果不会让它重新显示
    //守卫全部由 SiblingEnumMember 承担：同级没有“含指定成员的那个枚举字段”时返回null 表示本处不适用隐藏规则
    //（如 EventChangeConfig.type 的枚举里没有 Area/Pickup 这些成员 故它的同名字段一律不受影响；
    //  QuestBoardEntry / NpcQuestEntry 里没有 type 字段 它们的 scriptId 同样始终显示）
    private static bool IsHiddenInteractiveField(SerializedProperty prop)
    {
        switch (prop.name)
        {
            //区域交互物专属
            case "locations":
                return IsNotInteractiveType(prop, "Area");
            case "synthesisResultId":
                return IsNotInteractiveType(prop, "Synthesis");

            //可拾取交互物专属
            case "pickupId":
            case "pickupIsEquip":
            case "pickupCount":
            case "pickupTarget":
            case "pickupEquipOwnerUnitId":
            case "autoCollectOnLeave":
                return IsNotInteractiveType(prop, "Pickup");

            //花费字段：可拾取物的“拾取花费”与宝箱的“开箱花费”共用（可拾取物 或 宝箱 两处都显示）
            case "costGold":
            case "costItems":
                return IsNotInteractiveType(prop, "Pickup") && IsHiddenChestField(prop);

            //对话NPC交互物专属（scriptId=常规对话兜底剧本 scriptIds=常规对话候选剧本 deliverQuests=承接的可交付任务）
            case "scriptId":
            case "scriptIds":
            case "deliverQuests":
                return IsNotInteractiveType(prop, "DialogueNpc");

            //任务栏交互物专属
            case "quests":
                return IsNotInteractiveType(prop, "QuestBoard");

            //二级分类字段本身：交互物类型是单位就显示
            case "unitKind":
                return IsNotInteractiveType(prop, "Unit");

            //关联的单位配置ID：只有我方/敌方单位需要（中立单位是什么由 neutralKind 决定）
            case "unitId":
                return IsNotInteractiveType(prop, "Unit") || IsUnitKind(prop, "Neutral");

            //三级分类字段本身：单位子类型是中立就显示
            case "neutralKind":
                return IsNotInteractiveType(prop, "Unit") || !IsUnitKind(prop, "Neutral");

            //宝箱专属：中立单位且种类为宝箱
            case "chestLoots":
            case "chestDropMin":
            case "chestDropMax":
            case "chestTarget":
            case "chestLootPrefabPath":
                return IsHiddenChestField(prop);

            //全体效果专属：中立单位且种类为全体效果
            case "groupEffectType":
            case "groupEffectValue":
                return IsNotInteractiveType(prop, "Unit") || !IsUnitKind(prop, "Neutral") || !IsNeutralKind(prop, "GroupEffect");

            //传送门交互物专属（目的地种类 + 目的地业务配置ID）
            case "portalKind":
            case "portalRefId":
                return IsNotInteractiveType(prop, "Portal");

            //事件上报交互物专属（点击时逐条上报的事实 / 逐条取消上报的事实）
            //列表元素 EventReportEntry 里的 reportType/targetId/subTargetId/count 不受条件树叶子的隐藏规则影响：
            //那个规则由“同级有 nodeType 枚举”守卫 而 EventReportEntry 里没有 nodeType（见 IsHiddenByKind）
            case "reports":
            case "cancelReports":
                return IsNotInteractiveType(prop, "EventReport");
        }
        return false;
    }

    //交互物类型是否不是指定成员（同级没有交互物的 type 枚举时返回false 即不隐藏 表示本处不适用）
    private static bool IsNotInteractiveType(SerializedProperty prop, string memberName)
    {
        string type = SiblingEnumMember(prop, "type", "Area");
        return type != null && type != memberName;
    }

    //宝箱专属字段的隐藏条件：不是“单位+中立+宝箱”就隐藏（花费字段也用它判定要不要在宝箱上显示）
    private static bool IsHiddenChestField(SerializedProperty prop)
    {
        return IsNotInteractiveType(prop, "Unit") || !IsUnitKind(prop, "Neutral") || !IsNeutralKind(prop, "Chest");
    }

    //单位子类型是否指定成员（同级没有 E_InteractiveUnitKind 的 unitKind 时返回false）
    private static bool IsUnitKind(SerializedProperty prop, string memberName)
    {
        return SiblingEnumMember(prop, "unitKind", "Neutral") == memberName;
    }

    //中立单位种类是否指定成员（同级没有 E_NeutralUnitKind 的 neutralKind 时返回false）
    private static bool IsNeutralKind(SerializedProperty prop, string memberName)
    {
        return SiblingEnumMember(prop, "neutralKind", "Chest") == memberName;
    }

    //取同级分类字段当前选中的枚举成员名
    //（同级无此字段、字段不是枚举、或该枚举里没有 expectMember 这个成员时一律返回null 表示"本处不适用隐藏规则"）
    private static string SiblingEnumMember(SerializedProperty prop, string siblingName, string expectMember)
    {
        SerializedProperty sibling = FindSibling(prop, siblingName);
        if (sibling == null || sibling.hasMultipleDifferentValues || sibling.propertyType != SerializedPropertyType.Enum)
            return null;
        string[] names = sibling.enumNames;
        bool isExpectedEnum = false;
        for (int i = 0; i < names.Length; ++i)
        {
            if (names[i] != expectMember)
                continue;
            isExpectedEnum = true;
            break;
        }
        if (!isExpectedEnum)
            return null;
        return sibling.enumValueIndex >= 0 && sibling.enumValueIndex < names.Length ? names[sibling.enumValueIndex] : null;
    }

    #endregion

    #region 摊平树元素的路径编码标签（副本节点树 / 事件条件树）

    //摊平树的元素类型：这两类列表都是“根固定为下标0、子节点用列表下标引用”的摊平树
    //（DungeonConfig.nodes 与 GameEventConfig.conditions 同一范式）
    //默认的“元素 N”标签看不出节点在树里的位置 故额外算出路径编码一并显示
    private static readonly HashSet<string> flattenedTreeTypes = new HashSet<string>
    {
        "DungeonNodeConfig", "EventConditionNode",
    };

    //单个节点最多列出几条路径：摊平树允许多个父节点指向同一子节点（分支汇合）
    //菱形层层叠加会让路径数指数膨胀 超出上限补一个省略号即止（只影响编辑器显示 运行时不受此约束）
    private const int MaxPathsPerNode = 8;

    //路径编码的最大长度：与运行时条件树求值的深度上限（GameEventMgr.MaxConditionDepth）取同一个值
    //两处都是防 childIndices 配成环 超出即不再往下展开
    private const int MaxTreePathLength = 32;

    //本次遍历的递归次数硬上限：菱形汇合会让同一节点被反复访问
    //（每个节点记满 MaxPathsPerNode+1 条就剪枝 但前几条仍会各自完整递归一遍子树）
    //配错成“大菱形 + 深树”时靠这道上限兜底 避免编辑器每帧卡死（只影响显示完整性 不影响正确性）
    private const int MaxTreePathVisits = 4096;
    private static int treePathVisits;

    //路径编码的悬停提示（静态文本：说清“列表下标”与“路径编码”两套编号怎么对上 这是配树时最容易困惑的点）
    private const string TreePathTooltip =
        "方括号里是路径编码：根节点（下标 0）编码为 0，往下每层追加一位「该子节点在父节点 childIndices 里的序号」——每层最多三个子节点，故每位只取 0/1/2，编码长度 = 层数 + 1，如 [011] 读作根 → 第2个子节点 → 第2个子节点。\n"
        + "被多条路线汇合的节点会列出全部编码（如 [000/010]）；标 [不可达] 表示从根节点出发到不了（既不是根、也没有任何节点的 childIndices 指向它），运行时永远进不去，多半是配错。\n"
        + "注意：childIndices 里要填的是列表下标，也就是标签末尾「（下标N）」里的数字，不是方括号里的路径编码。";

    //本次绘制的标记（OnInspectorGUI 每进入一次递增）：一帧内每个树元素都要用同一份路径表
    //靠它把整棵树的遍历收敛成每帧一次 而不是每个元素各算一遍
    private static int drawStamp;
    private static string cachedTreeKey;
    private static int cachedTreeStamp = -1;
    private static string[] cachedTreeSuffixes;

    /// <summary>
    /// 算出某个列表元素的路径编码后缀（如"[011]"、"[000/010]"、"[不可达]"）
    /// 不是摊平树的元素时返回null（标签照旧只显示"元素 N"）
    /// </summary>
    private static string GetTreePathSuffix(SerializedProperty prop)
    {
        //先做数组元素与白名单两道廉价判断 再算路径（普通字段不会因此多出开销）
        if (!IsArrayElement(prop, out int index))
            return null;
        if (!flattenedTreeTypes.Contains(GetFieldTypeName(prop)))
            return null;
        int cut = prop.propertyPath.LastIndexOf(".Array.data[", StringComparison.Ordinal);
        string[] suffixes = GetTreeSuffixes(prop.serializedObject, prop.propertyPath.Substring(0, cut));
        return suffixes != null && index >= 0 && index < suffixes.Length ? suffixes[index] : null;
    }

    /// <summary>
    /// 是否数组/列表元素 并解析出它在列表里的下标（序列化路径形如 config.nodes.Array.data[4]）
    /// ⚠️ 不能靠 displayName 判断：Unity 若在元素类型里找到名为 name 的字符串字段 会直接拿它的值当显示名
    /// （DungeonNodeConfig.name 正好命中 节点的显示名是“森林入口”而不是“Element 0”）
    /// 故只按序列化路径的结构判断：元素的 name 属性恒为 data 且路径含 ".Array.data["
    /// </summary>
    private static bool IsArrayElement(SerializedProperty prop, out int index)
    {
        index = -1;
        if (prop.name != "data" || prop.isArray)
            return false;   //数组本身（name 为字段名）与数组容量（name 为 size）都不是元素
        if (prop.propertyPath.LastIndexOf(".Array.data[", StringComparison.Ordinal) <= 0)
            return false;
        return TryParseTailIndex(prop.propertyPath, out index);
    }

    //从序列化路径尾部（…Array.data[4]）解析出元素下标
    private static bool TryParseTailIndex(string propertyPath, out int index)
    {
        index = -1;
        int lb = propertyPath.LastIndexOf('[');
        int rb = propertyPath.LastIndexOf(']');
        if (lb < 0 || rb != propertyPath.Length - 1 || rb <= lb + 1)
            return false;
        return int.TryParse(propertyPath.Substring(lb + 1, rb - lb - 1), out index);
    }

    //取整棵树各元素的路径编码后缀（同一帧内复用同一份 见 drawStamp）
    private static string[] GetTreeSuffixes(SerializedObject so, string listPath)
    {
        SerializedProperty list = so.FindProperty(listPath);
        if (list == null || !list.isArray)
            return null;
        string key = so.targetObject.GetInstanceID() + "|" + listPath;
        if (key == cachedTreeKey && cachedTreeStamp == drawStamp)
            return cachedTreeSuffixes;
        cachedTreeSuffixes = BuildTreePathSuffixes(list);
        cachedTreeKey = key;
        cachedTreeStamp = drawStamp;
        return cachedTreeSuffixes;
    }

    /// <summary>
    /// 从根节点（下标0）出发遍历整棵摊平树 算出每个元素的路径编码：
    /// 根为"0" 往下每层追加一位"该子节点在父节点 childIndices 里的序号"（每层最多三个子节点 故每位只取0/1/2 不会进位歧义）
    /// 编码长度即层数+1 所以[011]读作"根 → 第2个子节点 → 第2个子节点"
    /// </summary>
    private static string[] BuildTreePathSuffixes(SerializedProperty list)
    {
        int count = list.arraySize;
        string[] suffixes = new string[count];
        if (count == 0)
            return suffixes;

        //各节点收集到的路径编码（一个节点被多条路线汇合时会有多条 上限见 MaxPathsPerNode）
        //整棵树每帧只算一次（见 drawStamp）且节点数量级很小 故直接用字典承载 不再做池化
        Dictionary<int, List<string>> paths = new Dictionary<int, List<string>>();
        List<int> stack = new List<int>();   //当前路径上的节点下标（成环时据此不再展开）
        treePathVisits = 0;
        CollectTreePaths(list, 0, "0", stack, paths);

        for (int i = 0; i < count; ++i)
        {
            if (!paths.TryGetValue(i, out List<string> found) || found.Count == 0)
            {
                //从根出发到不了：既不是根、也没有任何节点的 childIndices 指向它（运行时永远进不去 多半是配错）
                suffixes[i] = "[不可达]";
                continue;
            }
            string body = found[0];
            for (int k = 1; k < found.Count; ++k)
                body += "/" + found[k];
            suffixes[i] = "[" + body + "]";
        }
        return suffixes;
    }

    //从 index 出发沿 childIndices 往下走 把每种走法的路径编码记进 paths
    private static void CollectTreePaths(SerializedProperty list, int index, string path,
        List<int> stack, Dictionary<int, List<string>> paths)
    {
        if (++treePathVisits > MaxTreePathVisits)
            return;   //递归次数到顶：停止继续展开（见 MaxTreePathVisits）
        if (index < 0 || index >= list.arraySize)
            return;   //下标越界：运行时 GetNode 同样返回null并跳过这条路线
        if (stack.Contains(index) || path.Length > MaxTreePathLength)
            return;   //成环或过深：与运行时求值同一道防护 不再往下展开

        if (!paths.TryGetValue(index, out List<string> found))
            paths[index] = found = new List<string>();
        //记满上限后只补一个省略号；再被访问就直接返回、不再往下递归（防菱形叠加时无限膨胀）
        if (found.Count > MaxPathsPerNode)
            return;
        found.Add(found.Count == MaxPathsPerNode ? "…" : path);

        SerializedProperty element = list.GetArrayElementAtIndex(index);
        //条件树的叶子节点运行时直接比计数、不看 childIndices（见 GameEventMgr.Evaluate）故这里也不展开：
        //否则叶子上残留的下标会算出运行时根本走不到的假路径
        if (IsEnumMember(element.FindPropertyRelative("nodeType"), "Leaf"))
            return;
        SerializedProperty children = element.FindPropertyRelative("childIndices");
        if (children == null || !children.isArray)
            return;

        stack.Add(index);
        for (int k = 0; k < children.arraySize; ++k)
            CollectTreePaths(list, children.GetArrayElementAtIndex(k).intValue, path + k, stack, paths);
        stack.RemoveAt(stack.Count - 1);
    }

    //枚举属性当前是否选中指定成员（按名字比对 不依赖下标 枚举成员增删不会误判）
    private static bool IsEnumMember(SerializedProperty prop, string memberName)
    {
        if (prop == null || prop.propertyType != SerializedPropertyType.Enum)
            return false;
        string[] names = prop.enumNames;
        int index = prop.enumValueIndex;
        return index >= 0 && index < names.Length && names[index] == memberName;
    }

    #endregion

    #region 字段声明类型解析（标签按类型映射用）

    //字段声明类型解析缓存："SO类型名|序列化路径" → 类型名（解析失败存空串）
    //同一SO类型下序列化路径稳定 仅字段增删改名后旧缓存失效（只影响标签显示 无功能风险）
    private static readonly Dictionary<string, string> fieldTypeCache = new Dictionary<string, string>();

    /// <summary>
    /// 解析字段所属的声明类型名（不带命名空间 如StatusConfig/EquipBonus）：
    /// 从SO类型沿序列化路径逐段反射（列表/数组的"Array.data[N]"段取元素类型），
    /// 供中文标签按"类型名.字段名"精确查注释——不同配置类的重名字段（如各自的type/value）各显示各的；
    /// 解析失败返回null（回退全局字段名映射 仅影响标签文案）
    /// </summary>
    private static string GetFieldTypeName(SerializedProperty prop)
    {
        string cacheKey = prop.serializedObject.targetObject.GetType().Name + "|" + prop.propertyPath;
        if (fieldTypeCache.TryGetValue(cacheKey, out string cached))
            return cached.Length > 0 ? cached : null;

        Type type = prop.serializedObject.targetObject.GetType();
        string[] parts = prop.propertyPath.Split('.');
        //最后一段是字段名本身 逐段反射出它所在的容器类型
        for (int i = 0; i < parts.Length - 1; ++i)
        {
            string part = parts[i];
            if (part == "Array")
            {
                //列表/数组元素段：取元素类型（List<T>→T T[]→T）
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
                    type = type.GetGenericArguments()[0];
                else if (type.IsArray)
                    type = type.GetElementType();
                continue;
            }
            if (part.StartsWith("data["))
                continue;
            FieldInfo field = type.GetField(part, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null)
            {
                fieldTypeCache[cacheKey] = "";
                return null;
            }
            type = field.FieldType;
        }
        //字段所在容器类型即其声明类型（配置POCO均为无继承的简单结构）
        fieldTypeCache[cacheKey] = type.Name;
        return type.Name;
    }

    //字段自身类型解析缓存："SO类型名|序列化路径" → 字段类型名（解析失败存空串）
    private static readonly Dictionary<string, string> fieldOwnTypeCache = new Dictionary<string, string>();

    /// <summary>
    /// 解析字段自身的类型名（如枚举字段的枚举名E_EquipKind）：
    /// 从SO类型沿序列化路径逐段反射到最后一段字段 取其声明类型名；
    /// 供枚举下拉按"枚举类型名.成员名"查中文注释与选项缓存key（prop.type对枚举不可靠）；
    /// 解析失败返回null（回退prop.type 仅影响中文显示与缓存隔离）
    /// </summary>
    private static string GetFieldOwnTypeName(SerializedProperty prop)
    {
        string cacheKey = prop.serializedObject.targetObject.GetType().Name + "|" + prop.propertyPath;
        if (fieldOwnTypeCache.TryGetValue(cacheKey, out string cached))
            return cached.Length > 0 ? cached : null;
        Type type = prop.serializedObject.targetObject.GetType();
        string[] parts = prop.propertyPath.Split('.');
        string ownTypeName = null;
        for (int i = 0; i < parts.Length; ++i)
        {
            string part = parts[i];
            if (part == "Array")
            {
                //列表/数组元素段：取元素类型（List<T>→T T[]→T）
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
                    type = type.GetGenericArguments()[0];
                else if (type.IsArray)
                    type = type.GetElementType();
                continue;
            }
            if (part.StartsWith("data["))
                continue;
            FieldInfo field = type.GetField(part, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null)
                break;
            //最后一段是字段本身 取字段自身类型（前面的段下钻容器）
            if (i == parts.Length - 1)
            {
                ownTypeName = field.FieldType.Name;
                break;
            }
            type = field.FieldType;
        }
        fieldOwnTypeCache[cacheKey] = ownTypeName ?? "";
        return ownTypeName;
    }

    #endregion
}
