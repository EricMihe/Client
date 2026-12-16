using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 单位随身背包
    /// 每个我方角色维护一个自己的背包，格子数量可配置，
    /// 容纳道具时不可叠加（一个格子只放一个道具）；
    /// 槽位固定：取出道具后该格留空（记0），后续放入的道具补到首个空格，
    /// 不压缩不左移——已有道具始终停留在原格（0 表示空格）
    /// </summary>
    public class UnitBag
    {
        /// <summary>背包格子数量（固定槽位 长度恒定）</summary>
        public int Capacity => itemIds.Count;

        //每个格子存放的道具配置ID列表（一个元素即一个格子内的道具 0=空格 不叠加不压缩）
        private List<int> itemIds;

        /// <summary>当前背包内的道具ID列表（只读，供UI展示；0 表示空格）</summary>
        public IReadOnlyList<int> ItemIds => itemIds;

        /// <summary>背包是否已满（没有任何空格）</summary>
        public bool IsFull => !itemIds.Contains(0);

        public UnitBag(int capacity)
        {
            itemIds = new List<int>(capacity);
            for (int i = 0; i < capacity; ++i)
                itemIds.Add(0);
        }

        /// <summary>
        /// 设置背包容量（上限升级用）：
        /// 扩容直接在尾部补空格；缩容只允许裁掉尾部空格 尾部有道具时保持原容量不裁
        /// </summary>
        /// <returns>设置后的实际容量</returns>
        public int SetCapacity(int capacity)
        {
            if (capacity > itemIds.Count)
            {
                for (int i = itemIds.Count; i < capacity; ++i)
                    itemIds.Add(0);
                return itemIds.Count;
            }
            //缩容：尾部有道具时不能裁（避免把已有道具挤掉）
            for (int i = capacity; i < itemIds.Count; ++i)
            {
                if (itemIds[i] != 0)
                    return itemIds.Count;
            }
            if (capacity < itemIds.Count)
                itemIds.RemoveRange(capacity, itemIds.Count - capacity);
            return itemIds.Count;
        }

        /// <summary>
        /// 放入一个道具（补到首个空格 已有道具位置不变）
        /// </summary>
        /// <param name="itemId">道具配置ID</param>
        /// <returns>是否放入成功（背包满则失败）</returns>
        public bool AddItem(int itemId)
        {
            for (int i = 0; i < itemIds.Count; ++i)
            {
                if (itemIds[i] != 0)
                    continue;
                itemIds[i] = itemId;
                return true;
            }
            Debug.Log("[背包] 背包已满 无法放入道具");
            return false;
        }

        /// <summary>
        /// 按格子下标移除一个道具（使用道具后消耗 该格留空 后续道具不左移）
        /// </summary>
        /// <param name="index">格子下标</param>
        /// <returns>被移除的道具ID；下标非法或本就为空返回0</returns>
        public int RemoveAt(int index)
        {
            if (index < 0 || index >= itemIds.Count)
                return 0;
            int itemId = itemIds[index];
            itemIds[index] = 0;
            return itemId;
        }

        /// <summary>
        /// 获取指定格子的道具ID（下标非法或空格返回0）
        /// </summary>
        public int GetItemAt(int index)
        {
            if (index < 0 || index >= itemIds.Count)
                return 0;
            return itemIds[index];
        }
    }
}
