using System;
using UnityEngine;

namespace LottiePlugin
{
    [AddComponentMenu("Lottie/Animated Sprite")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class AnimatedSprite : MonoBehaviour
    {
        [SerializeField] private TextAsset _animationJson = null;
        [SerializeField] private string _resourcesPath = string.Empty;
        [SerializeField, Min(1)] private int _textureWidth = 128;
        [SerializeField, Min(1)] private int _textureHeight = 128;
        [SerializeField] private Vector2 _pivot = new Vector2(0.5f, 0.5f);
        [SerializeField, Min(0.01f)] private float _pixelsPerUnit = 100f;
        [SerializeField] private Material _material = null;
        [SerializeField] private bool _playOnAwake = true;
        [SerializeField] private bool _loop = true;
        [SerializeField, Min(0f)] private float _animationSpeed = 1f;
        [SerializeField, Min(1)] private int _targetFps = 30;

        public LottieAnimation Animation { get; private set; }

        private SpriteRenderer _renderer;
        private Sprite _sprite;
        private Sprite _originalSprite;
        private Material _boundMaterial;
        private Material _originalMaterial;

        private void Start()
        {
            if (Animation == null && CreateIfNeededAndReturnLottieAnimation() != null && _playOnAwake)
                Play();
        }

        internal LottieAnimation CreateIfNeededAndReturnLottieAnimation()
        {
            if (Animation == null && _animationJson != null)
                LoadFromAnimationJson(_animationJson.text, (uint)Mathf.Max(1, _textureWidth),
                    (uint)Mathf.Max(1, _textureHeight), _resourcesPath);
            return Animation;
        }

        private void Update()
        {
            Animation?.UpdateAsync(_animationSpeed);
        }

        public void Play() => Animation?.Play();
        public void Pause() => Animation?.Pause();

        public void Stop() => Animation?.StopPlayback(0);

        /// <summary>Loads an animation paused on its first frame.</summary>
        public void LoadFromAnimationJson(string jsonData, uint width, uint height, string resourcesPath = "")
        {
            if (_renderer == null)
                _renderer = GetComponent<SpriteRenderer>();

            Material material = _material != null ? _material : Resources.Load<Material>("RLottie/Sprite");
            if (material == null)
                throw new InvalidOperationException("The RLottie sprite material is missing.");

            var options = new LottieAnimationOptions
            {
                TargetFps = _targetFps,
                RequireTexture2D = true,
                UseManagedTextureUpload = !Application.isPlaying
            };
            LottieAnimation animation = LottieAnimation.LoadFromJsonData(jsonData, resourcesPath ?? string.Empty,
                width, height, options);
            Sprite sprite;
            try
            {
                animation.Loop = _loop;
                animation.StopPlayback(0);
                sprite = CreateSprite(animation.OutputTexture);
            }
            catch
            {
                animation.Dispose();
                throw;
            }

            ReleaseAnimation();
            Animation = animation;
            Animation.OutputTextureReplaced += ReplaceSprite;
            _originalSprite = _renderer.sprite;
            _originalMaterial = _renderer.sharedMaterial;
            _sprite = sprite;
            _boundMaterial = material;
            _renderer.sprite = _sprite;
            _renderer.sharedMaterial = _boundMaterial;
        }

        private Sprite CreateSprite(Texture outputTexture)
        {
            if (!(outputTexture is Texture2D texture))
                throw new InvalidOperationException("AnimatedSprite requires a Texture2D output.");

            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), _pivot,
                Mathf.Max(0.01f, _pixelsPerUnit), 0, SpriteMeshType.FullRect, Vector4.zero, false);
            if (sprite == null)
                throw new InvalidOperationException("Unity could not create the RLottie sprite.");

            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        private void ReplaceSprite(Texture previous, Texture replacement)
        {
            if (_renderer == null || _sprite == null || _renderer.sprite != _sprite || _sprite.texture != previous)
                return;

            Sprite sprite = CreateSprite(replacement);
            _renderer.sprite = sprite;
            DestroyGeneratedSprite();
            _sprite = sprite;
        }

        private void OnDestroy() => ReleaseAnimation();

        internal void ReleaseAnimation()
        {
            if (Animation == null)
                return;

            Animation.OutputTextureReplaced -= ReplaceSprite;
            if (_renderer != null)
            {
                if (_renderer.sprite == _sprite)
                    _renderer.sprite = _originalSprite;
                if (_renderer.sharedMaterial == _boundMaterial)
                    _renderer.sharedMaterial = _originalMaterial;
            }

            DestroyGeneratedSprite();
            _sprite = null;
            Animation.Dispose();
            Animation = null;
        }

        private void DestroyGeneratedSprite()
        {
            if (Application.isPlaying)
                Destroy(_sprite);
            else
                DestroyImmediate(_sprite);
        }
    }
}
