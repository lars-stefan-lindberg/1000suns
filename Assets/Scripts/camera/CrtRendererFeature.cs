using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using PixelPerfectCamera = UnityEngine.Experimental.Rendering.Universal.PixelPerfectCamera;

/// <summary>
/// CRT screen filter for the 2D Renderer. Runs right after post-processing on the camera color texture,
/// using the Pixel Perfect Camera's reference resolution as the game-pixel grid so scanlines line up
/// with the game's pixel rows. URP's final blit then presents the result (including windowboxing).
/// In the Editor it only renders while <see cref="IsEnabledInEditor"/> is true (Tools > CRT Filter).
/// </summary>
public class CrtRendererFeature : ScriptableRendererFeature
{
    [Serializable]
    public class CrtSettings
    {
        [Header("1. Horizontal blur")]
        [Tooltip("Gaussian blur radius along each row, in game pixels. Around 0.5 blends 1-pixel checkerboards.")]
        [Range(0f, 2f)] public float horizontalBlur = 0.55f;

        [Header("2. Scanlines")]
        [Tooltip("0 = flat image, 1 = full scanlines.")]
        [Range(0f, 1f)] public float scanlineStrength = 0.8f;
        [Tooltip("Beam thickness of dark pixels, as a fraction of a game pixel row.")]
        [Range(0.05f, 1f)] public float scanlineMinWidth = 0.22f;
        [Tooltip("Beam thickness of bright pixels, as a fraction of a game pixel row.")]
        [Range(0.05f, 1f)] public float scanlineMaxWidth = 0.5f;
        [Tooltip("Brightness boost that makes up for the dark gaps between scanlines.")]
        [Range(1f, 2f)] public float brightness = 1.3f;
        [Tooltip("Screen pixels per game pixel at which scanlines reach full strength. They fade out on smaller windows to avoid moire.")]
        [Range(1f, 6f)] public float fullScanlineScale = 3f;

        [Header("3. RGB mask")]
        [Tooltip("Strength of the red/green/blue aperture grille. 0 disables it.")]
        [Range(0f, 1f)] public float maskStrength = 0.2f;
        [Tooltip("Skips the RGB mask on phones and tablets, where it mostly darkens the image.")]
        public bool disableMaskOnMobile = true;

        [Header("4. Glow")]
        [Range(0f, 1f)] public float glowStrength = 0.12f;
        [Tooltip("Glow spread, in game pixels.")]
        [Range(0.5f, 4f)] public float glowRadius = 1.5f;
    }

    private const string ShaderName = "Hidden/1000Suns/CrtFilter";

    [SerializeField] private Shader _shader;
    [SerializeField] private CrtSettings _settings = new CrtSettings();

    private Material _material;
    private CrtRenderPass _renderPass;

    /// <inheritdoc />
    public override void Create()
    {
        _renderPass = new CrtRenderPass(RenderPassEvent.AfterRenderingPostProcessing);
    }

    /// <inheritdoc />
    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (!IsFilterRequested()
            || !TryGetPixelPerfectCamera(ref renderingData.cameraData, out PixelPerfectCamera pixelPerfectCamera)
            || !TryGetMaterial(out Material material))
        {
            return;
        }

        var gameResolution = new Vector2(pixelPerfectCamera.refResolutionX, pixelPerfectCamera.refResolutionY);
        _renderPass.Setup(material, _settings, gameResolution);
        renderer.EnqueuePass(_renderPass);
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        _renderPass?.Dispose();
        CoreUtils.Destroy(_material);
        _material = null;
    }

    private static bool IsFilterRequested()
    {
#if UNITY_EDITOR
        return IsEnabledInEditor;
#else
        // Builds rely only on the renderer feature's own active checkbox.
        return true;
#endif
    }

#if UNITY_EDITOR
    private const string EditorEnabledPrefsKey = "1000Suns.CrtFilter.EditorEnabled";
    private const bool DefaultEditorEnabled = true;
    private static bool? _isEnabledInEditor;

    /// <summary>
    /// Editor-only, per-machine switch for the filter, stored in EditorPrefs so toggling it
    /// never modifies the renderer asset. Toggled from the Tools menu.
    /// </summary>
    public static bool IsEnabledInEditor
    {
        get
        {
            _isEnabledInEditor ??= UnityEditor.EditorPrefs.GetBool(EditorEnabledPrefsKey, DefaultEditorEnabled);
            return _isEnabledInEditor.Value;
        }
        set
        {
            _isEnabledInEditor = value;
            UnityEditor.EditorPrefs.SetBool(EditorEnabledPrefsKey, value);
        }
    }
#endif

    private static bool TryGetPixelPerfectCamera(ref CameraData cameraData, out PixelPerfectCamera pixelPerfectCamera)
    {
        pixelPerfectCamera = null;
        if (cameraData.cameraType != CameraType.Game || cameraData.renderType != CameraRenderType.Base)
        {
            return false;
        }

        // The reference resolution defines the game-pixel grid the scanlines follow.
        return cameraData.camera.TryGetComponent(out pixelPerfectCamera)
               && pixelPerfectCamera.isActiveAndEnabled
               && pixelPerfectCamera.refResolutionX > 0
               && pixelPerfectCamera.refResolutionY > 0;
    }

    private bool TryGetMaterial(out Material material)
    {
        if (_material == null)
        {
            if (_shader == null)
            {
                _shader = Shader.Find(ShaderName);
            }

            if (_shader != null)
            {
                _material = CoreUtils.CreateEngineMaterial(_shader);
            }
        }

        material = _material;
        return material != null;
    }

    private class CrtRenderPass : ScriptableRenderPass
    {
        private static readonly int SourceSizeId = Shader.PropertyToID("_CrtSourceSize");
        private static readonly int GameResolutionId = Shader.PropertyToID("_CrtGameResolution");
        private static readonly int HorizontalBlurId = Shader.PropertyToID("_HorizontalBlur");
        private static readonly int ScanlineStrengthId = Shader.PropertyToID("_ScanlineStrength");
        private static readonly int ScanlineMinWidthId = Shader.PropertyToID("_ScanlineMinWidth");
        private static readonly int ScanlineMaxWidthId = Shader.PropertyToID("_ScanlineMaxWidth");
        private static readonly int BrightnessId = Shader.PropertyToID("_Brightness");
        private static readonly int MaskStrengthId = Shader.PropertyToID("_MaskStrength");
        private static readonly int GlowStrengthId = Shader.PropertyToID("_GlowStrength");
        private static readonly int GlowRadiusId = Shader.PropertyToID("_GlowRadius");

        private const string ProfilerTag = "CRT Filter";
        private const string TempTextureName = "_CrtFilterTexture";
        private const int ShaderPassIndex = 0;
        private const float MinimumScanlineScale = 1f;

        private RTHandle _tempColor;
        private Material _material;
        private CrtSettings _settings;
        private Vector2 _gameResolution;

        public CrtRenderPass(RenderPassEvent passEvent)
        {
            renderPassEvent = passEvent;
            profilingSampler = new ProfilingSampler(ProfilerTag);
        }

        public void Setup(Material material, CrtSettings settings, Vector2 gameResolution)
        {
            _material = material;
            _settings = settings;
            _gameResolution = gameResolution;
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            // Read the camera color here (not earlier): post-processing may have swapped it to another buffer.
            RTHandle cameraColor = renderingData.cameraData.renderer.cameraColorTargetHandle;
            if (_material == null || cameraColor == null || cameraColor.rt == null)
            {
                return;
            }

            RenderTextureDescriptor tempDescriptor = cameraColor.rt.descriptor;
            tempDescriptor.depthBufferBits = 0;
            tempDescriptor.msaaSamples = 1;
            RenderingUtils.ReAllocateIfNeeded(ref _tempColor, tempDescriptor, FilterMode.Point, TextureWrapMode.Clamp, name: TempTextureName);

            ApplyMaterialSettings(cameraColor, renderingData.cameraData.camera.pixelRect);

            CommandBuffer cmd = CommandBufferPool.Get();
            using (new ProfilingScope(cmd, profilingSampler))
            {
                Blitter.BlitCameraTexture(cmd, cameraColor, _tempColor, _material, ShaderPassIndex);
                Blitter.BlitCameraTexture(cmd, _tempColor, cameraColor);
            }

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        /// <summary>Releases the temporary texture.</summary>
        public void Dispose()
        {
            _tempColor?.Release();
            _tempColor = null;
        }

        private void ApplyMaterialSettings(RTHandle cameraColor, Rect viewport)
        {
            Vector2 viewportScale = cameraColor.useScaling
                ? new Vector2(cameraColor.rtHandleProperties.rtHandleScale.x, cameraColor.rtHandleProperties.rtHandleScale.y)
                : Vector2.one;
            Vector2 sourceSize = new Vector2(cameraColor.rt.width * viewportScale.x, cameraColor.rt.height * viewportScale.y);

            // Scanlines need several real pixels per game pixel, both in the texture and on screen.
            float renderedPixelsPerGamePixel = Mathf.Min(sourceSize.y, viewport.height) / _gameResolution.y;
            float scanlineFade = Mathf.InverseLerp(MinimumScanlineScale, _settings.fullScanlineScale, renderedPixelsPerGamePixel);
            bool skipMask = _settings.disableMaskOnMobile && Application.isMobilePlatform;

            _material.SetVector(SourceSizeId, new Vector4(sourceSize.x, sourceSize.y, 1f / sourceSize.x, 1f / sourceSize.y));
            _material.SetVector(GameResolutionId, new Vector4(_gameResolution.x, _gameResolution.y, 1f / _gameResolution.x, 1f / _gameResolution.y));
            _material.SetFloat(HorizontalBlurId, _settings.horizontalBlur);
            _material.SetFloat(ScanlineStrengthId, _settings.scanlineStrength * scanlineFade);
            _material.SetFloat(ScanlineMinWidthId, _settings.scanlineMinWidth);
            _material.SetFloat(ScanlineMaxWidthId, Mathf.Max(_settings.scanlineMinWidth, _settings.scanlineMaxWidth));
            _material.SetFloat(BrightnessId, _settings.brightness);
            _material.SetFloat(MaskStrengthId, skipMask ? 0f : _settings.maskStrength);
            _material.SetFloat(GlowStrengthId, _settings.glowStrength);
            _material.SetFloat(GlowRadiusId, _settings.glowRadius);
        }
    }
}
