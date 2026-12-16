using System;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 资源路径字段特性（标在配置类的string路径字段上）
    /// 编辑器中该字段会绘制成对象拖拽框：直接把Resources下的资源拖进来自动换算成相对Resources的路径（去扩展名），
    /// 无需手敲字符串；运行时仍按普通字符串加载（ResMgr/ResMgr.Load 逻辑不变）
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public class TBResourcePathAttribute : PropertyAttribute
    {
        /// <summary>拖拽接受的资源类型（如 Sprite/GameObject 用于ObjectField过滤）</summary>
        public readonly Type assetType;

        /// <summary>期望的Resources子目录（如"Item"/"Interactive" 空表示不限 拖入其它目录时给警告但仍赋值）</summary>
        public readonly string folder;

        public TBResourcePathAttribute(Type assetType, string folder = "")
        {
            this.assetType = assetType;
            this.folder = folder;
        }
    }

    /// <summary>
    /// ScriptableObject配置条目基类（新配置流程的统一入口）
    /// 每种配置对应一个TBConfigSO派生类：内嵌一个[Serializable]运行时POCO配置实例（config字段），
    /// Inspector直接绘制POCO全部字段，InstallTo把该实例注册进 TBConfigMgr（同ID覆盖旧注册）；
    /// 每条配置是一个独立的.asset资产文件 按类别存放在 Resources/Configs/&lt;类别&gt;/ 子目录下
    /// （Project窗口右键 Create/TB配置/xxx 创建 或由编辑器窗口"TB/配置管理"统一增删改）
    /// 注意：每个派生类必须单独一个.cs文件（多类同文件时CreateAsset解析不出脚本引用的fileID
    /// 会写出损坏的missing script资产）新增配置类型照抄任一派生类文件即可自动纳入管理
    /// </summary>
    public abstract class TBConfigSO : ScriptableObject
    {
        /// <summary>配置类别名（编辑器窗口分组页签显示用 如"道具"/"场景交互物"/"场景路由"）</summary>
        public abstract string CategoryName { get; }

        /// <summary>运行时配置ID（列表展示与重复检测用）</summary>
        public abstract int RuntimeId { get; }

        /// <summary>配置展示名称（列表展示用）</summary>
        public abstract string DisplayName { get; }

        /// <summary>把本条目转成运行时POCO配置并注册进配置中心（同ID覆盖已有注册）</summary>
        public abstract void InstallTo(TBConfigMgr mgr);
    }

}

/// <summary>
/// ScriptableObject配置资产安装器（全局命名空间 供 GameEntry 直接调用）
/// 在 TBDemoData.Install 之后调用：扫描 Resources/Configs 目录（含各类别子目录）下全部
/// 独立配置资产（每条配置一个.asset）逐条安装 同ID覆盖演示注册 实现配置迁移；
/// 目录下没有任何配置资产时只给警告不中断（新工程尚未创建资产也能正常跑演示数据）
/// </summary>
public static class TBConfigAssetInstaller
{
    /// <summary>独立配置资产所在的Resources目录（配置按类别存放在其子目录下）</summary>
    public const string ResourceFolder = "Configs";

    /// <summary>
    /// 扫描 Resources/Configs 目录（含全部子目录）下的独立配置资产并逐条安装进运行时配置中心
    /// （由 GameEntry 启动时调用一次）
    /// </summary>
    public static void Install()
    {
        //LoadAll按类型递归加载目录下全部独立配置资产（只匹配主资产 各文件互不干扰）
        TBGame.TBConfigSO[] configs = Resources.LoadAll<TBGame.TBConfigSO>(ResourceFolder);
        int count = 0;
        for (int i = 0; i < configs.Length; ++i)
        {
            if (configs[i] == null)
                continue;
            configs[i].InstallTo(TBGame.TBConfigMgr.Instance);
            ++count;
        }
        if (count == 0)
        {
            Debug.LogWarning($"[配置SO] Resources/{ResourceFolder} 目录下未找到任何配置资产 跳过SO配置安装（可在编辑器窗口 TB/配置管理 中创建）");
            return;
        }
        Debug.Log($"[配置SO] 独立配置资产安装完成 共{count}条");
    }
}
