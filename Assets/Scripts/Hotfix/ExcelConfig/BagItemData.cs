using System.Collections.Generic;
using UnityEngine;

namespace Game.Config
{
    public class BagItemData
    {

        static BagItemData()
        {
            entityDic = new Dictionary<int, BagItemEntity>(10);
            BagItemEntity e0 = new BagItemEntity(1,@"头盔",@"1",1,1,1,@"1");
            entityDic.Add(e0.id, e0);
            BagItemEntity e1 = new BagItemEntity(2,@"衣服",@"1",1,1,1,@"1");
            entityDic.Add(e1.id, e1);
            BagItemEntity e2 = new BagItemEntity(3,@"披风",@"1",1,1,1,@"1");
            entityDic.Add(e2.id, e2);
            BagItemEntity e3 = new BagItemEntity(4,@"裤子",@"1",1,1,1,@"1");
            entityDic.Add(e3.id, e3);
            BagItemEntity e4 = new BagItemEntity(5,@"靴子",@"1",1,1,1,@"1");
            entityDic.Add(e4.id, e4);
            BagItemEntity e5 = new BagItemEntity(6,@"武器",@"1",1,1,1,@"1");
            entityDic.Add(e5.id, e5);
            BagItemEntity e6 = new BagItemEntity(7,@"耳环",@"1",1,1,1,@"1");
            entityDic.Add(e6.id, e6);
            BagItemEntity e7 = new BagItemEntity(8,@"项链",@"1",1,1,1,@"1");
            entityDic.Add(e7.id, e7);
            BagItemEntity e8 = new BagItemEntity(9,@"戒指",@"1",1,1,1,@"1");
            entityDic.Add(e8.id, e8);
            BagItemEntity e9 = new BagItemEntity(10,@"腰带",@"1",1,1,1,@"1");
            entityDic.Add(e9.id, e9);
        }

        public static Dictionary<int, BagItemEntity> all
        {
            get { return entityDic; }
        }
        static Dictionary<int, BagItemEntity> entityDic;

        public static BagItemEntity Get(int keyID)
        {
            if (entityDic != null && entityDic.TryGetValue(keyID, out var entity))
            {
                return entity;
            }
            return null;
        }
    }

    public class BagItemEntity
    {
		public int id;//ID
		public string name;//名称
		public string icon;//图标
		public int type;//类型
		public int equipType;//装备类型
		public int price;//价格
		public string tips;//提示

        public BagItemEntity(){}
        public BagItemEntity(int id,string name,string icon,int type,int equipType,int price,string tips){
            this.id = id;
            this.name = name;
            this.icon = icon;
            this.type = type;
            this.equipType = equipType;
            this.price = price;
            this.tips = tips;
        }
    }
}
