using UnityEngine;

namespace Cubisc.Motion
{
    [AddComponentMenu("")]
    [DefaultExecutionOrder(-50)]
    public sealed class TweenDriver : MonoBehaviour
    {
        void Update() => Tween.Drive(this);
        void OnDestroy() => Tween.Detach(this);
    }
}
