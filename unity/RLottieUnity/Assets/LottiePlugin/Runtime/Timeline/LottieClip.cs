using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace LottiePlugin.Timeline
{
    [System.ComponentModel.DisplayName("Lottie Clip")]
    public sealed class LottieClip : PlayableAsset, ITimelineClipAsset
    {
        [Tooltip("Repeat the source animation if the clip runs past its last frame.")]
        public bool LoopSource;

        public ClipCaps clipCaps => ClipCaps.ClipIn | ClipCaps.SpeedMultiplier;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<LottieClipBehaviour>.Create(graph);
            playable.GetBehaviour().LoopSource = LoopSource;
            return playable;
        }
    }

    internal sealed class LottieClipBehaviour : PlayableBehaviour
    {
        public bool LoopSource;
    }
}
