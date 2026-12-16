using System;
using System.IO;
using TBGame;
using UnityEditor;
using UnityEngine;

/// <summary>
/// [TBResourcePath]字段的编辑器绘制（支持从Project窗口直接拖拽Resources下的资源自动填路径）
/// 第一行：对象选择框（拖入或点选资源 自动换算成相对Resources的路径并去掉扩展名）；
/// 第二行：当前路径只读展示 + 清除按钮；
/// 资产不在Assets/Resources下时给警告并拒绝赋值；不在期望子目录时给警告但仍赋值；
/// 子资产（如贴图内的Sprite）按主资产路径换算
/// </summary>
[CustomPropertyDrawer(typeof(TBResourcePathAttribute))]
public class TBResourcePathDrawer : PropertyDrawer
{
    //Resources目录前缀（资产路径形如 Assets/Resources/Item/1001.png）
    private const string ResourcesPrefix = "Assets/Resources/";

    //反向回显时按常见扩展名逐个尝试（路径存储不带扩展名）
    private static readonly string[] TryExtensions =
    {
        "", ".png", ".jpg", ".jpeg", ".psd", ".prefab", ".asset",
        ".mat", ".controller", ".anim", ".wav", ".mp3", ".ogg", ".otf", ".ttf",
    };

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        return EditorGUIUtility.singleLineHeight * 2f + EditorGUIUtility.standardVerticalSpacing;
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        if (property.propertyType != SerializedPropertyType.String)
        {
            EditorGUI.PropertyField(position, property, label);
            return;
        }
        TBResourcePathAttribute attr = (TBResourcePathAttribute)attribute;
        Type assetType = attr.assetType ?? typeof(UnityEngine.Object);

        float lineHeight = EditorGUIUtility.singleLineHeight;
        Rect objRect = new Rect(position.x, position.y, position.width, lineHeight);
        Rect pathRect = new Rect(position.x, position.y + lineHeight + EditorGUIUtility.standardVerticalSpacing, position.width, lineHeight);

        EditorGUI.BeginProperty(position, label, property);

        //第一行：对象拖拽框（拖入或点选资源自动换算路径）
        UnityEngine.Object current = LoadByResourcePath(property.stringValue, assetType);
        EditorGUI.BeginChangeCheck();
        UnityEngine.Object picked = EditorGUI.ObjectField(objRect, label, current, assetType, false);
        if (EditorGUI.EndChangeCheck())
            ApplyPickedAsset(property, picked, attr);

        //第二行：路径只读展示 + 清除按钮
        float clearWidth = 45f;
        Rect textRect = new Rect(pathRect.x, pathRect.y, pathRect.width - clearWidth - 4f, lineHeight);
        Rect clearRect = new Rect(pathRect.xMax - clearWidth, pathRect.y, clearWidth, lineHeight);
        using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(property.stringValue)))
        {
            EditorGUI.TextField(textRect, "资源路径", property.stringValue);
            if (GUI.Button(clearRect, "清除"))
                property.stringValue = "";
        }

        EditorGUI.EndProperty();
    }

    //把拖入/点选的资源换算成相对Resources的路径写入字段
    private static void ApplyPickedAsset(SerializedProperty property, UnityEngine.Object picked, TBResourcePathAttribute attr)
    {
        if (picked == null)
        {
            property.stringValue = "";
            return;
        }
        string assetPath = AssetDatabase.GetAssetPath(picked);
        if (string.IsNullOrEmpty(assetPath) || !assetPath.StartsWith(ResourcesPrefix))
        {
            EditorUtility.DisplayDialog("资源路径赋值失败",
                $"拖入的资源[{assetPath}]不在 Assets/Resources/ 目录下，无法作为运行时加载路径。\n请把资源放进Resources目录后再拖入。", "知道了");
            return;
        }
        string rel = assetPath.Substring(ResourcesPrefix.Length);
        rel = Path.ChangeExtension(rel, null);

        //目录校验：不在期望子目录时给警告但仍赋值（允许灵活调整目录规划）
        if (!string.IsNullOrEmpty(attr.folder) && !rel.StartsWith(attr.folder + "/"))
            Debug.LogWarning($"[配置路径] 拖入资源路径[{rel}]不在期望目录[{attr.folder}/]下 已按实际路径赋值 请确认目录规划");

        property.stringValue = rel;
    }

    //按存储的路径（无扩展名）回显当前引用的资产（逐个常见扩展名尝试加载）
    private static UnityEngine.Object LoadByResourcePath(string path, Type assetType)
    {
        if (string.IsNullOrEmpty(path))
            return null;
        string basePath = ResourcesPrefix + path;
        for (int i = 0; i < TryExtensions.Length; ++i)
        {
            UnityEngine.Object obj = AssetDatabase.LoadAssetAtPath(basePath + TryExtensions[i], assetType);
            if (obj != null)
                return obj;
        }
        return null;
    }
}
