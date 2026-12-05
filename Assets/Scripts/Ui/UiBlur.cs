using System;
using UnityEngine;

namespace XCity
{
    // Blurs the finished camera image for the glass backdrop: full size to 1/2, 1/4, 1/8, then back to 1/4.
    // XCityUiRoot adds it to the camera only while blur is allowed and glass is on screen.
    [RequireComponent(typeof(Camera))]
    internal sealed class UiBlur : MonoBehaviour
    {
        private const string ShaderName = "XCityUiBlur";
        private Material _material;
        private RenderTexture _half, _quarter, _eighth, _result;

        internal RenderTexture Texture => _result;
        // Raised when Texture is replaced (first frame, resolution change).
        internal event Action Changed;

        private void Awake()
        {
            var shader = Resources.Load<Shader>(ShaderName);
            if (shader == null || !shader.isSupported)
            {
                Debug.LogError("XCity UI blur shader is missing or unsupported.", this);
                enabled = false;
                return;
            }
            _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            Graphics.Blit(source, destination);
            if (_result == null || _half.width != Half(source.width) || _half.height != Half(source.height))
                Allocate(source.width, source.height);
            Graphics.Blit(source, _half, _material, 0);
            Graphics.Blit(_half, _quarter, _material, 0);
            Graphics.Blit(_quarter, _eighth, _material, 0);
            Graphics.Blit(_eighth, _result, _material, 1);
        }

        private static int Half(int size) => Mathf.Max(1, size / 2);

        private void Allocate(int width, int height)
        {
            Release();
            _half = Create(Half(width), Half(height));
            _quarter = Create(Half(_half.width), Half(_half.height));
            _eighth = Create(Half(_quarter.width), Half(_quarter.height));
            _result = Create(_quarter.width, _quarter.height);
            Changed?.Invoke();
        }

        private static RenderTexture Create(int width, int height) =>
            new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
            {
                name = "XCityUiBlur",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

        private void Release()
        {
            foreach (var texture in new[] { _half, _quarter, _eighth, _result })
                if (texture != null)
                {
                    texture.Release();
                    Destroy(texture);
                }
            _half = _quarter = _eighth = _result = null;
        }

        private void OnDestroy()
        {
            Release();
            if (_material != null) Destroy(_material);
        }
    }
}
