using System;
using LottiePlugin.UI;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using UnityEngine.UI;

namespace LottiePlugin.Timeline
{
    [TrackClipType(typeof(LottieClip))]
    [TrackBindingType(typeof(GameObject))]
    [TrackColor(0.17f, 0.72f, 0.66f)]
    public sealed class LottieTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject owner, int inputCount)
        {
            return ScriptPlayable<LottieTrackMixer>.Create(graph, inputCount);
        }
    }

    internal sealed class LottieTrackMixer : PlayableBehaviour
    {
        private GameObject _target;
        private AnimatedImage _image;
        private AnimatedSprite _sprite;
        private LottieAnimation _animation;
        private Texture _originalTexture;
        private bool _ownsPreview;
        private bool _resumePlayback;
        private int _originalFrame;
        private int _lastFrame = -1;

        private LottieAnimation BoundAnimation => _image != null ? _image.Animation :
            _sprite != null ? _sprite.Animation : null;

        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            var target = playerData as GameObject;
            if (target != _target)
            {
                Release();
                _target = target;
                _image = target != null ? target.GetComponent<AnimatedImage>() : null;
                _sprite = target != null && _image == null ? target.GetComponent<AnimatedSprite>() : null;
            }

            // Timeline can give more than one clip weight at a cut. One source frame can be displayed.
            int activeInput = -1;
            float strongestWeight = 0f;
            for (int i = 0; i < playable.GetInputCount(); i++)
            {
                float weight = playable.GetInputWeight(i);
                if (weight > 0f && weight >= strongestWeight)
                {
                    strongestWeight = weight;
                    activeInput = i;
                }
            }

            if (activeInput < 0 || !(_image != null && _image.isActiveAndEnabled ||
                                    _sprite != null && _sprite.isActiveAndEnabled))
            {
                Release();
                return;
            }

            if (_animation == null || _animation != BoundAnimation)
            {
                Release();
                Acquire();
            }

            if (_animation == null || _animation.TotalFramesCount <= 0 || _animation.FrameRate <= 0)
                return;

            var input = (ScriptPlayable<LottieClipBehaviour>)playable.GetInput(activeInput);
            double frame = Math.Floor(Math.Max(0d, input.GetTime()) * _animation.FrameRate + 1e-8);
            long count = _animation.TotalFramesCount;
            int nextFrame = (int)(input.GetBehaviour().LoopSource ? frame % count : Math.Min(frame, count - 1));
            if (_animation.IsPlaying)
                _animation.Pause();
            if (_lastFrame != nextFrame || _animation.CurrentFrame != nextFrame)
            {
                _animation.DrawOneFrame(nextFrame);
                _lastFrame = nextFrame;
            }
        }

        public override void OnPlayableDestroy(Playable playable) => Release();

        private void Acquire()
        {
            _animation = BoundAnimation;
            _ownsPreview = _animation == null && !Application.isPlaying;
            if (_ownsPreview && _image != null)
            {
                var rawImage = _image.RawImage != null ? _image.RawImage : _image.GetComponent<RawImage>();
                _originalTexture = rawImage != null ? rawImage.texture : null;
            }
            if (_animation == null)
                _animation = _image != null ? _image.CreateIfNeededAndReturnLottieAnimation() :
                    _sprite.CreateIfNeededAndReturnLottieAnimation();
            if (_animation == null)
                return;
            _originalFrame = _animation.CurrentFrame;
            _resumePlayback = _animation.IsPlaying;
        }

        private void Release()
        {
            if (_animation != null && _animation == BoundAnimation)
            {
                if (_ownsPreview)
                {
                    if (_image != null)
                    {
                        var rawImage = _image.RawImage;
                        bool restoreTexture = rawImage != null && rawImage.texture == _animation.OutputTexture;
                        _image.DisposeLottieAnimation();
                        if (restoreTexture)
                            rawImage.texture = _originalTexture;
                    }
                    else if (_sprite != null)
                    {
                        _sprite.ReleaseAnimation();
                    }
                }
                else
                {
                    if (_lastFrame >= 0 && _animation.CurrentFrame != _originalFrame)
                        _animation.DrawOneFrame(_originalFrame);
                    if (_resumePlayback)
                        _animation.Play();
                }
            }

            _animation = null;
            _originalTexture = null;
            _ownsPreview = false;
            _resumePlayback = false;
            _lastFrame = -1;
        }
    }
}
