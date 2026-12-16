using System;
using System.Collections.Generic;
using System.Globalization;

namespace TBGame
{
    /// <summary>剧本节点寻址与显式升级；除Upgrade外均不修改配置，也不执行事件或播放逻辑。</summary>
    public static class DialogueFlow
    {
        public const int CurrentVersion = 2;

        /// <summary>返回当前排列位置的节点ID；未升级的无ID节点使用确定性的旧ID。</summary>
        public static string NodeId(DialogueScriptConfig script, int index)
        {
            if (script == null || script.nodes == null || index < 0 || index >= script.nodes.Count
                || script.nodes[index] == null)
                return null;
            string id = script.nodes[index].nodeId;
            if (!string.IsNullOrEmpty(id)) return id;
            return script.schemaVersion < CurrentVersion
                ? "legacy-" + index.ToString(CultureInfo.InvariantCulture) : null;
        }

        /// <summary>按稳定ID查当前位置；空为结束(-1)，丢失或歧义为无效(-2)。</summary>
        public static int FindNode(DialogueScriptConfig script, string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            if (script == null || script.nodes == null || string.IsNullOrWhiteSpace(id)) return -2;
            int found = -2;
            for (int i = 0; i < script.nodes.Count; ++i)
            {
                if (!string.Equals(NodeId(script, i), id, StringComparison.Ordinal)) continue;
                if (found >= 0) return -2;
                found = i;
            }
            return found;
        }

        /// <summary>解析选项；稳定ID优先，旧下标只通过首次冻结的映射解析。</summary>
        public static int ResolveChoice(DialogueScriptConfig script, DialogueChoiceConfig choice)
        {
            if (choice == null) return -2;
            if (!string.IsNullOrEmpty(choice.targetNodeId)) return FindNode(script, choice.targetNodeId);
            if (choice.jumpToNode == -1) return -1;
            try { return FindNode(script, LegacyNodeId(script, choice.jumpToNode)); }
            catch (ArgumentException) { return -2; }
            catch (InvalidOperationException) { return -2; }
        }

        /// <summary>将原始下标转换为原节点ID；删除节点仍保留原ID，越界或映射损坏明确抛错。</summary>
        public static string LegacyNodeId(DialogueScriptConfig script, int oldIndex)
        {
            if (script == null) throw new ArgumentNullException(nameof(script), "剧本配置不存在");
            if (script.schemaVersion < 0 || script.schemaVersion > CurrentVersion)
                throw new InvalidOperationException("不支持的剧本结构版本：" + script.schemaVersion);
            if (oldIndex < 0) throw new ArgumentOutOfRangeException(nameof(oldIndex), "旧节点下标不能为负");
            if (HasFrozenMap(script))
            {
                if (script.legacyNodeIds == null || oldIndex >= script.legacyNodeIds.Count)
                    throw new ArgumentOutOfRangeException(nameof(oldIndex), "旧节点下标超出永久映射，禁止按当前排列猜测");
                string mapped = script.legacyNodeIds[oldIndex];
                if (string.IsNullOrWhiteSpace(mapped))
                    throw new InvalidOperationException("旧节点永久映射包含空ID");
                for (int i = 0; i < script.legacyNodeIds.Count; ++i)
                    if (i != oldIndex && string.Equals(script.legacyNodeIds[i], mapped, StringComparison.Ordinal))
                        throw new InvalidOperationException("旧节点永久映射包含重复ID：" + mapped);
                return mapped;
            }
            string id = NodeId(script, oldIndex);
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentOutOfRangeException(nameof(oldIndex), "旧节点下标无对应节点");
            return id;
        }

        /// <summary>复制为稳定引用的选项，不修改事件或剧本中的原始选项；悬空引用抛错。</summary>
        public static DialogueChoiceConfig StableChoice(DialogueScriptConfig script, DialogueChoiceConfig choice)
        {
            int index = ResolveChoice(script, choice);
            if (index == -2)
                throw new InvalidOperationException("剧本选项目标不存在、重复或无法从旧下标映射");
            return new DialogueChoiceConfig
            {
                text = choice.text,
                targetNodeId = index == -1 ? "" : NodeId(script, index),
                jumpToNode = -1,
                reportCustomId = choice.reportCustomId,
                branchId = choice.branchId
            };
        }

        /// <summary>仅供用户主动编辑命令调用；先完整预检，再冻结旧映射并转换固定选项。</summary>
        public static void Upgrade(DialogueScriptConfig script)
        {
            List<string> errors = Validate(script);
            if (errors.Count != 0) throw new InvalidOperationException(string.Join("\n", errors));
            var ids = new List<string>(script.nodes.Count);
            var choices = new List<DialogueChoiceConfig>();
            var targets = new List<string>();
            for (int i = 0; i < script.nodes.Count; ++i)
            {
                ids.Add(NodeId(script, i));
                if (script.nodes[i].choices == null) continue;
                foreach (DialogueChoiceConfig choice in script.nodes[i].choices)
                {
                    choices.Add(choice);
                    targets.Add(StableChoice(script, choice).targetNodeId);
                }
            }
            // 已有映射（包括v2空剧本的空映射）绝不重建，删除项作为永久墓碑保留。
            if (!HasFrozenMap(script)) script.legacyNodeIds = new List<string>(ids);
            for (int i = 0; i < script.nodes.Count; ++i) script.nodes[i].nodeId = ids[i];
            for (int i = 0; i < choices.Count; ++i)
            {
                choices[i].targetNodeId = targets[i];
                choices[i].jumpToNode = -1;
            }
            script.schemaVersion = CurrentVersion;
        }

        /// <summary>只读诊断结构、重复ID和悬空选项；不会调用事件系统或修补资产。</summary>
        public static List<string> Validate(DialogueScriptConfig script)
        {
            var errors = new List<string>();
            if (script == null) { errors.Add("剧本配置为空"); return errors; }
            if (script.schemaVersion < 0 || script.schemaVersion > CurrentVersion)
                errors.Add("不支持的剧本结构版本：" + script.schemaVersion);
            if (script.nodes == null) { errors.Add("剧本节点列表为空"); return errors; }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var nodes = new HashSet<DialogueNodeConfig>();
            for (int i = 0; i < script.nodes.Count; ++i)
            {
                DialogueNodeConfig node = script.nodes[i];
                if (node == null) { errors.Add("节点[" + i + "]为空"); continue; }
                if (!nodes.Add(node)) errors.Add("节点[" + i + "]重复使用同一节点对象");
                string id = NodeId(script, i);
                if (string.IsNullOrWhiteSpace(id)) errors.Add("节点[" + i + "]缺少有效稳定ID");
                else if (!ids.Add(id)) errors.Add("重复节点ID：" + id);
                if (node.choices == null) continue;
                for (int c = 0; c < node.choices.Count; ++c)
                    if (ResolveChoice(script, node.choices[c]) == -2)
                        errors.Add("节点[" + i + "]选项[" + c + "]为空或跳转目标失效");
            }
            if (HasFrozenMap(script))
            {
                if (script.legacyNodeIds == null) errors.Add("已升级剧本缺少永久旧下标映射");
                else
                {
                    var mapped = new HashSet<string>(StringComparer.Ordinal);
                    for (int i = 0; i < script.legacyNodeIds.Count; ++i)
                    {
                        string id = script.legacyNodeIds[i];
                        if (string.IsNullOrWhiteSpace(id) || !mapped.Add(id))
                            errors.Add("永久旧下标映射[" + i + "]为空或重复");
                    }
                }
            }
            return errors;
        }

        private static bool HasFrozenMap(DialogueScriptConfig script)
        {
            return script.schemaVersion >= CurrentVersion
                || (script.legacyNodeIds != null && script.legacyNodeIds.Count > 0);
        }
    }
}
