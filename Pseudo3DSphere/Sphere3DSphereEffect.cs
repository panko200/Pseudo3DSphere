using SkiaSharp;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using Vortice.DXGI;
using Vortice.Mathematics;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Exo;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Plugin.Effects;

namespace Pseudo3DSphere
{
    [VideoEffect("疑似3D球体", ["図形"], ["Sphere"])]
    internal class Sphere3DEffect : VideoEffectBase
    {
        static Sphere3DEffect()
        {
            RegisterSkiaNativeResolver();
        }

        private static bool _isResolverRegistered = false;

        private static void RegisterSkiaNativeResolver()
        {
            if (_isResolverRegistered) return;
            _isResolverRegistered = true;

            try
            {
                NativeLibrary.SetDllImportResolver(typeof(SKObject).Assembly, (libraryName, assembly, searchPath) =>
                {
                    if (libraryName == "libSkiaSharp")
                    {
                        var pluginDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                        if (!string.IsNullOrEmpty(pluginDir))
                        {
                            string arch = RuntimeInformation.ProcessArchitecture switch
                            {
                                Architecture.X64 => "win-x64",
                                Architecture.X86 => "win-x86",
                                Architecture.Arm64 => "win-arm64",
                                _ => "win-x64"
                            };

                            string dllPath = Path.Combine(pluginDir, "runtimes", arch, "native", "libSkiaSharp.dll");
                            if (File.Exists(dllPath) && NativeLibrary.TryLoad(dllPath, out IntPtr handle))
                            {
                                return handle;
                            }

                            string directPath = Path.Combine(pluginDir, "libSkiaSharp.dll");
                            if (File.Exists(directPath) && NativeLibrary.TryLoad(directPath, out IntPtr handleDirect))
                            {
                                return handleDirect;
                            }
                        }
                    }
                    return IntPtr.Zero;
                });
            }
            catch
            {
                // 無視
            }
        }

        public override string Label => "疑似3D球体";
        [Display(GroupName = "テクスチャ", Name = "テクスチャを使用する", Description = "チェックを入れると、元の画像を球体全体にぐるっと貼り付けます。オフにするとベースカラーで塗りつぶされます。")]
        [ToggleSlider]
        public bool UseTexture { get => _useTexture; set => Set(ref _useTexture, value); }
        private bool _useTexture = true;

        [Display(GroupName = "テクスチャ", Name = "透過を有効にする", Description = "オフにすると、画像の透明な部分がベースカラーで塗りつぶされ、完全な不透明の球体になります。")]
        [ToggleSlider]
        public bool EnableTextureAlpha { get => _enableTextureAlpha; set => Set(ref _enableTextureAlpha, value); }
        private bool _enableTextureAlpha = true;

        [Display(GroupName = "立体化", Name = "ベースカラー", Description = "テクスチャを使用しない場合の基本色です。透過を無効にした際の背景色や、断面のフタもこの色になります。")]
        [ColorPicker]
        public System.Windows.Media.Color BaseColor { get => _baseColor; set => Set(ref _baseColor, value); }
        private System.Windows.Media.Color _baseColor = System.Windows.Media.Colors.White;

        [Display(GroupName = "描画設定", Name = "背面カリング", Description = "裏側を向いている面を非表示にします。半透明の画像を貼り付ける際に裏側が透けるのが嫌な場合はONにしてください。")]
        [ToggleSlider]
        public bool EnableCulling { get => _enableCulling; set => Set(ref _enableCulling, value); }
        private bool _enableCulling = false;

        [Display(GroupName = "描画設定", Name = "簡易ライティング", Description = "光を当てて立体感を強調します。テクスチャ使用時も明暗がつきます。")]
        [ToggleSlider]
        public bool EnableLighting { get => _enableLighting; set => Set(ref _enableLighting, value); }
        private bool _enableLighting = true;

        [Display(GroupName = "球体設定", Name = "半径")]
        [AnimationSlider("F1", "px", 0, 1000)]
        public Animation SphereRadius { get; } = new Animation(200f, 0, 1000f);

        [Display(GroupName = "球体設定", Name = "経度分割数", Description = "横方向（ぐるっと1周）の分割数です。")]
        [AnimationSlider("F0", "", 3, 128)]
        public Animation SphereSlices { get; } = new Animation(32f, 3f, 128f);

        [Display(GroupName = "球体設定", Name = "緯度分割数", Description = "縦方向（北極から南極）の分割数です。")]
        [AnimationSlider("F0", "", 2, 64)]
        public Animation SphereStacks { get; } = new Animation(16f, 2f, 64f);

        [Display(GroupName = "変形 (縦横比)", Name = "Xスケール")]
        [AnimationSlider("F1", "%", 0, 500)]
        public Animation ScaleX { get; } = new Animation(100f, 0, 500f);

        [Display(GroupName = "変形 (縦横比)", Name = "Yスケール")]
        [AnimationSlider("F1", "%", 0, 500)]
        public Animation ScaleY { get; } = new Animation(100f, 0, 500f);

        [Display(GroupName = "変形 (縦横比)", Name = "Zスケール")]
        [AnimationSlider("F1", "%", 0, 500)]
        public Animation ScaleZ { get; } = new Animation(100f, 0, 500f);

        [Display(GroupName = "クリッピング", Name = "上クリッピング", Description = "上から削る割合を指定します。")]
        [AnimationSlider("F1", "%", 0, 100)]
        public Animation ClipTop { get; } = new Animation(0f, 0, 100f);

        [Display(GroupName = "クリッピング", Name = "下クリッピング", Description = "下から削る割合を指定します。")]
        [AnimationSlider("F1", "%", 0, 100)]
        public Animation ClipBottom { get; } = new Animation(0f, 0, 100f);

        [Display(GroupName = "クリッピング", Name = "左クリッピング", Description = "左から削る割合を指定します。")]
        [AnimationSlider("F1", "%", 0, 100)]
        public Animation ClipLeft { get; } = new Animation(0f, 0, 100f);

        [Display(GroupName = "クリッピング", Name = "右クリッピング", Description = "右から削る割合を指定します。")]
        [AnimationSlider("F1", "%", 0, 100)]
        public Animation ClipRight { get; } = new Animation(0f, 0, 100f);

        [Display(GroupName = "クリッピング", Name = "穴を塞ぐ (フタ)", Description = "クリッピングした際の断面にフタを生成します。")]
        [ToggleSlider]
        public bool CloseHole { get => _closeHole; set => Set(ref _closeHole, value); }
        private bool _closeHole = true;

        public override IEnumerable<string> CreateExoVideoFilters(int keyFrameIndex, ExoOutputDescription exoOutputDescription) => [];
        public override IVideoEffectProcessor CreateVideoEffect(IGraphicsDevicesAndContext devices) => new Sphere3DProcessor(devices, this);
        protected override IEnumerable<IAnimatable> GetAnimatables() => [SphereRadius, SphereSlices, SphereStacks, ScaleX, ScaleY, ScaleZ, ClipTop, ClipBottom, ClipLeft, ClipRight];
    }

    internal class Sphere3DProcessor : IVideoEffectProcessor
    {
        private readonly IGraphicsDevicesAndContext _devices;
        private readonly Sphere3DEffect _item;
        private ID2D1Image? _input;

        // 【最適化】GPU・CPUバッファを毎フレーム作らずに使い回す
        private ID2D1Bitmap1? _cpuReadBitmap;
        private ID2D1Bitmap1? _gpuBitmap;
        private ID2D1DeviceContext? _localContext;
        private SKBitmap? _cachedTexture;

        private ID2D1Bitmap? _outD2DBitmap;
        private AffineTransform2D? _mapTransformEffect;
        private ID2D1Image? _transformOutput;
        private bool _isEffectReady = false;

        public Sphere3DProcessor(IGraphicsDevicesAndContext devices, Sphere3DEffect item)
        {
            _devices = devices;
            _item = item;
            _mapTransformEffect = new AffineTransform2D(_devices.DeviceContext);
            _transformOutput = _mapTransformEffect.Output;
        }

        public ID2D1Image Output => (_isEffectReady && _transformOutput != null) ? _transformOutput : (_input ?? throw new NullReferenceException("Input is null"));
        public void SetInput(ID2D1Image? input) { _input = input; }

        private Vector3 GetLerpedVertex(float radius, int slices, int stacks, float v, float u)
        {
            float iFloat = v * stacks;
            int i = (int)Math.Floor(iFloat);
            float tV = iFloat - i;
            if (i >= stacks) { i = stacks - 1; tV = 1f; }

            float jFloat = u * slices;
            int j = (int)Math.Floor(jFloat);
            float tU = jFloat - j;
            if (j >= slices) { j = slices - 1; tU = 1f; }

            Vector3 origP1 = GetSphereVertex(radius, (float)(i * Math.PI / stacks), (float)(j * 2 * Math.PI / slices));
            Vector3 origP2 = GetSphereVertex(radius, (float)((i + 1) * Math.PI / stacks), (float)(j * 2 * Math.PI / slices));
            Vector3 origP3 = GetSphereVertex(radius, (float)((i + 1) * Math.PI / stacks), (float)((j + 1) * 2 * Math.PI / slices));
            Vector3 origP4 = GetSphereVertex(radius, (float)(i * Math.PI / stacks), (float)((j + 1) * 2 * Math.PI / slices));

            Vector3 top = Vector3.Lerp(origP1, origP4, tU);
            Vector3 bottom = Vector3.Lerp(origP2, origP3, tU);
            return Vector3.Lerp(top, bottom, tV);
        }

        private Vector3 GetSphereVertex(float radius, float theta, float phi)
        {
            float x = radius * (float)(Math.Sin(theta) * Math.Cos(phi));
            float y = -radius * (float)(Math.Cos(theta));
            float z = radius * (float)(Math.Sin(theta) * Math.Sin(phi));
            return new Vector3(x, y, z);
        }

        private List<RenderableFace> BuildSpherePolygons(float radius, int slices, int stacks, float texW, float texH, float clipTop, float clipBottom, float clipLeft, float clipRight)
        {
            var faces = new List<RenderableFace>();
            if (clipTop + clipBottom >= 1.0f || clipLeft + clipRight >= 1.0f) return faces;

            for (int i = 0; i < stacks; i++)
            {
                float v1 = (float)i / stacks;
                float v2 = (float)(i + 1) / stacks;
                if (v2 <= clipTop || v1 >= 1.0f - clipBottom) continue;

                float actV1 = Math.Max(v1, clipTop);
                float actV2 = Math.Min(v2, 1.0f - clipBottom);

                for (int j = 0; j < slices; j++)
                {
                    float u1 = (float)j / slices;
                    float u2 = (float)(j + 1) / slices;
                    if (u2 <= clipLeft || u1 >= 1.0f - clipRight) continue;

                    float actU1 = Math.Max(u1, clipLeft);
                    float actU2 = Math.Min(u2, 1.0f - clipRight);

                    Vector3 p1 = GetLerpedVertex(radius, slices, stacks, actV1, actU1);
                    Vector3 p2 = GetLerpedVertex(radius, slices, stacks, actV2, actU1);
                    Vector3 p3 = GetLerpedVertex(radius, slices, stacks, actV2, actU2);
                    Vector3 p4 = GetLerpedVertex(radius, slices, stacks, actV1, actU2);

                    float texU1 = 1.0f - actU1;
                    float texU2 = 1.0f - actU2;

                    var uv1 = new SKPoint(texU1 * texW, actV1 * texH);
                    var uv2 = new SKPoint(texU1 * texW, actV2 * texH);
                    var uv3 = new SKPoint(texU2 * texW, actV2 * texH);
                    var uv4 = new SKPoint(texU2 * texW, actV1 * texH);

                    Vector3 center = (p1 + p2 + p3 + p4) / 4.0f;

                    Vector3 origCenter = (
                        GetLerpedVertex(radius, slices, stacks, v1, u1) +
                        GetLerpedVertex(radius, slices, stacks, v2, u1) +
                        GetLerpedVertex(radius, slices, stacks, v2, u2) +
                        GetLerpedVertex(radius, slices, stacks, v1, u2)) / 4.0f;
                    Vector3 normal = Vector3.Normalize(origCenter);

                    faces.Add(new PolygonFace
                    {
                        Vertices = new List<Vector3> { p1, p2, p3, p4 },
                        TexCoords = new List<SKPoint> { uv1, uv2, uv3, uv4 },
                        Center = center,
                        Normal = normal,
                        IsCap = false
                    });
                }
            }

            if (_item.CloseHole)
            {
                if (clipTop > 0)
                {
                    var topVertices = new List<Vector3>();
                    float yCenter = GetLerpedVertex(radius, slices, stacks, clipTop, 0).Y;
                    if (clipLeft > 0 || clipRight > 0) topVertices.Add(new Vector3(0, yCenter, 0));

                    for (int j = slices - 1; j >= 0; j--)
                    {
                        float u1 = (float)j / slices;
                        float u2 = (float)(j + 1) / slices;
                        if (u2 <= clipLeft || u1 >= 1.0f - clipRight) continue;
                        float actU1 = Math.Max(u1, clipLeft);
                        float actU2 = Math.Min(u2, 1.0f - clipRight);

                        if (topVertices.Count == (clipLeft > 0 || clipRight > 0 ? 1 : 0))
                            topVertices.Add(GetLerpedVertex(radius, slices, stacks, clipTop, actU2));
                        topVertices.Add(GetLerpedVertex(radius, slices, stacks, clipTop, actU1));
                    }

                    if (topVertices.Count >= 3)
                    {
                        faces.Add(new PolygonFace { Vertices = topVertices, Center = new Vector3(0, yCenter, 0), Normal = new Vector3(0, -1, 0), IsCap = true });
                    }
                }

                if (clipBottom > 0)
                {
                    var bottomVertices = new List<Vector3>();
                    float yCenter = GetLerpedVertex(radius, slices, stacks, 1.0f - clipBottom, 0).Y;
                    if (clipLeft > 0 || clipRight > 0) bottomVertices.Add(new Vector3(0, yCenter, 0));

                    for (int j = 0; j < slices; j++)
                    {
                        float u1 = (float)j / slices;
                        float u2 = (float)(j + 1) / slices;
                        if (u2 <= clipLeft || u1 >= 1.0f - clipRight) continue;
                        float actU1 = Math.Max(u1, clipLeft);
                        float actU2 = Math.Min(u2, 1.0f - clipRight);

                        if (bottomVertices.Count == (clipLeft > 0 || clipRight > 0 ? 1 : 0))
                            bottomVertices.Add(GetLerpedVertex(radius, slices, stacks, 1.0f - clipBottom, actU1));
                        bottomVertices.Add(GetLerpedVertex(radius, slices, stacks, 1.0f - clipBottom, actU2));
                    }

                    if (bottomVertices.Count >= 3)
                    {
                        faces.Add(new PolygonFace { Vertices = bottomVertices, Center = new Vector3(0, yCenter, 0), Normal = new Vector3(0, 1, 0), IsCap = true });
                    }
                }

                if (clipLeft > 0)
                {
                    var leftVertices = new List<Vector3>();
                    float yTop = GetLerpedVertex(radius, slices, stacks, clipTop, clipLeft).Y;
                    float yBottom = GetLerpedVertex(radius, slices, stacks, 1.0f - clipBottom, clipLeft).Y;

                    leftVertices.Add(new Vector3(0, yTop, 0));
                    leftVertices.Add(new Vector3(0, yBottom, 0));

                    for (int i = stacks - 1; i >= 0; i--)
                    {
                        float v1 = (float)i / stacks;
                        float v2 = (float)(i + 1) / stacks;
                        if (v2 <= clipTop || v1 >= 1.0f - clipBottom) continue;
                        float actV1 = Math.Max(v1, clipTop);
                        float actV2 = Math.Min(v2, 1.0f - clipBottom);

                        if (leftVertices.Count == 2) leftVertices.Add(GetLerpedVertex(radius, slices, stacks, actV2, clipLeft));
                        leftVertices.Add(GetLerpedVertex(radius, slices, stacks, actV1, clipLeft));
                    }

                    if (leftVertices.Count >= 3)
                    {
                        float phi = clipLeft * 2f * (float)Math.PI;
                        Vector3 normal = new Vector3((float)Math.Sin(phi - Math.PI / 2), 0, (float)Math.Cos(phi - Math.PI / 2));
                        faces.Add(new PolygonFace { Vertices = leftVertices, Center = new Vector3(0, (yTop + yBottom) / 2f, 0), Normal = normal, IsCap = true });
                    }
                }

                if (clipRight > 0)
                {
                    var rightVertices = new List<Vector3>();
                    float yTop = GetLerpedVertex(radius, slices, stacks, clipTop, 1.0f - clipRight).Y;
                    float yBottom = GetLerpedVertex(radius, slices, stacks, 1.0f - clipBottom, 1.0f - clipRight).Y;

                    rightVertices.Add(new Vector3(0, yBottom, 0));
                    rightVertices.Add(new Vector3(0, yTop, 0));

                    for (int i = 0; i < stacks; i++)
                    {
                        float v1 = (float)i / stacks;
                        float v2 = (float)(i + 1) / stacks;
                        if (v2 <= clipTop || v1 >= 1.0f - clipBottom) continue;
                        float actV1 = Math.Max(v1, clipTop);
                        float actV2 = Math.Min(v2, 1.0f - clipBottom);

                        if (rightVertices.Count == 2) rightVertices.Add(GetLerpedVertex(radius, slices, stacks, actV1, 1.0f - clipRight));
                        rightVertices.Add(GetLerpedVertex(radius, slices, stacks, actV2, 1.0f - clipRight));
                    }

                    if (rightVertices.Count >= 3)
                    {
                        float phi = (1.0f - clipRight) * 2f * (float)Math.PI;
                        Vector3 normal = new Vector3((float)Math.Sin(phi + Math.PI / 2), 0, (float)Math.Cos(phi + Math.PI / 2));
                        faces.Add(new PolygonFace { Vertices = rightVertices, Center = new Vector3(0, (yTop + yBottom) / 2f, 0), Normal = normal, IsCap = true });
                    }
                }
            }

            return faces;
        }

        private unsafe SKBitmap? GetTextureBitmap(int width, int height, Vortice.RawRectF rawBounds)
        {
            if (_input == null) return null;
            var dc = _devices.DeviceContext;

            // 1024pxまでなら高画質でヌルヌル動きます
            int maxTexSize = 1024;
            float scale = 1.0f;
            if (width > maxTexSize || height > maxTexSize)
            {
                scale = Math.Min((float)maxTexSize / width, (float)maxTexSize / height);
            }
            int texW = Math.Max(1, (int)(width * scale));
            int texH = Math.Max(1, (int)(height * scale));

            // 【最適化1】サイズが変わらない限り、重いD2Dコンテキストやバッファを生成せず使い回す
            if (_cpuReadBitmap == null || _cpuReadBitmap.PixelSize.Width != texW || _cpuReadBitmap.PixelSize.Height != texH)
            {
                _cpuReadBitmap?.Dispose();
                _gpuBitmap?.Dispose();
                _localContext?.Dispose();
                _cachedTexture?.Dispose();

                _cpuReadBitmap = dc.CreateBitmap(new SizeI(texW, texH), IntPtr.Zero, 0, new BitmapProperties1(new PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.CpuRead | BitmapOptions.CannotDraw));

                _localContext = dc.Device.CreateDeviceContext(DeviceContextOptions.None);
                _gpuBitmap = _localContext.CreateBitmap(new SizeI(texW, texH), new BitmapProperties1(new PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.Target));
                _localContext.Target = _gpuBitmap;

                _cachedTexture = new SKBitmap(texW, texH, SKColorType.Bgra8888, SKAlphaType.Premul);
            }

            _localContext!.BeginDraw();
            _localContext.Clear(new Color4(0, 0, 0, 0));
            _localContext.Transform = Matrix3x2.CreateTranslation(-rawBounds.Left, -rawBounds.Top) * Matrix3x2.CreateScale(scale);
            _localContext.DrawImage(_input);
            _localContext.EndDraw();

            _cpuReadBitmap!.CopyFromBitmap(_gpuBitmap);
            var map = _cpuReadBitmap.Map(MapOptions.Read);
            try
            {
                byte* srcPtr = (byte*)map.Bits;
                byte* dstPtr = (byte*)_cachedTexture!.GetPixels();
                long srcPitch = map.Pitch;
                long dstPitch = _cachedTexture.RowBytes;

                for (int y = 0; y < texH; y++)
                {
                    Buffer.MemoryCopy(srcPtr + y * srcPitch, dstPtr + y * dstPitch, dstPitch, Math.Min(srcPitch, dstPitch));
                }
            }
            finally { _cpuReadBitmap.Unmap(); }

            return _cachedTexture;
        }

        public DrawDescription Update(EffectDescription desc)
        {
            _isEffectReady = false;
            if (_input == null) return desc.DrawDescription;
            var dc = _devices.DeviceContext;
            var frame = desc.ItemPosition.Frame;

            float d2r = (float)Math.PI / 180.0f;
            var drawDesc = desc.DrawDescription;

            float scaleX = Math.Max(0.001f, (float)_item.ScaleX.GetValue(frame, desc.ItemDuration.Frame, desc.FPS) / 100f);
            float scaleY = Math.Max(0.001f, (float)_item.ScaleY.GetValue(frame, desc.ItemDuration.Frame, desc.FPS) / 100f);
            float scaleZ = Math.Max(0.001f, (float)_item.ScaleZ.GetValue(frame, desc.ItemDuration.Frame, desc.FPS) / 100f);
            Matrix4x4 localScale = Matrix4x4.CreateScale(scaleX, scaleY, scaleZ);

            Matrix4x4 localRotation = Matrix4x4.CreateRotationZ(drawDesc.Rotation.Z * d2r) *
                                       Matrix4x4.CreateRotationY(-drawDesc.Rotation.Y * d2r) *
                                       Matrix4x4.CreateRotationX(-drawDesc.Rotation.X * d2r);

            Matrix4x4 localTransform = localScale * localRotation;
            Matrix4x4 worldTranslation = Matrix4x4.CreateTranslation(drawDesc.Draw.X, drawDesc.Draw.Y, drawDesc.Draw.Z);
            Matrix4x4 perspective = new Matrix4x4(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, -0.001f, 0, 0, 0, 1);
            Matrix4x4 m_fullProjection = localTransform * worldTranslation * drawDesc.Camera * perspective;

            Vector4 projectedCenter = Vector4.Transform(Vector3.Zero, m_fullProjection);
            float tx = 0, ty = 0, tz = 0;
            if (Math.Abs(projectedCenter.W) > 1e-6f)
            {
                tx = projectedCenter.X / projectedCenter.W;
                ty = projectedCenter.Y / projectedCenter.W;
                tz = projectedCenter.W;
            }
            Matrix4x4 m_adjustment = Matrix4x4.CreateTranslation(-tx, -ty, 0);
            Matrix4x4 m_internalDraw = m_fullProjection * m_adjustment;

            if (!Matrix4x4.Invert(drawDesc.Camera, out Matrix4x4 invView)) invView = Matrix4x4.Identity;
            Vector3 worldEye = Vector3.Transform(new Vector3(0, 0, 1000), invView);

            Matrix4x4 normalTransform;
            if (!Matrix4x4.Invert(localTransform, out normalTransform)) normalTransform = Matrix4x4.Identity;
            normalTransform = Matrix4x4.Transpose(normalTransform);

            Vortice.RawRectF rawBounds;
            try { rawBounds = dc.GetImageLocalBounds(_input); } catch { return desc.DrawDescription; }
            int imgW = (int)Math.Ceiling(rawBounds.Right) - (int)Math.Floor(rawBounds.Left);
            int imgH = (int)Math.Ceiling(rawBounds.Bottom) - (int)Math.Floor(rawBounds.Top);
            if (imgW <= 0 || imgH <= 0) return desc.DrawDescription;

            SKBitmap? texture = null;
            if (_item.UseTexture) texture = GetTextureBitmap(imgW, imgH, rawBounds);

            float radius = (float)_item.SphereRadius.GetValue(frame, desc.ItemDuration.Frame, desc.FPS);
            int slices = (int)_item.SphereSlices.GetValue(frame, desc.ItemDuration.Frame, desc.FPS);
            int stacks = (int)_item.SphereStacks.GetValue(frame, desc.ItemDuration.Frame, desc.FPS);

            float clipTop = Math.Clamp((float)_item.ClipTop.GetValue(frame, desc.ItemDuration.Frame, desc.FPS) / 100f, 0f, 1f);
            float clipBottom = Math.Clamp((float)_item.ClipBottom.GetValue(frame, desc.ItemDuration.Frame, desc.FPS) / 100f, 0f, 1f);
            float clipLeft = Math.Clamp((float)_item.ClipLeft.GetValue(frame, desc.ItemDuration.Frame, desc.FPS) / 100f, 0f, 1f);
            float clipRight = Math.Clamp((float)_item.ClipRight.GetValue(frame, desc.ItemDuration.Frame, desc.FPS) / 100f, 0f, 1f);
            bool enableTextureAlpha = _item.EnableTextureAlpha;

            float texW = texture != null ? texture.Width : 1f;
            float texH = texture != null ? texture.Height : 1f;

            var faces = BuildSpherePolygons(radius, slices, stacks, texW, texH, clipTop, clipBottom, clipLeft, clipRight);
            var validFaces = new List<RenderableFace>();

            foreach (var face in faces)
            {
                Vector3 rotatedNormal = Vector3.Normalize(Vector3.TransformNormal(face.Normal, normalTransform));
                Vector3 worldFaceCenter = Vector3.Transform(face.Center, localTransform * worldTranslation);
                Vector3 viewDir = worldEye - worldFaceCenter;
                float dot = Vector3.Dot(rotatedNormal, viewDir);

                if (!_item.EnableCulling || dot > 0)
                {
                    if (dot < 0) rotatedNormal = -rotatedNormal;
                    face.DistanceSq = viewDir.LengthSquared();
                    face.CalculateColorAndBrightness(_item.BaseColor, rotatedNormal, _item.EnableLighting);
                    validFaces.Add(face);
                }
            }

            // 【追加】カメラの裏側に回った、または近すぎる頂点を持つポリゴンを破棄する（ポリゴン爆発防止）
            var visibleFaces = new List<RenderableFace>();
            foreach (var face in validFaces)
            {
                bool isBehindCamera = false;

                // ★修正: PolygonFaceにキャスト(変換)してからVerticesにアクセスする
                if (face is PolygonFace polyFace)
                {
                    foreach (var v in polyFace.Vertices)
                    {
                        Vector4 t = Vector4.Transform(v, m_internalDraw);
                        if (t.W <= 0.001f) // カメラ後方またはスレスレ
                        {
                            isBehindCamera = true;
                            break;
                        }
                    }
                }

                if (!isBehindCamera) visibleFaces.Add(face);
            }

            if (visibleFaces.Count == 0) return desc.DrawDescription;

            // 奥から描画するためにソート
            visibleFaces.Sort((a, b) => b.DistanceSq.CompareTo(a.DistanceSq));

            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            foreach (var face in visibleFaces) face.CalcBounds(m_internalDraw, ref minX, ref minY, ref maxX, ref maxY);

            if (minX > maxX || minY > maxY || float.IsInfinity(minX)) return desc.DrawDescription;

            // 異常値クランプ
            float limit = 8192f;
            minX = Math.Max(minX, -limit); maxX = Math.Min(maxX, limit);
            minY = Math.Max(minY, -limit); maxY = Math.Min(maxY, limit);
            if (minX >= maxX || minY >= maxY) return desc.DrawDescription;

            int pad = 10;
            float rawOutW = (maxX - minX) + pad * 2;
            float rawOutH = (maxY - minY) + pad * 2;

            if (rawOutW <= 0 || rawOutH <= 0 || rawOutW > 32768 || rawOutH > 32768) return desc.DrawDescription;

            // 【追加】近づきすぎて超巨大キャンバスを作ろうとした時、重くならないように上限を設けてスケールダウンする
            float renderScale = 1.0f;
            float maxCanvasSize = 2048f; // ここが上限。これ以上は重くならない
            if (rawOutW > maxCanvasSize || rawOutH > maxCanvasSize)
            {
                renderScale = Math.Min(maxCanvasSize / rawOutW, maxCanvasSize / rawOutH);
            }

            int outW = (int)Math.Ceiling(rawOutW * renderScale);
            int outH = (int)Math.Ceiling(rawOutH * renderScale);
            float drawOffsetX = -minX + pad;
            float drawOffsetY = -minY + pad;

            if (outW <= 0 || outH <= 0) return desc.DrawDescription;

            using var outBitmap = new SKBitmap(outW, outH, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(outBitmap);
            canvas.Clear(SKColors.Transparent);

            // スケールを適用して小さく描く
            canvas.Scale(renderScale, renderScale);
            canvas.Translate(drawOffsetX, drawOffsetY);

            using var paint = new SKPaint { IsAntialias = true };

            SKShader? texShader = null;
            if (texture != null && _item.UseTexture)
            {
                texShader = SKShader.CreateBitmap(texture, SKShaderTileMode.Repeat, SKShaderTileMode.Clamp);
            }

            foreach (var face in visibleFaces) face.Draw(canvas, m_internalDraw, paint, texShader, enableTextureAlpha);

            texShader?.Dispose();

            _outD2DBitmap?.Dispose();
            _outD2DBitmap = dc.CreateBitmap(new SizeI(outW, outH), outBitmap.GetPixels(), outBitmap.RowBytes, new Vortice.Direct2D1.BitmapProperties(new PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied)));

            if (_mapTransformEffect != null && _outD2DBitmap != null)
            {
                _mapTransformEffect.SetInput(0, _outD2DBitmap, true);

                // 【追加】小さく描いた分、GPU側で元のサイズに拡大して表示を戻す
                Matrix3x2 invScaleMatrix = Matrix3x2.CreateScale(1.0f / renderScale);
                Matrix3x2 offsetMatrix = Matrix3x2.CreateTranslation(-drawOffsetX, -drawOffsetY);
                _mapTransformEffect.TransformMatrix = invScaleMatrix * offsetMatrix;

                _isEffectReady = true;
            }

            return drawDesc with
            {
                Draw = drawDesc.Draw with { X = tx, Y = ty, Z = -tz },
                Rotation = Vector3.Zero,
                Camera = Matrix4x4.Identity
            };
        }

        public void ClearInput() { _input = null; }
        public void Dispose()
        {
            // キャッシュしたGPU・CPUリソースも最後にきっちり破棄
            _cpuReadBitmap?.Dispose();
            _gpuBitmap?.Dispose();
            _localContext?.Dispose();
            _cachedTexture?.Dispose();
            _outD2DBitmap?.Dispose();
            _transformOutput?.Dispose();
            _mapTransformEffect?.Dispose();
        }
    }

    internal abstract class RenderableFace
    {
        public Vector3 Center { get; set; }
        public Vector3 Normal { get; set; }
        public float DistanceSq { get; set; }
        public SKColor BaseColor { get; set; }
        public float Brightness { get; set; } = 1.0f;
        public bool IsCap { get; set; } = false;

        public void CalculateColorAndBrightness(System.Windows.Media.Color bCol, Vector3 normal, bool enableLighting)
        {
            if (!enableLighting) { BaseColor = new SKColor(bCol.R, bCol.G, bCol.B, bCol.A); Brightness = 1.0f; return; }
            float intensity = Vector3.Dot(normal, Vector3.Normalize(new Vector3(-1, -1, 1)));
            Brightness = 0.3f + 0.7f * Math.Clamp((intensity + 1f) / 2f, 0f, 1f);
            BaseColor = new SKColor((byte)(bCol.R * Brightness), (byte)(bCol.G * Brightness), (byte)(bCol.B * Brightness), bCol.A);
        }

        public abstract void CalcBounds(Matrix4x4 m, ref float minX, ref float minY, ref float maxX, ref float maxY);
        public abstract void Draw(SKCanvas canvas, Matrix4x4 m, SKPaint paint, SKShader? texShader, bool enableTextureAlpha);

        protected Vector2 Project(Vector3 p, Matrix4x4 m)
        {
            Vector4 t = Vector4.Transform(p, m);
            float w = t.W; // Wが0になるポリゴンは事前に破棄されるためそのまま割ってOK
            return new Vector2(t.X / w, t.Y / w);
        }
        protected void UpdateBounds(Vector2 p, ref float minX, ref float minY, ref float maxX, ref float maxY)
        {
            if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X;
            if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y;
        }
    }

    internal class PolygonFace : RenderableFace
    {
        public List<Vector3> Vertices = new();
        public List<SKPoint> TexCoords = new();

        // 【最適化3】ループ内で配列を毎フレーム何千回も作るのを防ぎ、事前に用意した配列を使い回す
        public SKPoint[] PositionsBuf = new SKPoint[4];
        public SKPoint[] TexsBuf = new SKPoint[4];
        public SKColor[] ColorsBuf = new SKColor[4];
        public static readonly ushort[] IndicesBuf = new ushort[] { 0, 1, 2, 0, 2, 3 };

        public override void CalcBounds(Matrix4x4 m, ref float minX, ref float minY, ref float maxX, ref float maxY)
        {
            foreach (var v in Vertices) UpdateBounds(Project(v, m), ref minX, ref minY, ref maxX, ref maxY);
        }

        public override void Draw(SKCanvas canvas, Matrix4x4 m, SKPaint paint, SKShader? texShader, bool enableTextureAlpha)
        {
            if (!IsCap && texShader != null && TexCoords.Count == 4 && Vertices.Count == 4)
            {
                for (int i = 0; i < 4; i++)
                {
                    var p = Project(Vertices[i], m);
                    PositionsBuf[i] = new SKPoint(p.X, p.Y);
                    TexsBuf[i] = TexCoords[i];
                }

                if (!enableTextureAlpha)
                {
                    paint.Shader = null;
                    paint.Color = new SKColor(BaseColor.Red, BaseColor.Green, BaseColor.Blue, 255);
                    paint.Style = SKPaintStyle.StrokeAndFill;
                    paint.StrokeWidth = 0.5f;
                    paint.StrokeJoin = SKStrokeJoin.Round;
                    paint.IsAntialias = true;

                    using var path = new SKPath();
                    path.MoveTo(PositionsBuf[0].X, PositionsBuf[0].Y);
                    for (int i = 1; i < 4; i++) path.LineTo(PositionsBuf[i].X, PositionsBuf[i].Y);
                    path.Close();
                    canvas.DrawPath(path, paint);
                }

                byte b = (byte)(255 * Brightness);
                var lightingColor = new SKColor(b, b, b, 255);
                for (int i = 0; i < 4; i++) ColorsBuf[i] = lightingColor;

                paint.Shader = texShader;
                paint.Style = SKPaintStyle.Fill;

                paint.IsAntialias = false;
                canvas.DrawVertices(SKVertexMode.Triangles, PositionsBuf, TexsBuf, ColorsBuf, IndicesBuf, paint);

                paint.IsAntialias = true;
                canvas.DrawVertices(SKVertexMode.Triangles, PositionsBuf, TexsBuf, ColorsBuf, IndicesBuf, paint);

                paint.Shader = null;
            }
            else
            {
                paint.Color = BaseColor;
                paint.Style = SKPaintStyle.StrokeAndFill;
                paint.StrokeWidth = 0.5f;
                paint.StrokeJoin = SKStrokeJoin.Round;
                paint.IsAntialias = true;

                using var path = new SKPath();
                var p0 = Project(Vertices[0], m);
                path.MoveTo(p0.X, p0.Y);
                for (int i = 1; i < Vertices.Count; i++)
                {
                    var p = Project(Vertices[i], m);
                    path.LineTo(p.X, p.Y);
                }
                path.Close();
                canvas.DrawPath(path, paint);
            }
        }
    }
}