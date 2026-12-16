using System;
using Game.Config;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// Excel配置安装器
    /// 读取导表生成的静态配置类（Assets/Scripts/Hotfix/ExcelConfig/ 下的 XxxData），
    /// 转换为游戏内配置对象并注册到 TBConfigMgr，逐步替换 TBDemoData 中的硬编码注册
    ///
    /// 迁移一类新配置表的步骤：
    ///   1. 在 Excel/ 下按格式规范建表（如 Status.xlsx），执行 Tools/Excel导表/刷新配置脚本
    ///   2. 在本类中补一个 InstallXxx 方法，将 XxxEntity 逐字段转换为对应的 XxxConfig 并 Register
    ///   3. 在 TBDemoData.Install() 中用 InstallXxx 替换对应的 RegisterXxx 硬编码调用
    ///
    /// 注意：本文件不能放在 Hotfix/ExcelConfig/ 目录下，该目录每次导表会被清空重建
    /// </summary>
    public static class ExcelConfigInstaller
    {
        /// <summary>
        /// 安装状态配置（数据来源：Excel/Status.xlsx → StatusData）
        /// Excel表ID(1~5)映射到运行时ID分段2001~2005（见 Docs/配置与内容开发规范.md §2.1）
        /// </summary>
        public static void InstallStatuses(TBConfigMgr cfg)
        {
            foreach (StatusEntity e in StatusData.all.Values)
            {
                //枚举合法性校验：表里填错时报错并跳过，避免带病配置进入战斗
                if (!Enum.IsDefined(typeof(E_StatusEffectType), e.effectType))
                {
                    Debug.LogError($"[ExcelConfigInstaller] 状态表 id={e.id} 的 effectType={e.effectType} 非法（合法值 0~2），已跳过");
                    continue;
                }
                if (!Enum.IsDefined(typeof(E_AttributeType), e.attributeType))
                {
                    Debug.LogError($"[ExcelConfigInstaller] 状态表 id={e.id} 的 attributeType={e.attributeType} 非法（合法值 0~3），已跳过");
                    continue;
                }

                //Excel原始ID→运行时ID分段映射（状态区间2000+）
                int runtimeId = e.id + 2000;
                cfg.Register(new StatusConfig
                {
                    id = runtimeId,
                    name = e.name,
                    tips = e.tips,
                    effectType = (E_StatusEffectType)e.effectType,
                    value = e.value,
                    attributeType = (E_AttributeType)e.attributeType,
                    durationRounds = e.durationRounds,
                    startNextRound = e.startNextRound,
                });
            }
        }
    }
}
