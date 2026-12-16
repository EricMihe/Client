using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TB.Effects2D
{
    [Serializable, VolumeComponentMenu("TB/2D 常用后处理")]
    public sealed class TBPostProcessVolume : VolumeComponent, IPostProcessComponent
    {
        [Header("像素化"), InspectorName("像素块大小"), Tooltip("像素块边长，单位为渲染像素；1 表示关闭。")]
        public ClampedIntParameter pixelSize = new ClampedIntParameter(1, 1, 64);

        [Header("径向模糊"), InspectorName("模糊强度"), Tooltip("从中心向外的速度感；0 表示关闭。")]
        public ClampedFloatParameter radialBlur = new ClampedFloatParameter(0f, 0f, 1f);
        [InspectorName("模糊中心"), Tooltip("模糊中心的屏幕坐标，左下为 (0,0)，右上为 (1,1)。")]
        public Vector2Parameter blurCenter = new Vector2Parameter(new Vector2(0.5f, 0.5f));

        [Header("色差"), InspectorName("色差距离"), Tooltip("屏幕边缘红蓝通道的分离距离，单位为渲染像素。")]
        public ClampedFloatParameter chromaticAberration = new ClampedFloatParameter(0f, 0f, 30f);

        [Header("颜色"), InspectorName("灰度强度"), Tooltip("0 保留原色，1 完全灰度。")]
        public ClampedFloatParameter grayscale = new ClampedFloatParameter(0f, 0f, 1f);
        [InspectorName("染色"), Tooltip("乘法染色；白色不改变画面。")]
        public ColorParameter tint = new ColorParameter(Color.white, false, false, true);
        [InspectorName("闪屏颜色"), Tooltip("闪屏颜色；可用于受击、转场。")]
        public ColorParameter flashColor = new ColorParameter(Color.white, true, false, true);
        [InspectorName("闪屏强度"), Tooltip("0 不闪屏，1 完全覆盖。")]
        public ClampedFloatParameter flashAmount = new ClampedFloatParameter(0f, 0f, 1f);

        [Header("暗角"), InspectorName("暗角强度"), Tooltip("0 表示关闭。")]
        public ClampedFloatParameter vignette = new ClampedFloatParameter(0f, 0f, 1f);
        [InspectorName("暗角颜色"), Tooltip("暗角颜色。")]
        public ColorParameter vignetteColor = new ColorParameter(Color.black, false, false, true);
        [InspectorName("暗角柔和度"), Tooltip("暗角过渡的柔和程度。")]
        public ClampedFloatParameter vignetteSoftness = new ClampedFloatParameter(0.5f, 0.05f, 1f);

        [Header("复古屏幕"), InspectorName("扫描线强度"), Tooltip("扫描线强度；0 表示关闭。")]
        public ClampedFloatParameter scanlines = new ClampedFloatParameter(0f, 0f, 1f);
        [InspectorName("扫描线间隔"), Tooltip("每条扫描线占用的渲染像素数。")]
        public ClampedIntParameter scanlineSpacing = new ClampedIntParameter(3, 2, 12);
        [InspectorName("颗粒强度"), Tooltip("动态颗粒强度；0 表示关闭。")]
        public ClampedFloatParameter grain = new ClampedFloatParameter(0f, 0f, 0.5f);

        [Header("热浪"), InspectorName("热浪强度"), Tooltip("二维正弦折射的扰动强度，无单位；0 表示关闭，1 为最大扰动。")]
        public ClampedFloatParameter heatHaze = new ClampedFloatParameter(0f, 0f, 1f);
        [InspectorName("热浪频率"), Tooltip("正弦扰动的空间频率，单位为每屏幕高度的周期数。")]
        public ClampedFloatParameter heatFrequency = new ClampedFloatParameter(24f, 1f, 80f);
        [InspectorName("热浪速度"), Tooltip("主波的时间频率，单位为周期每秒；0 冻结热浪，使用传入的时间驱动。")]
        public ClampedFloatParameter heatSpeed = new ClampedFloatParameter(1f, 0f, 10f);

        [Header("环形冲击波"), InspectorName("冲击波强度"), Tooltip("环带径向折射强度，无单位；0 表示关闭，不会自动重复扩散。")]
        public ClampedFloatParameter shockwave = new ClampedFloatParameter(0f, 0f, 1f);
        [InspectorName("冲击波中心"), Tooltip("归一化屏幕坐标，左下为 (0,0)，右上为 (1,1)；距离按屏幕长宽比校正。")]
        public Vector2Parameter shockwaveCenter = new Vector2Parameter(new Vector2(0.5f, 0.5f));
        [InspectorName("冲击波半径"), Tooltip("环带中心线的半径，单位为屏幕高度；固定不变，可由动画驱动扩散。")]
        public ClampedFloatParameter shockwaveRadius = new ClampedFloatParameter(0.35f, 0f, 2f);
        [InspectorName("冲击波宽度"), Tooltip("折射环带的完整宽度，单位为屏幕高度。")]
        public ClampedFloatParameter shockwaveWidth = new ClampedFloatParameter(0.08f, 0.01f, 0.5f);

        [Header("故障条带"), InspectorName("故障强度"), Tooltip("分层行条带偏移与红蓝通道分离的强度，无单位；0 表示关闭。")]
        public ClampedFloatParameter glitch = new ClampedFloatParameter(0f, 0f, 1f);
        [InspectorName("故障速度"), Tooltip("随机条带每秒更新的次数；仅使用传入的时间，0 冻结故障图案。")]
        public ClampedFloatParameter glitchSpeed = new ClampedFloatParameter(12f, 0f, 30f);

        [Header("镜头畸变"), InspectorName("畸变强度"), Tooltip("有符号的桶形／枕形畸变系数，无单位；0 表示关闭，正负方向相反，越界区域为黑色。")]
        public ClampedFloatParameter lensDistortion = new ClampedFloatParameter(0f, -1f, 1f);

        [Header("双色映射"), InspectorName("双色强度"), Tooltip("按亮度映射阴影色与高光色的混合比例，无单位；0 保留原色，1 完全映射。")]
        public ClampedFloatParameter duotone = new ClampedFloatParameter(0f, 0f, 1f);
        [InspectorName("阴影颜色"), Tooltip("零亮度对应的双色映射颜色；只使用颜色通道，不改变源透明度。")]
        public ColorParameter shadowColor = new ColorParameter(new Color(0.06f, 0.02f, 0.18f, 1f), true, false, true);
        [InspectorName("高光颜色"), Tooltip("亮度为 1 及以上对应的双色映射颜色；只使用颜色通道，不改变源透明度。")]
        public ColorParameter highlightColor = new ColorParameter(new Color(1f, 0.75f, 0.3f, 1f), true, false, true);

        [Header("色阶量化"), InspectorName("色阶强度"), Tooltip("色阶量化的混合比例，无单位；0 表示关闭，超过 1 的高动态范围亮度保留。")]
        public ClampedFloatParameter posterize = new ClampedFloatParameter(0f, 0f, 1f);
        [InspectorName("色阶数量"), Tooltip("每个颜色通道在 0 到 1 范围内的离散色阶数，包含黑白两端，单位为级。")]
        public ClampedIntParameter posterizeLevels = new ClampedIntParameter(6, 2, 32);

        [Header("亮度描边"), InspectorName("描边强度"), Tooltip("根据上下左右四邻域亮度差描边，无单位；0 表示关闭并跳过邻域采样。")]
        public ClampedFloatParameter edgeStrength = new ClampedFloatParameter(0f, 0f, 1f);
        [InspectorName("描边颜色"), Tooltip("亮度边缘的描边颜色；只使用颜色通道，不改变源透明度。")]
        public ColorParameter edgeColor = new ColorParameter(Color.black, true, false, true);
        [InspectorName("描边宽度"), Tooltip("四邻域采样距离，单位为渲染像素，支持小数像素。")]
        public ClampedFloatParameter edgeWidth = new ClampedFloatParameter(1f, 1f, 4f);

        [Header("纯色遮幅与圆形收幕"), InspectorName("上下遮幅"), Tooltip("顶部和底部各自遮盖的屏幕高度比例，无单位；0 表示关闭，在闪屏等效果之后覆盖。")]
        public ClampedFloatParameter letterbox = new ClampedFloatParameter(0f, 0f, 0.45f);
        [InspectorName("圆形收幕"), Tooltip("圆形收幕进度，无单位；0 完全保留画面，1 完全覆盖为过渡颜色，优先于闪屏和畸变黑边。")]
        public ClampedFloatParameter iris = new ClampedFloatParameter(0f, 0f, 1f);
        [InspectorName("收幕中心"), Tooltip("归一化屏幕坐标，左下为 (0,0)，右上为 (1,1)；自动校正长宽比与偏心位置。")]
        public Vector2Parameter irisCenter = new Vector2Parameter(new Vector2(0.5f, 0.5f));
        [InspectorName("收幕柔和度"), Tooltip("圆形边界柔和过渡的半宽，单位为屏幕高度；不影响完全打开和完全关闭的端点。")]
        public ClampedFloatParameter irisSoftness = new ClampedFloatParameter(0.03f, 0.001f, 0.3f);
        [InspectorName("过渡颜色"), Tooltip("上下遮幅和圆形收幕共用的纯色；只覆盖颜色通道，始终保留源透明度。")]
        public ColorParameter transitionColor = new ColorParameter(Color.black, true, false, true);

        public bool IsActive()
        {
            return active && (pixelSize.value > 1 || radialBlur.value > 0f ||
                chromaticAberration.value > 0f || grayscale.value > 0f ||
                tint.value.r != 1f || tint.value.g != 1f || tint.value.b != 1f ||
                flashAmount.value > 0f || vignette.value > 0f ||
                scanlines.value > 0f || grain.value > 0f ||
                heatHaze.value > 0f || shockwave.value > 0f || glitch.value > 0f ||
                lensDistortion.value != 0f || duotone.value > 0f || posterize.value > 0f ||
                edgeStrength.value > 0f || letterbox.value > 0f || iris.value > 0f);
        }

        public bool IsTileCompatible() => false;
    }
}
