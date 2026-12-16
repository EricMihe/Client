using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public interface ITest
{
    int TestMethod<T>(int? a=null);    
}
public interface ITest2
{
    Action TestMethod2(Action a=null);
}
public interface ITest5
{
    int TestMethod5(int a=0, int type=0);
}   
public class Testclass: ITest, ITest2,ITest5
{
    int testVar;
    Action testAction;
    public int TestMethod<T>(int? a=null)
    {
        if (a.HasValue) testVar = a.Value;
        return testVar;
    }
    public Action TestMethod2(Action a=null)
    {
        if (a != null)
            testAction = a;
        return testAction;
    }

    public int TestMethod5(int a = 0, int type = 0)
    {
        switch (type)
        {
            case 1:
                return TestFun1(a);
            case 2:
                return TestFun2(a);
            default:
                return a;
        }
    }
    int TestFun1(int a = 0)
    {
        return a;
    }
    int TestFun2(int a = 0)
    {
        return a;
    }
}
public interface ITest3: ITest4
{

    int TestMethod3(int a=0);
    int ITest4.TestMethod4(int a)
    {
        return TestMethod3(a);
    }
}
public interface ITest4
{
    int TestMethod4(int a=0);
}
public interface IObject
{
    object Get { get;}
}
public class Test_Object :IObject, ITest4, ITest
{
    object testVar;

    object IObject.Get => testVar;

    public int TestMethod4(int a = 0)
    {
        return (testVar as ITest4).TestMethod4(a);
    }
    public int TestMethod<T>(int? a = null)
    {
        return (testVar as ITest).TestMethod<T>(a);
    }

     public void Set<T>(T a) where T : ITest4,ITest
    {
        if (a is IObject testObj)
            testVar = testObj.Get;
        else
            testVar = a;
    }

    public static Test_Object Create<T>(T a) where T : ITest4, ITest
    {
        var obj = new Test_Object();
        obj.Set(a); 
        return obj;
    }
    Test_Object()
    {
        
    } 


}











public class Test1 : MonoBehaviour
{
    // Start is called before the first frame update
    void Start()
    {
        
    }
    // Update is called once per frame
    void Update()
    {
        
    }

    //public Transform spawnPoint; // �ҵ�λ��
    //public ItemConfig[] itemConfigs; // ������������

    //void CreateParabolicItem()
    //{
    //    ItemConfig config = new ItemConfig
    //    {
    //        itemName = "ParabolicItem",
    //        flightMode = ItemFlightMode.ParabolicThrow,
    //        lifeTime = 10f,
    //        maxHitCount = 3,
    //        flightSpeed = 10f,
    //        useGravity = true,
    //        gravityStrength = 9.81f,
    //        detectionRadius = 0.5f,
    //        interactionLayers = LayerMask.GetMask("Default"),
    //        enableSelfRotation = true,
    //        selfRotationAxis = Vector3.up,
    //        selfRotationSpeed = 120f
    //    };

    //    ItemObject item = ItemSystemManager.Instance.CreateItem(config, spawnPoint);

    //    // ���ý����߼�
    //    item.onSpawn += (itemObj) =>
    //    {
    //        Debug.Log($"���� {itemObj.config.itemName} ������");
    //    };

    //    item.onHitUnit += (itemObj, collider) =>
    //    {
    //        Debug.Log($"���� {itemObj.config.itemName} ������λ: {collider.name}");
    //    };

    //    item.onDestroy += (itemObj) =>
    //    {
    //        Debug.Log($"���� {itemObj.config.itemName} ������");
    //    };
    //}

    //void CreateOrbitItem()
    //{
    //    ItemConfig config = new ItemConfig
    //    {
    //        itemName = "OrbitItem",
    //        flightMode = ItemFlightMode.CircularOrbit,
    //        lifeTime = 15f,
    //        maxHitCount = 1,
    //        flightSpeed = 2f,
    //        orbitRadius = 3f,
    //        detectionRadius = 0.3f,
    //        interactionLayers = LayerMask.GetMask("Default")
    //    };

    //    ItemObject item = ItemSystemManager.Instance.CreateItem(config, spawnPoint);
    //}

    //void CreateTrackingItem()
    //{
    //    // ���賡������һ����Ϊ"Target"����Ϸ������Ϊ����Ŀ��
    //    Transform target = GameObject.Find("Target")?.transform;
    //    if (target == null)
    //    {
    //        // ���û���ҵ�Ŀ�꣬����һ��ʾ��Ŀ��
    //        GameObject targetGO = new GameObject("Target");
    //        targetGO.transform.position = spawnPoint.position + Vector3.right * 5f + Vector3.forward * 3f;
    //        target = targetGO.transform;
    //    }

    //    ItemConfig config = new ItemConfig
    //    {
    //        itemName = "TrackingItem",
    //        flightMode = ItemFlightMode.TrackTarget,
    //        lifeTime = 8f,
    //        maxHitCount = 2,
    //        flightSpeed = 5f,
    //        trackDuration = 5f,
    //        detectionRadius = 0.4f,
    //        interactionLayers = LayerMask.GetMask("Default"),
    //        specificTags = new string[] { "Player", "Enemy" }
    //    };

    //    ItemObject item = ItemSystemManager.Instance.CreateItem(config, spawnPoint);
    //    item.SetTarget(target);
    //}
}

