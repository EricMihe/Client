using System.Collections.Generic;
using UnityEngine;

namespace Game.Config
{
    public class StatusData
    {

        static StatusData()
        {
            entityDic = new Dictionary<int, StatusEntity>(5);
            StatusEntity e0 = new StatusEntity(1,@"中毒",@"下5个回合每回合受到1点伤害",0,1,0,5,true);
            entityDic.Add(e0.id, e0);
            StatusEntity e1 = new StatusEntity(2,@"迅捷",@"2回合内速度提升2点",2,2,3,2,false);
            entityDic.Add(e1.id, e1);
            StatusEntity e2 = new StatusEntity(3,@"灼烧",@"3个回合每回合受到2点伤害",0,2,0,3,false);
            entityDic.Add(e2.id, e2);
            StatusEntity e3 = new StatusEntity(4,@"再生",@"下3个回合每回合恢复2点生命",1,2,0,3,true);
            entityDic.Add(e3.id, e3);
            StatusEntity e4 = new StatusEntity(5,@"虚弱",@"2回合内体力降低2点",2,-2,0,2,false);
            entityDic.Add(e4.id, e4);
        }

        public static Dictionary<int, StatusEntity> all
        {
            get { return entityDic; }
        }
        static Dictionary<int, StatusEntity> entityDic;

        public static StatusEntity Get(int keyID)
        {
            if (entityDic != null && entityDic.TryGetValue(keyID, out var entity))
            {
                return entity;
            }
            return null;
        }
    }

    public class StatusEntity
    {
		public int id;//状态唯一ID
		public string name;//状态名称
		public string tips;//状态描述
		public int effectType;//效果类型(0=每回合伤害 1=每回合治疗 2=属性修改)
		public int value;//效果数值(每回合伤害/治疗量；属性修改量可为负)
		public int attributeType;//属性类型(仅效果类型=2时有效 0=体力 1=生命 2=法力 3=速度)
		public int durationRounds;//持续回合数n
		public bool startNextRound;//是否下回合才开始生效(true=下n回合 false=当回合就算1回合)

        public StatusEntity(){}
        public StatusEntity(int id,string name,string tips,int effectType,int value,int attributeType,int durationRounds,bool startNextRound){
            this.id = id;
            this.name = name;
            this.tips = tips;
            this.effectType = effectType;
            this.value = value;
            this.attributeType = attributeType;
            this.durationRounds = durationRounds;
            this.startNextRound = startNextRound;
        }
    }
}
