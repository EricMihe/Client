using UnityEngine;
using UnityEngine.Sprites;

namespace TB.Effects2D
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    [AddComponentMenu("TB/二维特效/精灵效果")]
    public sealed class TBSpriteEffect : MonoBehaviour
    {
        [InspectorName("覆盖闪白")]
        [Tooltip("开启后使用本对象的闪白强度，否则读取当前共享材质。此组件独占管理渲染器属性块，关闭时恢复启用前快照；请勿由多个组件并行管理同一属性块。")]
        public bool overrideFlash;

        [InspectorName("闪白强度")]
        [Tooltip("仅在覆盖闪白开启时生效，可由动画或时间轴控制。")]
        [Range(0f, 1f)]
        public float flashAmount;

        [InspectorName("覆盖溶解")]
        [Tooltip("开启后使用本对象的溶解进度，否则读取当前共享材质。")]
        public bool overrideDissolve;

        [InspectorName("溶解进度")]
        [Tooltip("零为完整原图，一为完全透明；仅在覆盖溶解开启时生效。")]
        [Range(0f, 1f)]
        public float dissolveAmount;

        [InspectorName("覆盖灰度")]
        [Tooltip("开启后使用本对象的灰度强度，否则读取当前共享材质。")]
        public bool overrideGrayscale;

        [InspectorName("灰度强度")]
        [Tooltip("仅在覆盖灰度开启时生效，可由动画或时间轴控制。")]
        [Range(0f, 1f)]
        public float grayscale;

        [InspectorName("覆盖全息投影"), Tooltip("开启后使用本对象的全息强度，否则读取共享材质。")]
        public bool overrideHologram;
        [InspectorName("全息投影强度"), Tooltip("仅在覆盖全息投影开启时生效，可由动画或时间轴控制。"), Range(0f, 1f)]
        public float hologramAmount;

        [InspectorName("覆盖方向擦除"), Tooltip("开启后使用本对象的擦除进度；方向与柔和度由材质设置。")]
        public bool overrideWipe;
        [InspectorName("方向擦除进度"), Tooltip("零为完整原图，一为完全透明；仅在覆盖方向擦除开启时生效。"), Range(0f, 1f)]
        public float wipeAmount;

        private static readonly int UVRectId = Shader.PropertyToID("_UVRect");
        private static readonly int FlashAmountId = Shader.PropertyToID("_FlashAmount");
        private static readonly int DissolveAmountId = Shader.PropertyToID("_DissolveAmount");
        private static readonly int GrayscaleId = Shader.PropertyToID("_Grayscale");
        private static readonly int HologramAmountId = Shader.PropertyToID("_HologramAmount");
        private static readonly int WipeAmountId = Shader.PropertyToID("_WipeAmount");
        private static readonly Vector4 FullUVRect = new Vector4(0f, 0f, 1f, 1f);

        private SpriteRenderer spriteRenderer;
        private MaterialPropertyBlock originalBlock;
        private MaterialPropertyBlock workingBlock;
        private bool hasSnapshot;

        private void OnEnable()
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
            if (spriteRenderer == null)
                return;

            if (originalBlock == null)
                originalBlock = new MaterialPropertyBlock();
            if (workingBlock == null)
                workingBlock = new MaterialPropertyBlock();

            spriteRenderer.GetPropertyBlock(originalBlock);
            hasSnapshot = true;
            ApplyProperties();
        }

        private void LateUpdate()
        {
            ApplyProperties();
        }

        private void OnValidate()
        {
            flashAmount = Mathf.Clamp01(flashAmount);
            dissolveAmount = Mathf.Clamp01(dissolveAmount);
            grayscale = Mathf.Clamp01(grayscale);
            hologramAmount = Mathf.Clamp01(hologramAmount);
            wipeAmount = Mathf.Clamp01(wipeAmount);
        }

        private void ApplyProperties()
        {
            if (!hasSnapshot || spriteRenderer == null)
                return;

            Sprite sprite = spriteRenderer.sprite;
            Material sharedMaterial = spriteRenderer.sharedMaterial;
            spriteRenderer.GetPropertyBlock(workingBlock);
            workingBlock.SetVector(UVRectId, sprite != null ? DataUtility.GetOuterUV(sprite) : FullUVRect);
            workingBlock.SetFloat(FlashAmountId, overrideFlash
                ? Mathf.Clamp01(flashAmount) : ReadMaterialDefault(sharedMaterial, FlashAmountId));
            workingBlock.SetFloat(DissolveAmountId, overrideDissolve
                ? Mathf.Clamp01(dissolveAmount) : ReadMaterialDefault(sharedMaterial, DissolveAmountId));
            workingBlock.SetFloat(GrayscaleId, overrideGrayscale
                ? Mathf.Clamp01(grayscale) : ReadMaterialDefault(sharedMaterial, GrayscaleId));
            workingBlock.SetFloat(HologramAmountId, overrideHologram
                ? Mathf.Clamp01(hologramAmount) : ReadMaterialDefault(sharedMaterial, HologramAmountId));
            workingBlock.SetFloat(WipeAmountId, overrideWipe
                ? Mathf.Clamp01(wipeAmount) : ReadMaterialDefault(sharedMaterial, WipeAmountId));
            spriteRenderer.SetPropertyBlock(workingBlock);
        }

        private static float ReadMaterialDefault(Material material, int propertyId)
        {
            return material != null && material.HasProperty(propertyId) ? material.GetFloat(propertyId) : 0f;
        }

        private void OnDisable()
        {
            RestoreProperties();
        }

        private void OnDestroy()
        {
            RestoreProperties();
        }

        private void RestoreProperties()
        {
            if (!hasSnapshot)
                return;

            if (spriteRenderer != null)
                spriteRenderer.SetPropertyBlock(originalBlock.isEmpty ? null : originalBlock);

            hasSnapshot = false;
        }
    }
}
