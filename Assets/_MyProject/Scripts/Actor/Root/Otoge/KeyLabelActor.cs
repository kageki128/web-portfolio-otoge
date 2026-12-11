using System.Threading;
using Cysharp.Threading.Tasks;
using LitMotion;
using TMPro;
using UnityEngine;

namespace MyProject.Actor
{
    /// <summary>
    /// レーン上に表示する、1つのキー割り当てのラベル。
    /// </summary>
    [RequireComponent(typeof(TMP_Text))]
    public class KeyLabelActor : ActorBase
    {
        const float FadeDuration = 0.033f;
        const float ActiveAlpha = 1f;

        TMP_Text text;
        Color baseColor;
        MotionHandle colorHandle;

        public override void Initialize()
        {
            text = GetComponent<TMP_Text>();
            baseColor = text.color;
        }

        public override UniTask ShowAsync(CancellationToken ct)
        {
            colorHandle.TryCancel();
            text.color = baseColor;
            return UniTask.CompletedTask;
        }

        public override UniTask HideAsync(CancellationToken ct)
        {
            return UniTask.CompletedTask;
        }

        public void SetKey(string key) => text.text = key;

        public void LightUp()
        {
            colorHandle.TryCancel();
            var color = baseColor;
            color.a = ActiveAlpha;
            text.color = color;
        }

        public void LightDown()
        {
            colorHandle.TryCancel();
            colorHandle = LMotion.Create(text.color, baseColor, FadeDuration)
                .Bind(value => text.color = value)
                .AddTo(this);
        }
    }
}
