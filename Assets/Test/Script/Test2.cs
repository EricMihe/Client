using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Test2 : MonoBehaviour
{
    public RelateTrigger relateTrigger=new RelateTrigger();
    public RelatedObject<RD_Datatest1> relatedObject=new RelatedObject<RD_Datatest1>(new RD_Datatest1(){id=1,name="test",isDone=false });
    // Start is called before the first frame update
    void Start()
    {
        relateTrigger.AddRelate(relatedObject,new RD_Datatest1(){id=1,name="test",isDone=false},
        (r, o) =>
        {
            Debug.Log("Relate Triggered");
            o.newData.id=1;
            o.newData.name="test2";
            o.newData .isDone=false;
            o.Refresh();
        });
        relateTrigger.AddRelate(relatedObject,new RD_Datatest1(){id=1,name="test2",isDone=false},
        (r, o) =>
        {
            Debug.Log("Relate Triggered2");
            o.newData.id=2;
            o.newData.name="test2";
            o.newData .isDone=true;
            o.Refresh();
        });
        relatedObject.AddRelate(new RD_Datatest1(){id=3,name="test2",isDone=true},relateTrigger,
        (o, r) =>
        {
            Debug.Log($"Relate Triggered3");
        });


        InputMgr.Instance.ChangeKeyboardInfo(WorldEventType.E_Input_Attack1, KeyCode.Space, InputInfo.E_InputType.Down);
        InputMgr.Instance.StartOrCloseInputMgr(true);

    }

    // Update is called once per frame
    void Update()
    {
        
    }
    void OnGUI()
    {
        if (GUI.Button(new Rect(10, 10, 100, 30), "Click Me"))
        {
            relateTrigger.Refresh();
            Debug.Log($"{relatedObject.newData.id},{relatedObject.newData.name},{relatedObject.newData.isDone}");
        }    
        if (GUI.Button(new Rect(10, 50, 100, 30), "Click Me"))
        {
            relatedObject.newData.id=3;
            relatedObject.Refresh();
        }
        if (GUI.Button(new Rect(10, 90, 100, 30), "Click Me"))
        {
            EventCenter.Instance.AddEventListener(WorldEventType.E_Input_Attack1, () =>
            {
                Debug.Log("Input Triggered");
            });
        }
        if (GUI.Button(new Rect(10, 130, 100, 30), "Click Me"))
        {
            //UIMgr.Instance.ShowPanel<BeginPanel>();
        }
        
    }
}

public class RD_Datatest1 : IRelatedData<RD_Datatest1>
{
    public int id;
    public string name;
    public bool isDone;
    public void CopyData(RD_Datatest1 data)
    {
        if(data != null)
        {
            id = data.id;
            name = data.name;
            isDone = data.isDone;
        }
    }

    public bool Compare(RD_Datatest1 data)
    {
        if(data != null)
        {
            return id == data.id && name == data.name && isDone == data.isDone;
        }
        return false;
    }
}
